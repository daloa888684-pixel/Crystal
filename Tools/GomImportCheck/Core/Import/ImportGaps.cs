
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace GomImportCheck.Import;

internal static class ImportGaps
{
    internal const string FileName = "还差什么.html";
    private static readonly string[] StageNames = ["进游戏", "买药", "传送", "回收", "强化", "攻沙", "其他"];
    private sealed record Gap(int Stage, string Where, string Effect, string Owner, string Evidence);

    internal static string Html(ImportResult result)
    {
        var scan = result.Scan;
        var stops = scan.Stopped.ToLookup(s => (s.File, s.Page));
        var issues = scan.Findings.Where(f => f.Outcome == Outcome.No).ToLookup(f => f.File, StringComparer.OrdinalIgnoreCase);
        var npcs = scan.Sources.Npcs.ToLookup(n => n.Script, StringComparer.OrdinalIgnoreCase);
        var rows = new List<Gap>();
        var reported = new List<SourcePage>();
        int ready = 0, paused = 0;
        foreach (SourcePage page in scan.SourcePages)
        {
            var stop = stops[(page.File, page.Label)].OrderBy(s => s.How).FirstOrDefault();
            var failed = issues[page.File].Where(f => f.Line >= page.Start && f.Line <= page.End).ToArray();
            bool risk = scan.UnfinishedCharges.Contains((page.File, page.Label));
            if (stop == null && failed.Length == 0 && !risk) { ready++; continue; }
            if (stop != null) paused++;
            reported.Add(page);

            string name = page.Label.Trim('[', ']', '@', '~');
            var places = npcs[page.File].Take(3).Select(n => $"地图 {n.Map} ({n.X},{n.Y}) 找{n.Name}").ToArray();
            string where = places.Length == 0 ? $"点{Path.GetFileNameWithoutExtension(page.File)}的 {page.Label}" :
                $"{string.Join("、", places)}，点{Friendly(name)}";
            string detail = stop?.Why ?? string.Join("。", failed.Select(f => f.Note).Distinct().Take(3));
            if (detail.Length == 0 && risk) detail = "有已识别的扣除和未完成步骤，整批暂停试开。";
            string effect = risk ? "扣除仍可能执行，已阻止试开" : stop?.How switch
            {
                Stopping.Whole => $"整页停用，提示“{ScriptConverter.StoppedMessage}”",
                Stopping.Rest => "从出问题的一段起停用",
                Stopping.Part => "有段落停用，其他可读内容保留",
                _ => "本页有写法未搬，相关功能不完整"
            };
            string original = $"{page.File} 第 {stop?.Line ?? failed.FirstOrDefault()?.Line ?? page.Start} 行";
            int stage = Stage(name);
            if (stage == StageNames.Length - 1)
                stage = Stage(string.Join(' ', npcs[page.File].Select(n => n.Name).Concat(failed.Select(f => f.Name))));
            rows.Add(new(stage, where, effect, Owner(detail), original + "。 " + detail));
        }

        var byFile = reported.ToLookup(p => p.File, StringComparer.OrdinalIgnoreCase);
        var remainingReferences = scan.Missing.Where(m => !byFile[m.File].Any(p => m.Line >= p.Start && m.Line <= p.End));
        foreach (var missing in remainingReferences.GroupBy(m => (m.File, m.Kind)))
        {
            var first = missing.First();
            rows.Add(new(Stage(first.File + first.Detail), $"使用 {first.File} 里的{first.Kind}时",
                $"仍有 {missing.Count()} 处引用缺资料", "版本资料",
                $"第 {first.Line} 行起核对名称和源文件。{first.Detail}"));
        }

        foreach (string text in result.Checks.InvalidStarts.Examples)
            rows.Add(new(0, "选择角色并进图", "这个出生点不可用", "版本资料", text));
        foreach (string map in result.MissingMaps.Distinct(StringComparer.OrdinalIgnoreCase))
            rows.Add(new(2, $"进入地图 {map}", "缺少地图文件", "版本资料", "把原版对应的地图文件补齐后再搬。"));
        foreach (string message in result.Broken.Distinct())
            rows.Add(new(0, "开服并进图", "这批还有阻塞项", Owner(message), message));
        foreach (var group in result.Looks.Entries.Where(e => e.Basis == LookBasis.Unsure).GroupBy(e => e.Kind))
            rows.Add(new(Stage(group.Key), $"看到{group.Key}样子时", "沿用占位外观", "大雄导图",
                $"{group.Count()} 个外观编号待核对。导出对应图片后填写外观对照表。"));
        foreach (var remark in result.Remarks.Where(m => m.Skipped && m.Kind is "称号" or "NPC" or "刷怪"))
            rows.Add(new(Stage(remark.Kind + remark.Name), $"使用{remark.Name}", "对应内容未搬入", Owner(remark.Text), remark.Text));
        foreach (var f in scan.Encrypted.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase))
            rows.Add(new(Stage(f), $"使用 {f} 对应入口", "这份脚本跳过", "版本资料", "请提供可直接读取的原文件。"));

        var h = new StringBuilder("""
            <!doctype html>
            <html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <title>版本搬入还差什么</title>
            <style>
            body{margin:auto;max-width:70rem;padding:1rem;font:16px/1.55 system-ui,sans-serif;color:#1b3441}
            h1{font-size:1.65rem}h2{font-size:1.18rem;margin-top:1.5rem}strong{color:#006f61}.risk{color:#ac2a25}
            dl{padding:.75rem 1rem;background:#edf5f3}dd{margin:0;font-weight:600}dt{margin-top:.3rem}
            table{width:100%;border-collapse:collapse}th,td{padding:.6rem;border-bottom:1px solid #d6e4e4;text-align:left;vertical-align:top;overflow-wrap:anywhere}
            th{background:#edf5f3}td small{display:block;margin-top:.3rem;color:#425762}a{color:#146397}
            @media(max-width:580px){th,td{padding:.4rem;font-size:.9rem}th{width:30%}}
            </style><body><main><h1>版本搬入还差什么</h1>
            """);
        h.Append($"<dl><dt>能直接用的页面</dt><dd>{ready}</dd><dt>停用的页面</dt><dd>{paused}</dd>");
        int remaining = scan.UnfinishedCharges.Count;
        h.Append($"<dt>会扣东西却没做完的已识别路径</dt><dd><strong{(remaining > 0 ? " class=\"risk\"" : "")}>{remaining}</strong></dd></dl>");
        h.Append("<p>总账按原脚本页面统计，同一页的多个问题合计一页。部分停用也计入停用。</p>");
        foreach (var group in rows.Distinct().GroupBy(g => g.Stage).OrderBy(g => g.Key))
        {
            h.Append($"<h2>{StageNames[group.Key]}</h2><table><thead><tr><th>玩家在哪点什么</th><th>现在会怎样</th><th>要谁补</th></tr></thead><tbody>");
            foreach (var item in group)
                h.Append($"<tr><td>{E(item.Where)}</td><td>{E(item.Effect)}<small>{E(item.Evidence)}</small></td><td>{E(item.Owner)}</td></tr>");
            h.Append("</tbody></table>");
        }
        if (rows.Count == 0) h.Append("<p>本次没有列出待补项目。</p>");
        return h.Append("<p><a href=\"搬入报告.html\">查完整搬入报告</a></p></main></body></html>").ToString();
    }

    private static string E(string text) => WebUtility.HtmlEncode(text.Length > 450 ? text[..450] + "…" : text);

    private static string Friendly(string target) => target.ToUpperInvariant() switch
    {
        "MAIN" => "第一页", "BUY" => "购买", "SELL" => "出售", "SREPAIR" => "特殊修理", _ => target
    };

    private static int Stage(string text)
    {
        if (Regex.IsMatch(text, "攻沙|沙城|攻城|SIEGE|CASTLE", RegexOptions.IgnoreCase)) return 5;
        if (Regex.IsMatch(text, "出生|上线|STARTPOINT|LOGIN|进游戏", RegexOptions.IgnoreCase)) return 0;
        if (Regex.IsMatch(text, "买药|药店|杂货|商店|购买|商品|BUY", RegexOptions.IgnoreCase)) return 1;
        if (Regex.IsMatch(text, "传送|渡口|地图|MAPMOVE|TELEPORT", RegexOptions.IgnoreCase)) return 2;
        if (Regex.IsMatch(text, "回收|换物|收集|出售|SELL", RegexOptions.IgnoreCase)) return 3;
        if (Regex.IsMatch(text, "强化|洗炼|打造|UPGRADE|REFINE|SETNEWITEMVALUE", RegexOptions.IgnoreCase)) return 4;

        return 6;
    }

    private static string Owner(string text)
    {
        if (Regex.IsMatch(text, "图片|图库|外观编号|补丁图")) return "大雄导图";
        if (Regex.IsMatch(text, "物品表里没有|数据库里没有|缺少|没找到|加密|不存在|打不开|越界|写错")) return "版本资料";
        if (Regex.IsMatch(text, "引擎没有|引擎不认识|暂不支持|引擎还不能")) return "引擎";
        return "导入工具";
    }
}
