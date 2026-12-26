using GomImportCheck;
using GomImportCheck.Tests;

if (args.Length == 2 && args[0] == "--样例") { Samples.Create(args[1]); return 0; }
if (args.Length >= 2 && args[0] == "--扫描")
{
    var watch = System.Diagnostics.Stopwatch.StartNew();
    var result = Scanner.Scan(args[1], Console.WriteLine);
    Console.WriteLine(Report.Write(result, args.Length > 2 ? args[2] : Report.DefaultOutput(args[1])));
    Console.WriteLine($"{result.Score}% {result.Findings.Count} 处 {watch.Elapsed.TotalSeconds:0.0} 秒 内存 {GC.GetTotalMemory(false) / 1048576} MB");
    foreach (var p in result.LoadProblems.Take(20)) Console.WriteLine($"引擎提示 {p.File}: {p.Message}");
    return 0;
}
return 0;
