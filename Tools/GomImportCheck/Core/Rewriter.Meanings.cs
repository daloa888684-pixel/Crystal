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
    private string? Extra(string place, int number, string? boxType)
    {
        // ET 说明书的项链表：1 是 MAC2。物品框只有明确核对为项链以后才采用。
        if (_etItemAttributes && number == 1 && (place == "项链" || place == "-1" && boxType == "项链"))
            return "魔御";
        if (place == "-1" && boxType != null)
        {
            // 首饰这四种判断只能确定共同的 2–4 号属性，不能据此推断身上左右位置。
            if (boxType is "项链" or "手镯" or "戒指" or "首饰") return AccessoryExtra(number);
            place = boxType;
        }
        return Array.IndexOf(Places, place) switch
        {
            1 => number switch { 0 => "攻击", 1 => "魔法", 2 => "道术", 3 => "幸运", 5 => "准确", 6 => "攻击速度", 7 => "强度", _ => null },
            0 or 4 => number switch { 0 => "防御", 1 => "魔御", 2 => "攻击", 3 => "魔法", 4 => "道术", _ => null },
            3 or 5 or 6 or 7 or 8 => AccessoryExtra(number),
            _ => null,
        };
    }

    private static string? AccessoryExtra(int number) =>
        number switch { 2 => "攻击", 3 => "魔法", 4 => "道术", _ => null };

    // 带尖括号的是变量的值。GET 写回时只能用变量名，穿戴时则保留运行时取值。
    private static string? NumericOperand(string token)
    {
        var match = Regex.Match(token, @"^<\$STR\(([^<>()\s]+)\)>$", RegexOptions.IgnoreCase);
        return match.Success && Server.MirEnvir.ScriptVars.TryParseVar(match.Groups[1].Value, out var variable)
            && !variable.IsString ? match.Groups[1].Value : null;
    }

    private static string UnquoteNumber(string value) =>
        value.Length >= 3 && value[0] == '"' && value[^1] == '"' && Number(value[1..^1], out _) ? value[1..^1] : value;

    private static bool StatValue(string value, bool allowRange)
    {
        if (Number(value, out _) || NumericOperand(value) != null) return true;
        if (value.ToUpperInvariant() is "<$LEVEL>" or "<$REBIRTH>" or "<$GAMEGOLD>" or "<$CREDIT>") return true;
        if (Server.MirEnvir.ScriptVars.TryParseVar(value, out var variable)) return !variable.IsString;
        if (!allowRange) return false;
        var range = Regex.Match(value, @"^(?:(?:RANDOM|随机)\((-?\d+)[,，](-?\d+)\)|(-?\d+)~(-?\d+))$", RegexOptions.IgnoreCase);
        int first = range.Groups[1].Success ? 1 : 3;
        return range.Success && Number(range.Groups[first].Value, out _) && Number(range.Groups[first + 1].Value, out _);
    }

    private Plan? ExtraValue(string[] p, string line, string command, string? boxType)
    {
        bool read = command == "GETITEMADDVALUE";
        if (read)
        {
            if (p.Length != 3 && !(p.Length == 4 && Server.MirEnvir.ScriptVars.TryParseScope(p[2], out _)))
                return No("读取附加属性要写位置、属性和一个接收变量");
            if (p[2].StartsWith("<$"))
            {
                if (NumericOperand(p[2]) is not { } target) return No("接收附加属性要写能确认的数字变量");
                p[2] = target;
            }
        }
        else if (p.Length != 4) return No("附加属性只写位置、属性、符号和一个数值");
        p[0] = UnquoteNumber(p[0]);
        p[1] = UnquoteNumber(p[1]);
        if (Place(p[0]) is not { } place || p[0].Contains('%') || p[0].Contains('"'))
            return No($"装备位置“{p[0]}”不能换成确定的部位名");
        if (place == "盔甲") place = "衣服";
        if (Number(p[1], out int number))
        {
            if (Extra(place, number, boxType) is not { } name) return No($"位置 {p[0]} 的第 {number} 号属性，对不上引擎的哪一种，照抄会改到别的属性");
            if (!read && !StatValue(p[3], command == "CHANGEITEMADDVALUE"))
                return No($"附加属性数值“{p[3]}”无法确认是有效整数或数字变量");
            p[1] = name;
        }
        else if (p[1].Contains("<$") || p[1].Contains('%')) return No("属性号是变量，不知道代表哪种属性");
        p[0] = place;
        string note = place == "-1" && boxType != null ? $"按已确认的框内{boxType}换算附加属性" : "按装备部位换算附加属性";
        return new([Join(line, p)], read ? note + "，读取结果写回原变量" : note);
    }

    private Plan? Wear(string[] p, string line)
    {
        if (p.Length != 2) return null;
        p[1] = UnquoteNumber(p[1]);
        if (Number(p[1], out int slot))
        {
            if (slot < 0) return No("穿戴位置不能是物品框或负数");
            // 底板 ExtraEquip.ini 默认启用斗笠、盾牌，军鼓没有默认格。原样保留按实例号取物的写法。
            if (slot is 13 or 16)
            {
                p[1] = slot == 13 ? "斗笠" : "盾牌";
                return new([Join(line, p)], $"扩展位按名字穿戴，请确认 ExtraEquip.ini 启用了“{p[1]}”", true);
            }
        }
        else if (NumericOperand(p[1]) != null)
        {
            // TAKEON 运行时按 GOM 的编号找位置，但它只按物品名查找，不能拿实例编号替换。
            if (!Regex.IsMatch(p[0], @"^[\p{L}_][\p{L}\d_()（）·-]*$")) return No("位置是变量时，穿戴物品要写确定的名字");
            return new([$"TAKEON {p[0]} {p[1]}"], "按物品名穿戴，运行时按 GOM 编号查部位");
        }
        else if (p[1].Contains('%') || p[1].Contains('"') || Regex.IsMatch(p[1], @"^[+-]?\d"))
            return No("穿戴位置不是有效的装备编号或数字变量");
        return Placed(1, false)(p, line);
    }

    private string? StateItem(string[] p, bool check)
    {
        if (p.Length < 2 || !Number(p[1], out int item) || item is 0 or 1 or 2) return null;
        if (_etItemAttributes && check && item == 5 && p.Length == 2 &&
            Number(p[0], out int position) && (uint)position < (uint)Places.Length)
        {
            p[1] = "KEEPONDEATH";
            return null;
        }
        return $"第 {item} 项的这种写法不能确认，照抄没有效果";
    }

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
        rules["MOV"] = (p, _) =>
        {
            if (!_etItemAttributes || _robot || p is not [var destination, var value]) return null;
            var target = Regex.Match(destination, @"^(S\$[\p{L}\p{N}_]{1,64})<\$STR\((N\$[\p{L}\p{N}_]{1,64})\)>$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            var source = Regex.Match(value, @"^<\$STR\((S\$[\p{L}\p{N}_]{1,64})\)>$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return target.Success && source.Success ? new([
                $"ETSETINDEXEDTEXT {target.Groups[1].Value} {target.Groups[2].Value} {source.Groups[1].Value}"
            ], "按数字后缀写入同一角色的命名文字变量") : null;
        };
        foreach (string name in PlacedActs) rules[name] = Placed(0, false, name switch { "SETITEMSTATE" => p => StateItem(p, false), "CHANGECUSTOMITEMVALUE" or "CHANGECUSTOMITEMABIL" => CustomLine, _ => null });
        var custom = rules["CHANGECUSTOMITEMABIL"];
        rules["CHANGECUSTOMITEMABIL"] = (p, line) => p is [_, _, "2", ..] ? new([$"; {line}（引擎按行号排，不能另外指定位置）"], "自定义属性的显示位置改不了，引擎按行号排", true) : custom(p, line);
        rules["TAKEONITEM"] = Wear;
        rules["SETSHOWITEMMSG"] = (p, _) => _etItemAttributes && p is ["0"]
            ? new(["; SETSHOWITEMMSG 0（缺少指定穿戴物时默认不弹窗）"], "原命令关闭缺装备弹窗，保留服务端脚本诊断")
            : null;
        rules["SETSTORAGEOPEN"] = (p, _) => _etItemAttributes && IsEtPermanentStorageOpen(p, "2")
            ? new(["SETSTORAGEOPEN 2 1"], "按手册确认第 5 项是第二页，第 9 项是开启，沿用账户仓库页")
            : null;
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

    internal static bool IsEtPermanentStorageOpen(string[] parts, string page) =>
        parts is ["20130801", "20130802", "20130803", "20130804", var number,
            "20130806", "20130807", "20130808", "1", "20130810"] && number == page;

    private void CheckMeanings(Dictionary<string, Func<string[], string, Plan?>> rules)
    {
        foreach (string name in PlacedChecks) rules[name] = Placed(0, true, name == "CHECKITEMSTATE" ? p => StateItem(p, true) : null);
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
