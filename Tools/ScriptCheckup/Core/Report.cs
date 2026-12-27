// SPDX-License-Identifier: GPL-3.0-only
using System.Net;
using System.Text;

namespace ScriptCheckup;

/// <summary>网页报告：一个文件，不用联网，手机上也能看。</summary>
public static class Report
{
    /// <summary>默认放在服务端文件夹旁边，不放进去。</summary>
    public static string DefaultOutput(string server)
    {
        server = Path.TrimEndingDirectorySeparator(Path.GetFullPath(server.Trim().Trim('"')));
        string name = Path.GetFileName(server) is { Length: > 0 } last ? last : "服务端";
        return Path.Combine(Path.GetDirectoryName(server) ?? Path.GetTempPath(), $"{name}_脚本体检_{DateTime.Now:yyyyMMdd_HHmmss}.html");
    }

    public static (string Title, string Text) Conclusion(ScanResult r)
    {
        int bad = r.Count(Severity.严重), much = r.Count(Severity.重要), some = r.Count(Severity.一般), hint = r.Count(Severity.提醒);
        string title = bad > 0 ? $"有 {bad} 处严重的，先改这些" : much > 0 ? $"没查出严重的，有 {much} 处要改" : some > 0 ? $"没查出要紧的，有 {some} 处小毛病" : "没查出问题";
        string text = bad + much + some == 0 ? "这不等于一定没有问题，下面列了工具查不到的几种情况，要自己试一遍。" : $"严重 {bad}　重要 {much}　一般 {some}　提醒 {hint}";
        return (title, text);
    }

    public static string Explain(Severity severity) => severity switch
    {
        Severity.严重 => "会白送东西、停服，或者全服卡住",
        Severity.重要 => "玩家会白丢东西、画面卡住，或者整个功能用不了",
        Severity.一般 => "这一行没反应，或者显示不对",
        _ => "不一定是毛病，看一眼就行",
    };

    /// <returns>写好的网页在哪里。</returns>
    public static string Write(ScanResult result, string file)
    {
        file = Path.GetFullPath(file);
        if (!Path.GetExtension(file).Equals(".html", StringComparison.OrdinalIgnoreCase)) file += ".html";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, Html(result), new UTF8Encoding(true));
            return file;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new UserException($"报告写不进去：{file}（{error.Message}）"); }
    }

    private const int Open = 12;

    public static string Html(ScanResult r)
    {
        var (title, text) = Conclusion(r);
        var h = new StringBuilder();
        h.Append("<!DOCTYPE html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>脚本体检报告</title><style>").Append(Style).Append("</style></head><body><main>");
        h.Append($"<h1>{E(title)}</h1>");
        if (r.Count(Severity.严重) + r.Count(Severity.重要) + r.Count(Severity.一般) == 0) h.Append($"<p class=\"lead\">{E(text)}</p>");
        h.Append($"<p class=\"meta\">{E(r.Server)}　{r.When:yyyy-MM-dd HH:mm}　看了 {r.Files:N0} 个脚本文件、{r.Lines:N0} 行、{r.Pages:N0} 页，用了 {r.Took.TotalSeconds:0.0} 秒。原来的文件没有改动。</p>");
        h.Append("<div class=\"chips\">");
        foreach (var severity in Enum.GetValues<Severity>())
            h.Append($"<a class=\"chip s{(int)severity}\" href=\"#s{(int)severity}\"><b>{r.Count(severity)}</b><span>{severity}</span><small>{E(Explain(severity))}</small></a>");
        h.Append("</div>");
        foreach (string note in r.Notes) h.Append($"<p class=\"note\">{E(note)}</p>");

        foreach (var severity in Enum.GetValues<Severity>())
        {
            var found = r.Findings.Where(f => f.Severity == severity).ToList();
            if (found.Count == 0) continue;
            h.Append($"<h2 id=\"s{(int)severity}\" class=\"s{(int)severity}\">{severity}<small>{found.Count} 处，{E(Explain(severity))}</small></h2>");
            bool quiet = severity == Severity.提醒;
            foreach (var group in found.GroupBy(f => (f.Id, f.Title)).OrderBy(g => g.Key.Id == "505").ThenByDescending(g => g.Count()))
            {
                var items = group.ToList();
                // 每一处说的都一样，就放到上面说一次
                string what = items.All(f => f.What == items[0].What) && items.Count > 1 ? items[0].What : "", fix = items.All(f => f.Fix == items[0].Fix) && items.Count > 1 ? items[0].Fix : "", line = items.All(f => f.Text == items[0].Text) && items.Count > 1 ? items[0].Text : "";
                h.Append(quiet ? "<details class=\"rule\"><summary>" : "<section class=\"rule\"><h3>");
                h.Append($"{E(group.Key.Title)}<em>{items.Count} 处</em>").Append(quiet ? "</summary>" : "</h3>");
                if (what.Length > 0) h.Append($"<p>{E(what)}</p>");
                if (fix.Length > 0) h.Append($"<p class=\"fix\">{E(fix)}</p>");
                if (line.Length > 0) h.Append($"<code>{E(line)}</code>");
                h.Append("<ul>");
                foreach (var f in items.Take(Open)) Item(f);
                h.Append("</ul>");
                if (items.Count > Open)
                {
                    h.Append($"<details><summary>还有 {items.Count - Open} 处</summary><ul>");
                    foreach (var f in items.Skip(Open)) Item(f);
                    h.Append("</ul></details>");
                }
                h.Append(quiet ? "</details>" : "</section>");

                void Item(Finding f)
                {
                    h.Append($"<li><div class=\"at\">{E(f.File)}{(f.Line > 0 ? $"　<b>第 {f.Line} 行</b>" : "")}{(f.Page.Length > 0 && f.Page != f.Text ? "　" + E(f.Page) : "")}</div>");
                    if (f.Text.Length > 0 && line.Length == 0) h.Append($"<code>{E(f.Text)}</code>");
                    if (what.Length == 0) h.Append($"<p>{E(f.What)}</p>");
                    if (fix.Length == 0) h.Append($"<p class=\"fix\">{E(f.Fix)}</p>");
                    h.Append("</li>");
                }
            }
        }

        if (r.Unused.Count > 0)
        {
            h.Append($"<h2>没有查的文件<small>{r.Unused.Count} 个</small></h2><p>数据库里没有哪个 NPC 用它们，别的脚本也没有引用。写得对不对都不影响游戏，所以没有往下查。要用的话，先在 M2 的 NPC 设置里把脚本名填成它，再查一次。</p><details class=\"rule\"><summary>看文件名</summary><ul class=\"files\">");
            foreach (string file in r.Unused) h.Append($"<li>{E(file)}</li>");
            h.Append("</ul></details>");
        }
        h.Append("<h2>工具查不到的<small>没查出问题，不等于没有问题</small></h2><ul class=\"limits\">");
        foreach (var (what, why) in Limits.All) h.Append($"<li><b>{E(what)}：</b>{E(why)}</li>");
        h.Append("</ul><p class=\"meta\">改完先在测试服开一次，拿不满足条件的小号把领奖、购买的页都点一遍，再放正式服。</p></main></body></html>");
        return h.ToString();
    }

    private static string E(string text) => WebUtility.HtmlEncode(text);

    private const string Style = """
        :root{color-scheme:light;--ink:#1f2328;--soft:#5b636d;--line:#d9dee4;--back:#f6f7f9;--card:#fff}
        *{box-sizing:border-box}body{margin:0;background:var(--back);color:var(--ink);font:15px/1.7 "Microsoft YaHei UI","PingFang SC","Noto Sans SC",sans-serif}
        main{max-width:960px;margin:0 auto;padding:28px 18px 60px}h1{font-size:26px;margin:0 0 4px}.lead{font-size:16px;margin:0 0 6px}.meta{color:var(--soft);font-size:13px;overflow-wrap:anywhere}
        .chips{display:grid;grid-template-columns:repeat(auto-fit,minmax(170px,1fr));gap:10px;margin:18px 0}.chip{display:block;background:var(--card);border:1px solid var(--line);border-left:5px solid var(--c);border-radius:6px;padding:10px 12px;color:inherit;text-decoration:none}
        .chip b{font-size:24px;margin-right:8px;color:var(--c)}.chip small{display:block;color:var(--soft);line-height:1.5}
        .s0{--c:#b3261e}.s1{--c:#b45309}.s2{--c:#1f5fa8}.s3{--c:#6b7280}
        h2{font-size:20px;margin:34px 0 10px;border-bottom:2px solid var(--c,#9aa3ad);padding-bottom:4px}h2 small,h3 em,summary em{font-size:13px;font-weight:400;font-style:normal;color:var(--soft);margin-left:10px}
        .note{background:#fff7e0;border:1px solid #ecd9a0;border-radius:6px;padding:8px 12px}
        .rule{background:var(--card);border:1px solid var(--line);border-radius:6px;padding:12px 16px;margin:12px 0}.rule h3{font-size:16px;margin:0 0 6px}.rule>summary{font-weight:600}summary{cursor:pointer}
        .rule p{margin:4px 0}.fix{color:#0b5d3b}.fix::before{content:"怎么改　";font-weight:600}
        .rule ul{list-style:none;margin:8px 0 0;padding:0}.rule li{border-top:1px solid var(--line);padding:8px 0}.rule details{margin-top:6px}
        .at{font-size:13px;color:var(--soft);overflow-wrap:anywhere}.at b{color:var(--ink)}code{display:block;font:14px/1.6 Consolas,"Microsoft YaHei UI",monospace;background:#f1f3f5;border-radius:4px;padding:3px 8px;margin:4px 0;white-space:pre-wrap;overflow-wrap:anywhere}
        .files li{padding:3px 0;font-size:13px;overflow-wrap:anywhere}.limits li{margin:4px 0}@media print{details>*{display:block}}
        """;
}
