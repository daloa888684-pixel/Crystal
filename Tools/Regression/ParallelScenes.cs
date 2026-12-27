using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Regression;

// 单路和夜间保持原流程。并发时复用同一份构建，进程间不共享静态状态、数据库和日志。
internal static class ParallelScenes
{
    private const string Variable = "ENGINE_REGRESSION_WORKERS";

    internal static int Count()
    {
        string? value = Environment.GetEnvironmentVariable(Variable);
        if (string.IsNullOrEmpty(value)) return 1;
        if (value.Length == 1 && value[0] is >= '1' and <= '8') return value[0] - '0';
        throw new InvalidOperationException("验收并发数必须是 1 至 8");
    }

    internal static async Task Run(string[] names, bool repeat, int workers, string evidence,
        Action<Outcome> publish, CancellationToken cancellation)
    {
        Check.That(names.Distinct(StringComparer.Ordinal).Count() == names.Length && (!repeat || names.Length == 1),
            "登记场景名称重复");
        int total = repeat ? workers : names.Length;
        int next = -1;
        var sync = new object();
        async Task Lane(int slot)
        {
            while (!cancellation.IsCancellationRequested)
            {
                int index = repeat ? slot - 1 : Interlocked.Increment(ref next);
                if (index >= total) return;
                string name = repeat ? names[0] : names[index];
                string title = repeat ? $"{name}（第 {slot} 路）" : name;
                string directory = Path.Combine(evidence, $"场景{index + 1:D3}-路{slot}");
                var watch = Stopwatch.StartNew();
                Outcome row;
                try
                {
                    string detail = await RunOne(name, directory, slot);
                    row = new Outcome(title, true, detail, watch.Elapsed.TotalSeconds);
                }
                catch (Exception error)
                {
                    row = new Outcome(title, false, error.GetBaseException().Message, watch.Elapsed.TotalSeconds);
                    lock (sync)
                        File.AppendAllText(Path.Combine(evidence, "失败详情.log"),
                            $"{title}{Environment.NewLine}{error}{Environment.NewLine}");
                }
                lock (sync) publish(row);
                if (repeat) return;
            }
        }

        await Task.WhenAll(Enumerable.Range(1, workers).Select(Lane));
        cancellation.ThrowIfCancellationRequested();
    }

    private static async Task<string> RunOne(string name, string directory, int slot)
    {
        Check.That(!Directory.Exists(directory), "并发验收目录已存在");
        Directory.CreateDirectory(directory);
        var start = new ProcessStartInfo
        {
            FileName = Environment.ProcessPath!,
            WorkingDirectory = directory,
            CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Assembly.GetEntryAssembly()!.Location);
        foreach (string arg in new[] { "--scene", directory, name }) start.ArgumentList.Add(arg);
        start.Environment.Remove(Variable);
        start.Environment["ENGINE_REGRESSION_LOOPBACK_SLOT"] = slot.ToString(CultureInfo.InvariantCulture);

        DateTime begin = DateTime.UtcNow;
        using var child = Process.Start(start) ?? throw new InvalidOperationException("场景进程未能启动");
        var output = child.StandardOutput.ReadToEndAsync();
        var error = child.StandardError.ReadToEndAsync();
        await child.WaitForExitAsync();
        await File.WriteAllTextAsync(Path.Combine(directory, "运行.log"), await output + await error);

        string report = Directory.EnumerateFiles(directory, "报告_*.md").Single();
        string folder = Directory.EnumerateDirectories(directory, "证据_*").Single();
        string json = Path.Combine(folder, "结果.json");
        Check.That(File.GetLastWriteTimeUtc(report) >= begin && File.GetLastWriteTimeUtc(json) >= begin &&
            Path.GetFileName(folder) == "证据_" + Path.GetFileNameWithoutExtension(report)["报告_".Length..] &&
            !Directory.Exists(Path.Combine(directory, "共享隔离区")), "验收记录不属于本轮或隔离区未释放");
        var rows = JsonSerializer.Deserialize<Outcome[]>(await File.ReadAllTextAsync(json));
        if (rows is not [var item] || item == null || item.Name != name)
            throw new InvalidOperationException("回执与本轮登记场景不符");
        Check.That(child.ExitCode == 0 && item.Passed, $"退出码 {child.ExitCode}，{item.Detail}");
        return item.Detail;
    }
}
