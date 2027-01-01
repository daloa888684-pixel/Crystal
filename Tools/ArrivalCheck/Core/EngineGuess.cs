using System.Text.RegularExpressions;

namespace ArrivalCheck;

/// <param name="Engine">指向哪个引擎。</param>
/// <param name="Points">有多硬：5 是这个引擎独有的，1 只是沾边。</param>
/// <param name="From">这条规矩从哪来的。</param>
public sealed record Clue(string Engine, int Points, string What, string From);

public enum Sureness { Sure, Likely, Family, Unknown }

/// <summary>认引擎。只看文件名、文件夹名和程序属性里的说明文字，凭什么认的全部列出来；对不上就说认不准。</summary>
public sealed class EngineGuess
{
    public const string OldGom = "老 GOM", NewGom = "新 GOM", Gee = "GEE", Lf = "凌风（翎风 LF）", V8 = "V8M2", Et = "ET", Pc996 = "996", Hero = "HERO", Blue = "BLUE / LEG";
    /// <summary>同一家的几个，配置器和界面文件长得一样，光看这些分不出是哪个。</summary>
    private static readonly string[] GeeFamily = [Gee, Lf, V8];
    private const string Manual = "新 GOM 说明书", Guide = "网上公开的教程", Guessed = "按名字推的", Property = "程序属性";

    public List<Clue> Clues { get; } = [];
    public string Name { get; private set; } = "";
    public Sureness Sure { get; private set; } = Sureness.Unknown;
    public string Title { get; private set; } = "";
    public Dictionary<string, int> Points { get; } = [];

    /// <summary>名字里直接写着引擎的。短的词前后不能连着别的字母，免得 PLANET 也算 ET。</summary>
    private static readonly (string Engine, Regex Word)[] Words =
    [
        ("GOM", W(@"gameofmir|(?<![a-z])gom(?![a-z])")), (Gee, W(@"geem2|(?<![a-z])gee(?![a-z])")), (Lf, W(@"lfm2|lfengine|翎风|凌风|(?<![a-z])lf引擎")), (V8, W(@"v8m2|(?<![a-z])v8引擎")),
        (Et, W(@"etm2|(?<![a-z])et引擎|(?<![a-z])et(?:登录器|登陆器|配置器|高清)")), (Pc996, W(@"996(?:m2|引擎|pc|box|盒子|传奇)")), (Hero, W(@"herom2|(?<![a-z])hero引擎")), (Blue, W(@"bluem2|(?<![a-z])blue引擎|legm2|(?<![a-z])leg引擎")),
    ];
    private static Regex W(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public EngineGuess(Inventory all)
    {
        var folders = all.Folders;
        bool Folder(string pattern) => folders.Any(f => Regex.IsMatch(f, pattern, RegexOptions.IgnoreCase));
        string? File(string pattern) => all.Files.FirstOrDefault(f => Regex.IsMatch(f.Path, pattern, RegexOptions.IgnoreCase))?.Path;

        // ---- 说明书和教程里写明的 ----
        if (File(@"(^|/)GameOfMir(登录器生成器|登陆器生成器|引擎控制器)[^/]*\.exe$") is { } gom) Add("GOM", 5, $"有 {Last(gom)}", Manual);
        if (Folder(@"(^|/)登录器参数/[^/]+/[^/]+/游戏界面UI$")) Add(NewGom, 5, @"有“登录器参数\账号\登录器名\游戏界面UI”这样一层层的文件夹", Manual);
        else if (Folder(@"(^|/)游戏界面UI$")) Add(NewGom, 3, "有“游戏界面UI”文件夹", Manual);
        if (File(@"(^|/)UI_[0-3]/(UI|ConfigUI|StateUI)\.db$") is not null) Add(OldGom, 5, @"有 UI_0\UI.db、ConfigUI.db、StateUI.db 这种老配置器（20151108）的界面文件", Guide);
        if (File(@"(^|/)GEEM2\.DB$") is not null) Add(Gee, 5, "数据库叫 GEEM2.DB", Guide);
        if (File(@"(^|/)ApexM2\.DB$") is not null) Add(Lf, 5, "数据库叫 ApexM2.DB", Guide);
        if (File(@"(^|/)GuiEdit\.dll$") is not null) Add(Lf, 2, "配置器里有 GuiEdit.dll", Guide);
        if (File(@"(^|/)MakeGameLogin\.exe$") is not null) Family(2, "配置器叫 MakeGameLogin.exe");
        if (File(@"(^|/)GUI_Config\.ini$") is not null) Family(2, "配置器里有 GUI_Config.ini");
        if (File(@"(^|/)(mir|StateWin|MirConfigDlg)\.ui$") is not null) Family(2, "界面文件是 mir.ui、StateWin.ui 这一种");
        if (File(@"(^|/)Envir/Data/cfg_(item|equip|monster|magic|npclist|mongen)\.xlsx?$") is not null) Add(Pc996, 5, @"数据表是 Envir\Data\cfg_*.xls", Guide);
        if (File(@"(^|/)(GUILayout|GUIExport)/.*\.lua$") is not null || Folder(@"(^|/)dev/(scripts|GUILayout|GUIExport)($|/)")) Add(Pc996, 3, @"界面是 dev 文件夹里的 Lua 文件", Guide);
        if (File(@"\.jpk$") is not null) Add(Pc996, 2, "补丁里有 .jpk", Guessed);

        // ---- 名字里写着的 ----
        foreach (var (engine, word) in Words)
        {
            var names = all.Files.Where(f => f.Ext is ".exe" or ".dll" or ".chm" or ".ini" or ".db" && word.IsMatch(f.Name) && !Regex.IsMatch(f.Name, @"^(GameOfMir(登录器|登陆器|引擎)|GEEM2\.DB)", RegexOptions.IgnoreCase)).Select(f => f.Name)
                .Concat(folders.Select(Last).Append(Last(all.Root.Replace('\\', '/'))).Where(n => word.IsMatch(n))).Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList();
            // “GOM素材”“GOM转凌风教程”这种，说的不是这个版本用什么引擎
            if (names.Count > 0) Add(engine, names.All(n => Regex.IsMatch(n, "素材|教程|转|对照|工具箱")) ? 1 : 3, $"名字里写着：{string.Join("、", names)}", Guessed);
        }
        if (all.Real)
        {
            var programs = all.Files.Where(f => f.Ext == ".exe" && Regex.IsMatch(f.Name, @"M2|登录器|登陆器|配置器|生成器|GameLogin|DBServer|GameCenter|控制器", RegexOptions.IgnoreCase)).Take(40);
            bool counted64 = false;
            var said = new HashSet<string>();
            foreach (var program in programs)
            {
                if (ProgramInfo.Read(program.Full!) is not { } info) continue;
                foreach (var (engine, word) in Words)
                    if (word.Match(info.Text) is { Success: true } hit && said.Add(engine)) Add(engine, 4, $"{program.Name} 的属性里写着 {hit.Value}", Property);
                if (!counted64 && info.Is64 && program.Name.StartsWith("M2Server", StringComparison.OrdinalIgnoreCase)) { counted64 = true; Add(NewGom, 1, $"{program.Name} 是 64 位的，老 GOM 没有 64 位", Guessed); }
            }
        }
        Decide();

        void Add(string engine, int points, string what, string from) => Clues.Add(new(engine, points, what, from));
        void Family(int points, string what) => Clues.Add(new("GEE 这一系（GEE、凌风、V8）", points, what, Guide));
        static string Last(string path) => path[(path.LastIndexOf('/') + 1)..];
    }

    private void Decide()
    {
        int Sum(string engine) => Clues.Where(c => c.Engine == engine).Sum(c => c.Points);
        int family = Clues.Where(c => c.Engine.StartsWith("GEE 这一系")).Sum(c => c.Points), gom = Sum("GOM");
        foreach (string engine in new[] { OldGom, NewGom, Gee, Lf, V8, Et, Pc996, Hero, Blue })
        {
            int own = Sum(engine);
            // 沾边的只给已经有自己线索的加分；64 位这种一分的，自己站不住
            if (own > 0 && GeeFamily.Contains(engine)) own += family;
            if (own > 1 && engine is OldGom or NewGom) own += gom;
            if (own > 1 || own > 0 && engine is not (OldGom or NewGom)) Points[engine] = own;
        }
        // 只知道是哪一家
        bool sixty = Sum(NewGom) == 1;
        if (gom > 0 && !Points.ContainsKey(OldGom) && !Points.ContainsKey(NewGom)) Points["GOM"] = gom + (sixty ? 1 : 0);
        if (family > 0 && !GeeFamily.Any(Points.ContainsKey)) Points["GEE 系"] = family;

        var order = Points.OrderByDescending(p => p.Value).ToList();
        int best = order.Count > 0 ? order[0].Value : 0, second = order.Count > 1 ? order[1].Value : 0;
        string first = order.Count > 0 ? order[0].Key : "";
        if (best >= 2 && best - second >= 2 && first is ("GOM" or "GEE 系"))
            (Name, Sure, Title) = first == "GEE 系" ? (first, Sureness.Family, "是 GEE 这一系的（GEE、凌风、V8 都像），具体哪个认不准")
                : best < 3 ? ("", Sureness.Unknown, "认不准是哪个引擎")
                : sixty ? (NewGom, Sureness.Likely, "像新 GOM，把握不大") : (first, Sureness.Family, "是 GOM，新老分不清");
        else if (best >= 5 && best - second >= 3) (Name, Sure, Title) = (first, Sureness.Sure, "是" + Gap(first) + first);
        else if (best >= 3 && best - second >= 2) (Name, Sure, Title) = (first, Sureness.Likely, $"像{Gap(first)}{first}，把握不大");
        else if (order.Count > 1 && best >= 3) (Sure, Title) = (Sureness.Unknown, $"认不准：{first} 和 {order[1].Key} 的痕迹都有");
        else (Sure, Title) = (Sureness.Unknown, "认不准是哪个引擎");

        static string Gap(string name) => char.IsAscii(name[0]) ? " " : "";
    }
}
