using System.Globalization;
using System.Text.RegularExpressions;

namespace GomImportCheck;

public enum Outcome { Ok, Auto, No }

/// <param name="Lines">改好以后的写法；不支持时是空的。</param>
/// <param name="Confirm">改了，但意思可能有出入，要人看一眼。</param>
public sealed record Rewrite(Outcome Outcome, string Name, IReadOnlyList<string> Lines, string Note, bool Confirm = false);

/// <summary>
/// 一行 GOM 命令怎么变成雄哥引擎的写法。这里只管“怎么改”；改完能不能用，每一行都再交给引擎判断，引擎不认就不算数。
/// </summary>
public sealed class Rewriter
{
    private readonly Engine _engine;
    private readonly HashSet<string> _maps;
    private readonly Dictionary<string, string> _spells = new();
    private readonly Dictionary<string, string> _purposes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Func<string[], string, Plan?>> _acts, _checks;

    /// <summary>脚本里用到的、要换成引擎变量的 GOM 变量。</summary>
    public SortedDictionary<string, string> Variables { get; } = new(Comparer<string>.Create((a, b) => a[0] != b[0] ? a[0].CompareTo(b[0]) : int.Parse(a[1..]).CompareTo(int.Parse(b[1..]))));

    private sealed record Plan(string[] Lines, string Note = "", bool Confirm = false);

    /// <summary>GOM 变量字母 → 引擎变量字母和起始编号。数字变量放 U，文字放 T，全局放 G，都从大编号开始，不会和脚本里原有的撞上。</summary>
    private static readonly Dictionary<char, (char To, int Start, string Meaning)> AllLetters = new()
    {
        ['P'] = ('U', 2000, "关对话框就清零"), ['D'] = ('U', 3000, "下线就清零"), ['M'] = ('U', 4000, "换地图就清零"),
        ['N'] = ('U', 5000, "下线就清零"), ['J'] = ('U', 6000, "每天零点清零"), ['S'] = ('T', 5000, "下线就清空的文字"), ['I'] = ('G', 5000, "重启就清零的全局数字"),
    };
    private readonly Dictionary<char, (char To, int Start, string Meaning)> _letters = new();
    public static string VariableMeaning(char letter) => AllLetters[letter].Meaning;

    /// <summary>机器人没有玩家，存不了个人变量，一律放全局：数字放 G，文字放 A。</summary>
    private static readonly Dictionary<char, (char To, int Start)> RobotLetters = new()
    {
        ['N'] = ('G', 6000), ['D'] = ('G', 7000), ['M'] = ('G', 8000), ['P'] = ('G', 9000), ['J'] = ('G', 4000), ['U'] = ('G', 3000), ['I'] = ('G', 5000), ['S'] = ('A', 5000), ['T'] = ('A', 3000),
    };
    public Dictionary<string, string> RobotVariables { get; } = [];
    private bool _robot;

    public Rewriter(Engine engine, IEnumerable<string> maps)
    {
        _engine = engine;
        _maps = new(maps, StringComparer.OrdinalIgnoreCase);
        foreach (var (letter, target) in AllLetters)
            if (engine.Probe($"MOV {letter}12 1", false).Verdict != Verdict.Ok || engine.Probe($"INC {letter}1 1", false).Verdict != Verdict.Ok) _letters[letter] = target;
        foreach (string line in Engine.Source("Magics.txt").Split('\n'))
            if (!line.StartsWith('#') && line.Trim('\r', ' ').Split('\t') is [var english, var chinese]) _spells.TryAdd(chinese, english);
        foreach (string line in Engine.Source("GOM命令说明.txt").Split('\n'))
            if (!line.StartsWith('#') && line.Trim('\r', ' ').Split('\t') is [var name, var purpose]) _purposes[name] = purpose;
        _acts = BuildActs();
        _checks = BuildChecks();
    }

    public string Purpose(string name) => _purposes.GetValueOrDefault(name.StartsWith("H.") || name.StartsWith("M.") ? name[2..] : name, "");

    // ---------- 变量 ----------

    private static readonly Regex InText = new(@"<\$(C?)STR\(\s*([A-Za-z])(\d{1,3})\s*\)>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Bare = new(@"^([A-Za-z])(0|[1-9]\d{0,3})$", RegexOptions.Compiled);
    /// <summary>第一个参数是变量名、后面是取值的命令。</summary>
    private static readonly HashSet<string> Arithmetic = new(StringComparer.OrdinalIgnoreCase)
        { "MOV", "INC", "DEC", "MUL", "DIV", "MOVR", "SUM", "MOD", "EQUAL", "LARGE", "SMALL", "CALCPER" };
    /// <summary>参数里直接写变量名来收结果的命令，变量名原样留着。</summary>
    private static readonly Regex Output = new(@"^(GET|READ|TEXT|UNIXTOSTR|EXTRACT|ANSIREPLACE|SETSTRING|PARSE|MOVEX|CLEARVAR|FIND|SORT|CSV|HTTP|DECODE|DAYSBETWEEN|FORMAT|VAR$|CALCVAR|LOADVAR|SAVEVAR|CHECKVAR|FORMULA|QUERY)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Message = new(@"MSG|MESSAGE|^GMEXECUTE|^OPENWEBSITE|^OPENURL", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex MapFirst = new(@"^(MAP|MAPMOVE|MOVE|MONGEN|MONGENEX|GROUPMAPMOVE|GROUPMOVE|PARAM1|ISONMAP|CHECKMAP|CHECKMONMAP|CHECKHUM|CLEARMAPMON|MONCLEAR|INSTANCEMOVE|GUILDMAPMOVE|MOVEMAPPLAY|THROWITEM)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private string? MapVariable(string letter, string number)
    {
        char from = char.ToUpperInvariant(letter[0]);
        int index = int.Parse(number, CultureInfo.InvariantCulture);
        if (_robot && index <= 999 && RobotLetters.TryGetValue(from, out var global))
            return RobotVariables[from.ToString() + index] = global.To.ToString() + (global.Start + index);
        if (!_letters.TryGetValue(from, out var target) || index > 999) return null;
        string mapped = target.To.ToString() + (target.Start + index);
        Variables[from.ToString() + index] = mapped;
        return mapped;
    }

    /// <summary>对话和命令里的 &lt;$STR(N1)&gt;，还有意思不一样的 &lt;$GAMEGOLD&gt;。</summary>
    public string Tokens(string text, bool robot = false)
    {
        _robot = robot;
        text = InText.Replace(text, m => MapVariable(m.Groups[2].Value, m.Groups[3].Value) is { } mapped ? $"<${m.Groups[1].Value}STR({mapped})>" : m.Value);
        // GOM 里 GAMEGOLD 是元宝，引擎里是金币
        return Regex.Replace(text, @"<\$(C\.)?(GAMEGOLD|GOLDCOUNT)>", m => $"<${m.Groups[1].Value}{(m.Groups[2].Value.Equals("GAMEGOLD", StringComparison.OrdinalIgnoreCase) ? "CREDIT" : "GAMEGOLD")}>", RegexOptions.IgnoreCase);
    }

    /// <summary>
    /// 这个位置要写变量名（用来收结果），还是写数值就行？把它换成普通数字试一下：
    /// 引擎不收，说明这里只能写变量名。
    /// </summary>
    private bool WantsVariable(string line, Match slot, string mapped, bool check) =>
        _engine.Probe(line[..slot.Index] + mapped + line[(slot.Index + slot.Length)..], check).Verdict == Verdict.Ok &&
        _engine.Probe(line[..slot.Index] + "1" + line[(slot.Index + slot.Length)..], check).Verdict != Verdict.Ok;

    private string MapVariables(string line, bool keepBare, bool check)
    {
        line = Tokens(line, _robot);
        string name = Regex.Match(line, @"^\S+").Value;
        if (Message.IsMatch(name)) return line;
        bool arithmetic = Arithmetic.Contains(name), output = Output.IsMatch(name), mapFirst = MapFirst.IsMatch(name);
        int position = -1;
        return Regex.Replace(line, @"\S+", m =>
        {
            position++;
            var bare = Bare.Match(m.Value);
            if (position == 0 || !bare.Success || position == 1 && mapFirst) return m.Value;
            if (!arithmetic && !output && _maps.Contains(m.Value)) return m.Value;
            string letter = bare.Groups[1].Value.ToUpperInvariant();
            if (MapVariable(letter, bare.Groups[2].Value) is not { } mapped)
            {
                if (letter[0] is not ('U' or 'T' or 'G' or 'A')) return m.Value;
                mapped = m.Value.ToUpperInvariant();
            }
            return output || keepBare || arithmetic && position == 1 || !arithmetic && WantsVariable(line, m, mapped, check) ? mapped : $"<$STR({mapped})>";
        });
    }

    // ---------- 一行命令 ----------

    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

    /// <param name="any">在 #OR 段里：条件不能拆成两行。</param>
    public Rewrite Line(string original, bool check, bool robot = false, bool any = false)
    {
        _robot = robot;
        string line = TextFile.StripComment(original);
        string first = Regex.Match(line, @"^\S+").Value;
        string prefix = "";
        if (check && first.Equals("NOT", StringComparison.OrdinalIgnoreCase)) { prefix = "NOT "; line = line[3..].Trim(); }
        else if (check && first.StartsWith('!')) { prefix = "NOT "; line = line[1..].Trim(); }
        string name = Regex.Match(line, @"^\S+").Value.ToUpperInvariant();
        if (name.Length == 0) return new(Outcome.No, "（空条件）", [], "只写了 NOT，没有写条件");

        Rewrite? best = null;
        foreach (bool keepBare in new[] { false, true })
        {
            string mapped = MapVariables(line, keepBare, check);
            if (keepBare && best != null && mapped == MapVariables(line, false, check)) break;
            string[] parts = Spaces.Split(mapped)[1..];
            Plan? plan = (check ? _checks : _acts).GetValueOrDefault(name)?.Invoke(parts, mapped);
            string[] lines = plan?.Lines ?? [mapped];
            if (check && lines.Length > 1 && (any || prefix.Length > 0))
            {
                best ??= new(Outcome.No, name, [], "要拆成两个条件写，放在 #OR 或 NOT 后面意思会变，要手工改");
                continue;
            }
            lines = lines.Select(l => prefix + l).ToArray();
            var results = lines.Where(l => !l.StartsWith(';')).Select(l => _engine.Probe(l, check)).ToList();
            var bad = results.FirstOrDefault(r => r.Verdict != Verdict.Ok);
            if (results.All(r => r.Verdict == Verdict.Ok))
            {
                if (robot && results.Any(r => !r.WithoutPlayer))
                    return new(Outcome.No, name + "（定时脚本里）", [], "机器人定时脚本里没有玩家，引擎的定时脚本不能用这个命令");
                bool same = lines.Length == 1 && Spaces.Replace(lines[0], " ").Equals(Spaces.Replace(TextFile.StripComment(original), " "), StringComparison.OrdinalIgnoreCase);
                if (same) return new(Outcome.Ok, name, lines, plan?.Note ?? "", plan?.Confirm ?? false);
                string note = plan?.Note is { Length: > 0 } text ? text : "变量换成引擎的写法";
                return new(Outcome.Auto, name, lines, note, plan?.Confirm ?? false);
            }
            best ??= new(Outcome.No, name, [], bad.Verdict switch
            {
                Verdict.Unknown => name.StartsWith("H.") ? "英雄命令，引擎没有" : "引擎没有这个命令",
                Verdict.Complained => "引擎有这个命令，但不收这种写法：" + bad.Message,
                _ => "引擎有这个命令，但不收这种写法",
            });
        }
        return best!;
    }

    // ---------- 改写规则 ----------

    private static bool Number(string text, out int value) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    private static bool IsValue(string text) => Number(text, out _) || text.StartsWith("<$");
    private static bool IsOperator(string text) => text is "=" or ">" or "<" or ">=" or "<=" or "?" or "<>";
    private static string Rest(string line, int skip) => Regex.Replace(line, @"^\s*(\S+\s*){" + skip + "}", "");

    private static string? Job(string text) => text.ToUpperInvariant() switch
    {
        "WARR" or "WARRIOR" or "0" or "战士" => "Warrior",
        "WIZARD" or "WIZ" or "1" or "法师" => "Wizard",
        "TAOS" or "TAOIST" or "TAO" or "2" or "道士" => "Taoist",
        _ => null,
    };

    /// <summary>提示文字：去掉颜色标记，换掉 GOM 的 %s，引号换成中文引号（引擎用英文引号框住整句）。</summary>
    private static string PlainMessage(string text)
    {
        text = Regex.Replace(text, @"\{([^{}|/]+)[|/][^{}]*\}", "$1");
        text = text.Replace("%s", "<$USERNAME>").Replace("%d", "<$NPCNAME>");
        text = Regex.Replace(text, "%ServerName", "<$SERVERNAME>", RegexOptions.IgnoreCase);
        bool open = false;
        return Regex.Replace(text, "\"", _ => (open = !open) ? "“" : "”").Trim();
    }

    private string? Spell(string name) => _spells.GetValueOrDefault(name) ?? (_spells.ContainsValue(name) ? name : null);

    private Dictionary<string, Func<string[], string, Plan?>> BuildActs()
    {
        var rules = new Dictionary<string, Func<string[], string, Plan?>>(StringComparer.OrdinalIgnoreCase);
        void Rename(string from, string to, string note, bool confirm = false) =>
            rules[from] = (p, line) => new([to + line[from.Length..]], note, confirm);

        rules["SENDMSG"] = (p, line) =>
        {
            if (p.Length < 2 || !Number(p[0], out int type)) return null;
            string text = Rest(line, 2);
            var colours = Regex.Match(text, @"^\d{1,3}\s+\d{1,3}\s+(?=\S)");
            if (colours.Success) text = text[colours.Length..];
            text = PlainMessage(text);
            if (text.Length == 0) return null;
            string note = colours.Success ? "自定的文字颜色没有了，用引擎默认的颜色" : "";
            return type switch
            {
                0 or 1 or 2 or 3 => new([$"GLOBALMESSAGE \"{text}\" {(type == 0 ? "Announcement" : "System")}"], note.Length > 0 ? note : "改成全服公告"),
                4 => new([$"LOCALMESSAGE \"{text}\" Hint"], "原来是 NPC 头顶说话，改成给自己的提示", true),
                5 => new([$"LOCALMESSAGE \"{text}\" System"], note.Length > 0 ? note : "改成给自己的提示"),
                6 or 7 => new([$"LOCALMESSAGE \"{text}\" Hint"], note.Length > 0 ? note : "改成给自己的提示"),
                8 => new([$"GLOBALMESSAGE \"{text}\" Announcement"], "原来是跨服公告，改成本服公告", true),
                _ => null,
            };
        };
        rules["GIVE"] = (p, line) => p.Length >= 2 && p[0] == "金币" ? new([$"GIVEGOLD {p[1]}"], "给金币要用 GIVEGOLD") :
            p.Length >= 2 && p[0] == "经验" ? new([$"GIVEEXP {p[1]}"], "给经验要用 GIVEEXP") : null;
        rules["TAKE"] = (p, line) => p.Length >= 2 && p[0] == "金币" ? new([$"TAKEGOLD {p[1]}"], "收金币要用 TAKEGOLD") : null;
        rules["GAMEGOLD"] = (p, line) => p is not [var op, var value, ..] || !IsValue(value) ? null : op switch
        {
            "+" => new([$"GIVECREDIT {value}"], "元宝在引擎里叫 CREDIT"),
            "-" => new([$"TAKECREDIT {value}"], "元宝在引擎里叫 CREDIT"),
            "=" => new(["TAKECREDIT <$CREDIT>", $"GIVECREDIT {value}"], "元宝在引擎里叫 CREDIT，先清零再给"),
            _ => null,
        };
        rules["DELAYGOTO"] = (p, line) =>
        {
            if (p.Length < 2) return null;
            var (time, page) = p[0].StartsWith('@') ? (p[1], p[0]) : (p[0], p[1]);
            if (!Number(time, out int ms)) return new([$"DELAYGOTO {time} {page}"], "GOM 的时间是毫秒，引擎是秒，变量里的数要自己除以 1000", true);
            return new([$"DELAYGOTO {Math.Max(1, (ms + 500) / 1000)} {page}"], "GOM 的时间是毫秒，引擎是秒" + (ms % 1000 != 0 ? "，不足一秒的凑整了" : ""));
        };
        rules["TIMERECALL"] = (p, line) => p.Length >= 1 && Number(p[0], out int minutes)
            ? new([$"TIMERECALL {minutes * 60}" + (p.Length > 1 && p[1].StartsWith('@') ? " " + p[1] : "")], "GOM 的时间是分钟，引擎是秒") : null;
        rules["CHANGELEVEL"] = (p, line) => p switch
        {
            ["=", var value, ..] => new([$"CHANGELEVEL {value}"], "引擎直接写等级"),
            [("+" or "-") and var op, var value, ..] => new(["MOV U9999 <$LEVEL>", $"{(op == "+" ? "INC" : "DEC")} U9999 {value}", "CHANGELEVEL <$STR(U9999)>"], "引擎只能直接设等级，先算好再设（用了变量 U9999）"),
            _ => null,
        };
        rules["CHANGEGENDER"] = (p, line) => p.Length > 0 ? new(["CHANGEGENDER"], "引擎只能男女互换，不能指定成男或女", true) : null;
        rules["HUMANHP"] = (p, line) => p switch
        {
            ["+", var value, ..] => new([$"GIVEHP {value}"], "引擎的 HUMANHP 是百分比，加血用 GIVEHP"),
            ["-", var value, ..] when Number(value, out _) => new([$"GIVEHP -{value}"], "引擎的 HUMANHP 是百分比，扣血用 GIVEHP 负数"),
            ["=", _, ..] => new([line], "引擎的 HUMANHP 是百分比，GOM 是点数，看一眼数字对不对", true),
            _ => null,
        };
        rules["HUMANMP"] = (p, line) => p switch
        {
            ["+", var value, ..] => new([$"GIVEMP {value}"], "加魔法用 GIVEMP"),
            ["-", var value, ..] when Number(value, out _) => new([$"GIVEMP -{value}"], "扣魔法用 GIVEMP 负数"),
            _ => null,
        };
        rules["RESET"] = (p, line) =>
        {
            if (p.Length < 1 || !Number(p[0].Trim('[', ']'), out int start)) return null;
            int count = p.Length > 1 && Number(p[1], out int n) ? n : 1;
            return count is < 1 or > 1000 ? null : new(Enumerable.Range(start, count).Select(i => $"SET [{i}] 0").ToArray(), "逐个把标记清成 0");
        };
        rules["ADDSKILL"] = (p, line) => p.Length < 1 || Spell(p[0]) is not { } spell ? null : new([$"GIVESKILL {spell} {(p.Length > 1 ? p[1] : "0")}"], "学技能用 GIVESKILL，技能名换成引擎内部名");
        rules["DELSKILL"] = (p, line) => p.Length < 1 || Spell(p[0]) is not { } spell ? null : new([$"REMOVESKILL {spell}"], "删技能用 REMOVESKILL，技能名换成引擎内部名");
        rules["CHANGEJOB"] = (p, line) => p.Length < 1 || Job(p[0]) is not { } job ? null : new([$"CHANGECLASS {job}"], "转职业用 CHANGECLASS");
        rules["CHANGEPKPOINT"] = (p, line) => p switch
        {
            ["=", var value, ..] => new([$"SETPKPOINT {value}"], "设 PK 值用 SETPKPOINT"),
            ["+", var value, ..] => new([$"INCREASEPKPOINT {value}"], "加 PK 值用 INCREASEPKPOINT"),
            ["-", var value, ..] => new([$"REDUCEPKPOINT {value}"], "减 PK 值用 REDUCEPKPOINT"),
            _ => null,
        };
        rules["KILLSLAVE"] = (p, line) => new(["CLEARPETS"], "清掉宝宝用 CLEARPETS");
        rules["RECALLMOB"] = (p, line) => p.Length < 1 ? null : new([$"GIVEPET {p[0]} 1 {(p.Length > 1 ? p[1] : "0")}"], "召唤宝宝用 GIVEPET，叛变时间没有了", p.Length > 2);
        rules["CLOSE"] = (p, line) => new(["; CLOSE（引擎执行完没有对话就自动关）"], "引擎没有对话内容就自动关，这行不用写");
        foreach (string name in new[] { "SAVEVAR", "LOADVAR" })
            rules[name] = (p, line) => new([$"; {line}（引擎自动存，不用写）"], "引擎的变量改了就自动存，这行不用写");
        rules["MOB"] = (p, line) => p.Length >= 1 ? new(["MONGEN " + string.Join(' ', p)], "刷怪用 MONGEN") : null;
        rules["CLEARMON"] = (p, line) => p.Length >= 1 ? new([$"CLEARMAPMON {p[0]}"], "清怪用 CLEARMAPMON", true) : null;
        rules["GMEXECUTE"] = (p, line) => new([line], "GM 命令的名字两边可能不一样，进游戏试一下", true);
        Rename("HAIRSTYLE", "CHANGEHAIR", "换发型用 CHANGEHAIR");
        Rename("OPENWEBSITE", "OPENBROWSER", "打开网页用 OPENBROWSER");
        Rename("OPENURL", "OPENBROWSER", "打开网页用 OPENBROWSER");
        Rename("WEBBROWSER", "OPENBROWSER", "打开网页用 OPENBROWSER");
        Rename("GETRANDOMLINETEXT", "GETRANDOMTEXT", "随机取一行用 GETRANDOMTEXT");
        rules["RESTRENEWLEVEL"] = (p, line) => new(["SETREBIRTH 0"], "清掉转生用 SETREBIRTH 0");
        // GOM 的身上位置编号 → 引擎的部位名
        string[] slots = ["Armour", "Weapon", "Torch", "Necklace", "Helmet", "BraceletR", "BraceletL", "RingR", "RingL", "Amulet", "Belt", "Boots", "Stone"];
        rules["TAKEOFFITEM"] = (p, line) => p.Length >= 1 && Number(p[0], out int slot) && slot >= 0 && slot < slots.Length ? new([$"UNEQUIPITEM {slots[slot]}"], "脱装备用 UNEQUIPITEM，背包满了不会脱") : null;
        return rules;
    }

    private Dictionary<string, Func<string[], string, Plan?>> BuildChecks()
    {
        var rules = new Dictionary<string, Func<string[], string, Plan?>>(StringComparer.OrdinalIgnoreCase);
        void Compare(string from, string to, string note) => rules[from] = (p, line) => p switch
        {
            [var op, var value, ..] when IsOperator(op) => new([$"{to} {op} {value}"], note),
            [var value, ..] when IsValue(value) => new([$"{to} >= {value}"], note),
            _ => null,
        };
        Compare("CHECKLEVELEX", "LEVEL", "查等级用 LEVEL");
        Compare("CHECKLEVEL", "LEVEL", "查等级用 LEVEL");
        Compare("CHECKGAMEGOLD", "CHECKCREDIT", "元宝在引擎里叫 CREDIT");
        Compare("CHECKPKPOINTEX", "CHECKPKPOINT", "查 PK 值用 CHECKPKPOINT");
        Compare("CHECKSLAVECOUNT", "PETCOUNT", "查宝宝数用 PETCOUNT");
        rules["CHECKGOLD"] = (p, line) => p.Length >= 1 && IsValue(p[0]) ? new([$"CHECKGOLD >= {p[0]}"], "引擎要写比较符号") : null;
        rules["CHECKPKPOINT"] = (p, line) => p.Length >= 1 && Number(p[0], out int level)
            ? new([$"CHECKPKPOINT >= {(level < 100 ? level * 100 : level)}"], level < 100 ? "GOM 这里写的是红名等级，1 级等于 100 点" : "引擎要写比较符号", level < 100) : null;
        rules["CHECKJOB"] = (p, line) => p.Length < 1 || Job(p[0]) is not { } job ? null : new([$"CHECKCLASS {job}"], "查职业用 CHECKCLASS");
        rules["JOB"] = rules["CHECKJOB"];
        rules["GENDER"] = (p, line) => p.Length < 1 ? null : p[0].ToUpperInvariant() switch
        {
            "MAN" or "男" or "0" => new(["CHECKGENDER Male"], "查性别用 CHECKGENDER"),
            "WOMAN" or "女" or "1" => new(["CHECKGENDER Female"], "查性别用 CHECKGENDER"),
            _ => null,
        };
        rules["GENDERMAN"] = (p, line) => new(["CHECKGENDER Male"], "查性别用 CHECKGENDER");
        rules["GENDERWOMAN"] = (p, line) => new(["CHECKGENDER Female"], "查性别用 CHECKGENDER");
        rules["CHECKMAGIC"] = (p, line) => p.Length == 1 ? new([$"CHECKSKILL {p[0]}"], "学没学技能用 CHECKSKILL") : null;
        rules["ISSYSOP"] = (p, line) => new(["ISADMIN"], "查管理员用 ISADMIN");
        rules["CHECKSLAVENAME"] = (p, line) => p.Length >= 1 ? new([$"CHECKPET {p[0]}"], "有没有这种宝宝用 CHECKPET") : null;
        rules["HAVEGUILD"] = (p, line) => new(["INGUILD"], "查行会用 INGUILD");
        rules["HOUR"] = (p, line) => p is [var from, var to, ..] && Number(from, out int a) && Number(to, out int b) && a is >= 0 and < 24 && b is >= 0 and < 24
            ? new([$"CHKTIME {a}:00 {b}:59"], "引擎的 HOUR 只能写一个数，时间段用 CHKTIME") : null;
        rules["MIN"] = (p, line) => p is not [var from, var to, ..] || !Number(from, out int a) || !Number(to, out int b) ? null
            : a == b ? new([$"MIN {a}"], "引擎的 MIN 只能写一个数")
            : new([$"CHECKCALC <$TIME(mm)> >= {a}", $"CHECKCALC <$TIME(mm)> <= {b}"], "引擎的 MIN 只能写一个数，拆成两个条件");
        rules["DAYOFWEEK"] = (p, line) =>
        {
            if (p.Length < 1) return null;
            string[] days = ["SUNDAY", "MONDAY", "TUESDAY", "WEDNESDAY", "THURSDAY", "FRIDAY", "SATURDAY"];
            string? day = days.FirstOrDefault(d => p[0].Length >= 3 && d.StartsWith(p[0], StringComparison.OrdinalIgnoreCase));
            return day == null ? null : new([$"DAYOFWEEK {day}"], "星期要写全名");
        };
        rules["CHECKHUM"] = (p, line) => p is [var map, var count, ..] && !IsOperator(map) && IsValue(count) ? new([$"CHECKHUM >= {count} {map}"], "引擎的顺序是 符号 数量 地图") : null;
        rules["CHECKMONMAP"] = (p, line) => p is [var map, var count, ..] && IsValue(count) ? new([$"CHECKMON >= {count} {map}"], "查地图怪物数用 CHECKMON")
            : p is [var place, var op, var number, ..] && IsOperator(op) && op != "?" && IsValue(number) ? new([$"CHECKMON {op} {number} {place}"], "查地图怪物数用 CHECKMON") : null;
        rules["CHECKMAPHUMENCOUNT"] = (p, line) => p is [var map, var op, var count, ..] && IsOperator(op) && _engine.Probe(line, true).Verdict != Verdict.Ok ? new([$"CHECKHUM {op} {count} {map}"], "查地图人数用 CHECKHUM") : null;
        foreach (string name in new[] { "EQUAL", "LARGE", "SMALL" })
            rules[name] = (p, line) =>
            {
                if (p.Length < 2 || Regex.IsMatch(p[0], @"^[UTGA]\d+$|^[NS]\$", RegexOptions.IgnoreCase)) return null;
                string right = Rest(line, 2);
                return name == "EQUAL"
                    ? new([$"CHKSTR {p[0]} = {right}"], "引擎的 EQUAL 左边只能是变量")
                    : new([$"CHECKCALC {p[0]} {(name == "LARGE" ? ">" : "<")} {right}"], $"引擎的 {name} 左边只能是变量");
            };
        return rules;
    }
}
