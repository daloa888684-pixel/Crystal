using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 常用的文字、时间和变量命令（claude/gom-cmd2-basic），参数顺序照 GOM 说明书。全部能写在机器人定时脚本里（结果要用 G/A 变量收）。
/// #ACT
///   GETSTRINGPOS 文件 文字                     文字在第几行，放进 N0；没有 = 9999999（最后多写一个变量的写法照旧）
///   TEXTSPLIT 分割符 文字 起始变量 [个数] [数量变量]   依次放进起始变量和后面的编号；个数比段数多，多出的清空；不写或写 0 = 全部
///   EXTRACTSTRING 分割符 文字 变量1 变量2 …    依次放进各个变量，不够的清空
///   DECODESECTIME 秒数 变量1 [变量2]           变量1 = 0天0小时48分0秒，变量2 = 48分0秒（去掉前面的 0）
///   UNIXTOSTR 时间戳 变量1 [变量2]             变量1 = 2022/11/29 14:59:27，变量2 = 2022-11-29-14-59-27
///   DAYSBETWEEN 日期1 日期2 变量               相差几天，不分先后
///   TAKETIME 时间1 时间2 变量                  从时间1 到时间2 有多少秒，时间2 在前面就是负数
///   SUM 变量A [数B]                           加到同一组的 9 号变量：SUM P0 P1 就是 P9 = P9 + P0 + P1
///   CLEARVAR 变量 [个数]                       从这个变量起连着清掉几个
/// </summary>
public partial class NPCSegment
{
    private const int ClassicGomMaxVars = 1000;

    static partial void AddClassicGomText(Dictionary<string, ClassicGomCommand> table)
    {
        table["GETSTRINGPOS"] = new("GETSTRINGPOS 文件 文字",
            a => a.Count == 2 ? null : ClassicGomPassOn, World: true, FreeText: true,
            Act: call =>
            {
                if (!GomTextFiles.TryResolve(call.Text(0), out string path, out string error) ||
                    GomTextFiles.PeekLines(path, out error) is not { } lines)
                {
                    call.Fail(error);
                    SetClassicGomFixed(call, 'N', 0, long.Parse(GomNotFound));
                    return;
                }
                string text = call.Text(1);
                long row = long.Parse(GomNotFound);
                for (int i = 0; i < lines.Count; i++)
                    if (GomTextFiles.SameLine(lines[i], text)) { row = i; break; }
                SetClassicGomFixed(call, 'N', 0, row);
            });

        table["TEXTSPLIT"] = new("TEXTSPLIT | 甲|乙|丙 S1 [个数] [数量变量]",
            a => ClassicGomFirstError(ClassicGomCount(a, 3, 5), ClassicGomTargetAt(a, 2),
                a.Count > 3 ? ClassicGomNumberAt(a, 3, 0, ClassicGomMaxVars, "个数") : null, a.Count > 4 ? ClassicGomTargetAt(a, 4) : null), World: true, FreeText: true,
            Act: call =>
            {
                long count = 0;
                if (call.Count > 3 && !call.Number(3, 0, ClassicGomMaxVars, "个数", out count)) return;
                string[] pieces = ClassicGomPieces(call);
                if (call.Count > 4) call.Set(call.Name(4), pieces.Length);
                if (count == 0) count = Math.Min(pieces.Length, ClassicGomMaxVars);
                for (int i = 0; i < count; i++)
                {
                    if (ClassicGomNextVar(call.Name(2), i) is not { } name)
                    {
                        call.Fail($"从 {call.Name(2)} 往后放不下 {count} 段，只放了 {i} 段");
                        return;
                    }
                    call.Set(name, i < pieces.Length ? pieces[i] : string.Empty);
                }
            });

        table["EXTRACTSTRING"] = new("EXTRACTSTRING : 甲:乙:丙 S1 S2 S3",
            a =>
            {
                string error = ClassicGomCount(a, 3, 102);
                for (int i = 2; i < a.Count && error == null; i++) error = ClassicGomTargetAt(a, i);
                return error;
            }, World: true, FreeText: true,
            Act: call =>
            {
                string[] pieces = ClassicGomPieces(call);
                for (int i = 2; i < call.Count; i++) call.Set(call.Name(i), i - 2 < pieces.Length ? pieces[i - 2] : string.Empty);
            });

        table["DECODESECTIME"] = new("DECODESECTIME 秒数 S1 [S2]",
            a => ClassicGomFirstError(ClassicGomCount(a, 2, 3), ClassicGomNumberAt(a, 0, 0, uint.MaxValue, "秒数"), ClassicGomTargetAt(a, 1),
                a.Count > 2 ? ClassicGomTargetAt(a, 2) : null), World: true,
            Act: call =>
            {
                if (!call.Number(0, 0, uint.MaxValue, "秒数", out long seconds)) return;
                (long Value, string Unit)[] units = [(seconds / 86400, "天"), (seconds / 3600 % 24, "小时"), (seconds / 60 % 60, "分"), (seconds % 60, "秒")];
                static string Join(IEnumerable<(long Value, string Unit)> list) => string.Concat(list.Select(unit => unit.Value.ToString(CultureInfo.InvariantCulture) + unit.Unit));
                call.Set(call.Name(1), Join(units));
                if (call.Count > 2) call.Set(call.Name(2), seconds == 0 ? "0秒" : Join(units.SkipWhile(unit => unit.Value == 0)));
            });

        table["UNIXTOSTR"] = new("UNIXTOSTR 时间戳 S1 [S2]",
            a => ClassicGomFirstError(ClassicGomCount(a, 2, 3), ClassicGomNumberAt(a, 0, 0, 253_402_214_400, "时间戳"), ClassicGomTargetAt(a, 1),
                a.Count > 2 ? ClassicGomTargetAt(a, 2) : null), World: true,
            Act: call =>
            {
                if (!call.Number(0, 0, 253_402_214_400, "时间戳", out long stamp)) return;
                DateTime time = ScriptLang.StampToLocal(stamp);
                call.Set(call.Name(1), time.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture));
                if (call.Count > 2) call.Set(call.Name(2), time.ToString("yyyy-MM-dd-HH-mm-ss", CultureInfo.InvariantCulture));
            });

        table["DAYSBETWEEN"] = new("DAYSBETWEEN 2026-1-1 2026-12-31 N1", ClassicGomTimeArgs, World: true,
            Act: call =>
            {
                if (ClassicGomTimes(call) is var (from, to)) call.Set(call.Name(call.Count - 1), (long)Math.Floor((to - from).Duration().TotalDays));
            });

        table["TAKETIME"] = new("TAKETIME 2026-12-1 08:00:00 2026-12-2 08:00:00 N1", ClassicGomTimeArgs, World: true,
            Act: call =>
            {
                if (ClassicGomTimes(call) is var (from, to)) call.Set(call.Name(call.Count - 1), (long)(to - from).TotalSeconds);
            });

        table["SUM"] = new("SUM P0 P1（结果加到 P9）",
            a => a.Count == 0 ? "少写了参数" : ClassicGomFirstError(ClassicGomCount(a, 1, 2), ClassicGomTargetAt(a, 0),
                ClassicGomNextVar(a[0], 0) == null || ScriptVars.TryParseVar(a[0], out var first) && first.IsString ? $"「{a[0]}」不是带编号的数字变量" : null,
                a.Count > 1 ? ClassicGomNumberAt(a, 1, long.MinValue, long.MaxValue, "要加的数") : null), World: true,
            Act: call =>
            {
                string name = call.Name(0), sum = ClassicGomSumVar(name);
                long second = 0;
                if (!ClassicGomRead(call, name, out long first) || !ClassicGomRead(call, sum, out long total) ||
                    call.Count > 1 && !call.Number(1, long.MinValue, long.MaxValue, "要加的数", out second)) return;
                try { call.Set(sum, checked(total + first + second)); }
                catch (OverflowException) { call.Fail($"加出来的数太大，{sum} 没有改"); }
            });

        table["CLEARVAR"] = new("CLEARVAR S0 5",
            a => ClassicGomFirstError(ClassicGomCount(a, 1, 2), ClassicGomTargetAt(a, 0), a.Count > 1 ? ClassicGomNumberAt(a, 1, 1, ClassicGomMaxVars, "个数") : null), World: true,
            Act: call =>
            {
                long count = 1;
                if (call.Count > 1 && !call.Number(1, 1, ClassicGomMaxVars, "个数", out count)) return;
                if (count == 1) { ClassicGomClear(call, call.Name(0)); return; }
                for (int i = 0; i < count; i++)
                {
                    if (ClassicGomNextVar(call.Name(0), i) is not { } name)
                    {
                        call.Fail($"从 {call.Name(0)} 往后没有 {count} 个变量，只清了 {i} 个");
                        return;
                    }
                    ClassicGomClear(call, name);
                }
            });
    }

    private static string[] ClassicGomPieces(ClassicGomCall call)
    {
        string separator = SLSeparator(call.Text(0)), text = call.Text(1);
        return text.Length == 0 ? [] : separator.Length == 0 ? [text] : text.Split(separator);
    }

    /// <summary>编号往后数 n 个。临时变量只有 0 到 9 号；N$名字 没有编号，返回 null。</summary>
    private static string ClassicGomNextVar(string start, int n)
    {
        if (ScriptVars.TryParseVar(start, out var named)) return named.Key[0] == '@' ? null : SLOffsetVar(start, n);
        if (!ClassicGomTempVar.IsMatch(start)) return null;
        int index = start[1] - '0' + n;
        return index > 9 ? null : start[..1].ToUpperInvariant() + index;
    }

    private static void ClassicGomClear(ClassicGomCall call, string name) =>
        call.Set(name, ScriptVars.TryParseVar(name, out var target) ? target.IsString ? string.Empty : "0"
            : name[0] is 'S' or 's' ? string.Empty : "0");

    /// <summary>P0 → P9，U5 → U9；导入工具把 P0 换成了 U2000，它的 9 号就是 U2009。</summary>
    private static string ClassicGomSumVar(string name)
    {
        if (!ScriptVars.TryParseVar(name, out var var)) return name[..1].ToUpperInvariant() + "9";
        int index = int.Parse(var.Key[1..], CultureInfo.InvariantCulture);
        return var.Key[0].ToString() + (index / 1000 * 1000 + 9);
    }

    private static bool ClassicGomRead(ClassicGomCall call, string name, out long value)
    {
        value = 0;
        if (ScriptVars.TryParseVar(name, out var var))
        {
            value = ScriptVars.GetInt(call.Player, var);
            return true;
        }
        if (call.Player == null)
        {
            call.Fail($"这里没有玩家，读不到个人变量 {name}");
            return false;
        }
        string text = call.Player.NPCVar.Find(pair => pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
        if (string.IsNullOrEmpty(text) || long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return true;
        call.Fail($"{name} 里的「{text}」不是整数");
        return false;
    }

    // 日期和钟点之间有空格，一个时间可能占两格；写变量时一格里也可能带空格。所以整段拼起来找。
    private static readonly Regex ClassicGomDate = new(@"\d{4}[-/.年]\d{1,2}[-/.月]\d{1,2}[日号]?(?:[\sT-]*\d{1,2}[:：时点]\d{1,2}(?:[:：分]\d{1,2}秒?)?)?", RegexOptions.Compiled);

    private static string ClassicGomTimeArgs(List<string> args)
    {
        if (args.Count < 3) return "少写了参数";
        if (ClassicGomTargetAt(args, args.Count - 1) is { } error) return error;
        string text = string.Join(' ', args.Take(args.Count - 1));
        return args.Take(args.Count - 1).Any(word => word.Contains("<$") || word.Contains('%') || ScriptVars.TryParseVar(word, out _) || ClassicGomTempVar.IsMatch(word)) ||
            ClassicGomDates(text).Count == 2 ? null : $"「{text}」里要有两个日期，像 2026-12-1 或 2026-12-1 08:00:00";
    }

    private static List<DateTime> ClassicGomDates(string text)
    {
        var dates = new List<DateTime>();
        text = Regex.Replace(text, @"(\d{4}-\d{1,2}-\d{1,2})-(\d{1,2})-(\d{1,2})-(\d{1,2})", "$1 $2:$3:$4"); // UNIXTOSTR 第二种结果的写法
        foreach (Match match in ClassicGomDate.Matches(text))
        {
            string one = Regex.Replace(match.Value, "[年月/.]", "-").Replace("日", " ").Replace("号", " ").Replace('：', ':');
            one = Regex.Replace(Regex.Replace(one, "[时点分]", ":").TrimEnd('秒', ':'), @"^(\d+-\d+-\d+)[\sT-]+", "$1 ").Trim();
            if (DateTime.TryParseExact(one, ["yyyy-M-d", "yyyy-M-d H:m", "yyyy-M-d H:m:s"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) dates.Add(date);
        }
        return dates;
    }

    private static (DateTime From, DateTime To)? ClassicGomTimes(ClassicGomCall call)
    {
        string[] words = Enumerable.Range(0, call.Count - 1).Select(i => call.Text(i).Trim()).Select(word => GomStrWrap.IsMatch(word) ? string.Empty : word).ToArray();
        string text = string.Join(' ', words);
        var dates = ClassicGomDates(text);
        if (dates is [var from, var to]) return (from, to);
        // 从没写过的日期变量是空的。GOM 当成 1899-12-30，所以“隔一天领一次”第一次来就能领。
        bool Blank(string word) => word is "" or "0";
        var never = new DateTime(1899, 12, 30);
        if (dates is [var only] && Blank(words[0])) return (never, only);
        if (dates is [var first] && Blank(words[^1])) return (first, never);
        if (words.All(Blank)) return (never, never);
        call.Fail($"「{text}」里要有两个日期，像 2026-12-1 或 2026-12-1 08:00:00");
        return null;
    }
}
