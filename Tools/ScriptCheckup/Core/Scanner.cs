// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace ScriptCheckup;

public sealed class ScanResult
{
    public required string Server { get; init; }
    public required string Envir { get; init; }
    public required List<Finding> Findings { get; init; }
    public int Files { get; init; }
    public int Lines { get; init; }
    public int Pages { get; init; }
    public int Items { get; init; }
    /// <summary>有些地方没查成，写在报告最上面。</summary>
    public List<string> Notes { get; } = [];
    /// <summary>没有哪个 NPC 用的脚本文件，没有查。</summary>
    public List<string> Unused { get; } = [];
    public TimeSpan Took { get; init; }
    public DateTime When { get; } = DateTime.Now;
    public int Count(Severity severity) => Findings.Count(f => f.Severity == severity);
}

public static class Scanner
{
    internal static readonly object Gate = new();

    /// <summary>path 可以是服务端文件夹、Envir，或者装着 NPCs 的文件夹。只读，不改任何东西。</summary>
    public static ScanResult Scan(string path, Action<string>? progress = null)
    {
        lock (Gate)
        {
            progress ??= _ => { };
            var watch = Stopwatch.StartNew();
            if (!Directory.Exists(path.Trim().Trim('"')) && !File.Exists(path.Trim().Trim('"'))) throw new UserException("找不到这个文件夹：" + path);
            var (server, envir) = Loader.Locate(path) ?? throw new UserException("这里面没有找到脚本。要选服务端文件夹，就是里面有 Envir 的那个。");
            var notes = new List<string>();
            using var engine = new EngineHost();
            var loader = new Loader(engine, server, envir);
            string database = Path.Combine(server, "Server.MirDB");
            if (File.Exists(database))
            {
                progress("读物品、怪物和地图的名字…");
                if (engine.LoadDatabase(database) is { } why) notes.Add("数据库没有读成，物品名、怪物名、地图名写得对不对没有查。原因：" + why);
            }
            else notes.Add("没有找到 Server.MirDB，物品名、怪物名、地图名写得对不对没有查。");
            loader.Load(progress);
            engine.LoadSettings(server);
            if (loader.Unread.Count > 0) notes.Insert(0, $"有 {loader.Unread.Count} 个文件读不了，没有查：{Names(loader.Unread)}。多半是服务端正开着，在用它们。关掉服务端再查一次。");
            if (loader.TooBig.Count > 0) notes.Insert(0, $"有 {loader.TooBig.Count} 个文件超过 20 兆，没有查：{Names(loader.TooBig)}。");
            if (loader.Scripts.Count == 0 && loader.Findings.Count == 0 && loader.Unread.Count + loader.TooBig.Count == 0) throw new UserException("NPCs 文件夹里没有脚本。");

            var rules = new Rules(engine, loader.Files, loader.Scripts);
            var found = new List<Finding>(loader.Findings);
            int done = 0;
            foreach (var script in loader.Scripts)
            {
                if (++done % 100 == 0) progress($"找毛病…　{done} / {loader.Scripts.Count}");
                found.AddRange(rules.Check(script));
            }
            found.AddRange(rules.Drops(loader.DropPages, loader.Scripts));
            // 同一页从别的脚本那边进得来，就不算没有入口
            var used = loader.Scripts.SelectMany(s => s.Pages).Where(p => p.Reachable).Select(p => (p.Header.File, p.Header.Number)).ToHashSet();
            found.RemoveAll(f => f.Id == "505" && used.Contains((f.File, f.Line)));
            if (engine.HasDatabase && !Directory.Exists(Path.Combine(server, "Localization", "Chinese")) && found.Count(f => f.Id == "214" && f.Text.Any(c => c > 0x2E80)) is > 0 and var strange)
                notes.Insert(0, $"有 {strange} 处中文物品名在数据库里找不到。服务端里没有 Localization\\Chinese 这个中文对照表：物品库里存的是英文名的话，把它从引擎文件夹拷过来再查一次，这几处可能就没有了。");
            // 公共文件会被很多脚本引用，同一行同一个毛病只留一条，留要紧的那条
            var single = found.GroupBy(f => (f.Id, f.File, f.Line)).Select(g => g.OrderBy(f => f.Severity).First())
                .Select(f => loader.Untouchable.Contains(f.File) ? f with { Untouchable = true } : f)
                .OrderBy(f => f.Severity).ThenBy(f => f.Id, StringComparer.Ordinal).ThenBy(f => f.File, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Line).ToList();
            if (rules.Later.Met.Count > 0)
                notes.Insert(0, "有些写法这一版引擎还不认得，等下面几个 PR 合进来才有用：" + string.Join("、", rules.Later.Met.OrderByDescending(m => m.Value).Select(m => $"#{m.Key.Pr} {m.Key.Name}（{m.Value} 处）")) + "。合了以后服务端和这个工具都要换成新编的，再查一遍。");
            var result = new ScanResult
            {
                Server = server, Envir = envir, Findings = single, Took = watch.Elapsed, Lines = loader.LineCount, Items = engine.HasDatabase ? engine.ItemCount : 0,
                Files = loader.Scripts.SelectMany(s => s.Lines).Select(l => l.File).Distinct(StringComparer.OrdinalIgnoreCase).Count(), Pages = loader.Scripts.Sum(s => s.Pages.Count),
            };
            result.Notes.AddRange(notes);
            result.Unused.AddRange(loader.Unused);
            return result;
        }
    }

    private static string Names(List<string> files) => string.Join("、", files.Take(5)) + (files.Count > 5 ? " 这些" : "");
}
