using System.Net;
using System.Text;

namespace GomImportCheck;

/// <summary>报告、明细表和改好的副本，全部写进一个新文件夹。</summary>
public static class Report
{
    /// <summary>默认放在版本文件夹旁边，不放进去。</summary>
    public static string DefaultOutput(string version)
    {
        version = GameVersion.Whole(version);
        string name = Path.GetFileName(version) is { Length: > 0 } last ? last : "版本";
        return Path.Combine(Path.GetDirectoryName(version) ?? Path.GetTempPath(), $"{name}_导入检查_{DateTime.Now:yyyyMMdd_HHmmss}");
    }

    /// <returns>报告.html 的位置。</returns>
    public static string Write(ScanResult result, string output) => Write(result, output, false);

    internal static string Write(ScanResult result, string output, bool quick)
    {
        output = Path.TrimEndingDirectorySeparator(Path.GetFullPath(output));
        if (Inside(output, result.Version.Root) || Inside(output, result.Version.Envir)) throw new UserException("结果不能放在版本文件夹里面，换一个地方。");
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new UserException("结果文件夹里已经有东西了，换一个空的：" + output);
        try
        {
            GameVersion.Mark(output);
            if (!quick)
            {
                foreach (var (name, text) in result.Output)
                {
                    string path = Path.GetFullPath(Path.Combine(output, "改好的", name.Replace('/', Path.DirectorySeparatorChar)));
                    if (!Inside(path, output)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllText(path, text, new UTF8Encoding(false));
                }
                if (result.Pictures.Source.Length > 0) result.Pictures.Write(Path.Combine(output, "改好的", "客户端", "Data", "NpcUI"));
            }
            if (result.Pictures.Uses.Count > 0) File.WriteAllText(Path.Combine(output, "要导出的图.txt"), PictureList(result), new UTF8Encoding(true));
            WriteTables(result, Path.Combine(output, "明细"));
            string report = Path.Combine(output, "报告.html");
            File.WriteAllText(report, Html(result, quick), new UTF8Encoding(true));
            return report;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new UserException($"结果写不进去：{output}（{error.Message}）"); }
    }

    private static bool Inside(string path, string folder) =>
        path.Equals(folder, StringComparison.OrdinalIgnoreCase) || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    // ---------- 明细表 ----------

    private static void Csv(string folder, string name, string[] head, IEnumerable<object[]> rows)
    {
        var text = new StringBuilder(string.Join(',', head)).Append("\r\n");
        foreach (var row in rows) text.Append(string.Join(',', row.Select(Cell))).Append("\r\n");
        File.WriteAllText(Path.Combine(folder, name), text.ToString(), new UTF8Encoding(true));

        static string Cell(object value)
        {
            string text = value.ToString() ?? "";
            // 脚本里 = 开头的内容，不让 Excel 当公式算
            if (text.Length > 0 && value is string && "=+-@".Contains(text[0])) text = "'" + text;
            return text.IndexOfAny([',', '"', '\n', '\r']) < 0 ? text : $"\"{text.Replace("\"", "\"\"")}\"";
        }
    }

    private static string Word(Outcome outcome) => outcome switch { Outcome.Ok => "能直接跑", Outcome.Auto => "已自动改", _ => "不支持" };

    private static void WriteTables(ScanResult r, string folder)
    {
        Directory.CreateDirectory(folder);
        Csv(folder, "全部命令汇总.csv", ["结果", "类别", "名字", "作用", "次数", "文件数", "说明", "例子", "改成", "要看一眼", "在哪些文件"],
            r.Groups.OrderByDescending(g => g.Outcome).Select(g => new object[] { Word(g.Outcome), g.Category, g.Name, g.Purpose, g.Count, g.Files, g.Note, g.Example, g.ExampleAfter, g.Confirm ? "是" : "", string.Join("；", g.FileList) }));
        Csv(folder, "不支持的每一处.csv", ["文件", "行号", "类别", "名字", "原来的写法", "原因"],
            r.Findings.Where(f => f.Outcome == Outcome.No).Select(f => new object[] { f.File, f.Line, f.Category, f.Name, f.Before, f.Note }));
        Csv(folder, "改动清单.csv", ["原文件", "行号", "原来", "改成", "说明", "要看一眼"],
            r.Changes.Select(c => new object[] { c.Source, c.Line, c.Before, c.After, c.Note, c.Confirm ? "是" : "" }));
        Csv(folder, "停用的页面.csv", ["文件", "页面", "行号", "停了多少", "为什么"], r.Stopped.Select(s => new object[] { s.File, s.Page, s.Line, s.HowMuch, s.Why }));
        if (r.Pictures.Uses.Count > 0) Csv(folder, "要导出的图.csv", ["图库", "编号", "做什么用", "哪个窗口", "哪一页", "行号", "有没有图"],
            r.Pictures.Uses.Distinct().OrderBy(u => u.Library, StringComparer.OrdinalIgnoreCase).ThenBy(u => u.Index).Select(u => new object[] { u.Library, u.Index, u.For, u.File, u.Page, u.Line, r.Pictures.Has(u.Library, u.Index) ? "有" : "" }));
        if (r.Windows.Count > 0) Csv(folder, "窗口里转不了的.csv", ["什么", "文件", "页面", "行号", "原来的写法", "说明"], r.Windows.Select(w => new object[] { w.What, w.File, w.Page, w.Line, w.Text, w.Note }));
        Csv(folder, "能跑但有坑的写法.csv", ["哪种", "改好的文件", "页面", "写法", "建议"], r.Pitfalls.Select(p => new object[] { p.What, p.File, p.Page, p.Text, p.Advice }));
        Csv(folder, "找不到的东西.csv", ["种类", "名字", "哪个文件用到", "行号", "说明"], r.Missing.Select(m => new object[] { m.Kind, m.Name, m.File, m.Line, m.Detail }));
        Csv(folder, "爆率刷怪地图里读不了的行.csv", ["哪一类", "文件", "行号", "原来的写法", "原因"], r.BadLines.Select(b => new object[] { b.Title, b.File, b.Line, b.Text, b.Reason }));
        Csv(folder, "加密和打不开的文件.csv", ["文件", "原因"], r.Encrypted.Concat(r.Unreadable).Select(f => new object[] { f.Name, f.Reason }));
    }

    // ---------- NPC 窗口的图 ----------

    /// <summary>按图库合在一起：大雄照着在补丁工具里导。</summary>
    private static string PictureList(ScanResult r)
    {
        var text = new StringBuilder("NPC 窗口用到的图。用你平时的补丁工具，按图库和编号导成 PNG。\r\n放法：一个图库一个文件夹，文件夹名就是图库名，图片名就是编号，例如 ui_n\\122.png。\r\n放好以后回到工具，在“导出的图片”那一栏选中这个大文件夹，再检查一次，窗口就换成真的图，大小也对得上。\r\n\r\n");
        foreach (var library in Libraries(r))
        {
            text.Append($"【{library.Key}】一共 {library.Count()} 张");
            var need = library.Where(p => !r.Pictures.Has(p.Library, p.Index)).Select(p => p.Index).ToList();
            text.Append(need.Count == 0 ? "，都有了\r\n" : need.Count == library.Count() ? "\r\n" : $"，还差 {need.Count} 张\r\n");
            if (need.Count > 0) text.Append("要导的编号：").Append(PatchConverter.Ranges.Text(need)).Append("\r\n");
            text.Append("\r\n");
        }
        if (!r.Pictures.HasList) text.Append($"版本里没有 {DialogPictures.ListFile}，不知道第几号图库叫什么名字。在 M2 里看：查看 → 列表信息二 → WIL资源，从 0 开始数。\r\n");
        return text.ToString();
    }

    private static List<IGrouping<string, PictureUse>> Libraries(ScanResult r) =>
        r.Pictures.Uses.DistinctBy(u => (u.Library.ToLowerInvariant(), u.Index)).GroupBy(u => u.Library, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).ToList();

    private static void Windows(ScanResult r, StringBuilder h)
    {
        if (r.LaidPages.Count == 0) return;
        int big = r.LaidPages.Count(p => p.Big), all = Libraries(r).Sum(l => l.Count()), have = Libraries(r).Sum(l => l.Count(p => r.Pictures.Has(p.Library, p.Index)));
        h.Append($"<h2>NPC 窗口排版</h2><div class=\"card\">有 {r.LaidPages.Count:N0} 页带图片或者坐标，已经换成引擎的排版标签，其中 {big:N0} 页是大对话框。字色、字号、位置照 GOM 的换算。");
        if (all > 0) h.Append(have == all ? $"用到的 {all:N0} 张图都有了，在“改好的\\客户端”里，把里面的 Data 文件夹复制到客户端。"
            : $"用到 {all:N0} 张图，{(have > 0 ? $"还差 {all - have:N0} 张" : "还没有导出来")}。没有图的窗口先用引擎自己画的框，按钮上写着字，能点能用。");
        h.Append("<br><span class=\"mute\">普通文字的起点和行高，GOM 说明书没写，用的是老客户端公开源码里的数（左 30、上 20、每行 16），第一次进游戏对着原版看一眼。</span></div>");
        if (all > 0)
        {
            h.Append("<h3>要导出的图</h3><p>用你平时的补丁工具按下面的编号导成 PNG，一个图库一个文件夹，放好以后在工具里选“导出的图片”，再检查一次。</p><div class=\"wrap\"><table><tr><th>图库</th><th>张数</th><th>还差的编号</th><th>哪个窗口用</th></tr>");
            foreach (var library in Libraries(r))
            {
                var need = library.Where(p => !r.Pictures.Has(p.Library, p.Index)).Select(p => p.Index).ToList();
                var where = r.Pictures.Uses.Where(u => u.Library.Equals(library.Key, StringComparison.OrdinalIgnoreCase)).Select(u => $"{Path.GetFileNameWithoutExtension(u.File)} {u.Page}").Distinct().ToList();
                h.Append($"<tr><td>{E(library.Key)}</td><td class=\"n\">{library.Count():N0}</td><td><code>{(need.Count == 0 ? "都有了" : E(Short(PatchConverter.Ranges.Text(need), 400)))}</code></td><td>{E(string.Join("、", where.Take(4)))}{(where.Count > 4 ? $" 等 {where.Count} 页" : "")}</td></tr>");
            }
            h.Append("</table></div><p class=\"mute\">每一张在哪个窗口的哪一页用，在“明细\\要导出的图.csv”。只列编号的在“要导出的图.txt”。</p>");
        }
        if (r.Windows.Count == 0) return;
        h.Append("<h3>窗口里转不了，或者转了少点东西的</h3><div class=\"wrap\"><table><tr><th>什么</th><th>处数</th><th>说明</th><th>在哪一页</th></tr>");
        foreach (var g in r.Windows.GroupBy(w => w.What).OrderByDescending(g => g.Count()))
        {
            var pages = g.Select(w => $"{Path.GetFileNameWithoutExtension(w.File)} {w.Page}").Distinct().ToList();
            h.Append($"<tr><td>{E(g.Key)}</td><td class=\"n\">{g.Count():N0}</td><td>{E(Short(g.First().Note, 160))}</td><td>{E(string.Join("、", pages.Take(6)))}{(pages.Count > 6 ? $" 等 {pages.Count} 页" : "")}</td></tr>");
        }
        h.Append("</table></div><p class=\"mute\">每一处的行号和原来的写法，在“明细\\窗口里转不了的.csv”。</p>");
    }

    // ---------- 结论 ----------

    public static (string Title, string Text) Conclusion(ScanResult r)
    {
        if (!r.Checks.CanStart) return (r.Checks.Title, r.Checks.Advice + " 第一次检查只看版本，已有底板地图时请再试搬核对。");
        int score = r.Score, bad = r.Count(Outcome.No);
        bool blind = r.Encrypted.Any(f => ScanResult.IsGlobal(f.Name));
        if (r.Findings.Count == 0) return r.Encrypted.Count > 0
            ? ("看不了：脚本是加密的", "脚本全是加密的，没法检查。要找版本作者拿没加密的脚本。")
            : ("没读到脚本", "确认拖进来的是完整的服务端文件夹。");
        var (title, text) = score switch
        {
            >= 98 => ("基本能直接搬", "脚本几乎不用动，照着下面的导入步骤做，进游戏走一遍就行。"),
            >= 92 => ("小改就能搬", "大部分能用，把下面列的几项处理掉就可以开服试。"),
            >= 80 => ("要改一部分", "主体能用，但有些玩法用了引擎没有的命令。先看这些玩法你要不要，不要的删掉最省事。"),
            _ => ("改动很大", "这个版本大量用了引擎没有的命令，建议换一个用老命令多的版本，或者只搬地图、怪物、装备，脚本重做。"),
        };
        if (bad > 0) text = $"脚本里一共检查了 {r.Findings.Count:N0} 处，{bad:N0} 处引擎还不支持。" + text;
        if (blind) (title, text) = ("先解决加密脚本", "主要的功能脚本（QFunction 或 QManage）是加密的，下面的分数没算它。没有没加密的版本，这个区开不全。" + text);
        return (title, text);
    }

    /// <summary>先处理哪几项，用大白话写。</summary>
    public static List<string> Priorities(ScanResult r)
    {
        var list = new List<string>();
        var doors = Doors(r);
        if (doors.Count > 0) list.Add($"有 {doors.Count} 个 NPC 的第一页就停用了，点开什么都没有，先补这几个：{string.Join("、", doors.Take(12))}{(doors.Count > 12 ? " 等，完整的在“停用的页面.csv”里" : "")}。");
        if (r.BrokenLists.Count > 0) list.Add($"有 {r.BrokenLists.Count} 个名单加密或者打不开：{Names(r.BrokenLists.Select(f => f.Name))}。用到它们的页面都停了，不然人人都算在名单里。");
        if (r.Encrypted.Count > 0) list.Add($"有 {r.Encrypted.Count} 个加密文件看不了：{Names(r.Encrypted.Select(f => f.Name))}。找版本作者要没加密的，这个工具不解密。");
        if (r.Database.ItemNames.Count == 0) list.Add("没读到物品数据库，物品名对不对查不了。" + GomDatabase.HowToExport);
        foreach (var g in r.Groups.Where(g => g.Outcome == Outcome.No).Take(6))
            list.Add($"{Title(g)}：{g.Count} 处，在 {g.Files} 个文件里。{g.Note}。");
        if (r.Stopped.Any(s => s.How != Stopping.Part)) list.Add($"有 {r.Stopped.Count(s => s.How != Stopping.Part)} 个页面停用了：里面有认不出的条件或者扣东西的命令，照搬会白送东西。玩家点了会看到“{ScriptConverter.StoppedMessage}”，补好才能用。");
        if (r.Pitfalls.Count > 0) list.Add($"有 {r.Pitfalls.Count} 处能跑，但容易出事，开区前看一遍“能跑，但有已知的坑”。");
        foreach (string kind in new[] { "脚本文件", "物品", "怪物", "地图" })
        {
            var names = r.Missing.Where(m => m.Kind == kind).Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (names.Count > 0) list.Add($"有 {names.Count} 个{kind}被用到，但版本里没有：{Names(names)}。");
        }
        int look = r.Changes.Count(c => c.Confirm);
        if (look > 0) list.Add($"有 {look} 处自动改了，但意思可能有一点出入，改动清单里标了“要看一眼”。");
        return list;
    }

    /// <summary>第一页就停用的 NPC。</summary>
    public static List<string> Doors(ScanResult r) => r.Stopped.Where(s => s.Door).Select(s => Path.GetFileNameWithoutExtension(s.File)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private static string Title(Group g) => g.Name + (g.Purpose.Length > 0 ? $"（{g.Purpose}）" : "");
    private static string Names(IEnumerable<string> names)
    {
        var all = names.ToList();
        return string.Join("、", all.Take(4)) + (all.Count > 4 ? $" 等 {all.Count} 个" : "");
    }

    // ---------- 网页 ----------

    private static string E(string text) => WebUtility.HtmlEncode(text);
    private static string Short(string text, int length = 90) => text.Length <= length ? text : text[..length] + "…";

    internal const string Style = """
        :root{color-scheme:light dark;--bg:#f6f5f1;--card:#fff;--ink:#22211d;--mute:#6b675d;--line:#dedad0;--ok:#2f7d4f;--auto:#b7791f;--no:#b3392f}
        @media(prefers-color-scheme:dark){:root{--bg:#1b1a17;--card:#25241f;--ink:#ece8dd;--mute:#a49f92;--line:#3a3831;--ok:#63b883;--auto:#dba548;--no:#e2776d}}
        *{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--ink);font:15px/1.65 "Microsoft YaHei UI","PingFang SC","Noto Sans CJK SC",sans-serif}
        main{max-width:1080px;margin:0 auto;padding:28px 20px 60px}h1{font-size:22px;margin:0}h2{font-size:18px;margin:34px 0 10px}h3{font-size:15px;margin:20px 0 6px}
        .mute{color:var(--mute)}.card{background:var(--card);border:1px solid var(--line);border-radius:8px;padding:18px 20px;margin:14px 0}
        .top{display:flex;gap:26px;align-items:center;flex-wrap:wrap}.score{font-size:58px;line-height:1;font-weight:700}.score small{font-size:22px;font-weight:400}
        .top>div:last-child{flex:1 1 340px}.verdict{font-size:20px;font-weight:700;margin-bottom:4px}
        .bar{display:flex;height:14px;border-radius:7px;overflow:hidden;margin:16px 0 8px;background:var(--line)}.bar i{display:block}.b-ok{background:var(--ok)}.b-auto{background:var(--auto)}.b-no{background:var(--no)}
        .key span{margin-right:20px;white-space:nowrap}.key i{display:inline-block;width:10px;height:10px;border-radius:3px;margin-right:6px}
        ol{padding-left:24px;margin:6px 0}li{margin:6px 0}.wrap{overflow-x:auto}table{border-collapse:collapse;width:100%;background:var(--card);border:1px solid var(--line)}
        th,td{text-align:left;vertical-align:top;padding:7px 10px;border-bottom:1px solid var(--line)}th{font-weight:600;white-space:nowrap;color:var(--mute);font-size:13px}td.n{text-align:right;white-space:nowrap;font-variant-numeric:tabular-nums}
        td:first-child{min-width:190px}code{font:13px/1.5 Consolas,"Sarasa Mono SC","Microsoft YaHei UI",monospace;word-break:break-all}.look{color:var(--auto);white-space:nowrap}details>summary{cursor:pointer;padding:4px 0}
        .red{color:var(--no)}.green{color:var(--ok)}
        """;

    public static string Html(ScanResult r) => Html(r, false);

    private static string Html(ScanResult r, bool quick)
    {
        var h = new StringBuilder();
        var (title, text) = Conclusion(r);
        int ok = r.Count(Outcome.Ok), auto = r.Count(Outcome.Auto), no = r.Count(Outcome.No), all = Math.Max(1, ok + auto + no);
        string name = Path.GetFileName(r.Version.Root);

        h.Append($"<!DOCTYPE html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>{E(name)} 导入检查报告</title><style>{Style}</style></head><body><main>");
        h.Append($"<h1>{E(name)} · 导入雄哥引擎检查报告</h1><p class=\"mute\">{DateTime.Now:yyyy-MM-dd HH:mm}　原来的版本文件一个字都没动。</p>");

        h.Append("<div class=\"card\"><div class=\"top\"><div class=\"score\">").Append(r.Findings.Count == 0 ? "—" : $"{r.Score}<small>%</small>").Append("</div>")
            .Append($"<div><div class=\"verdict{(r.Checks.CanStart ? "" : " red")}\">{E(title)}</div><div>{E(text)}</div></div></div>");
        h.Append($"<div class=\"bar\"><i class=\"b-ok\" style=\"width:{100.0 * ok / all:0.##}%\"></i><i class=\"b-auto\" style=\"width:{100.0 * auto / all:0.##}%\"></i><i class=\"b-no\" style=\"width:{100.0 * no / all:0.##}%\"></i></div>")
            .Append($"<div class=\"key\"><span><i class=\"b-ok\"></i>能直接跑 {ok:N0}</span><span><i class=\"b-auto\"></i>已自动改好 {auto:N0}</span><span><i class=\"b-no\"></i>不支持 {no:N0}</span></div>")
            .Append("<p class=\"mute\" style=\"margin:10px 0 0\">百分比 = 能直接跑的加上自动改好的，占脚本里全部命令、条件、触发点、对话的多少。它说的是命令认不认得，不等于玩起来一模一样。</p></div>");

        r.Checks.WriteHtml(h);
        var first = Priorities(r);
        if (first.Count > 0) h.Append("<h2>先处理这几项</h2><div class=\"card\"><ol>").Append(string.Concat(first.Select(f => $"<li>{E(f)}</li>"))).Append("</ol></div>");

        Groups("不支持的命令", "改好的脚本里，这些行前面加了“; [不支持]”停用了。认不出的是条件，或者是扣东西、算数、跳转的，那一页整页停用，免得白送东西。",
            r.Groups.Where(g => g.Outcome == Outcome.No).ToList(), 60, false);
        if (r.Stopped.Count > 0)
        {
            h.Append($"<h2>停用的页面</h2><p>玩家点进来会看到“{ScriptConverter.StoppedMessage}”，不收也不给。上线、杀怪这类自动触发的页面，前面不相干的几段照样跑，只停后面。只有对话、不收也不给的页面，光停条件认不出的那几段，会提示“{ScriptConverter.PartMessage}”。原来的内容都在，每行前面加了分号。</p><div class=\"wrap\"><table><tr><th>文件</th><th>页面</th><th>停了多少</th><th>为什么</th></tr>");
            foreach (var s in r.Stopped.OrderByDescending(s => s.Door).Take(80)) h.Append($"<tr><td>{E(s.File)}</td><td><code>{E(s.Page)}</code></td><td>{E(s.HowMuch)}</td><td>{E(Short(s.Why, 160))}</td></tr>");
            h.Append("</table></div>").Append(More(r.Stopped.Count, 80, "停用的页面.csv"));
        }
        Windows(r, h);
        if (r.Pitfalls.Count > 0)
        {
            h.Append("<h2>能跑，但有已知的坑</h2><p>按写法找出来的，不一定每处都有问题。没有替你改，看一眼再决定。</p><div class=\"wrap\"><table><tr><th>哪种</th><th>次数</th><th>建议</th><th>例子</th></tr>");
            foreach (var g in r.Pitfalls.GroupBy(p => p.What).OrderByDescending(g => g.Count()))
            {
                var p = g.First();
                h.Append($"<tr><td>{E(p.What)}</td><td class=\"n\">{g.Count():N0}</td><td>{E(p.Advice)}</td><td><code>{E(Short(p.Text))}</code><br><span class=\"mute\">{E(p.File)} {E(p.Page)}</span></td></tr>");
            }
            h.Append("</table></div><p class=\"mute\">每一处都在“明细\\能跑但有坑的写法.csv”。</p>");
        }
        Groups("已经自动改好的", "例子里上面是 GOM 的写法，箭头后面是改成的写法。每一行改完都交给引擎的脚本解析器试过，认得才算数。",
            r.Groups.Where(g => g.Outcome == Outcome.Auto).ToList(), 40, true);

        var variables = r.Changes.Where(c => c.Source.StartsWith('（')).ToList();
        if (variables.Count > 0)
        {
            h.Append($"<details><summary>变量对照（{variables.Count}）</summary><p>GOM 的 P、D、M、N、J、S、I 变量引擎没有，换成了大编号的 U、T、G。到点清零的，已经在上线、每天、开服触发里补了清零。</p><p>")
                .Append(string.Join("　", variables.Take(200).Select(v => $"<code>{E(v.Before)} → {E(v.After)}</code>"))).Append("</p></details>");
        }

        h.Append("<h2>爆率、刷怪、地图、NPC</h2><div class=\"wrap\"><table><tr><th>内容</th><th>总行数</th><th>原样能用</th><th>已转格式</th><th>读不了</th><th>说明</th></tr>");
        foreach (var d in r.Data) h.Append($"<tr><td>{E(d.Title)}</td><td class=\"n\">{d.Total:N0}</td><td class=\"n\">{d.Direct:N0}</td><td class=\"n\">{d.Converted:N0}</td><td class=\"n{(d.Failed > 0 ? " red" : "")}\">{d.Failed:N0}</td><td>{E(d.Note)}</td></tr>");
        h.Append("</table></div>");
        if (r.BadLines.Count > 0)
        {
            h.Append($"<details><summary>读不了的行（{r.BadLines.Count:N0}）</summary><div class=\"wrap\"><table><tr><th>文件</th><th>行</th><th>内容</th><th>原因</th></tr>");
            foreach (var b in r.BadLines.Take(80)) h.Append($"<tr><td>{E(b.File)}</td><td class=\"n\">{b.Line}</td><td><code>{E(Short(b.Text))}</code></td><td>{E(b.Reason)}</td></tr>");
            h.Append("</table></div>").Append(More(r.BadLines.Count, 80, "爆率刷怪地图里读不了的行.csv")).Append("</details>");
        }
        if (r.MapFlags.Any(f => f.Outcome != Outcome.Ok))
        {
            h.Append("<details open><summary>地图参数</summary><div class=\"wrap\"><table><tr><th>参数</th><th>结果</th><th>地图数</th><th>说明</th></tr>");
            foreach (var f in r.MapFlags.Where(f => f.Outcome != Outcome.Ok)) h.Append($"<tr><td><code>{E(f.Name)}</code></td><td class=\"{(f.Outcome == Outcome.No ? "red" : "")}\">{Word(f.Outcome)}</td><td class=\"n\">{f.Count}</td><td>{E(f.Note)}</td></tr>");
            h.Append("</table></div></details>");
        }

        h.Append("<h2>物品、怪物、技能数据库</h2>");
        if (r.Database.Sources.Count == 0) h.Append($"<div class=\"card\">没找到数据库文件。一般在 Mud2\\DB 里，叫 StdItems.DB、Monster.DB、Magic.DB，或者是一个 .mdb。{E(GomDatabase.HowToExport)}</div>");
        else
        {
            h.Append("<div class=\"wrap\"><table><tr><th>文件</th><th>结果</th></tr>");
            foreach (var s in r.Database.Sources) h.Append($"<tr><td>{E(s.File)}</td><td class=\"{(s.Good ? "green" : "red")}\">{E(s.Result)}</td></tr>");
            h.Append("</table></div>");
        }
        h.Append("<p class=\"mute\">这里只读来核对名字。要搬进引擎，用窗口的第二页“搬进引擎”。</p>");

        if (r.Missing.Count > 0)
        {
            h.Append("<h2>用到了但找不到的</h2>");
            foreach (var kind in r.Missing.GroupBy(m => m.Kind))
            {
                var names = kind.GroupBy(m => m.Name, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).ToList();
                h.Append($"<details{(names.Count <= 12 ? " open" : "")}><summary>{E(kind.Key)}（{names.Count:N0} 个）</summary><div class=\"wrap\"><table><tr><th>名字</th><th>次数</th><th>第一次用到</th><th>说明</th></tr>");
                foreach (var g in names.Take(60)) { var m = g.First(); h.Append($"<tr><td>{E(g.Key)}</td><td class=\"n\">{g.Count()}</td><td>{E(m.File)}{(m.Line > 0 ? $" 第 {m.Line} 行" : "")}</td><td><code>{E(Short(m.Detail))}</code></td></tr>"); }
                h.Append("</table></div>").Append(More(names.Count, 60, "找不到的东西.csv")).Append("</details>");
            }
        }

        if (r.Encrypted.Count + r.Unreadable.Count > 0)
        {
            h.Append("<h2>加密或者打不开的文件</h2><p>没有解密，也没有放进改好的文件夹。</p><div class=\"wrap\"><table><tr><th>文件</th><th>原因</th></tr>");
            foreach (var f in r.Encrypted.Concat(r.Unreadable).Take(100)) h.Append($"<tr><td>{E(f.Name)}</td><td>{E(f.Reason)}</td></tr>");
            h.Append("</table></div>").Append(More(r.Encrypted.Count + r.Unreadable.Count, 100, "加密和打不开的文件.csv"));
        }

        h.Append("<h2>改好的脚本，引擎复查结果</h2><div class=\"card\">");
        h.Append($"用雄哥引擎自己的载入程序，把改好的 {r.LoadedScripts:N0} 个脚本读了一遍，");
        if (r.LoadProblems.Count == 0) h.Append("<span class=\"green\">没有报错</span>。</div>");
        else
        {
            h.Append($"<span class=\"red\">有 {r.LoadProblems.Count:N0} 条提示</span>：</div><div class=\"wrap\"><table><tr><th>脚本</th><th>引擎的提示</th></tr>");
            foreach (var p in r.LoadProblems.Take(60)) h.Append($"<tr><td>{E(p.File)}</td><td>{E(Short(p.Message, 220))}</td></tr>");
            h.Append("</table></div>").Append(r.LoadProblems.Count > 60 ? $"<p class=\"mute\">只列了前 60 条。</p>" : "");
        }

        var fine = r.Groups.Where(g => g.Outcome == Outcome.Ok).ToList();
        if (fine.Count > 0)
            h.Append($"<h2>能直接跑的</h2><details><summary>{fine.Count} 种，{ok:N0} 处</summary><p>").Append(string.Join("　", fine.Select(g => $"<code>{E(g.Name)}</code>×{g.Count}"))).Append("</p></details>");

        if (quick)
            h.Append("<h2>一键转</h2><p>这里是只读检查明细。请回到上一级的“一键转结果”查看搬入和试走进度。</p>");
        else
            h.Append("<h2>怎么导入</h2><div class=\"card\"><ol>")
                .Append("<li>回到窗口，点第二页“搬进引擎”，选好雄哥引擎服务端的文件夹。</li>")
                .Append("<li>点“试搬”，只出报告，什么都不写。</li>")
                .Append("<li>没问题再点“正式搬”，会另外新建一个测试服，物品、怪物、地图、NPC、刷怪、脚本、爆率都放好。正式服不动。</li></ol>")
                .Append("<p class=\"mute\">也可以自己手工导：先建好物品和怪物，再在服务端的地图窗口导入“改好的\\导入用”里的 MapInfo.txt 和 MonGen.txt，在 NPC 窗口导入 NPC.csv，最后合并“改好的\\Envir”。注意服务端的“导入地图信息”会清空所有地图原来的连接、矿区和安全区，不要对着正式服做。</p></div>");

        h.Append("<h2>这次扫了什么</h2><div class=\"card\">");
        h.Append($"脚本 {r.ScriptFiles:N0} 个。").Append(r.Encodings.Count == 0 ? "" : $"文字编码：{E(string.Join("，", r.Encodings.OrderByDescending(e => e.Value).Select(e => $"{e.Key} {e.Value} 个")))}。改好的副本统一是 UTF-8。");
        if (r.NotChecked.Count > 0) h.Append($"<br>看到了但没有检查的：{E(string.Join("、", r.NotChecked.Distinct()))}。这些要在引擎的服务端界面里另外设。");
        foreach (string warning in r.Pictures.Problems.Concat(r.Warnings).Take(30)) h.Append($"<br>提醒：{E(warning)}。");
        h.Append("</div></main></body></html>");
        return h.ToString();

        void Groups(string heading, string intro, List<Group> groups, int limit, bool after)
        {
            if (groups.Count == 0) return;
            h.Append($"<h2>{heading}</h2><p>{E(intro)}</p><div class=\"wrap\"><table><tr><th>名字</th><th>次数</th><th>文件</th><th>{(after ? "怎么改的" : "原因")}</th><th>例子</th></tr>");
            foreach (var g in groups.Take(limit))
                h.Append($"<tr><td><code>{E(g.Name)}</code>{(g.Purpose.Length > 0 ? $"<br><span class=\"mute\">{E(g.Purpose)}</span>" : "")}</td><td class=\"n\">{g.Count:N0}</td><td class=\"n\" title=\"{E(string.Join("\n", g.FileList.Take(20)))}\">{g.Files:N0}</td><td>{E(g.Note)}{(g.Confirm ? " <span class=\"look\">要看一眼</span>" : "")}</td><td><code>{E(Short(g.Example))}</code>{(after ? $"<br>→ <code>{E(Short(g.ExampleAfter))}</code>" : $"<br><span class=\"mute\">{E(g.FileList[0])}</span>")}</td></tr>");
            h.Append("</table></div>").Append(More(groups.Count, limit, "全部命令汇总.csv"));
        }

        static string More(int count, int limit, string file) => count > limit ? $"<p class=\"mute\">只列了前 {limit} 项，完整的在“明细\\{file}”。</p>" : "";
    }
}
