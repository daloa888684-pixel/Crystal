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
public sealed partial class Rewriter
{
    internal bool UsesEtItemAttributes => _etItemAttributes;
    private readonly Engine _engine;
    private readonly DialogPictures? _pictures;
    private readonly HashSet<string> _maps;
    internal Import.SkillNames Skills { get; } = new();
    private readonly Dictionary<string, string> _purposes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Func<string[], string, Plan?>> _acts, _checks;

    /// <summary>脚本里用到的、要换成引擎变量的 GOM 变量。</summary>
    public SortedDictionary<string, string> Variables { get; } = new(Comparer<string>.Create((a, b) => a[0] != b[0] ? a[0].CompareTo(b[0]) : int.Parse(a[1..]).CompareTo(int.Parse(b[1..]))));

    /// <param name="Refuse">不为空：引擎就算收这一行，意思也不对，要当成不支持。</param>
    private sealed record Plan(string[] Lines, string Note = "", bool Confirm = false, string Refuse = "");
    private static Plan No(string why) => new([], Refuse: why);

    /// <summary>版本数据库里的物品名。真有叫“声望”的物品时，按物品处理。</summary>
    public HashSet<string> Items { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 玩家在 @@InputString1 输入框里填的字，引擎放在 S1 里。脚本用了这种输入框，那个 S 变量就不能改名，不然读到的是空的。
    /// </summary>
    public HashSet<string> InputVariables { get; } = new(StringComparer.OrdinalIgnoreCase);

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

    private readonly bool _etItemAttributes;

    public Rewriter(Engine engine, IEnumerable<string> maps, DialogPictures? pictures = null, bool etItemAttributes = false)
    {
        _engine = engine;
        _etItemAttributes = etItemAttributes;
        _pictures = pictures;
        _maps = new(maps, StringComparer.OrdinalIgnoreCase);
        // 引擎自己的 N1、S1 这些只有一位数，MUL、DIV 也不认，所以一律换成 U、T、G。
        foreach (var (letter, target) in AllLetters) _letters[letter] = target;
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
        if (InputVariables.Contains(from.ToString() + index)) return null;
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
        text = VariableTokens(text, out _);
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
    private static readonly Regex HardPath = new(@"(?<![A-Za-z])[A-Za-z]:[\\/]\S*\.(txt|ini|csv)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    /// <summary>从 Envir\NameLists 开始找文件的命令。GOM 从 Envir 开始找，写成 ..\ 才是同一个文件。</summary>
    private static readonly Regex NameList = new(@"^(?:M\.CHECK|(?:CHECK|ADD|DEL|CLEAR)(?:GUILD)?)NAMELIST$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Dictionary<string, string> Operators = new() { ["?"] = ">=", ["=>"] = ">=", ["=<"] = "<=", ["=="] = "=" };

    /// <summary>引号外面的制表符、全角空格、连着的空格，统一成一个半角空格。提示文字里的空格是排版，只动命令和前两个参数中间的。</summary>
    private static string Tidy(string line)
    {
        bool message = Message.IsMatch(Regex.Match(line, @"^\S+").Value);
        var text = new System.Text.StringBuilder();
        bool quoted = false;
        int gaps = 0;
        foreach (char c in line)
        {
            if (c == '"') quoted = !quoted;
            if (quoted || !(char.IsWhiteSpace(c) || c == '\u3000')) { text.Append(c); continue; }
            if (text.Length > 0 && text[^1] == ' ' && !(message && gaps > 2)) continue;
            text.Append(' ');
            gaps++;
        }
        return text.ToString().Trim();
    }

    /// <summary>比较符写法统一。引擎碰到不认识的比较符会出大错，不能照搬。</summary>
    private static string Compares(string line, bool check, out bool changed, out string wrong)
    {
        bool touched = false;
        string bad = "";
        string name = Regex.Match(line, @"^\S+").Value;
        string result = Message.IsMatch(name) ? line : Regex.Replace(line, @"(?<=\s)[<>=!?？＝＞＜]+(?=\s|$)", m =>
        {
            string wide = m.Value.Replace('＝', '=').Replace('＞', '>').Replace('＜', '<').Replace('？', '?');
            string plain = Operators.GetValueOrDefault(wide, wide);
            // 动作里的 = 是赋值，写成 == 才换
            touched |= plain != m.Value;
            if (check && plain is not ("=" or ">" or "<" or ">=" or "<=") && !(plain is "!=" or "<>" && Regex.IsMatch(name, "^(CHKVAR|CHECKVAR|CHECKCALC|CHKSTR|CHECKITEMADDVALUE)$", RegexOptions.IgnoreCase))) bad = m.Value;
            return plain;
        });
        (changed, wrong) = (touched, bad);
        return result;
    }

    /// <param name="any">在 #OR 段里：条件不能拆成两行。</param>
    public Rewrite Line(string original, bool check, bool robot = false, bool any = false, string? boxType = null)
    {
        _robot = robot;
        string line = Tidy(TextFile.StripComment(original));
        if (!Message.IsMatch(Regex.Match(line, @"^\S+").Value)) line = TextFile.StripTight(line);
        string first = Regex.Match(line, @"^\S+").Value;
        string prefix = "";
        if (check && first.Equals("NOT", StringComparison.OrdinalIgnoreCase)) { prefix = "NOT "; line = line[3..].Trim(); }
        else if (check && first.StartsWith('!')) { prefix = "NOT "; line = line[1..].Trim(); }
        string name = Regex.Match(line, @"^\S+").Value.ToUpperInvariant();
        if (name.Length == 0) return new(Outcome.No, "（空条件）", [], "只写了 NOT，没有写条件");
        if (HardPath.IsMatch(line) && !Message.IsMatch(name)) return new(Outcome.No, name, [], "写的是硬盘上的完整路径，引擎只能读 Envir 里面的文件");
        if (CommonVariables(name, ref line) is { } error) return new(Outcome.No, name, [], error);
        if (BadNumber(name, line) is { Length: > 0 } number) return new(Outcome.No, name, [], number);
        line = Compares(line, check, out bool compared, out string wrong);
        if (wrong.Length > 0) return new(Outcome.No, name, [], $"不认识的比较符“{wrong}”，照搬进引擎会出大错");

        Rewrite? best = null;
        foreach (bool keepBare in new[] { false, true })
        {
            string mapped = MapVariables(line, keepBare, check);
            if (keepBare && best != null && mapped == MapVariables(line, false, check)) break;
            if (NameList.IsMatch(name)) mapped = Regex.Replace(mapped, @"[^\s""]+\.txt", m => @"..\" + GameVersion.Normalize(m.Value).Replace('/', '\\'), RegexOptions.IgnoreCase);
            string[] parts = Spaces.Split(mapped)[1..];
            Plan? plan = (check, name) switch
            {
                (false, "SKILLLEVEL") or (true, "CHECKSKILL") => SkillLine(name, parts, check),
                (true, "CHECKITEMADDVALUE") or (false, "CHANGEITEMADDVALUE" or "GETITEMADDVALUE") =>
                    ExtraValue(parts, mapped, name, boxType),
                _ => (check ? _checks : _acts).GetValueOrDefault(name)?.Invoke(parts, mapped)
            };
            if (plan?.Refuse is { Length: > 0 } refused) return new(Outcome.No, name, [], refused);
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
                if (compared) return new(Outcome.Auto, name, lines, "比较符换成引擎认的写法" + (plan?.Note is { Length: > 0 } more ? "；" + more : ""), true);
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

    /// <summary>
    /// 数量、价钱写得不对，引擎不报错，但会当成 0 或者 1：“1个”、小数、除以 0。
    /// </summary>
    private static string BadNumber(string name, string line)
    {
        string[] p = Spaces.Split(line)[1..];
        if (name == "GAMEGOLD" && p.Length != 2) return "元宝命令只写运算符和一个数量，请核对。";
        int at = CountSecond.IsMatch(name) ? 1 : CountFirst.IsMatch(name) ? 0 : -1;
        if (at >= 0 && p.Length > at)
        {
            string count = p[at];
            if (at == 0 && p.Length > 1 && Regex.IsMatch(count, @"^[<>=!?？＝＞＜+\-]+$")) count = p[1];
            if (!Regex.IsMatch(count, @"^[+-]?\d+$|^[A-Za-z]\$?\w*$|^<\$|^%")) return $"数量“{count}”不是整数，引擎会当成别的数";
        }
        if (Sums.IsMatch(name) && p.Length > 1 && !Regex.IsMatch(p[0], @"^[STA]\d|^S\$|^<\$STR\([STA]", RegexOptions.IgnoreCase))
        {
            if (p[1..].FirstOrDefault(v => Regex.IsMatch(v, @"^[+-]?\d*\.\d+$")) is { } part) return $"引擎算数只能用整数，“{part}”会算成 0";
            if (name is "DIV" or "MOD" && Regex.IsMatch(p[^1], @"^[+-]?0+$")) return "除以 0，算不出来";
        }
        return "";
    }

    private static readonly Regex CountSecond = new(@"^(TAKE|TAKEW|GIVE|CHECKITEM|CHECKITEMW)$", RegexOptions.Compiled);
    private static readonly Regex CountFirst = new(@"^(CHECK|TAKE|GIVE)(GOLD|CREDIT|GAMEGOLD|EXP)$|^CHECKLEVEL(EX)?$|^GAMEGOLD$", RegexOptions.Compiled);
    private static readonly Regex Sums = new(@"^(MOV|INC|DEC|MUL|DIV|MOD|SUM|PERCENT|CALCPER|EQUAL|LARGE|SMALL)$", RegexOptions.Compiled);

    // ---------- 改写规则 ----------

    private static bool Number(string text, out int value) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    private static bool IsValue(string text) => Number(text, out _) || text.StartsWith("<$");
    private static bool IsOperator(string text) => text is "=" or ">" or "<" or ">=" or "<=";
    private static string Rest(string line, int skip) => Regex.Replace(line, @"^\s*(\S+\s*){" + skip + "}", "");

    internal static string? Job(string text) => text.ToUpperInvariant() switch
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
        text = Regex.Replace(text, @"<(?!\$)([^<>/]+)/[^<>]*>", "$1"); // 聊天栏里点不了按钮，只留字
        text = text.Replace("%s", "<$USERNAME>").Replace("%d", "<$NPCNAME>");
        text = Regex.Replace(text, "%ServerName", "<$SERVERNAME>", RegexOptions.IgnoreCase);
        bool open = false;
        return Regex.Replace(text, "\"", _ => (open = !open) ? "“" : "”").Trim();
    }

    private string? ResolveSkill(string name)
    {
        var id = Skills.Resolve(name, out _, conversionAliases: _etItemAttributes);
        return id == Spell.None ? null : id.ToString();
    }

    private Plan SkillLine(string command, string[] p, bool check)
    {
        if (p.Length == 0) return No("请填写技能名");
        var spell = Skills.Resolve(p[0], out string issue, conversionAliases: _etItemAttributes);
        if (spell == Spell.None)
        {
            string name = p[0].Trim('"');
            if (!check || issue != Import.SkillNames.Unmatched || !name.Any(char.IsLetter) ||
                name.IndexOfAny(['<', '>', '$', '%', '"']) >= 0 || Server.MirEnvir.ScriptVars.TryParseTarget(name, out _))
                return No("技能名未能唯一确认，不能读写技能等级或重数");
        }
        if ((!check && p.Length is < 3 or > 4) || (check && (p.Length == 2 || p.Length > 6)) ||
            (p.Length >= 4 && p[3] is not ("0" or "1")))
            return No("请核对技能参数，第四个参数只认 0 普通或 1 重数");
        bool rank = p.Length >= 4 && p[3] == "1";
        if (rank && (!int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value > 10 ||
            !check && p[1] is not ("+" or "-" or "=")))
            return No("技能重数应为 0 至 10 的整数，操作只认 +、- 或 =");
        if (check && p.Skip(4).Any(s => !Server.MirEnvir.ScriptVars.TryParseTarget(s, out var v) || v.IsString))
            return No("技能等级和重数要写到数字变量中");
        // 只查未收录的固定名称，沿用 CHECKSKILL 的未学分支。NOT 仍由调用处处理。
        if (spell == Spell.None)
            return new([command + " " + string.Join(" ", p)], $"底板未收录「{p[0]}」，保留检查，按未学过处理", true);
        p[0] = spell.ToString();
        return new([command + " " + string.Join(" ", p)], rank ? "按技能编号读写重数，普通等级单独保留" : "按技能编号核对普通等级");
    }

    private static readonly Regex NamedListOutput = new(@"^<\$(GLOBAL|HUMAN)\(([\p{L}\p{N}_]+)\)>$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static Plan? ListStringOutputs(string[] parts)
    {
        if (parts.Length is not (3 or 4)) return null;

        var targets = parts[2..].Select(part => NamedListOutput.Match(part)).ToArray();
        if (targets.Any(target => !target.Success)) return null;

        string outputs = string.Join(" ", targets.Select(target =>
            $"{target.Groups[1].Value.ToUpperInvariant()} {target.Groups[2].Value}"));
        return new([$"GETLISTSTRING {parts[0]} {parts[1]} {outputs}"],
            "把结果写回指定的命名变量，读取路径和从零开始的行号照旧");
    }

    private Dictionary<string, Func<string[], string, Plan?>> BuildActs()
    {
        var rules = new Dictionary<string, Func<string[], string, Plan?>>(StringComparer.OrdinalIgnoreCase);
        void Rename(string from, string to, string note, bool confirm = false) =>
            rules[from] = (p, line) => new([to + line[from.Length..]], note, confirm);

        rules["GETLISTSTRING"] = (p, _) => ListStringOutputs(p);
        rules["CALCVAR"] = (p, _) => ClearNamedGlobalText(p);
        rules["SETICON"] = (p, _) =>
        {
            if (!HeadIconCommand.TryRead(p, index => _pictures?.LibraryRow(index) ?? "", false, out var icon, out string why))
                return No(why);
            return new([icon.Script], icon.Clear ? "只清除指定位置" :
                $"按 {DialogPictures.ListFile} 换为客户端库名 {icon.Library}。缺图不显示。");
        };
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
        rules["GIVE"] = (p, line) => (p.Length > 0 && !Items.Contains(p[0]) ? p[0] : "") switch
        {
            "金币" => new([$"GIVEGOLD {(p.Length > 1 ? p[1] : "1")}"], "给金币要用 GIVEGOLD"),
            "经验" => new([$"GIVEEXP {(p.Length > 1 ? p[1] : "1")}"], "给经验要用 GIVEEXP"),
            "元宝" => new([$"GIVECREDIT {(p.Length > 1 ? p[1] : "1")}"], "元宝在引擎里叫 CREDIT"),
            "声望" or "荣誉" => No($"引擎没有{p[0]}，照搬会去找一件叫“{p[0]}”的物品"),
            // 第三个数是绑定：引擎要写成 BIND=1，照抄的话东西发不出来
            _ => p is [var item, var count, "0" or "1", ..] ? new([$"GIVE {item} {count}{(p[2] == "1" ? " BIND=1" : "")}"], "第三个数是绑不绑定，引擎写 BIND=1") : null,
        };
        rules["TAKE"] = (p, line) => (p.Length > 0 && !Items.Contains(p[0]) ? p[0] : "") switch
        {
            "金币" => new([$"TAKEGOLD {(p.Length > 1 ? p[1] : "1")}"], "收金币要用 TAKEGOLD"),
            "元宝" => new([$"TAKECREDIT {(p.Length > 1 ? p[1] : "1")}"], "元宝在引擎里叫 CREDIT"),
            "声望" or "荣誉" or "经验" => No($"引擎不能这样收{p[0]}，照搬会去找一件叫“{p[0]}”的物品，等于没收"),
            _ => null,
        };
        rules["MUL"] = rules["DIV"] = (p, line) =>
        {
            if (p is not [var target, var factor]) return null;
            string command = Regex.Match(line, @"^\S+").Value;
            if (_etItemAttributes && command.Equals("MUL", StringComparison.OrdinalIgnoreCase) &&
                Regex.Match(target, @"^<\$STR\((N\$[\p{L}\p{N}_]+)\)>$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                    is { Success: true } named)
                target = named.Groups[1].Value;
            return new([$"{command} {target} <$STR({target})> {factor}"], "引擎要写三个：结果 数1 数2");
        };
        rules["PERCENT"] = (p, line) => p.Length == 2
            ? new([$"PERCENT {p[0]} <$STR({p[0]})> {p[1]}"], "按“第一个数占第二个数的百分之几”改的。这种写法各个 GOM 版本说法不一，进游戏对一下得数", true) : null;
        rules["SUM"] = (p, line) => _engine.Probe(line, false).Verdict == Verdict.Ok ? null : No("SUM 把结果放在哪个变量，各个 GOM 版本不一样，不敢猜。改成 MOV 和 INC 就行");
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
            ? new([$"TIMERECALL {minutes * 60} " + (p.Length > 1 && p[1].StartsWith('@') ? p[1] : "@到点")], "GOM 的时间是分钟，引擎是秒" + (p.Length > 1 && p[1].StartsWith('@') ? "" : "；引擎一定要写到点去哪一页，补了一个空的")) : null;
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
        rules["ADDSKILL"] = (p, line) =>
        {
            if (p.Length is < 1 or > 2) return No("学技能只写技能名和可选的等级（0 到 3）");
            var spell = ResolveSkill(p[0]);
            if (spell == null) return No($"引擎里没有技能“{p[0]}”");
            if (!Number(p.Length == 2 ? p[1] : "0", out int level) || level is < 0 or > 3)
                return No("学技能等级必须是 0 到 3 的整数，引擎会把不合要求的等级改成别的数");
            return new([$"GIVESKILL {spell} {level}"], "学技能用 GIVESKILL，技能名换成引擎内部名");
        };
        rules["GIVESKILL"] = rules["ADDSKILL"];
        rules["REMOVESKILL"] = rules["DELSKILL"] = (p, line) => p.Length != 1 || ResolveSkill(p[0]) is not { } spell
            ? No("删技能应填写一个能唯一确认的技能名") : new([$"REMOVESKILL {spell}"], "删技能用 REMOVESKILL，技能名换成引擎内部名");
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
        // 引擎的 MONGEN 要先写 PARAM1、2、3；GOM 的 MOB 是在自己站的地方刷
        rules["MOB"] = (p, line) => p.Length >= 1 ? new([$"MONGENEX <$MAP> <$X_COORD> <$Y_COORD> {p[0]} 1 {(p.Length > 1 ? p[1] : "1")}"], "在自己脚下刷怪用 MONGENEX") : null;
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
        ActMeanings(rules);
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
        rules["CHECKLUCKPOINT"] = (p, _) => _etItemAttributes && p is [(">" or "<" or "=") and var comparison, var value] &&
            Number(value, out int luck) && luck is >= -1000 and <= 1000
            ? new([$"CHECKLUCKYPOINT {comparison} {value}"], "读取人物总体幸运并保留原比较符")
            : null;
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
        rules["CHECKMAGIC"] = (p, line) => p.Length == 1 ? SkillLine("CHECKSKILL", p, true) : No("查技能应写一个技能名");
        rules["ISSYSOP"] = (p, line) => new(["ISADMIN"], "查管理员用 ISADMIN");
        rules["CHECKSLAVENAME"] = (p, line) => p.Length >= 1 ? new([$"CHECKPET {p[0]}"], "有没有这种宝宝用 CHECKPET") : null;
        rules["CHECKITEM"] = (p, line) => (p.Length > 0 && !Items.Contains(p[0]) ? p[0] : "") switch
        {
            "金币" => new([$"CHECKGOLD >= {(p.Length > 1 ? p[1] : "1")}"], "查金币用 CHECKGOLD"),
            "元宝" => new([$"CHECKCREDIT >= {(p.Length > 1 ? p[1] : "1")}"], "元宝在引擎里叫 CREDIT"),
            "声望" or "荣誉" or "经验" => No($"引擎不能这样查{p[0]}，照搬会去找一件叫“{p[0]}”的物品"),
            _ => null,
        };
        rules["CHECKBAGGAGE"] = (p, line) => new(["HASBAGSPACE >= 1"], "查背包还有没有空位用 HASBAGSPACE");
        rules["HAVEGUILD"] = (p, line) => new(["INGUILD"], "查行会用 INGUILD");
        rules["HOUR"] = (p, line) => p is [var from, var to, ..] && Number(from, out int a) && Number(to, out int b) && a is >= 0 and < 24 && b is >= 0 and < 24
            ? new([$"CHKTIME {a}:00 {b}:59"], "引擎的 HOUR 只能写一个数，时间段用 CHKTIME")
            : p.Length > 0 && Number(p[0], out a) && a is >= 0 and < 24 ? new([$"CHKTIME {a}:00 {a}:59"], "引擎的 HOUR 按世界时算，差 8 小时。CHKTIME 按北京时间") : null;
        rules["MIN"] = (p, line) => p is not [var from, var to, ..] || !Number(from, out int a) || !Number(to, out int b) ? null
            : a == b ? new([$"MIN {a}"], "引擎的 MIN 只能写一个数")
            : new([$"CHECKCALC <$TIME(mm)> >= {a}", $"CHECKCALC <$TIME(mm)> <= {b}"], "引擎的 MIN 只能写一个数，拆成两个条件");
        rules["DAYOFWEEK"] = (p, line) =>
        {
            if (p.Length < 1) return null;
            string[] days = ["SUNDAY", "MONDAY", "TUESDAY", "WEDNESDAY", "THURSDAY", "FRIDAY", "SATURDAY"];
            var numbers = p.Select(d => Array.FindIndex(days, n => d.Length >= 3 && n.StartsWith(d, StringComparison.OrdinalIgnoreCase))).ToList();
            return numbers.Contains(-1) ? null : new(["CHKWEEKDAY " + string.Join(' ', numbers.Select(d => d == 0 ? 7 : d))], "引擎的 DAYOFWEEK 按世界时算，差 8 小时。CHKWEEKDAY 按北京时间，1 到 7 是周一到周日");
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
        CheckMeanings(rules);
        return rules;
    }
}
