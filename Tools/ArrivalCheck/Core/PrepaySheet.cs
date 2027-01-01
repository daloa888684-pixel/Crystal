using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GomImportCheck;

namespace ArrivalCheck;

/// <param name="Look">截图里长什么样。</param>
/// <param name="Ask">没看到的时候怎么问卖家。</param>
/// <param name="Found">从清单里找，找到了返回凭什么，没找到返回空。</param>
public sealed record Point(string Group, string What, string Look, string Ask, Func<Arrival, string> Found);

/// <summary>付钱前对照单：一页能打勾的网页。没勾的自动变成一段问卖家的话，手机上也能用。</summary>
public static class PrepaySheet
{
    private static string Name(Inventory all, string pattern) => all.Files.Select(f => f.Path).Concat(all.Folders).FirstOrDefault(p => Regex.IsMatch(p, pattern, RegexOptions.IgnoreCase)) ?? "";

    public static readonly Point[] Points =
    [
        new("服务端", "Envir 文件夹", @"Mir200\Envir 里有 Market_Def、MonItems、QuestDiary、MapInfo.txt、MonGen.txt、Merchant.txt", @"Mir200\Envir 文件夹打开的截图（要看到 Market_Def、MonItems、MapInfo.txt、MonGen.txt、Merchant.txt）",
            a => a.Server.Found && new[] { "脚本", "爆率", "MapInfo", "MonGen", "Merchant" }.All(a.Server.Has) ? a.Server.Envir : ""),
        new("服务端", "两个主脚本", @"Market_Def\QFunction-0.txt 和 MapQuest_def\QManage.txt", "QFunction-0.txt 和 QManage.txt 在不在", a => a.Server.Has("QFunction") && a.Server.Has("QManage") ? "两个都在" : ""),
        new("服务端", "脚本没加密", "用记事本打开 QFunction-0.txt，看得到中文和 [@…]，不是乱码", "用记事本打开 QFunction-0.txt 和随便一个 NPC 脚本的截图，确认脚本没有加密", _ => ""),
        new("服务端", "数据库", @"Mud2\DB 里的 StdItems、Monster、Magic 三个文件，或者一个 GEEM2.DB、ApexM2.DB，996 的是 Envir\Data\cfg_*.xls", "数据库文件的截图（物品、怪物、技能三张表），有没有密码", a => a.Server is { Items: true, Monsters: true, Magics: true } ? a.Server.Databases[0].File : ""),
        new("服务端", "地图", @"Mir200\Map 里有几百个 .map", "Mir200 里 Map 文件夹的截图，看一下有多少个地图", a => a.Server.ServerMaps > 20 ? $"{a.Server.ServerMaps} 个" : a.Server.ServerMaps == 0 ? Name(a.All, @"(^|/)Mir200/Map$") : ""),
        new("服务端", "引擎程序", "M2Server.exe，旁边看得出是哪个引擎", "用的是什么引擎、哪个日期的版本（老 GOM、新 GOM、GEE、凌风、ET 还是别的）", a => a.Engine.Sure == Sureness.Unknown ? "" : a.Engine.Title),

        new("补丁", "完整补丁，不是微端", @"一个补丁文件夹，里面有 Data、Map、Graphics，几百 MB 到几个 GB", "完整的客户端补丁有多大，是不是全部在包里，不是只给微端", a => a.Patches.OnlyStock() ? "" : a.Patches.All.Sum(p => Math.Max(0, p.File.Size)) is var size && size > 100L << 20 ? $"{a.Patches.All.Count} 个图库，{Report.Bytes(size)}" : size == 0 && a.Patches.All.Count >= 20 ? $"{a.Patches.All.Count} 个图库" : ""),
        new("补丁", "界面用的图库", "Data 里有 NewopUI.pak、Prguse 开头的、ui 开头的", "补丁 Data 文件夹的截图，要看到 NewopUI、Prguse、ui 开头的那几个", a => a.Patches.Interface.Count > 0 ? string.Join("、", a.Patches.Interface.Take(3).Select(p => p.File.Name)) : ""),
        new("补丁", "没有 JPK", "后缀是 .pak、.wzl、.wil。有 .jpk 的先别买，没工具能读", "补丁里有没有 .jpk 格式的，有的话能不能给没加密的", a => a.Patches.All.Count > 0 && !a.Patches.Of("JPK").Any() ? "清单里没有 .jpk" : ""),

        new("配置器", "登录器配置器", "是配置器整个文件夹，不是一个配好的登录器。程序名带“配置器”“生成器”，或者叫 MakeGameLogin.exe", "登录器配置器给不给，是不是整个文件夹", a => a.Launcher.Programs.Count > 0 ? a.Launcher.Programs[0].Name : ""),
        new("配置器", "配好的界面设置", @"新 GOM：登录器参数\账号\登录器名\游戏界面UI；老 GOM：UI_0 到 UI_3；GEE、凌风：mir.ui、StateWin.ui、GUI_Config.ini", "配置器里这个版本的界面设置在不在包里（游戏里的背包、人物、NPC 窗口是改过的那一套）", a => a.Launcher.Interface.Count > 0 ? a.Launcher.Interface[0].File.Name : ""),
        new("配置器", "pak.txt", "打开是一行一个 PAK，后面跟着密码。让卖家把密码打码，只看行数和补丁个数对不对得上", "pak.txt 给不给，里面是不是每个 PAK 都有密码（密码可以先打码）", a => a.Patches.All.Count > 0 && !a.Patches.Of("PAK").Any() ? "没有 PAK，用不上" : a.Launcher.HasPakTxt ? "清单里有，密码全不全要看截图" : ""),

        new("界面好不好", "进游戏的截图", "背包、人物、技能、NPC 对话、底栏、小地图，六张都要，是这个版本自己的，不是宣传图", "进游戏的截图：背包、人物、技能、NPC 对话、底栏、小地图各一张", _ => ""),
        new("问清楚", "什么玩法", "轻变还是中变，三职业还是单职业，带不带英雄合击。带英雄合击的，那部分你用不上", "这个版本是轻变还是中变，三职业还是单职业，带不带英雄合击", _ => ""),
        new("问清楚", "要不要授权", "引擎、登录器开起来要不要注册、绑机器、按月交钱", "引擎和登录器要不要注册或者授权，另外收不收钱", _ => ""),
        new("问清楚", "缺了补不补", "到手清点发现少东西，卖家补。先说好再付钱", "到手以后少文件、少密码，补不补", _ => ""),
    ];

    /// <param name="a">从卖家清单里读出来的；给空就是一张白的。</param>
    public static string Html(Arrival? a)
    {
        string E(string text) => WebUtility.HtmlEncode(a?.Secrets.Cover(text) ?? text);
        var h = new StringBuilder();
        Report.Head(h, "付钱前对照单");
        h.Append("<header><h1>付钱前对照单</h1>");
        if (a == null) h.Append("<p>对着卖家的截图看，看到的打勾。没勾的会自动写成一段话，在最下面，复制就能发给卖家。</p>");
        else
        {
            var found = Points.Select(p => p.Found(a)).ToList();
            h.Append($"<p>卖家的清单里认出 {a.All.Files.Count:N0} 个文件、{a.All.Folders.Count:N0} 个文件夹，已经先勾了 {found.Count(f => f.Length > 0)} 样。剩下的对着截图看，没勾的会自动写成一段话，在最下面。</p>");
            h.Append($"<p><b>{E(a.Engine.Title)}</b>{(a.Engine.Clues.Count > 0 ? "　<span class=mute>" + E(string.Join("；", a.Engine.Clues.OrderByDescending(c => c.Points).Take(3).Select(c => c.What))) + "</span>" : "")}</p>");
        }
        h.Append("</header><p class=count><b id=done></b></p>");
        string group = "";
        for (int i = 0; i < Points.Length; i++)
        {
            var point = Points[i];
            if (point.Group != group) { if (group.Length > 0) h.Append("</section>"); h.Append($"<section><h2>{group = point.Group}</h2>"); }
            string found = a == null ? "" : point.Found(a);
            h.Append($"<label><input type=checkbox data-i={i}{(found.Length > 0 ? " checked" : "")}><span><b>{E(point.What)}</b><br>{E(point.Look)}{(found.Length > 0 ? $"<br><em class=ok>清单里有：{E(a!.Secrets.Hide(found.Replace('/', '\\')))}</em>" : "")}</span></label>");
        }
        h.Append("</section><h2>问卖家的话</h2><div class=say><pre id=say></pre><button onclick=\"copySay()\">复制</button></div>");
        h.Append("<footer class=mute><p>清单只能看出有没有，看不出能不能用。到手以后先别开里面的程序，用“到货清点”扫一遍再说。</p></footer>");
        string asks = JsonSerializer.Serialize(Points.Select(p => p.Ask), new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All) });
        h.Append($"<style>{Extra}</style>").Append(Report.CopyScript).Append(Live.Replace("@@asks@@", asks).Replace("@@blank@@", a == null ? "true" : "false"));
        h.Append("</main></body></html>");
        return h.ToString();
    }

    /// <summary>勾一下，下面那段话跟着变。白的那张会记住勾到哪了，关掉再开还在。</summary>
    private const string Live = """
        <script>(function(){var asks=@@asks@@,blank=@@blank@@,key='付钱前对照单',boxes=[].slice.call(document.querySelectorAll('input[data-i]'));
        function store(){if(!blank)return;try{localStorage.setItem(key,boxes.map(function(b){return b.checked?1:0}).join(''))}catch(e){}}
        if(blank)try{(localStorage.getItem(key)||'').split('').forEach(function(c,i){if(boxes[i])boxes[i].checked=c==='1'})}catch(e){}
        function show(){var left=boxes.filter(function(b){return !b.checked}).map(function(b){return asks[+b.dataset.i]});
        document.getElementById('done').textContent=left.length?'看到了 '+(boxes.length-left.length)+' 样，还有 '+left.length+' 样没看到':'全部看到了';
        document.getElementById('say').textContent=left.length?'你好，这个版本我想要，付款前想先确认几样：\n'+left.map(function(t,i){return (i+1)+'. '+t}).join('\n')+'\n方便的话截图发我看一下，谢谢。':'没有要问的了。'}
        boxes.forEach(function(b){b.addEventListener('change',function(){store();show()})});show()})()</script>
        """;

    private const string Extra = """
        section{margin:0}label{display:flex;gap:12px;padding:11px 4px;border-bottom:1px solid var(--line);cursor:pointer}label input{width:22px;height:22px;flex:none;margin:3px 0 0;accent-color:var(--ok)}label em{font-style:normal;font-size:14px}label:has(input:checked) b{color:var(--ok)}
        .count{position:sticky;top:0;background:var(--bg);padding:8px 0;margin:10px 0 0;z-index:1}section h2{margin-top:24px}
        @media print{label{padding:5px 0;font-size:13px}h2{font-size:15px;margin:12px 0 2px!important;padding-top:6px}.say button,.count{display:none}}
        """;

    /// <summary>要写的地方，是不是在某个版本的服务端里面。</summary>
    private static bool InVersion(string path)
    {
        for (string? up = Path.GetDirectoryName(path); up != null; up = Path.GetDirectoryName(up))
            if (Path.GetFileName(up).ToLowerInvariant() is "envir" or "mir200" || Directory.Exists(Path.Combine(up, "Mir200")) || Directory.Exists(Path.Combine(up, "Envir")) || Directory.Exists(Path.Combine(up, "Market_Def"))) return true;
        return false;
    }

    public static string Write(Arrival? a, string path)
    {
        string full = Path.GetFullPath(path);
        if (a is { All.Real: true } && Report.Inside(full, a.All.Root) || InVersion(full)) throw new UserException("对照单不能放在版本文件夹里面，换一个地方。");
        try { File.WriteAllText(path, Html(a), new UTF8Encoding(true)); return path; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new UserException($"写不进去：{path}（{error.Message}）"); }
    }
}
