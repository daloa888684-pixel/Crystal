// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using System.Text.RegularExpressions;
using ScriptCheckup;
using ScriptCheckup.Tests;

// 不带参数：跑全部测试。
// --样例 文件夹：在那里生成一个自己写的小服务端，里面故意写错几处，可以拿来试工具。
// --扫 服务端文件夹 [每条列几处]：不开窗口扫一次，结果打在屏幕上。
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
if (args is ["--扫", var path, ..])
{
    var r = Scanner.Scan(path, s => Console.Error.WriteLine($"{DateTime.Now:ss.f} {s}"));
    foreach (var n in r.Notes) Console.WriteLine("! " + n);
    foreach (var g in r.Findings.GroupBy(f => (f.Severity, f.Id, f.Title)).OrderBy(g => g.Key.Severity).ThenByDescending(g => g.Count()))
    {
        Console.WriteLine($"== {g.Key.Severity} {g.Key.Id} {g.Key.Title} ×{g.Count()}");
        foreach (var f in g.Take(args.Length > 2 ? int.Parse(args[2]) : 3)) Console.WriteLine($"   {f.File}:{f.Line} {f.Page} | {f.Text} | {f.What} → {f.Fix}");
    }
    Console.WriteLine($"{r.Files} 个文件 {r.Lines} 行 {r.Pages} 页，{r.Took.TotalSeconds:0.0} 秒，{r.Findings.Count} 条");
    return 0;
}

// --认得 词表：一行一个「类 Tab 词」，把这一版引擎认得的打出来，用来更新「要等合并的命令」那张表。
if (args is ["--认得", var words])
{
    var rows = File.ReadAllLines(words).Select(l => l.Split('\t')).Where(p => p.Length > 1).ToList();
    using var engine = new EngineHost();
    foreach (var p in rows) if (engine.Knows(p[0], p[1])) Console.WriteLine(string.Join('\t', p));
    return 0;
}

if (args is ["--样例", var place]) { Samples.Demo(Path.GetFullPath(place)); Console.WriteLine("样例服务端放在：" + place); return 0; }

int passed = 0, failed = 0;
void Check(string what, bool good, string detail = "")
{
    if (good) { passed++; return; }
    failed++;
    Console.WriteLine($"不对：{what}{(detail.Length > 0 ? "　" + detail : "")}");
}

string work = Path.Combine(Path.GetTempPath(), "ScriptCheckupTests_" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(work);
try
{
    if (args is not ["--刷怪测试"])
    {
        Samples.CreateDatabase(work);
        EveryRule();
        More.Run(work, Check);
    }
    SpawnTests.Run(work, Check);
}
finally { Directory.Delete(work, true); }
Console.WriteLine($"对的 {passed} 条，不对的 {failed} 条");
return failed == 0 ? 0 : 1;

// 每条规则都有会报和不该报的样例。普通 NPC 的样例放进同一个服务端一次扫完，动到公共文件的各扫各的
void EveryRule()
{
    var all = Samples.Read();
    List<Sample> samples;
    using (var engine = new EngineHost())
    {
        samples = all.Where(s => s.Fits(engine)).ToList();
        // 要等合并的命令表：一批要么都认得，要么都不认得。只认得一半，就是表旧了
        foreach (var batch in new Upcoming().All.Where(a => a.Kind is Upcoming.Kind.判断 or Upcoming.Kind.动作).GroupBy(a => a.Batch))
            Check($"等合并的命令表里 {batch.Key} 要么都认得、要么都不认得", batch.Select(a => engine.IsCommand(a.Word, a.Kind == Upcoming.Kind.判断)).Distinct().Count() == 1, string.Join(" ", batch.Where(a => engine.IsCommand(a.Word, a.Kind == Upcoming.Kind.判断)).Select(a => a.Word)));
    }
    if (samples.Count < all.Count) Console.WriteLine($"有 {all.Count - samples.Count} 段样例是给别的引擎版本的（老 GOM 第三批合进来以前或者以后），这次跳过");
    var shared = samples.Where(s => s.Files.Keys.All(f => f == Samples.Default)).ToList();
    var results = new Dictionary<Sample, List<Finding>>();
    var together = Samples.Scan(Path.Combine(work, "一起扫"), work, shared);
    foreach (var sample in shared) results[sample] = together.Findings.Where(f => f.File.EndsWith("\\" + sample.Name + ".txt")).ToList();
    foreach (var sample in samples.Except(shared)) results[sample] = Samples.Scan(Path.Combine(work, sample.Name), work, [sample]).Findings;

    // 有几条说的是引擎自己的毛病。引擎修好以后就不该再报，那时候会报的样例反过来要求不报
    Dictionary<string, bool> stillThere;
    using (var engine = new EngineHost())
    {
        var now = new Behaviour(engine);
        stillThere = new()
        {
            ["205"] = now.RandomZeroAlwaysHits, ["206"] = now.TimerNeverHolds, ["207"] = now.PetLevelPassesAlone, ["210"] = now.UnreadableTakePasses, ["216"] = now.GivesAfterFailedTake, ["223"] = now.SharedPageRepeats, ["504"] = now.BreakLeaks, ["601"] = now.DailyMissed, ["506"] = now.UnknownCheckPasses, // 506：以后并到 203 里报
            ["403"] = now.BadOperatorStops, ["405"] = now.RandomNegativeStops, ["406"] = now.RandomNegativeStops || now.RandomZeroAlwaysHits, ["407"] = now.DivideByZeroStops,
        };
    }
    foreach (string id in stillThere.Where(p => !p.Value).Select(p => p.Key)) Console.WriteLine($"引擎已经修好，规则 {id} 不再报");

    foreach (var (sample, found) in results)
    {
        string got = string.Join("；", found.Select(f => $"{f.Id} 第{f.Line}行 {f.What}"));
        if (sample.Bad && !stillThere.GetValueOrDefault(sample.Rule, true)) Check($"{sample.Name} 引擎修好了就不该再报", found.All(f => f.Id != sample.Rule), got);
        else if (sample.Bad) Check($"{sample.Name} 应该报出来", found.Any(f => f.Id == sample.Rule), got);
        else
        {
            Check($"{sample.Name} 不该报", found.All(f => f.Id != sample.Rule), got);
            // 对的写法里也不能冒出别的要紧毛病。样例图省事，有的直接给金币，“可以一直点”不算
            Check($"{sample.Name} 对的写法不该有别的毛病", found.All(f => f.Severity >= Severity.一般 || f.Id == "224" && sample.Rule != "224"), got);
        }
        foreach (var f in found)
        {
            Check($"{sample.Name} {f.Id} 说了会怎样和怎么改", f.What.Length > 5 && f.Fix.Length > 3 && f.Title.Length > 3, f.What + f.Fix);
            Check($"{sample.Name} {f.Id} 行号对得上原文", f.Line == 0 || f.Text.Length == 0 || sample.Line(f)?.Replace('\\', Path.DirectorySeparatorChar) is { } line && line.Replace('\t', ' ').Trim(' ', '\u3000') == f.Text.Replace('\\', Path.DirectorySeparatorChar).Trim(' ', '\t', '\u3000'), $"第 {f.Line} 行 {f.Text}");
        }
    }

    // 源码里写了多少条规则，样例就要覆盖多少条
    var ids = Samples.RuleIds();
    foreach (string id in ids)
    {
        Check($"规则 {id} 缺会报的样例", all.Any(s => s.Rule == id && s.Bad));
        Check($"规则 {id} 缺不该报的样例", all.Any(s => s.Rule == id && !s.Bad));
    }
    Check("样例里的规则都还在", samples.All(s => ids.Contains(s.Rule)), string.Join(" ", samples.Select(s => s.Rule).Except(ids)));
    Console.WriteLine($"规则 {ids.Count} 条，样例 {all.Count} 段，这次跑了 {samples.Count} 段");
}