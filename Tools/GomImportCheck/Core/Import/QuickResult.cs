using System.Net;
using System.Text;

namespace GomImportCheck.Import;

internal static class QuickResult
{
    internal static string Stage(QuickStep step) => step switch
    {
        QuickStep.Check => "只读检查",
        QuickStep.Convert => "搬进新目录",
        QuickStep.Start => "本机试开",
        QuickStep.Play => "机器人试走",
        _ => "试走结束"
    };

    internal static IEnumerable<string> Issues(ImportChecks checks, ScanResult scan)
    {
        foreach (var (items, what) in new[]
        {
            (checks.InvalidStarts, "出生点"), (checks.Maps, "地图"), (checks.Prices, "商品价格"),
            (checks.Scripts, "对话脚本"), (checks.Buttons, "对话选项")
        })
            if (items.Count > 0) yield return $"{what}请核对 {items.Count} 处。{items.Examples.FirstOrDefault()}";
        if (scan.Encrypted.Count > 0) yield return $"有 {scan.Encrypted.Count} 份文件读不出内容。请补可读的原文件。";
        if (scan.Missing.Count > 0) yield return $"有 {scan.Missing.Count} 处引用没找到。请照检查报告补齐名字和文件。";
        if (scan.LoadProblems.Count > 0) yield return $"有 {scan.LoadProblems.Count} 处脚本没载好。请按检查报告核对。";
        if (scan.Count(Outcome.No) > 0) yield return $"有 {scan.Count(Outcome.No)} 处写法不支持。请先处理进游戏和买卖用的页面。";
    }

    internal static QuickTrial.Overview Describe(QuickFolders.Job state)
    {
        bool finished = state.Step == QuickStep.Finished && string.IsNullOrEmpty(state.Problem);
        string title = finished ? "能进游戏，基础玩法已走通" : $"还不能确认能玩，停在{Stage(state.Step)}";
        var todo = state.Missing.Prepend(state.Problem).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToArray();
        return new(state.Source, state.Root, finished, title, todo, state.Done.ToArray(), state.Pictures);
    }

    internal static void Write(QuickFolders job)
    {
        var state = job.State;
        static string E(string s) => WebUtility.HtmlEncode(s.Length > 220 ? s[..220] + "…" : s);
        var view = Describe(state);
        bool finished = view.Finished;
        var todo = view.Priorities;
        var page = new StringBuilder("""
            <!doctype html><html lang="zh-CN"><meta charset="utf-8">
            <meta name="viewport" content="width=device-width,initial-scale=1">
            <title>一键转结果</title><style>
            body{font:17px/1.65 system-ui,sans-serif;color:#1b3441;max-width:40rem;margin:auto;padding:1em;overflow-wrap:anywhere}
            h1{font-size:1.48em;line-height:1.35}h2{font-size:1.12em;margin:1.3em 0 .25em}
            li{margin:.35em 0}ol,ul{padding-left:1.35em}.ok{color:#007254}.stop{color:#a0351f}
            small{color:#425967}a{color:#175697;margin-right:1em}
            </style><body>
            """);
        page.Append($"<small>一键转 · 第 {state.Attempt} 次 · {E(Path.GetFileName(state.Source))}</small>");
        page.Append($"<h1 class={(finished ? "ok" : "stop")}>{E(view.Heading)}</h1>");
        page.Append("<p>按精简空库在本机试跑，不要求原版召唤怪和精炼矿齐全。未开充值和外部服务。正式使用前仍需核对完整底板和客户端画面。</p>");
        page.Append("<h2>缺什么，先补哪三样</h2>");
        if (todo.Length == 0) page.Append("<p>本次没有需要优先补的项目。</p>");
        else
        {
            page.Append("<ol>");
            foreach (string t in todo.Take(3)) page.Append($"<li>{E(t)}</li>");
            page.Append("</ol>");
            if (todo.Length > 3) page.Append($"<small>还有 {todo.Length - 3} 类提示，见下方明细。</small>");
        }
        page.Append("<h2>这次走到了哪一步</h2><ul>");
        foreach (string s in view.Done) page.Append($"<li>{E(s)}</li>");
        page.Append("</ul>");
        if (!finished) page.Append("<p>补好后，用原来的版本路径和结果路径继续。原版有改动会先重新检查。</p>");
        if (File.Exists(Path.Combine(job.Root, $"检查-{state.CheckNumber}", "报告.html")))
            page.Append($"<a href=\"检查-{state.CheckNumber}/报告.html\">查看检查明细</a>");
        if (File.Exists(Path.Combine(job.CopyRoot, "搬入报告.html")))
            page.Append($"<a href=\"搬入-{state.Batch}/搬入报告.html\">查看搬入明细</a>");
        if (File.Exists(Path.Combine(job.CopyRoot, ExportedArt.FileName)))
            page.Append($"<a href=\"搬入-{state.Batch}/{ExportedArt.FileName}\">要导哪些图</a>");
        page.Append("</body></html>");
        job.Put(QuickFolders.Page, page.ToString());
    }
}