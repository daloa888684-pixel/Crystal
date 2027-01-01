using System.Net;
using System.Text;
using GomImportCheck;

namespace ArrivalCheck;

/// <summary>清点报告和明细表，写进版本文件夹旁边的新文件夹。</summary>
public static class Report
{
    public static string DefaultOutput(string folder)
    {
        folder = GameVersion.Whole(folder);
        string name = Path.GetFileName(folder) is { Length: > 0 } last ? last : "版本";
        // 拖进来的是整个盘，旁边没地方放
        string where = Path.GetDirectoryName(folder) ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        return Path.Combine(where.Length > 0 ? where : Path.GetTempPath(), $"{name}_到货清点_{DateTime.Now:yyyyMMdd_HHmmss}");
    }

    public static string Write(Arrival a, string output)
    {
        output = Path.TrimEndingDirectorySeparator(Path.GetFullPath(output));
        if (Inside(output, a.All.Root)) throw new UserException("结果不能放在版本文件夹里面，换一个地方。");
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new UserException("结果文件夹里已经有东西了，换一个空的：" + output);
        try
        {
            GameVersion.Mark(output);
            string html = Html(a), details = Path.Combine(output, "明细");
            Directory.CreateDirectory(details);
            Csv(a, details, "补丁清单.csv", "文件,格式,用途,大小(KB),图的位置数,问题", a.Patches.All.Select(p => new object[] { p.File, p.Format, Patches.Name(p.Use), p.File.Size / 1024, p.Count < 0 ? "" : p.Count, p.Trouble }));
            if (a.Launcher.Paks.Count > 0) Csv(a, details, "PAK有没有密码.csv", "PAK,有几份,密码,用途", a.Launcher.Paks.Select(p => new object[] { a.Secrets.Hide(p.Name), p.Copies, Word(p.State), Patches.Name(p.Use) }));
            if (a.Launcher.Interface.Count > 0) Csv(a, details, "界面设置文件.csv", "文件,大小(字节),格式,位置几处,图号几处,说明", a.Launcher.Interface.Select(i => new object[] { i.File, i.File.Size, i.Kind, i.Positions < 0 ? "有，数不出来" : i.Positions, i.Pictures < 0 ? "有，数不出来" : i.Pictures, i.Note }));
            if (a.Launcher.Values.Count > 0) Csv(a, details, "界面里写的位置和图号.csv", "文件,窗口或控件,名称,数值,是什么", a.Launcher.Values.Select(v => new object[] { a.Secrets.Hide(v.File), v.Window, v.Key, v.Value, v.Picture ? "图号" : "位置" }));
            if (a.Server.AbsentMaps.Count > 0) Csv(a, details, "少的地图.csv", "地图文件", a.Server.AbsentMaps.Select(m => new object[] { m + ".map" }));
            if (a.Server.Scan is { } scan) Csv(a, details, "还不支持的命令.csv", "写法,类别,次数,在几个文件里,说明", scan.Groups.Where(g => g.Outcome == Outcome.No).Select(g => new object[] { g.Name, g.Category, g.Count, g.Files, g.Purpose }));
            string report = Path.Combine(output, "到货清点.html");
            File.WriteAllText(report, html, new UTF8Encoding(true));
            return report;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new UserException($"结果写不进去：{output}（{error.Message}）"); }
    }

    internal static bool Inside(string path, string folder) => path.Equals(folder, StringComparison.OrdinalIgnoreCase) || path.StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static void Csv(Arrival a, string folder, string name, string head, IEnumerable<object[]> rows)
    {
        var text = new StringBuilder(head).Append("\r\n");
        foreach (var row in rows) text.Append(string.Join(',', row.Select(Cell))).Append("\r\n");
        File.WriteAllText(Path.Combine(folder, name), text.ToString(), new UTF8Encoding(true));

        string Cell(object value)
        {
            if (value is int or long || value is string digits && int.TryParse(digits, out _)) return value.ToString()!;
            string cell = value is Entry file ? a.Secrets.Hide(file.Path) : a.Secrets.Cover(value.ToString() ?? "");
            // 等号开头的，Excel 会当公式跑；负数照写
            if (cell.Length > 0 && cell[0] is '=' or '+' or '@' or '-' && !double.TryParse(cell, out _)) cell = "'" + cell;
            return cell.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? $"\"{cell.Replace("\"", "\"\"")}\"" : cell;
        }
    }

    public static string Word(Secret state) => state switch { Secret.Has => "有", Secret.NoneNeeded => "写明没设密码", Secret.MayBeEmpty => "没写，说明书说它可以没有密码", Secret.Empty => "没有（写了名字，没写密码）", _ => "没有" };

    public static string Bytes(long n) => n < 0 ? "" : n >= 1L << 30 ? $"{n / (double)(1L << 30):0.0} GB" : n >= 1 << 20 ? $"{n / (double)(1 << 20):0.#} MB" : $"{Math.Max(1, n / 1024):N0} KB";

    private static string Mark(State state) => state switch { State.Good => "<b class=ok>齐</b>", State.Look => "<b class=look>看一眼</b>", State.Bad => "<b class=no>缺</b>", _ => "" };

    public static string Html(Arrival a)
    {
        string E(string text) => WebUtility.HtmlEncode(a.Secrets.Cover(text));
        string N(string name) => WebUtility.HtmlEncode(a.Secrets.Hide(name.Replace('/', '\\')));
        var h = new StringBuilder();
        var (title, text, good) = a.Conclusion();
        string name = Path.GetFileName(a.All.Root);
        Head(h, "到货清点：" + N(name));
        h.Append($"<header><p class=mute>到货清点　{DateTime.Now:yyyy-MM-dd HH:mm}　{N(name)}</p><h1 class={(good ? "ok" : "no")}>{title}</h1><p>{text}</p></header>");

        h.Append("<div class=tiles>");
        Tile(a.Engine.Title, "凭什么认的，看第一段");
        if (a.Tenths >= 0) Tile($"大约 {a.Tenths} 成", "脚本能搬过来的。按命令认不认得算，不是玩起来一样" + (a.Server.Encrypted.Count > 0 ? "。加密的没算进去" : ""));
        else if (!a.InterfaceOnly) Tile("算不出", a.Server.Found ? "脚本没读成" : "没有服务端");
        int paks = a.Launcher.Paks.Count, opened = a.Launcher.Paks.Count(p => p.State == Secret.Has);
        Tile(paks == 0 ? "没有 PAK" : $"{opened} / {paks}", paks == 0 ? "不用密码" : "个 PAK 有对应的密码");
        Tile(Bytes(a.All.Bytes), $"{a.All.Files.Count:N0} 个文件，{a.Programs} 个程序，一个都没运行");
        h.Append("</div>");

        if (a.Gaps.Count > 0)
        {
            h.Append("<h2>先看这几样</h2><ol>");
            foreach (var gap in a.Gaps.OrderByDescending(g => g.Must && g.Unseen).ThenByDescending(g => g.Must).ThenByDescending(g => g.Unseen)) h.Append($"<li>{(gap.Unseen ? "<b class=no>没查到</b>" : gap.Must ? "<b class=no>必须</b>" : "<b class=look>最好</b>")}　{E(gap.What)}</li>");
            h.Append("</ol>");
        }

        // ---- 引擎 ----
        h.Append($"<h2>一、是什么引擎</h2><p><b>{E(a.Engine.Title)}</b></p>");
        if (a.Engine.Clues.Count == 0) h.Append("<p class=mute>一点痕迹都没找到。把登录器配置器和 M2Server 所在的文件夹也放进来再扫，或者直接问卖家。</p>");
        else
        {
            h.Append("<table><tr><th>指向<th>看到了什么<th>这条规矩从哪来</tr>");
            foreach (var clue in a.Engine.Clues.OrderByDescending(c => c.Points)) h.Append($"<tr><td>{clue.Engine}<td>{N(clue.What)}<td class=mute>{E(clue.From)}</tr>");
            h.Append("</table>");
        }

        // ---- 服务端 ----
        h.Append("<h2>二、服务端</h2>");
        if (!a.Server.Found) h.Append(a.InterfaceOnly ? "<p class=mute>没有。选的是“只要界面”，不算缺。</p>" : "<p>没找到服务端。里面应该有 <code>Mir200\\Envir</code>。</p>");
        else
        {
            h.Append($"<p class=mute>看的是 <code>{N(a.Server.Envir)}</code></p><table>");
            foreach (var line in a.Server.Lines) h.Append($"<tr><td class=s>{(line.Useless ? "<b class=no>用不了</b>" : Mark(line.State))}<td class=w>{E(line.What)}<td>{E(line.Text)}</tr>");
            h.Append("</table>");
            if (a.Server.ScanProblem.Length > 0) h.Append($"<p class=no>脚本没检查成：{E(a.Server.ScanProblem)}</p>");
            if (a.Server.Scan is { } scan) Scripts(scan);
        }

        // ---- 补丁 ----
        h.Append("<h2>三、客户端补丁</h2>");
        if (a.Patches.All.Count == 0) h.Append("<p>一个图库都没有。</p>");
        else
        {
            h.Append("<table><tr><th>格式<th>几个<th>多大<th>其中界面用的<th>能不能读</tr>");
            foreach (var (format, _, how) in Patches.Formats)
            {
                var some = a.Patches.Of(format).ToList();
                if (some.Count > 0) h.Append($"<tr><td>{format}<td class=n>{some.Count:N0}<td class=n>{Bytes(some.Sum(p => Math.Max(0, p.File.Size)))}<td class=n>{some.Count(p => p.Use is Use.Interface or Use.Dialog)}<td>{how}</tr>");
            }
            h.Append("</table>");
            var ui = a.Patches.Interface;
            if (ui.Count > 0)
            {
                h.Append("<h3>界面用的</h3><p class=mute>按图库名字认的，NPC 窗口用到的是从脚本里查的。换界面先导这几个。</p><table><tr><th>图库<th>格式<th>多大<th>用途<th>密码</tr>");
                foreach (var p in ui.OrderBy(p => p.File.Name, StringComparer.OrdinalIgnoreCase).Take(80))
                {
                    var secret = p.Format == "PAK" ? a.Launcher.Paks.Find(s => s.Name.Equals(p.File.Name, StringComparison.OrdinalIgnoreCase)) : null;
                    h.Append($"<tr><td title=\"{N(p.File.Path)}\">{N(p.File.Name)}{(p.Trouble.Length > 0 ? $"<br><span class=no>{E(p.Trouble)}</span>" : "")}<td>{p.Format}<td class=n>{Bytes(p.File.Size)}<td>{Patches.Name(p.Use)}<td>{(secret == null ? "不用" : secret.State == Secret.Has ? "<b class=ok>有</b>" : secret.State == Secret.NoneNeeded ? "没设" : secret.State == Secret.MayBeEmpty ? "可能没设" : "<b class=no>没有</b>")}</tr>");
                }
                h.Append(ui.Count > 80 ? $"</table><p class=mute>一共 {ui.Count} 个，其余在“明细\\补丁清单.csv”。</p>" : "</table>");
            }
            var rest = a.Patches.All.Where(p => p.Use is not (Use.Interface or Use.Dialog)).GroupBy(p => p.Use).OrderBy(g => g.Key).Select(g => $"{Patches.Name(g.Key)} {g.Count()} 个（{Bytes(g.Sum(p => Math.Max(0, p.File.Size)))}）").ToList();
            if (rest.Count > 0) h.Append($"<p>别的：{string.Join("、", rest)}。{(a.Patches.Maps.Count > 0 ? $"地图 {a.Patches.Maps.Count:N0} 个。" : "")}</p>");
        }

        // ---- 配置器 ----
        h.Append("<h2>四、登录器配置器</h2>");
        if (!a.Launcher.Found) h.Append("<p>没找到。</p>");
        else
        {
            h.Append("<table>");
            h.Append($"<tr><td class=s>{Mark(a.Launcher.Programs.Count > 0 ? State.Good : State.Look)}<td class=w>配置器程序<td>{(a.Launcher.Programs.Count > 0 ? string.Join("<br>", a.Launcher.Programs.Take(6).Select(p => $"<code>{N(p.Path)}</code>")) : "没找到，只有它的设置文件")}</tr>");
            bool needed = a.Patches.Of("PAK").Any();
            h.Append($"<tr><td class=s>{Mark(!needed ? State.Good : a.Launcher.SecretFiles.Any(s => s.Good) ? a.Launcher.Locked.Any() ? State.Look : State.Good : State.Bad)}<td class=w>PAK 密码<td>");
            h.Append(a.Launcher.SecretFiles.Count == 0 ? needed ? "没有 pak.txt，也没找到别的密码文件" : "没有 PAK，不用密码" : string.Join("<br>", a.Launcher.SecretFiles.Take(6).Select(s => $"<code>{N(s.File.Path)}</code>　{E(s.Result)}")));
            h.Append("</tr>");
            int positions = a.Launcher.Interface.Count(i => i.Positions != 0);
            h.Append($"<tr><td class=s>{Mark(positions > 0 ? State.Good : a.Launcher.Interface.Count > 0 ? State.Look : State.Bad)}<td class=w>界面设置<td>{(a.Launcher.Interface.Count == 0 ? "没找到" : $"{a.Launcher.Interface.Count} 个文件，{positions} 个里面写着窗口位置")}</tr></table>");
            if (a.Launcher.Interface.Count > 0)
            {
                h.Append("<table><tr><th>界面设置文件<th>格式<th>窗口位置<th>图号<th>说明</tr>");
                foreach (var i in a.Launcher.Interface.OrderByDescending(i => i.Positions != 0).ThenBy(i => i.File.Path, StringComparer.OrdinalIgnoreCase).Take(60))
                    h.Append($"<tr><td><code>{N(i.File.Path)}</code><td>{E(i.Kind)}<td>{Places(i.Positions)}<td>{Places(i.Pictures)}<td>{E(i.Note.Length > 0 ? i.Note : i.Windows.Count > 0 ? "写着：" + string.Join("、", i.Windows.Take(10)) + (i.Windows.Count > 10 ? $" 等 {i.Windows.Count} 个" : "") : "")}</tr>");
                h.Append("</table>");
                if (a.Launcher.Values.Count > 0) h.Append("<p>读得出来的数值都抄在“明细\\界面里写的位置和图号.csv”，照着摆窗口用。</p>");
            }
            if (paks > 0)
            {
                h.Append($"<h3>每个 PAK 有没有密码</h3><p class=mute>只写有没有，密码没有抄出来，要用的时候打开上面那个文件看。</p><details{(a.Launcher.Locked.Any() ? " open" : "")}><summary>{paks} 个 PAK，{opened} 个有密码</summary><table><tr><th>PAK<th>密码<th>用途</tr>");
                foreach (var p in a.Launcher.Paks.Take(300)) h.Append($"<tr><td>{N(p.Name)}{(p.Copies > 1 ? $"（{p.Copies} 份）" : "")}<td class={(p.State == Secret.Has ? "ok" : p.State is Secret.MayBeEmpty or Secret.NoneNeeded ? "look" : "no")}>{Word(p.State)}<td>{Patches.Name(p.Use)}</tr>");
                h.Append("</table></details>");
            }
        }

        // ---- 卖家 ----
        h.Append("<h2>五、还缺什么，找卖家要什么</h2>");
        string message = a.Message();
        if (a.Again) h.Append("<p>先照最上面说的做，再清点一遍。现在看到的不全，问卖家会问错。</p>");
        else if (message.Length == 0) h.Append("<p><b class=ok>没有要问的。</b></p>");
        else h.Append($"<p>复制下面这段，直接发给卖家。</p><div class=say><pre id=say>{E(message)}</pre><button onclick=\"copySay()\">复制</button></div>");

        h.Append("<footer class=mute><p>怎么看的：全程只读，没改、没挪、没运行这个版本里的任何东西。PAK 和 JPK 没有打开，只看了名字和大小。加密的脚本没去解。</p><p>管不到的：图好不好看、玩起来对不对、程序里有没有木马。里面的程序要开，只在断网的虚拟机里开。</p></footer>");
        h.Append(CopyScript).Append("</main></body></html>");
        return h.ToString();

        void Tile(string big, string small) => h.Append($"<div><strong>{E(big)}</strong><span>{E(small)}</span></div>");
        static string Places(int n) => n < 0 ? "有，数不出来" : n == 0 ? "没有" : $"{n:N0} 处";

        void Scripts(ScanResult scan)
        {
            int no = scan.Count(Outcome.No), all = scan.Findings.Count;
            if (all > 0)
            {
                h.Append($"<h3>脚本能搬多少</h3><p>一共 {all:N0} 处写法，{scan.Count(Outcome.Ok):N0} 处直接能用，{scan.Count(Outcome.Auto):N0} 处能自动改好，<b>{no:N0} 处还不支持</b>。</p>");
                var groups = scan.Groups.Where(g => g.Outcome == Outcome.No).ToList();
                if (groups.Count > 0)
                {
                    h.Append($"<details open><summary>不支持的有 {groups.Count:N0} 种，用得最多的是这些</summary><table><tr><th>写法<th>干什么的<th>几处<th>几个文件</tr>");
                    foreach (var g in groups.Take(15)) h.Append($"<tr><td><code>{E(g.Name.Length > 60 ? g.Name[..60] + "…" : g.Name)}</code><td>{E(g.Purpose)}<td class=n>{g.Count:N0}<td class=n>{g.Files:N0}</tr>");
                    h.Append("</table></details>");
                }
            }
            if (scan.Encrypted.Count > 0) h.Append($"<p><b class=no>加密的脚本 {scan.Encrypted.Count} 个：</b>{string.Join("、", scan.Encrypted.Take(20).Select(f => N(f.Name)))}{(scan.Encrypted.Count > 20 ? "…" : "")}。没有算进上面的几成。</p>");
            else if (a.All.Closed.Count > 0 || a.Server.Unseen.Count > 0) h.Append("<p>读到的脚本都是明文。有没读到的，写在最上面。</p>");
            else h.Append("<p><b class=ok>脚本都是明文，没有加密的。</b></p>");
            // 缺脚本的单独写在最上面，要问卖家
            var absent = scan.Missing.Where(m => m.Kind != "脚本文件").GroupBy(m => m.Kind).Select(g => $"{g.Key} {g.Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()} 个").ToList();
            if (absent.Count > 0) h.Append($"<p>脚本和表里点了名、版本里却没有的：{E(string.Join("、", absent))}。{(a.Server.Mismatches.Any(m => m.Must) ? "少得明显的写在最上面，别的" : "少量对不上很平常，不用找卖家，")}搬的时候“GOM 版本导入检查”会一条条列出来。</p>");
            foreach (string warning in scan.Warnings.Where(w => !w.StartsWith("文件夹打不开")).Take(4)) h.Append($"<p class=mute>{N(warning)}</p>");
        }
    }

    internal const string CopyScript = """
        <script>function copySay(){var t=document.getElementById('say').innerText,b=document.querySelector('.say button');function ok(){b.textContent='复制好了';setTimeout(function(){b.textContent='复制'},1500)}
        function old(){var a=document.createElement('textarea');a.value=t;document.body.appendChild(a);a.select();document.execCommand('copy');a.remove();ok()}
        if(navigator.clipboard&&window.isSecureContext)navigator.clipboard.writeText(t).then(ok,old);else old()}</script>
        """;

    internal static void Head(StringBuilder h, string title) => h.Append($"<!DOCTYPE html><html lang=zh-CN><head><meta charset=utf-8><meta name=viewport content=\"width=device-width,initial-scale=1\"><title>{title}</title><style>{Style}</style></head><body><main>");

    internal const string Style = """
        :root{color-scheme:light dark;--bg:#f5f4f0;--card:#fff;--ink:#22211d;--mute:#6b675d;--line:#dedad0;--ok:#2b7a4b;--look:#a66a10;--no:#b3392f}
        @media(prefers-color-scheme:dark){:root{--bg:#1b1a17;--card:#25241f;--ink:#ece8dd;--mute:#a49f92;--line:#3a3831;--ok:#63b883;--look:#dba548;--no:#e8867c}}
        *{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--ink);font:16px/1.65 "Microsoft YaHei UI","PingFang SC","Noto Sans CJK SC","WenQuanYi Micro Hei",sans-serif}
        main{max-width:960px;margin:0 auto;padding:24px 18px 60px}h1{font-size:28px;line-height:1.3;margin:2px 0 6px}h2{font-size:20px;margin:40px 0 10px;padding-top:14px;border-top:2px solid var(--line)}h3{font-size:16px;margin:24px 0 6px}
        header p{margin:0}.mute{color:var(--mute)}.ok{color:var(--ok)}.look{color:var(--look)}.no{color:var(--no)}
        .tiles{display:grid;grid-template-columns:repeat(auto-fit,minmax(190px,1fr));gap:1px;background:var(--line);border:1px solid var(--line);margin:22px 0}.tiles div{background:var(--card);padding:14px 16px}.tiles strong{display:block;font-size:19px;line-height:1.35}.tiles span{font-size:13px;color:var(--mute);line-height:1.5;display:block;margin-top:4px}
        ol{padding-left:26px;margin:8px 0}li{margin:7px 0}table{border-collapse:collapse;width:100%;background:var(--card);border:1px solid var(--line);margin:8px 0 14px}th,td{text-align:left;vertical-align:top;padding:7px 11px;border-bottom:1px solid var(--line);overflow-wrap:break-word}
        th{font-weight:600;color:var(--mute);font-size:13px;white-space:nowrap}td.n{text-align:right;white-space:nowrap;font-variant-numeric:tabular-nums}td.s{width:1%;white-space:nowrap}td.w{width:190px}
        code{font:13.5px/1.5 Consolas,"Microsoft YaHei UI",monospace;overflow-wrap:anywhere}table{table-layout:auto}details>summary{cursor:pointer;padding:4px 0}
        .say{position:relative;background:var(--card);border:1px solid var(--line);padding:16px}.say pre{margin:0;font:inherit;white-space:pre-wrap;overflow-wrap:anywhere}.say button{margin-top:12px;font:inherit;padding:7px 20px;border:1px solid var(--ok);background:var(--ok);color:#fff;border-radius:4px;cursor:pointer}
        footer{margin-top:44px;border-top:1px solid var(--line);font-size:14px}@media(max-width:560px){td.w{width:auto}th,td{padding:7px 7px}body{font-size:15px}}
        """;
}
