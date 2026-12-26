using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Server;
using TrialStart;

// 命令行：试开检查 <服务端目录> [--report 报告文件] [--seconds 开着观察多少秒]
// 退出码：0 能开，1 能开但有要看的，2 开不起来，3 没有检查成。
try { Console.OutputEncoding = new UTF8Encoding(false); }
catch (IOException) { } // 没有控制台窗口时保持系统编码，报告文件不受影响。

if (args is ["--trial-child", var result, var watch])
    return TrialHost.Run(result, int.Parse(watch, CultureInfo.InvariantCulture));

string? root = null, report = null;
int seconds = 15;
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--report" && i + 1 < args.Length) report = args[++i];
    else if (args[i] == "--seconds" && i + 1 < args.Length && int.TryParse(args[i + 1], out int value) && value is >= 3 and <= 600)
    {
        seconds = value;
        i++;
    }
    else if (root == null && !args[i].StartsWith("--", StringComparison.Ordinal)) root = args[i];
    else return Usage();
}
if (root == null) return Usage();

try
{
    root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
    foreach (string needed in new[] { "Server.MirDB", Path.Combine("Configs", "Setup.ini") })
        if (!File.Exists(Path.Combine(root, needed)))
            throw new IOException($"这里不像服务端目录，缺少 {needed}。目录：{root}");

    // 占住和 M2、控制台同一把锁。正在开服时拿不到，检查期间也不会有人把服打开。
    using var lease = ServerInstallLease.Acquire(root);
    using var copy = TrialCopy.Create(root);
    Console.WriteLine("已复制一份到临时目录，地图只做链接。接着用副本试开，正式的文件一个都不改。");

    string output = Path.Combine(copy.Root, "试开结果.json");
    var start = new ProcessStartInfo
    {
        FileName = Environment.ProcessPath!, WorkingDirectory = copy.Root, UseShellExecute = false, RedirectStandardError = true,
        StandardErrorEncoding = Encoding.UTF8
    };
    if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "试开检查.dll"));
    foreach (string value in new[] { "--trial-child", output, seconds.ToString(CultureInfo.InvariantCulture) })
        start.ArgumentList.Add(value);
    using var child = Process.Start(start) ?? throw new InvalidOperationException("试开进程没有启动。");
    Task<string> errors = child.StandardError.ReadToEndAsync();
    bool finished = child.WaitForExit(TimeSpan.FromSeconds(TrialHost.StartLimitSeconds + seconds + 90));
    if (!finished)
    {
        child.Kill(entireProcessTree: true);
        child.WaitForExit();
    }
    TrialResult trial = File.Exists(output)
        ? JsonSerializer.Deserialize<TrialResult>(File.ReadAllText(output))!
        : new TrialResult { Failure = finished ? "试开中途程序直接退出了。" : "试开超时，一直没有结束。" };
    string crash = await errors;
    if (!trial.Completed && crash.Trim().Length > 0) trial.Errors.Insert(0, crash.Trim());

    Console.WriteLine();
    Console.WriteLine(TrialReport.Write(root, trial, 12, out int code));
    if (report != null) File.WriteAllText(report, TrialReport.Write(root, trial, int.MaxValue, out _), new UTF8Encoding(true));
    return code;
}
catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException or ArgumentException or
    JsonException or System.ComponentModel.Win32Exception)
{
    Console.Error.WriteLine("没有检查成：" + error.Message);
    return 3;
}

static int Usage()
{
    Console.Error.WriteLine("用法：试开检查 <服务端目录> [--report 报告文件] [--seconds 观察秒数 3 到 600]");
    return 3;
}
