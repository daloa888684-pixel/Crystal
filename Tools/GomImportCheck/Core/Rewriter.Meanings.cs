using System.Text.RegularExpressions;

namespace GomImportCheck;

/// <summary>
/// 引擎认得、照抄也不报错，但意思和 GOM 不一样的命令。拿得准的换写法；拿不准的不搬，带着它的那一页按老规矩停用。
/// GOM 那边的意思以它的说明书为准。
/// </summary>
public sealed partial class Rewriter
{
    /// <summary>GOM 的身上位置号 → 引擎的部位名。写数字引擎会当成自己的编号：0 是武器、1 是衣服，和 GOM 正好相反。</summary>
    private static readonly string[] Places = ["衣服", "武器", "照明物", "项链", "头盔", "右手镯", "左手镯", "右戒指", "左戒指", "护身符", "腰带", "鞋子", "宝石"];

    /// <summary>用引擎自己编号的命令。CHECKUSEITEM、CHECKITEMDURA 这些已经按 GOM 的编号认，不用管。</summary>
    private static readonly string[] PlacedActs = ["TAKEEX", "SETITEMBIND", "SETITEMFLAG", "CHANGEITEMNAME", "CHANGEITEMNAMECOLOR", "GETITEMCREATEINFO", "CHANGEMAKEITEMINFO", "CHANGEITEMSHAPE", "GETUSERITEMNAME", "SETITEMSTATE",
        "CHANGECUSTOMITEMVALUE", "CHANGECUSTOMITEMABIL", "CHANGECUSTOMITEMTEXT", "CHANGECUSTOMITEMTEXTCOLOR", "SETSHOWITEMWINDOWEFFECTINDEX"];
    private static readonly string[] PlacedChecks = ["CHECKITEMBIND", "CHECKITEMFLAG", "CHECKITEMNAMECOLOR", "CHECKITEMSTATE"];

    /// <summary>上线次数。GOM 的“新人”是第一次进游戏还没下线的人，引擎的是账号里只有一个角色，差得远，自己数。</summary>
    public const string LoginCount = "U9997";
    public bool CountsLogins { get; private set; }

    /// <summary>引擎最多转几次。开服时放进这个变量，满了就不收钱。</summary>
    public const string RebirthLimit = "G9990";
    public const string RebirthRoom = "CHECKCALC <$REBIRTH> < <$STR(" + RebirthLimit + ")>";
    public const int DefaultRebirths = 10;
    public bool CapsRebirth { get; set; }

    private static string Join(string line, string[] p) => Regex.Match(line, @"^\S+").Value + " " + string.Join(' ', p);

    private static string? Place(string text) =>
        text == "-1" || !Number(text, out int n) && !text.StartsWith("<$") ? text
        : Number(text, out n) && n >= 0 && n < Places.Length ? Places[n] : n == 15 ? "坐骑" : null;

    /// <summary>引擎本来就不认的，照原来的说法报“没有这个命令”，不说别的。</summary>
    private bool Accepts(string line, bool check) => _engine.Probe(line, check).Verdict == Verdict.Ok;

    private Func<string[], string, Plan?> Placed(int at, bool check, Func<string[], string?>? more = null) => (p, line) =>
    {
        if (p.Length <= at || !Accepts(line, check)) return null;
        if (Place(p[at]) is not { } place) return No($"第 {at + 1} 个数是身上的位置，“{p[at]}”换不成引擎的部位名，照抄会弄到别的装备上");
        if (more?.Invoke(p) is { } why) return No(why);
        bool same = place == p[at];
        p[at] = place;
        return new([Join(line, p)], same ? "" : "身上的位置换成部位名，两边的编号不一样");
    };

    /// <summary>GOM 的极品属性号每种装备不一样。武器、衣服、头盔照说明书；项链、手镯、戒指的 0 和 1 要看是哪一种，不猜。</summary>
    private static string? Extra(string place, int number) => Array.IndexOf(Places, place) switch
    {
        1 => number switch { 0 => "攻击", 1 => "魔法", 2 => "道术", 3 => "幸运", 5 => "准确", _ => null },
        0 or 4 => number switch { 0 => "防御", 1 => "魔御", 2 => "攻击", 3 => "魔法", 4 => "道术", _ => null },
        3 or 5 or 6 or 7 or 8 => number switch { 2 => "攻击", 3 => "魔法", 4 => "道术", _ => null },
        _ => null,
    };

    private Func<string[], string, Plan?> ExtraValue(bool check) => (p, line) =>
    {
        if (p.Length < 2 || !Accepts(line, check)) return null;
        if (!Number(p[1], out int number)) return Placed(0, check)(p, line);
        if (Place(p[0]) is not { } place || Extra(place, number) is not { } name) return No($"位置 {p[0]} 的第 {number} 号属性，对不上引擎的哪一种，照抄会改到别的属性");
        (p[0], p[1]) = (place, name);
        return new([Join(line, p)], "位置和属性换成名字，两边的编号不一样");
    };

    private static string? StateItem(string[] p) => p.Length > 1 && Number(p[1], out int item) && item is not (0 or 1 or 2)
        ? $"第 {item} 项（禁止修、卖、爆这些）引擎没有，照抄不报错，也不起作用" : null;

    /// <summary>自定义属性 GOM 有 20 行，引擎只有 10 行。</summary>
    private static string? CustomLine(string[] p) => p.Length > 1 && !(Number(p[1], out int row) && row is >= 0 and < CustomItemTooltip.MaxLines)
        ? $"第 {p[1]} 行自定义属性，引擎没有（只有 0 到 {CustomItemTooltip.MaxLines - 1}），照抄不报错，也加不上" : null;

    private static string? Poison(string text) => text switch { "0" => "绿毒", "1" => "红毒", "5" => "麻痹", "12" => "冰冻", _ => Number(text, out _) || text.StartsWith("<$") ? null : text };
    private static string? Attack(string text) => text switch { "0" => "全体", "1" => "和平", _ => Number(text, out _) || text.StartsWith("<$") ? null : text };

    /// <summary>第一个参数两边编号不一样，换成名字；换不了就不搬。</summary>
    private Func<string[], string, Plan?> Named(Func<string, string?> map, string what, bool check) => (p, line) =>
    {
        if (p.Length < 1 || !Accepts(line, check)) return null;
        if (map(p[0]) is not { } name) return No($"{what}“{p[0]}”在引擎里没有对得上的，照抄会变成另外一种");
        if (name == p[0]) return null;
        p[0] = name;
        return new([Join(line, p)], $"{what}换成名字，两边的编号不一样");
    };

    private void ActMeanings(Dictionary<string, Func<string[], string, Plan?>> rules)
    {
        // GOM 是“再转几次”，引擎是“变成第几转”。照抄的话，3 转的人会变回 1 转
        rules["RENEWLEVEL"] = (p, line) =>
        {
            if (p.Length is 0 or > 3 || !p.All(IsValue) || !Accepts($"RENEWLEVEL {p[0]} 0 0", false)) return null;
            bool points = p.Length > 2 && p[2] != "0";
            return new(["MOV U9999 <$REBIRTH>", $"INC U9999 {p[0]}", $"RENEWLEVEL <$STR(U9999)> {(p.Length > 1 ? p[1] : "0")} 0"],
                "GOM 是再转几次，引擎是直接变成第几转，先加好再设（用了变量 U9999）。引擎默认最多 10 转，转生前按 G9990 核对上限；要更多就改 Configs\\RebirthTitle.ini 的 MaxRebirth，再把 00Default.txt 里 [@Startup] 的 G9990 改成一样" + (points ? "。GOM 送的属性点引擎没有，要另外补" : ""), points);
        };
        foreach (string name in PlacedActs) rules[name] = Placed(0, false, name switch { "SETITEMSTATE" => StateItem, "CHANGECUSTOMITEMVALUE" or "CHANGECUSTOMITEMABIL" => CustomLine, _ => null });
        var custom = rules["CHANGECUSTOMITEMABIL"];
        rules["CHANGECUSTOMITEMABIL"] = (p, line) => p is [_, _, "2", ..] ? new([$"; {line}（引擎按行号排，不能另外指定位置）"], "自定义属性的显示位置改不了，引擎按行号排", true) : custom(p, line);
        rules["TAKEONITEM"] = Placed(1, false);
        rules["CHANGEITEMADDVALUE"] = rules["GETITEMADDVALUE"] = ExtraValue(false);
        var place = rules["GETUSERITEMNAME"];
        rules["GETUSERITEMNAME"] = (p, line) =>
        {
            // GOM 第二个数只写号，指的是 S 变量
            if (p.Length > 1 && Number(p[1], out _) && MapVariable("S", p[1]) is { } text) line = Join(line, [p[0], p[1] = text]);
            return place(p, line);
        };
        rules["MAKEPOSION"] = rules["GETSTATEVALUE"] = Named(Poison, "中毒的种类", false);
        rules["DETOXIFCATION"] = (p, line) => p switch
        {
            [_, "1"] => new(["DETOXIFCATION 红毒"], "只清红毒"),
            [_, "2"] => new(["DETOXIFCATION 绿毒"], "只清绿毒"),
            [var kind, ..] when Number(kind, out _) && (p.Length == 1 || p[1] == "0") => new(["DETOXIFCATION"], "引擎不分毒是谁放的，一起清掉", true),
            [var kind, ..] when Number(kind, out _) => No("引擎没有紫毒"),
            _ => null,
        };
        rules["SETHUMATTACKMODE"] = (p, line) =>
        {
            if (p.Length is not (1 or 2) || !Number(p[0], out _) && !p[0].StartsWith("<$")) return null;
            if (Attack(p[0]) is not { } mode) return No($"攻击模式“{p[0]}”在引擎里没有对得上的，照抄会变成另外一种");
            return new(["SETHUMATTACKMODE " + mode], "攻击模式换成名字，两边的编号不一样" + (p.Length > 1 ? "。引擎只管换过去，不管锁多久，玩家自己能换回来" : ""), p.Length > 1);
        };
        rules["CHANGEMODE"] = Named(text => text switch { "1" => "GAMEMASTER", "2" => "INVINCIBLE", "3" => "HIDDEN", _ => Number(text, out _) || text.StartsWith("<$") ? null : text }, "模式", false);
        rules["CHANGENAMECOLOR"] = (p, line) => p.Length < 1 || !Number(p[0], out _) || NpcLayout.ParseColour(p[0]) is not { } colour ? null
            : new([$"CHANGENAMECOLOR #{colour.R:X2}{colour.G:X2}{colour.B:X2}"], "色号换成引擎的颜色写法");
        rules["PLAYSOUND"] = (p, line) => p.Length < 1 || Number(p[0], out _) || p[0].StartsWith("<$") ? null : No("引擎的 PLAYSOUND 只认声音编号，写文件名没有声音");
        rules["ADDTOCASTLEWARLIST"] = (p, line) => p is ["*"] ? new(["ADDATTACKSABUKALL"], "所有行会一起报名用 ADDATTACKSABUKALL") : null;
        rules["MAPMOVE"] = (p, line) => p.Length < 4 || !Accepts(line, false) ? null : new([line], "引擎不看第四个数（范围），所有人都落在同一格", true);
    }

    private void CheckMeanings(Dictionary<string, Func<string[], string, Plan?>> rules)
    {
        foreach (string name in PlacedChecks) rules[name] = Placed(0, true, name == "CHECKITEMSTATE" ? StateItem : null);
        rules["CHECKITEMADDVALUE"] = ExtraValue(true);
        rules["CHECKSTATEVALUE"] = Named(Poison, "中毒的种类", true);
        rules["CHECKATTACKMODE"] = Named(Attack, "攻击模式", true);
        rules["CHECKPOSEGENDER"] = Named(text => text.ToUpperInvariant() switch { "MAN" => "男", "WOMAN" => "女", _ => text }, "性别", true);
        rules["CHECKMOD"] = (p, line) => p is [var number, var by, "=", var left] ? new([$"CHECKMOD {number} {by} {left}"], "引擎不写等号，写了永远不成立") : null;
        rules["DAYOFMONTH"] = rules["MONTHOFYEAR"] = (p, line) => p.Length > 0 && IsOperator(p[0]) ? No("要写从几到几，带比较符的引擎不报错，但永远不成立") : null;
        rules["CHECKTIMER"] = (p, line) => No("引擎的 CHECKTIMER 是另一回事，没开始计时也算成立，不能拿来当冷却");
        rules["ISNEWHUMAN"] = (p, line) =>
        {
            if (_robot) return No("机器人定时脚本里没有玩家");
            CountsLogins = true;
            return new([$"EQUAL {LoginCount} 1"], $"GOM 的新人是第一次进游戏的人，引擎的是账号里只有一个角色。改成自己数上线次数（用了变量 {LoginCount}）");
        };
    }
}
