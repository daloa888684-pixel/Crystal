using System.Globalization;
using System.Text;
using System.Text.Json;
using Regression;

Console.OutputEncoding = Encoding.UTF8;

if (args is ["--isolated-host", var port, var profile, var hostReport])
{
    try { await Lab.RunHost(int.Parse(port, CultureInfo.InvariantCulture), profile, hostReport); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args is not [("--all" or "--night" or "--load" or "--smoke" or "--scene"), var output, ..])
{
    Console.Error.WriteLine("用法：Regression [--all|--night|--load|--smoke|--scene] 报告目录 [--seconds 秒数|场景名]");
    return 2;
}

string mode = args[0];
int seconds = 7200;
string? selected = mode == "--scene" && args.Length == 3 ? args[2] : null;
if (selected == null && (mode == "--scene" || args.Length != 2))
{
    if (args is not [("--load" or "--smoke"), _, "--seconds", var raw] ||
        !int.TryParse(raw, out seconds) || seconds is < 10 or > 7200)
    {
        Console.Error.WriteLine("仅压测试运行可以指定 10 至 7200 秒。");
        return 2;
    }
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };
string root = Path.GetFullPath(output);
Directory.CreateDirectory(root);
using var runLease = AcquireRunLease(root);
if (runLease == null) return 2;
string date = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
string evidence = Path.Combine(root, "证据_" + date);
Directory.CreateDirectory(evidence);
string report = Path.Combine(root, "报告_" + date + ".md");
var results = new List<Outcome>();

async Task Run(string title, Func<Task<string>> test)
{
    DateTimeOffset start = DateTimeOffset.UtcNow;
    try
    {
        string detail = await test();
        results.Add(new Outcome(title, true, detail, (DateTimeOffset.UtcNow - start).TotalSeconds));
        Console.WriteLine($"通过 {title} {detail}");
    }
    catch (Exception error)
    {
        results.Add(new Outcome(title, false, error.GetBaseException().Message,
            (DateTimeOffset.UtcNow - start).TotalSeconds));
        File.AppendAllText(Path.Combine(evidence, "失败详情.log"), title + Environment.NewLine + error + Environment.NewLine);
        Console.Error.WriteLine($"失败 {title} {error.Message}");
    }
    WriteReport();
}

void WriteReport()
{
    var lines = new List<string>
    {
        "# 雄哥引擎自动测试",
        "",
        $"模式 {mode}，启动时间 {date}，通过 {results.Count(item => item.Passed)}，失败 {results.Count(item => !item.Passed)}。",
        "",
        "| 场景 | 结果 | 用时（秒） | 观察 |",
        "| --- | --- | ---: | --- |"
    };
    foreach (var result in results)
        lines.Add($"| {result.Name} | {(result.Passed ? "通过" : "失败")} | {result.Seconds:F1} | {result.Detail.Replace("|", "｜").ReplaceLineEndings(" ")} |");
    lines.Add("");
    lines.Add($"[服务端日志、采样与账户快照]({Path.GetFileName(evidence)})");
    File.WriteAllLines(report, lines, new UTF8Encoding(false));
    File.WriteAllText(Path.Combine(evidence, "结果.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
}

WriteReport();
if (mode is "--all" or "--night" or "--scene")
{
    var scenarios = ScenarioAttribute.All().Where(scene => mode != "--scene" || scene.Title == selected).ToArray();
    if (scenarios.Length == 0) throw new InvalidOperationException("没有找到已登记的验收场景");
    foreach (var scenario in scenarios)
        await Run(scenario.Title, () => scenario.Run(root, evidence, cancellation.Token));
}
if (mode is "--night" or "--load" or "--smoke")
{
    await Run(mode == "--smoke" ? "压力预跑" : $"50 机器人 {seconds} 秒压测",
        () => Pressure.Run(root, evidence, mode == "--smoke" ? 2 : 50, seconds, cancellation.Token));
}
Console.WriteLine(report);
return results.All(result => result.Passed) && !cancellation.IsCancellationRequested ? 0 : 1;

static FileStream? AcquireRunLease(string root)
{
    try
    {
        return new FileStream(Path.Combine(root, ".regression-run.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
    }
    catch (IOException error)
    {
        Console.Error.WriteLine($"无法独占共享验收区 {error.Message}");
        return null;
    }
}

internal sealed record Outcome(string Name, bool Passed, string Detail, double Seconds);
