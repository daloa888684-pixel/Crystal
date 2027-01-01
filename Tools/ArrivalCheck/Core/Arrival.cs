using System.Text;
using System.Text.RegularExpressions;
using GomImportCheck;

namespace ArrivalCheck;

/// <param name="Must">true：没有它就动不了手。false：最好有。</param>
/// <param name="What">报告里怎么写。</param>
/// <param name="Ask">发给卖家怎么写；空的是自己要做的事，不用问卖家。</param>
/// <param name="Unseen">true：东西也许在，是这次没查成、没查完。有一条这样的，结论就不能是“齐了”。</param>
public sealed record Gap(bool Must, string What, string Ask, bool Unseen = false);

/// <summary>清点一个版本：认引擎，看服务端、补丁、配置器齐不齐，最后列出还缺什么。全程只读，不运行里面的任何程序。</summary>
public sealed class Arrival
{
    public required Inventory All { get; init; }
    public required EngineGuess Engine { get; init; }
    public required ServerCheck Server { get; init; }
    public required Patches Patches { get; init; }
    public required Launcher Launcher { get; init; }
    public required Secrets Secrets { get; init; }
    /// <summary>只买界面：没有服务端也算齐。</summary>
    public bool InterfaceOnly { get; init; }
    public List<Gap> Gaps { get; } = [];
    public List<Entry> Archives { get; private set; } = [];
    public int Programs { get; private set; }
    public IEnumerable<Gap> Must => Gaps.Where(g => g.Must);

    public static Arrival FromFolder(string folder, bool interfaceOnly = false, Action<string>? progress = null)
    {
        progress ??= _ => { };
        progress("数文件…");
        var all = Inventory.FromFolder(folder, progress);
        if (all.Files.Count == 0) throw new UserException(all.Closed.Count > 0 ? "这个文件夹打不开，没有权限，或者被别的程序拦着。换个地方重新解压一次再来。" : "这个文件夹是空的。");
        return Check(all, interfaceOnly, progress);
    }

    /// <summary>付钱之前：照卖家给的文字清单对。</summary>
    public static Arrival FromListing(string text, bool interfaceOnly = false)
    {
        var all = Inventory.FromListing(text);
        if (all.Files.Count + all.Folders.Count == 0) throw new UserException("清单里没认出文件名。一行写一个，照着截图打也行，比如 Mir200\\Envir\\MapInfo.txt。");
        return Check(all, interfaceOnly, _ => { });
    }

    public static Arrival FromZip(string path, bool interfaceOnly = false) => Check(Inventory.FromZip(path), interfaceOnly, _ => { });

    private static Arrival Check(Inventory all, bool interfaceOnly, Action<string> progress)
    {
        var secrets = new Secrets();
        progress("认引擎…");
        var engine = new EngineGuess(all);
        var server = new ServerCheck(all, progress, secrets);
        progress("数补丁…");
        var patches = new Patches(all, server.Envir == "." ? "" : server.Envir, server.Wanted, secrets);
        progress("看配置器…");
        var launcher = new Launcher(all, patches, secrets);
        var arrival = new Arrival { All = all, Engine = engine, Server = server, Patches = patches, Launcher = launcher, Secrets = secrets, InterfaceOnly = interfaceOnly };
        arrival.Archives = all.Files.Where(f => f.Ext is ".rar" or ".zip" or ".7z" || Regex.IsMatch(f.Name, @"\.(7z|zip|rar)\.\d{3}$", RegexOptions.IgnoreCase)).OrderByDescending(f => f.Size).ToList();
        arrival.Programs = all.Files.Count(f => f.Ext == ".exe");
        arrival.Find();
        return arrival;
    }

    /// <summary>脚本大约能搬几成。没有脚本可算时是 -1。</summary>
    public int Tenths => Server.Scan is { Findings.Count: > 0 } scan ? Math.Min(scan.Count(Outcome.No) > 0 ? 9 : 10, (int)Math.Round(scan.Score / 10.0)) : -1;

    private void Find()
    {
        void Need(bool must, string what, string ask) => Gaps.Add(new(must, what, ask));
        void Unseen(string what) => Gaps.Add(new(false, what, "", true));
        void Redo(string title, string text) { if (_redo.Title.Length == 0) _redo = (title, text); }
        string Some(IEnumerable<string> names, int most = 12)
        {
            var list = names.Select(n => Secrets.Hide(n.Replace('/', '\\'))).ToList();
            return string.Join("、", list.Take(most)) + (list.Count > most ? $" 等 {list.Count} 个" : "");
        }
        bool real = All.Real;

        // 只拖了里面一层
        if (real && !InterfaceOnly && Path.GetFileName(All.Root).ToLowerInvariant() is "mir200" or "envir" && Path.GetFileName(Path.GetDirectoryName(All.Root)) is { Length: > 0 } outer)
        {
            Need(true, $"你拖的是里面一层（{Path.GetFileName(All.Root)}），数据库、补丁、配置器都在它外面。把外面整个文件夹拖进来再清点，比如“{Secrets.Hide(outer)}”", "");
            Redo("拖错了一层", "往外拖一层再清点，现在看到的不全。");
        }

        // 有一样没查成，就不能说齐
        if (real && !InterfaceOnly && Server.ScanProblem.Length > 0)
        {
            Gaps.Add(new(true, $"脚本没检查成：{Server.ScanProblem}。有没有加密、缺不缺脚本、能搬几成，这次都不知道", "", true));
            Redo("脚本没检查成，先别当齐了", "照下面第一条弄好，再清点一遍。");
        }
        if (All.Closed.Count > 0)
        {
            Gaps.Add(new(true, $"有 {All.Closed.Count:N0} 个文件或文件夹打不开，里面是什么不知道：{Some(All.Closed, 8)}。看看是不是杀毒软件拦了；不是的话，换个文件夹重新解压一次", "", true));
            Redo("有几个打不开，先弄开再清点", "打不开的写在下面。弄开以前看到的不全，先别当齐了。");
        }
        var half = All.Files.Where(f => Regex.IsMatch(f.Name, @"\.(downloading|crdownload|td|xltd|tdl|aria2|!ut|bc!|part|partial|opdownload|baiduyun\.p\.downloading)(\.cfg)?$", RegexOptions.IgnoreCase)).ToList();
        if (half.Count > 0)
        {
            Gaps.Add(new(true, $"有 {half.Count} 个文件没下完：{Some(half.Select(f => f.Name), 6)}。重新下一遍，下完再清点", "", true));
            Redo("有文件没下完", "下完再清点一遍，现在看到的不全。");
        }
        foreach (string lost in Volumes()) Need(true, $"分卷压缩包少了：{Secrets.Hide(lost)}，解出来的东西也会不全", $"分卷压缩包少了 {Secrets.Hide(lost)}，补发一下");
        if (All.Links.Count > 0) Unseen($"有 {All.Links.Count} 个链接指到别的地方去，没跟过去看：{Some(All.Links, 4)}");

        // 大压缩包没解开，后面缺的东西很可能就在里面
        var shut = Archives.Where(a => !Opened(a)).ToList();
        var packed = shut.Where(a => a.Size < 0 || a.Size > 1024 * 1024).ToList();
        if (shut.Count > packed.Count) Need(false, $"还有 {shut.Count - packed.Count} 个小压缩包没解开：{Some(shut.Except(packed).Select(a => a.Name), 4)}。解开看一眼有没有用得上的", "");
        if (packed.Count > 0) Gaps.Add(new((!Server.Found || Patches.All.Count == 0 || !Launcher.Found), $"有 {packed.Count} 个压缩包还没解开：{Some(packed.Select(a => a.Name), 4)}。先自己解开再清点一遍，缺的东西可能就在里面；用不着的挪出去", "", real));
        if (Gaps.LastOrDefault() is { Must: true } && packed.Count > 0) Redo("先解压，再清点一遍", "里面还有没解开的压缩包，现在看到的不全。");

        if (!InterfaceOnly)
        {
            if (!Server.Found) Need(true, "没有服务端", "服务端整个文件夹：Mir200（里面有 Envir 和 Map）、数据库、引擎程序，原样打包");
            else
            {
                string[] tables = [.. new[] { ("MapInfo", "MapInfo.txt"), ("MonGen", "MonGen.txt"), ("Merchant", "Merchant.txt"), ("QFunction", @"Market_Def\QFunction-0.txt"), ("QManage", @"MapQuest_def\QManage.txt"), ("脚本", "Market_Def 里的 NPC 脚本"), ("爆率", "MonItems 里的爆率") }
                    .Where(t => !Server.Has(t.Item1)).Select(t => t.Item2)];
                if (tables.Length > 0) Need(true, $"Envir 里少了：{string.Join("、", tables)}", $"Envir 里的 {string.Join("、", tables)}，包里没有");
                if (!Server.Items || !Server.Monsters || !Server.Magics)
                {
                    string lacking = string.Join("、", new[] { (Server.Items, "物品"), (Server.Monsters, "怪物"), (Server.Magics, "技能") }.Where(t => !t.Item1).Select(t => t.Item2));
                    bool locked = Server.Databases.Any(d => d.Trouble.Contains("密码") || d.Trouble.Contains("加密") || d.Trouble.Contains("加了密"));
                    Need(true, $"数据库缺 {lacking}" + (locked ? "，文件在，但是设了密码或者加了密" : ""), locked ? $"没有密码的数据库（{lacking}表），或者导出成 CSV 给我" : $"数据库里的{lacking}表（StdItems、Monster、Magic 这几张）");
                }
                if (Server.Unreadable.Count > 0) Need(true, $"这几个表有文件，但是打开看不懂：{string.Join("、", Server.Unreadable)}", $"没加密的 {string.Join("、", Server.Unreadable)}，现在这份打开是乱码");
                if (Server.Encrypted.Count > 0) Need(Server.Encrypted.Any(ScanResult.IsGlobal) || Server.Encrypted.Count > 3, $"有 {Server.Encrypted.Count} 个脚本加密了：{Some(Server.Encrypted, 6)}", $"没加密的脚本，这几个打开是乱码：{Some(Server.Encrypted, 20)}");
                if (real && Server.MapCount == 0 || !real && !Server.Has("地图")) Need(true, "没有地图文件", "地图文件（Mir200 里的 Map 文件夹，还有客户端补丁里的 Map）");
                else if (Server.AbsentMaps.Count > 0) Need(Server.AbsentMaps.Count > 10 || Server.AbsentMaps.Count * 10 > Server.WantedMaps, $"地图表里写了、文件没有的地图 {Server.AbsentMaps.Count} 张", $"缺的地图文件：{string.Join("、", Server.AbsentMaps.Take(30).Select(m => m + ".map"))}{(Server.AbsentMaps.Count > 30 ? $" 等 {Server.AbsentMaps.Count} 张（完整单子我可以发你）" : "")}");
                if (Server.BadMaps.Count > 0) Need(Server.BadMaps.Count > 10 || Server.BadMaps.Count * 10 > Server.WantedMaps, $"有 {Server.BadMaps.Count} 张地图是空的、不完整或者读不了：{Some(Server.BadMaps, 6)}", $"这几张地图是空的或者打不开，重新发一份：{Some(Server.BadMaps, 30)}");
                if (Server.TallMaps > 0) Need(Server.TallMaps * 10 > Server.WantedMaps, $"有 {Server.TallMaps} 张是高清地图，雄哥引擎现在读不了", "地图有没有普通尺寸的（不是高清重绘的那种），有的话发我一份");
                foreach (var (must, what, ask) in Server.Mismatches) Need(must, what, ask);
                foreach (string what in Server.Unseen) Unseen(what);
                if (Server.Others.Count > 0) Need(false, $"里面不止一个服务端，还有 {Server.Others.Count} 个这次没看：{Some(Server.Others, 3)}。要用哪个，单独拖进来再清点", "");
                if (!Server.HasProgram) Need(false, "没看到引擎程序 M2Server.exe，搬的时候用不上，但想先看看原版就开不起来", "引擎程序（M2Server.exe 和配套的几个）");
            }
        }

        // 旁边有同名的文件夹，或者一个叫“解开”的，就当已经解过了
        bool Opened(Entry a) => All.Folders.Contains((a.Folder.Length > 0 ? a.Folder + "/" : "") + Regex.Replace(a.Stem, @"\.part\d+$|\.7z$|\.zip$|\.rar$", "", RegexOptions.IgnoreCase)) || All.FoldersNamed("^解(开|压)").Any();

        var ui = Patches.Interface;
        if (Patches.All.Count == 0) Need(true, "没有客户端补丁", "客户端补丁整个文件夹（Data、Map、Graphics 这些），微端版的也要给我完整补丁");
        else if (Patches.OnlyStock()) Need(true, "只看到盛大原版客户端，没有这个版本自己的补丁", "这个版本自己的补丁（不是盛大客户端），自定义的装备、怪物、界面都在里面");
        else if (ui.Count == 0) Need(InterfaceOnly, "补丁里没认出界面用的图库", "界面用的补丁（NewopUI、Prguse、ui 开头的那几个），包里没看到");
        var broken = Patches.All.Where(p => p.Trouble.Length > 0).ToList();
        if (broken.Count > 0 && real) Need(broken.Any(p => p.Use is Use.Interface or Use.Dialog), $"有 {broken.Count} 个图库不完整：{Some(broken.Select(p => p.File.Name), 6)}", $"这几个图库不完整，少了配套的索引文件或者是空的，重新发一份：{Some(broken.Select(p => p.File.Name), 20)}");
        var absent = Server.Wanted.Where(w => !Regex.IsMatch(w, "^第.*号图库$") && Patches.All.All(p => !p.File.Stem.Equals(w, StringComparison.OrdinalIgnoreCase))).Order(StringComparer.OrdinalIgnoreCase).ToList();
        if (absent.Count > 0 && Patches.All.Count > 0) Need(false, $"NPC 窗口要用、补丁里却没有的图库：{Some(absent)}", $"脚本里用到、补丁里没有的图库：{Some(absent, 20)}");
        if (Patches.Of("JPK").Any()) Need(true, $"有 {Patches.Of("JPK").Count()} 个 JPK，加了密，没有工具能读", "JPK 补丁的没加密版本（PAK、WZL 或者 PNG 都行）");

        var locks = Launcher.Locked.ToList();
        bool anyPak = Patches.Of("PAK").Any();
        if (!Launcher.Found) Need(true, "没有登录器配置器", "登录器配置器整个文件夹（不是配好的登录器），里面要带界面设置和 pak.txt");
        else
        {
            if (Launcher.Interface.Count == 0) Need(true, "配置器里没找到界面设置", "配置器里你们配好的界面设置（GOM 的在“登录器参数”里，GEE、凌风的是 .ui 文件和 GUI_Config.ini），连文件夹一起打包");
            else if (Launcher.Interface.All(i => i.Kind == "空文件" || i.Kind == "打不开")) Need(true, "配置器里的界面设置文件全是空的", "配置器里配好的界面设置，现在这几个文件是空的");
            else if (real && Launcher.Interface.All(i => i.Positions == 0)) Unseen("界面设置文件有，但没一个看得出写着窗口位置，要用配置器打开看一眼");
            if (Launcher.Programs.Count == 0) Need(false, "没找到配置器程序，只有它的设置文件", "登录器配置器的程序本身");
        }
        if (anyPak)
        {
            if (!real)
            {
                if (Launcher.SecretFiles.Count == 0) Need(true, "有 PAK，清单里没看到 pak.txt", "pak.txt（配置器里的，每个 PAK 的密码都在里面），付款前打码截个图给我看有几行就行");
            }
            else if (Launcher.SecretFiles.Count == 0) Need(true, $"有 {Patches.Of("PAK").Count()} 个 PAK，没有密码文件 pak.txt", "配置器里的 pak.txt，就是写着每个 PAK 密码的那个文件");
            else if (locks.Count > 0) Need(locks.Any(l => l.Use is Use.Interface or Use.Dialog) || locks.Count * 2 > Launcher.Paks.Count || ServerCheck.Many(locks.Count, Launcher.Paks.Count), $"有 {locks.Count} 个 PAK 没有对应的密码：{Some(locks.Select(l => l.Name))}", $"这几个 PAK 的密码：{Some(locks.Select(l => l.Name), 40)}（没设密码的说一声就行）");
            if (real && Launcher.ListedButAbsent.Count > 0) Need(ServerCheck.Many(Launcher.ListedButAbsent.Count + Launcher.Unnamed, Launcher.Listed), $"密码文件里写了、包里却没有的 PAK：{Some(Launcher.ListedButAbsent)}", $"pak.txt 里写了但包里没有的补丁：{Some(Launcher.ListedButAbsent, 40)}");
        }
        if (real && Launcher.Unnamed > 0) Need(ServerCheck.Many(Launcher.Unnamed, Launcher.Listed), $"密码文件里另外还有 {Launcher.Unnamed} 个 PAK，包里没有，也分不清名字里带没带密码，这里不抄名字，自己打开看一眼", ServerCheck.Many(Launcher.Unnamed, Launcher.Listed) ? $"pak.txt 里写着的补丁，有 {Launcher.Unnamed} 个包里没有，麻烦对着 pak.txt 补齐" : "");
        if (Launcher.Unclear > 0) Need(false, $"密码文件里有 {Launcher.Unclear} 行认不准哪截是文件名、哪截是密码，自己打开看一眼", "");
    }

    /// <summary>分卷压缩包中间少了哪一卷。最后一卷少没少，光看名字看不出来。</summary>
    private IEnumerable<string> Volumes()
    {
        var parts = Archives.Select(a => (File: a, Match: Regex.Match(a.Name, @"^(?<head>.+\.part)(?<n>\d+)(?<tail>\.rar)$|^(?<head>.+\.(?:7z|zip|rar)\.)(?<n>\d{3})(?<tail>)$", RegexOptions.IgnoreCase))).Where(p => p.Match.Success);
        foreach (var set in parts.GroupBy(p => (p.File.Folder + "/" + p.Match.Groups["head"].Value).ToLowerInvariant()))
        {
            var first = set.First().Match;
            var have = set.Select(p => int.Parse(p.Match.Groups["n"].Value)).ToHashSet();
            if (have.Max() > 2000) continue;
            for (int n = 1; n < have.Max(); n++)
                if (!have.Contains(n)) yield return first.Groups["head"].Value + n.ToString(new string('0', first.Groups["n"].Length)) + first.Groups["tail"].Value;
        }
    }

    private (string Title, string Text) _redo = ("", "");
    /// <summary>自己这边还没弄好，弄好再清点一遍，现在先别问卖家。</summary>
    public bool Again => _redo.Title.Length > 0;

    /// <summary>一句话结论。</summary>
    public (string Title, string Text, bool Good) Conclusion()
    {
        int must = Must.Count(g => g.Ask.Length > 0), nice = Gaps.Count(g => !g.Must && g.Ask.Length > 0);
        if (_redo.Title.Length > 0) return (_redo.Title, _redo.Text, false);
        int unseen = Gaps.Count(g => g.Unseen);
        string more = (nice > 0 ? $"另外有 {nice} 样最好也补上。" : "") + (unseen > 0 && must > 0 ? $"还有 {unseen} 样没查到底，写在下面。" : "");
        if (must == 0 && (unseen > 0 || Must.Any())) return ("先别当齐了，有几样没查到底", $"该有的都看到了，但是有 {Math.Max(1, unseen)} 样这次没看到里面，写在下面，自己看一眼再动手。" + more, false);
        if (must == 0) return (InterfaceOnly ? "界面这一套齐了" : "齐了，可以动手", (InterfaceOnly ? "图库、界面设置" : "服务端、补丁、配置器") + (Launcher.Locked.Any() ? $"都在，只有 {Launcher.Locked.Count()} 个不是界面用的 PAK 没密码。" : Patches.Of("PAK").Any() ? "、密码都在。" : "都在。") + more, true);
        return ($"还差 {must} 样，先找卖家补", "补齐之前先别动手。要问卖家的话已经写好，复制就能发。" + more, false);
    }

    /// <summary>能直接发给卖家的话。没什么要问的，返回空。</summary>
    public string Message()
    {
        // 自己这边还没弄好，现在去问会问错
        if (_redo.Title.Length > 0) return "";
        var asks = Gaps.Where(g => g.Ask.Length > 0).OrderByDescending(g => g.Must).Select(g => g.Ask).ToList();
        if (asks.Count == 0) return "";
        var text = new StringBuilder("你好，版本收到了，我清点了一遍，还差下面几样，麻烦补给我：\r\n");
        for (int i = 0; i < asks.Count; i++) text.Append($"{i + 1}. {asks[i]}\r\n");
        return text.Append("补好打个包发我就行，谢谢。").ToString();
    }
}
