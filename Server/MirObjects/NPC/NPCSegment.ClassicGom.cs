using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 常用命令的登记和分发（claude/gom-cmd2-basic）。命令本身写在 NPCSegment.ClassicGom.*.cs 里，每个文件往总表里加几条。
/// 参数在载入脚本时就查好：写错的在日志里报“哪个文件、第几行、哪里不对”，判断按不成立算，动作不执行，这一段后面的动作也停下。
/// </summary>
public partial class NPCSegment
{
    /// <param name="Usage">写错时告诉用户的正确写法。</param>
    /// <param name="Parse">载入时检查和整理参数（不含命令名）。返回 null = 没问题，PassOn = 不是这里管的写法，交回原来的代码，其他 = 哪里不对。</param>
    /// <param name="World">没有玩家（机器人定时脚本）也能用。</param>
    /// <param name="Page">这条命令之后会跑的页面，登记了才会载入。</param>
    private sealed record ClassicGomCommand(string Usage, Func<List<string>, string> Parse,
        Func<ClassicGomCall, bool> Check = null, Action<ClassicGomCall> Act = null, bool World = false, bool FreeText = false, Func<List<string>, string> Page = null);

    private const string ClassicGomPassOn = "\0", ClassicGomInvalid = "INVALID";
    private static readonly Dictionary<string, ClassicGomCommand> ClassicGomCommands = CollectClassicGomCommands();
    private static readonly Dictionary<string, Func<PlayerObject, int, string>> ClassicGomTokens = CollectClassicGomTokens();

    private static Dictionary<string, ClassicGomCommand> CollectClassicGomCommands()
    {
        var table = new Dictionary<string, ClassicGomCommand>(StringComparer.OrdinalIgnoreCase);
        AddClassicGomChecks(table);
        AddClassicGomText(table);
        AddClassicGomMaps(table);
        AddClassicGomPlayer(table);
        AddClassicGomCombat(table);
        AddClassicGomValues(table);
        AddClassicGomState(table);
        AddClassicGomPlaces(table);
        AddClassicGomTriggers(table);
        AddClassicGomBag(table);
        AddEtBoxLuck(table);
        AddClassicGomFight(table);
        AddClassicGomMisc(table);
        AddClassicGomCommon(table);
        AddClassicGomLife(table);
        return table;
    }

    private static Dictionary<string, Func<PlayerObject, int, string>> CollectClassicGomTokens()
    {
        var table = new Dictionary<string, Func<PlayerObject, int, string>>(StringComparer.OrdinalIgnoreCase);
        AddClassicGomMapTokens(table);
        AddClassicGomPlayerTokens(table);
        AddClassicGomCombatTokens(table);
        AddClassicGomValueTokens(table);
        AddClassicGomCommonTokens(table);
        AddClassicGomLifeTokens(table);
        return table;
    }

    // 没有对应文件时，编译器会去掉这几个调用。
    static partial void AddClassicGomChecks(Dictionary<string, ClassicGomCommand> table);
    static partial void AddClassicGomText(Dictionary<string, ClassicGomCommand> table);
    static partial void AddClassicGomMaps(Dictionary<string, ClassicGomCommand> table);
    static partial void AddClassicGomPlayer(Dictionary<string, ClassicGomCommand> table);
    static partial void AddClassicGomCombat(Dictionary<string, ClassicGomCommand> table);
    static partial void AddClassicGomValues(Dictionary<string, ClassicGomCommand> table);
    static partial void AddClassicGomState(Dictionary<string, ClassicGomCommand> table);
    static partial void AddClassicGomPlaces(Dictionary<string, ClassicGomCommand> table);
    static partial void AddClassicGomTriggers(Dictionary<string, ClassicGomCommand> table);
    static partial void AddClassicGomBag(Dictionary<string, ClassicGomCommand> table);
    static partial void AddClassicGomFight(Dictionary<string, ClassicGomCommand> table);
    static partial void AddClassicGomMisc(Dictionary<string, ClassicGomCommand> table);
    static partial void AddClassicGomCommon(Dictionary<string, ClassicGomCommand> table);
    static partial void AddClassicGomLife(Dictionary<string, ClassicGomCommand> table);
    static partial void AddClassicGomMapTokens(Dictionary<string, Func<PlayerObject, int, string>> table);
    static partial void AddClassicGomPlayerTokens(Dictionary<string, Func<PlayerObject, int, string>> table);
    static partial void AddClassicGomCombatTokens(Dictionary<string, Func<PlayerObject, int, string>> table);
    static partial void AddClassicGomValueTokens(Dictionary<string, Func<PlayerObject, int, string>> table);
    static partial void AddClassicGomCommonTokens(Dictionary<string, Func<PlayerObject, int, string>> table);
    static partial void AddClassicGomLifeTokens(Dictionary<string, Func<PlayerObject, int, string>> table);

    #region 载入

    /// <param name="acts">null = #IF 下面的判断。</param>
    private bool ParseClassicGom(string line, List<NPCActions> acts)
    {
        string first = line.TrimStart().Split([' ', '\t'], 2)[0];
        if (!ClassicGomCommands.TryGetValue(first, out var command)) return first.Contains('.') && ParseClassicGomRoute(line, acts);

        bool check = acts == null;
        string name = first.ToUpperInvariant(), error;
        List<string> args = [];
        if ((check ? command.Check : command.Act as Delegate) == null)
            error = check ? $"{name} 是动作，要写在 #ACT 下面" : $"{name} 是判断，要写在 #IF 下面";
        else
        {
            args.AddRange(ParseArguments(ScriptLangTokens(line).ToArray()).Skip(1));
            if (!command.FreeText)
            {
                int note = args.FindIndex(word => word.StartsWith(';'));
                if (note >= 0) args.RemoveRange(note, args.Count - note);
            }
            error = command.Parse(args);
            if (error == ClassicGomPassOn) return false;
        }

        if (error != null)
        {
            ScriptPoint.Reject($"{error}。正确写法：{command.Usage}");
            // 判断永远不成立；动作停在这一行，免得没扣成东西后面的照给。
            if (check) CheckList.Add(new NPCChecks(CheckType.ClassicGom, ClassicGomInvalid));
            else if (name == EtBoxLuckChange) acts.Add(new NPCActions(ActionType.ClassicGom, ClassicGomInvalid, name));
            else acts.Add(new NPCActions(command.World ? ActionType.ClassicGomWorld : ActionType.ClassicGom, ClassicGomInvalid));
            return true;
        }

        if (command.Page != null) Page.ExternalCallbacks.Add($"[{command.Page(args)}]".ToUpperInvariant());
        string[] stored = [name, .. args];
        if (check) CheckList.Add(new NPCChecks(command.World ? CheckType.ClassicGomWorld : CheckType.ClassicGom, stored));
        else acts.Add(new NPCActions(command.World ? ActionType.ClassicGomWorld : ActionType.ClassicGom, stored));
        return true;
    }

    /// <summary>参数个数要在范围内。</summary>
    private static string ClassicGomCount(List<string> args, int min, int max) =>
        args.Count < min ? "少写了参数" : args.Count > max ? "多写了参数" : null;

    /// <summary>把 “>5” 这种连写拆成 “>” 和 “5”，再检查比较符。</summary>
    private static string ClassicGomCompareAt(List<string> args, int index)
    {
        if (index >= args.Count) return "少写了参数";
        var joined = Regex.Match(args[index], @"^(<>|[<>!=]=|[<>=])(?!\$)(.+)$");
        if (!ScriptVars.IsCompareOp(args[index]) && joined.Success)
        {
            args[index] = joined.Groups[1].Value;
            args.Insert(index + 1, joined.Groups[2].Value);
        }
        return ScriptVars.IsCompareOp(args[index]) ? null : $"比较符「{args[index]}」不对，能用 = != > < >= <=";
    }

    /// <summary>载入时就能看出来的数字错误；写变量的等执行时再查。</summary>
    private static string ClassicGomNumberAt(List<string> args, int index, long min, long max, string what)
    {
        if (index >= args.Count) return "少写了" + what;
        string text = args[index].Trim('"');
        if (text.Contains("<$") || text.Contains('%') || ScriptVars.TryParseVar(text, out _) || ClassicGomTempVar.IsMatch(text)) return null;
        return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) && value >= min && value <= max
            ? null : $"{what}「{text}」不对，要写 {min} 到 {max} 的整数";
    }

    private static readonly Regex ClassicGomTempVar = new(@"^(?:[A-Za-z]\d|[NSPDMIJ]\d{2,4})$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// 这个位置要写“收结果的变量”。引擎的持久变量（U1、T1、G1、A1、N$名字）和原版的临时变量（N0、S1、P0、D0）都收，
    /// &lt;$STR(S1)&gt; 这种包法去掉外壳。
    /// </summary>
    private static string ClassicGomTargetAt(List<string> args, int index)
    {
        if (index >= args.Count) return "少写了收结果的变量";
        var wrapped = GomStrWrap.Match(args[index]);
        if (wrapped.Success) args[index] = wrapped.Groups[1].Value.Trim();
        return ScriptVars.TryParseVar(args[index], out _) || ClassicGomTempVar.IsMatch(args[index])
            ? null : $"「{args[index]}」不是变量，收结果要写 U1、T1、N0、S0 这样的变量名";
    }

    private static string ClassicGomFirstError(params string[] errors) => errors.FirstOrDefault(error => error != null);

    #endregion

    #region 执行

    private bool RunClassicGomCheck(PlayerObject player, NPCChecks check, List<string> param)
    {
        if (!ClassicGomCommands.TryGetValue(param[0], out var command)) return check.Not;
        var call = new ClassicGomCall(this, player, param, check.Params);
        bool passed = command.Check(call);
        return call.Failed ? check.Not : passed; // 出错的判断，写不写 NOT 都不成立
    }

    /// <summary>出错返回 false，这一段后面的动作都不再执行。</summary>
    private bool RunClassicGomAct(PlayerObject player, NPCActions act, List<string> param)
    {
        if (!ClassicGomCommands.TryGetValue(param[0], out var command)) return false;
        var call = new ClassicGomCall(this, player, param, act.Params);
        command.Act(call);
        return !call.Failed;
    }

    /// <summary>一次执行。参数从 0 数，不含命令名。</summary>
    private sealed class ClassicGomCall(NPCSegment segment, PlayerObject player, List<string> values, List<string> raw)
    {
        private static readonly Dictionary<string, long> Reported = [];

        public NPCSegment Segment => segment;
        public PlayerObject Player => player;
        public int Count => values.Count - 1;
        public bool Failed { get; private set; }

        /// <summary>原样的参数，用来取变量名。</summary>
        public string Name(int index) => index < Count ? raw[index + 1] : string.Empty;

        /// <summary>
        /// 参数的内容。变量已经换成内容的（写成 &lt;$STR(T1)&gt; 或 %INPUTSTR），内容碰巧叫 A9 也不再当变量读，
        /// 不然玩家在输入框里填变量名就能读到别的变量。
        /// </summary>
        public string Text(int index)
        {
            if (index >= Count) return string.Empty;
            string value = values[index + 1];
            if (!raw[index + 1].Contains("<$") && !raw[index + 1].Contains('%')) return SLValue(player, value);
            return value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;
        }

        public string TextFrom(int index) => string.Join(' ', Enumerable.Range(index, Math.Max(0, Count - index)).Select(Text));

        public bool Number(int index, long min, long max, string what, out long value)
        {
            string text = Text(index).Trim();
            if (ClassicGomTempVar.IsMatch(text) && player != null)
                text = player.NPCVar.Find(pair => pair.Key.Equals(text, StringComparison.OrdinalIgnoreCase)).Value ?? "0";
            if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value >= min && value <= max) return true;
            Fail($"{what}「{text}」不对，要是 {min} 到 {max} 的整数");
            return false;
        }

        public bool Compare(int op, long left, long right) => ScriptVars.Compare(Text(op), left, right);

        /// <summary>把结果写进变量。</summary>
        public void Set(string name, string value)
        {
            if (string.IsNullOrEmpty(name)) return;
            bool lasting = ScriptVars.TryParseVar(name, out var target);
            if (player == null && (!lasting || target.Scope == ScriptVars.VarScope.Player))
            {
                Fail($"这里没有玩家，存不了个人变量 {name}，用 G 或 A 开头的全服变量");
                return;
            }
            if (!lasting) segment.AddVariable(player, name.ToUpperInvariant(), value);
            else if (!target.IsString && value.Length > 0 && !long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                Fail($"结果「{value}」不是整数，写不进数字变量 {name}，换成 T 或 A 开头的文字变量");
            else ScriptVars.SetString(player, target, value);
        }

        public void Set(string name, long value) => Set(name, value.ToString(CultureInfo.InvariantCulture));

        /// <summary>原因别处已经报过，只停下来。</summary>
        public void Stop() => Failed = true;

        /// <summary>执行时出错：同一行同一个原因一分钟报一次，防止刷屏。</summary>
        public void Fail(string reason)
        {
            Failed = true;
            var point = ScriptPoint.Current;
            string key = $"{point.File}|{point.Number}|{reason}";
            long now = Environment.TickCount64;
            lock (Reported)
            {
                if (Reported.TryGetValue(key, out long last) && now - last < 60_000) return;
                if (Reported.Count > 500) Reported.Clear();
                Reported[key] = now;
            }
            point.Report(reason);
        }
    }

    #endregion

    #region GOM 固定编号的变量

    /// <summary>
    /// GOM 有几条命令把结果放进固定的变量（N0、D0 到 D9）。引擎里这些字母默认是原版的临时变量；
    /// “GOM 版本导入检查”搬过来的脚本改用 U5000、U3000 起的编号，所以两边都写，脚本怎么写都读得到。
    /// </summary>
    private static readonly Dictionary<char, (int Personal, int Global)> ClassicGomImported = new() { ['N'] = (5000, 6000), ['D'] = (3000, 7000) };

    private static void SetClassicGomFixed(ClassicGomCall call, char letter, int index, long value)
    {
        string name = letter.ToString() + index;
        if (ScriptVars.TryParseVar(name, out _))
        {
            call.Set(name, value);
            return;
        }
        var (personal, global) = ClassicGomImported[letter];
        if (call.Player != null) call.Set(name, value);
        char target = call.Player != null ? ScriptVars.PlayerIntLetter : ScriptVars.GlobalIntLetter;
        if (target != '\0') call.Set($"{target}{(call.Player != null ? personal : global) + index}", value);
    }

    #endregion

    #region 文字里的变量

    private static readonly Regex ClassicGomToken = new(@"<\$([A-Za-z._]+)(\d*)>", RegexOptions.Compiled);

    private static string ReplaceClassicGomTokens(PlayerObject player, string text)
    {
        if (ClassicGomTokens.Count == 0 || !text.Contains("<$", StringComparison.Ordinal)) return text;
        if (text.Contains("<$BOXITEM[", StringComparison.OrdinalIgnoreCase)) text = ReplaceClassicGomBox(player, text);
        return ClassicGomToken.Replace(text, match =>
        {
            if (!ClassicGomTokens.TryGetValue(match.Groups[1].Value, out var read)) return match.Value;
            int number = match.Groups[2].Length is > 0 and < 5 ? int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
            return player == null && !ClassicGomWorldTokens.Contains(match.Groups[1].Value) ? string.Empty : read(player, number) ?? match.Value;
        });
    }

    #endregion
}
