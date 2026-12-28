// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;
using PatchConverter;

namespace UiEditor;

/// <summary>插入菜单里的一项。Check 是要先满足的条件，Line 是动作，两样至少有一样。</summary>
public sealed record Snippet(string Group, string Name, string? Line, string? Check = null)
{
    /// <summary>跟在条件够的那一段最前面，也就是先扣、先记，再给。</summary>
    public bool First { get; init; }
    public string Shown => Line ?? Check!;
}

/// <summary>
/// 按钮那一页里收钱、收东西、给东西的先后。身上不够扣时引擎会停在那一行，那一段下面的都不执行；前面已经给的收不回来，后面别的段照样执行，
/// 所以一定要先查够不够。插入时自动把这几行放对，写错了也能指出来。
/// </summary>
public static class PageGuard
{
    private static readonly Regex Mark = new(@"领过_\S+");
    private const string AutoMessage = "LOCALMESSAGE \"不行，要：";

    /// <summary>一段：从 #IF（或页首）到下一个 #IF、#OR 之前。引擎就是这样断的。</summary>
    private sealed class Part(int start, int end)
    {
        public int Start => start;
        public int End => end;
        public bool Any;
        public int If = -1, Act = -1, Else = -1, FirstLine = -1;
        public readonly List<(int Line, string[] Tokens)> Checks = [], Acts = [], ElseActs = [];
        public IEnumerable<(int Line, string[] Tokens)> AllActs => Acts.Concat(ElseActs).OrderBy(a => a.Line);
    }

    private static List<Part> Split(IReadOnlyList<string> lines)
    {
        var parts = new List<Part>();
        int start = 0;
        for (int i = 1; i <= lines.Count; i++)
        {
            if (i < lines.Count && !lines[i].StartsWith("#IF") && !lines[i].StartsWith("#OR", StringComparison.OrdinalIgnoreCase)) continue;
            parts.Add(Read(lines, start, i));
            start = i;
        }
        return parts;
    }

    private static Part Read(IReadOnlyList<string> lines, int start, int end)
    {
        var part = new Part(start, end);
        List<(int, string[])>? into = null;
        for (int i = start; i < end; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line[0] == ';') continue;
            if (part.FirstLine < 0) part.FirstLine = i;
            if (lines[i][0] != '#') { into?.Add((i, ScriptDocument.Tokens(line))); continue; }
            string word = line[1..].Trim().ToUpperInvariant();
            if (word.StartsWith("IF") || word.StartsWith("OR")) { part.If = i; part.Any |= word != "IF"; into = part.Checks; }
            else if (word.StartsWith("ACT")) { if (part.Act < 0) part.Act = i; into = part.Acts; }
            else if (word.StartsWith("ELSEACT")) { if (part.Else < 0) part.Else = i; into = part.ElseActs; }
            else into = null;
        }
        return part;
    }

    private static bool Is(string[] tokens, string command) => tokens[0].Equals(command, StringComparison.OrdinalIgnoreCase);
    private static string Word(string[] tokens, int index) => index < tokens.Length ? ScriptDocument.Unquote(tokens[index]) : "";
    private static long? Number(string[] tokens, int index) => long.TryParse(Word(tokens, index), out long value) ? value : null;

    // ---------------- 插入 ----------------

    /// <summary>
    /// 把一项放进光标所在的那一段：条件进 #IF，收东西和记账放在 #ACT 最前面，给东西放在后面，
    /// 不够时说一声再停下。返回新的内容和光标该去的行。page 是页名，用来给「领过了」起名字。
    /// </summary>
    public static (List<string> Lines, int Row) Insert(IReadOnlyList<string> body, int row, Snippet item, string page, DateTime? now = null)
    {
        var lines = body.ToList();
        string name = new(page.Where(c => char.IsLetterOrDigit(c) || c == '_').ToArray());
        // 「领过了」的记号跟着玩家走，全服共用一个名字空间。带上时间，两个 NPC 的页同名也不会撞
        string mark = body.Select(l => Mark.Match(l)).FirstOrDefault(m => m.Success)?.Value ?? $"领过_{name}_{now ?? DateTime.Now:yyMMddHHmmss}";
        string? action = item.Line?.Replace("{记号}", mark), check = item.Check?.Replace("{记号}", mark);
        while (lines.Count > 0 && lines[^1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
        row = Math.Clamp(row, 0, Math.Max(0, lines.Count - 1));
        if (lines.Count == 0) lines.Add("#ACT");

        // 光标在两段之间的注释或空行上时，算后面那一段。单独在注释后面起一段，前面的条件就管不到它了
        Part Here()
        {
            var parts = Split(lines);
            int at = parts.FindLastIndex(p => p.Start <= row || p.Start == 0);
            if (parts[at].FirstLine < 0 && at + 1 < parts.Count) at++;
            return parts[at];
        }
        void Put(int at, string line) { lines.Insert(at, line); if (at <= row) row++; }

        if (check != null)
        {
            var part = Here();
            if (part.Any) throw new UserException("光标这一段是「满足几条就行」（#OR 或 #IF(n)），条件加进去也不一定管用。把光标放到别的段，或者先把它改成 #IF");
            if (!Raise(lines, part, action, check))
            {
                if (part.If < 0)
                {
                    int at = part.FirstLine < 0 ? part.Start : part.FirstLine;
                    // 原来开头就是 NPC 说的话，补上 #SAY，不然会被当成条件
                    if (part.FirstLine >= 0 && lines[at][0] != '#') Put(at, "#SAY");
                    Put(at, check);
                    Put(at, "#IF");
                    row = Math.Max(row, at);
                }
                else Put(part.Checks.Count > 0 ? part.Checks[^1].Line + 1 : part.If + 1, check);
            }
        }

        int target = -1;
        if (action != null)
        {
            var part = Here();
            if (part.Act < 0)
            {
                int at = part.Else >= 0 ? part.Else : Trim(lines, part);
                Put(at, "#ACT");
                part = Here();
            }
            bool plain = check == null && item.Group != "给东西";
            if (item.First) target = part.Act + 1;
            else if (plain && part.AllActs.Any(a => a.Line == row)) target = row + 1;
            else
            {
                target = part.Acts.Count > 0 ? part.Acts[^1].Line + 1 : part.Act + 1;
                // 跳走、停下的那行后面不会再执行，放到它前面
                while (target > part.Act + 1 && part.Acts.FirstOrDefault(a => a.Line == target - 1).Tokens is { } last && (Is(last, "BREAK") || Is(last, "GOTO"))) target--;
            }
            Put(target, action);
        }
        if (check != null) Explain(lines, Here());
        Settle(lines);
        return (lines, Math.Clamp(target >= 0 ? target : row, 0, lines.Count - 1));
    }

    private static int Trim(List<string> lines, Part part)
    {
        int end = part.End;
        while (end > part.Start && lines[end - 1].Trim().Length == 0) end--;
        return end;
    }

    /// <summary>这一段已经查过同一样东西：把数加上去，不要写两条各查各的。</summary>
    private static bool Raise(List<string> lines, Part part, string? action, string check)
    {
        var wanted = ScriptDocument.Tokens(check);
        bool item = Is(wanted, "CHECKITEM");
        if (!item && !Is(wanted, "CHECKGOLD") && !Is(wanted, "CHECKCREDIT") && !Is(wanted, "HASBAGSPACE") && !Is(wanted, "CHKVAR")) return false;
        foreach (var (line, tokens) in part.Checks)
        {
            if (!Is(tokens, wanted[0]) || !Word(tokens, 1).Equals(Word(wanted, 1), StringComparison.OrdinalIgnoreCase)) continue;
            if (Is(wanted, "CHKVAR")) { if (tokens.SequenceEqual(wanted)) return true; continue; }
            if (Number(tokens, 2) is not { } old || Number(wanted, 2) is not { } more) continue;
            if (action != null)
                lines[line] = string.Join(' ', [.. tokens[..2], (old + more).ToString(), .. tokens[3..]]);
            return true;
        }
        return false;
    }

    /// <summary>不够的时候说清楚要什么，再停下，后面的段就不会接着跑。人自己写过话的就不动。</summary>
    private static void Explain(List<string> lines, Part part)
    {
        var needs = new List<string>();
        foreach (var (_, tokens) in part.Checks)
        {
            string amount = Word(tokens, 2);
            string? need = tokens[0].ToUpperInvariant() switch
            {
                "CHECKGOLD" => $"金币 {amount}",
                "CHECKCREDIT" => $"元宝 {amount}",
                "CHECKITEM" => $"{Word(tokens, 1)} {(amount.Length > 0 ? amount : "1")} 个",
                "LEVEL" => $"{amount} 级",
                "HASBAGSPACE" => $"背包空 {amount} 格",
                "CHKVAR" when Word(tokens, 2).StartsWith("领过_") => "没有领过",
                _ => null
            };
            if (need != null) needs.Add(need);
        }
        string message = AutoMessage + string.Join("、", needs) + "\" System";
        var mine = part.ElseActs.FirstOrDefault(a => lines[a.Line].StartsWith(AutoMessage));
        if (mine.Tokens != null) { lines[mine.Line] = message; return; }
        if (part.ElseActs.Count > 0)
        {
            // 话是人写的，不动。可是不停下来，后面的段会接着跑
            if (part.End < lines.Count && !part.ElseActs.Any(a => Is(a.Tokens, "BREAK"))) lines.Insert(part.ElseActs[0].Line, "BREAK");
            return;
        }
        if (part.Else >= 0) lines.InsertRange(part.Else + 1, [message]);
        else lines.InsertRange(Trim(lines, part), ["#ELSEACT", message]);
    }

    /// <summary>
    /// 工具写的「不行，要：…」后面有别的段才写 BREAK。停下的记号引擎要到下一段才清，
    /// 写在最后一段就留在这一页上，下一个人点了没反应。
    /// </summary>
    public static List<string> Tidy(IReadOnlyList<string> body)
    {
        var lines = body.ToList();
        Settle(lines);
        return lines;
    }

    private static void Settle(List<string> lines)
    {
        var parts = Split(lines);
        for (int i = parts.Count - 1; i >= 0; i--)
        {
            var acts = parts[i].ElseActs;
            if (!acts.Any(a => lines[a.Line].StartsWith(AutoMessage))) continue;
            bool stops = acts.Any(a => Is(a.Tokens, "BREAK"));
            // 写在最前面：传送的地图名写错时，引擎从那一行起后面的都不做，BREAK 在后面就停不下来
            if (i < parts.Count - 1 && !stops) lines.Insert(acts[0].Line, "BREAK");
            else if (i == parts.Count - 1 && acts.FirstOrDefault(a => Is(a.Tokens, "BREAK")) is { Tokens: not null } stop) lines.RemoveAt(stop.Line);
        }
    }

    // ---------------- 检查 ----------------

    /// <summary>查不到的几种，报「没查出问题」的时候一起说。</summary>
    public static readonly string[] Blind =
    [
        "跳去别的文件里的页，或者过一会儿才跳的（DELAYGOTO、TIMERECALL），那边给什么看不到",
        "数字写成变量的，比如 <$STR(N1)>，够不够看不出来",
        "「领过了」查的数写反了，或者别的地方又把它改回去",
        "同一份脚本复制给几个 NPC 用，「每人只领一次」是几个 NPC 合起来一次",
        "价钱定得合不合适，比如扣 1 金币给一把好武器",
    ];

    /// <summary>一样能扣能给的东西。引擎里同一样有好几种写法，换成同一个名字来比。</summary>
    private static (string Key, string Name, bool Take, string? Amount)? Trade(string[] t)
    {
        string command = t[0].ToUpperInvariant();
        string One(int index) => Word(t, index).Length > 0 ? Word(t, index) : "1";
        return command switch
        {
            "TAKEGOLD" or "GIVEGOLD" => ("金币", "金币", command[0] == 'T', Word(t, 1)),
            "TAKECREDIT" or "GIVECREDIT" => ("元宝", "元宝", command[0] == 'T', Word(t, 1)),
            "TAKEPEARLS" or "GIVEPEARLS" => ("珍珠", "珍珠", command[0] == 'T', Word(t, 1)),
            "TAKEGUILDGOLD" or "GIVEGUILDGOLD" => ("行会金币", "行会金币", command[0] == 'T', Word(t, 1)),
            "TAKECURRENCY" or "GIVECURRENCY" or "减货币" or "加货币" => ("货币" + Word(t, 1).ToUpperInvariant(), Word(t, 1), command[0] is 'T' or '减', Word(t, 2)),
            "GAMEGOLDEX" when Word(t, 1) is "-" or "+" => ("GAMEGOLDEX", "GAMEGOLDEX", Word(t, 1) == "-", Word(t, 2)),
            "TAKEITEM" or "TAKE" or "GIVEITEM" or "GIVE" or "GIVEEX" => ("物品" + Word(t, 1).ToUpperInvariant(), $"「{Word(t, 1)}」", command[0] == 'T', One(2)),
            "GIVEHP" or "GIVEMP" => null,
            _ when command.StartsWith("GIVE") => (command, command, false, null),
            _ => null
        };
    }

    /// <summary>条件查的是哪样东西。Enough 是条件成立才算够；反过来的（小于）是不成立才算够。</summary>
    private static (string Key, bool Enough, string Amount)? Holding(string[] t)
    {
        string command = t[0].ToUpperInvariant();
        if (command is "CHECKITEM") return ("物品" + Word(t, 1).ToUpperInvariant(), true, Word(t, 2).Length > 0 ? Word(t, 2) : "1");
        var (key, first) = command switch
        {
            "CHECKGOLD" => ("金币", 1),
            "CHECKCREDIT" => ("元宝", 1),
            "CHECKGUILDGOLD" => ("行会金币", 1),
            "CHECKGAMEGOLDEX" => ("GAMEGOLDEX", 1),
            "CHECKCURRENCY" or "检查货币" => ("货币" + Word(t, 1).ToUpperInvariant(), 2),
            _ => ("", 0)
        };
        if (first == 0)
        {
            // CHECKCALC <$GAMEGOLD> >= 100 这一类
            int at = Array.FindIndex(t, w => w.Contains("<$GAMEGOLD>", StringComparison.OrdinalIgnoreCase) || w.Contains("<$CREDIT>", StringComparison.OrdinalIgnoreCase));
            if (at < 0 || at + 2 >= t.Length) return null;
            (key, first) = (t[at].Contains("CREDIT", StringComparison.OrdinalIgnoreCase) ? "元宝" : "金币", at + 1);
        }
        string op = Word(t, first), amount = Word(t, first + 1);
        if (amount.Length == 0) (op, amount) = (">=", op);
        if (op is ">" or "<=") amount = long.TryParse(amount, out long n) ? (n + 1).ToString() : amount;
        return op is ">" or ">=" or "=" or "==" ? (key, true, amount) : op is "<" or "<=" ? (key, false, amount) : null;
    }

    /// <summary>记下来的是什么：旗标、存得住的变量、名单。临时变量下次就没了，不算。</summary>
    private static string? Recorded(string[] t)
    {
        string command = t[0].ToUpperInvariant(), first = Word(t, 1);
        if (command == "SET") return first;
        if (command == "CALCVAR") return Word(t, 2);
        if (command is "MOV" or "INC" or "DEC" or "CALC" or "MUL" or "DIV") return Regex.IsMatch(first, @"^([UTGA]\d+|[NS]\$.+)$", RegexOptions.IgnoreCase) ? first : null;
        if (command.StartsWith("ADD") && command.EndsWith("LIST")) return first;
        return null;
    }

    /// <summary>这一行会跳去哪几页。随机跳的每次只去其中一页，空的那个是哪页都没去。</summary>
    private static string[] Targets(string[] t)
    {
        string command = t[0].ToUpperInvariant();
        if (command is "GOTO" or "CALLEX" or "CALL" or "LOOPGOTO" or "ETLOOPGOTO") return Word(t, 1).StartsWith('@') ? [Word(t, 1)] : [];
        if (command != "RANDOMGOTO") return [];
        var pages = Server.MirObjects.NPCSegment.GomRandomPairs(t);
        bool always = pages.Any(p => long.TryParse(p.Key, out long part) && Number(t, 1) <= part);
        return [.. pages.Select(p => p.Value).Distinct(StringComparer.OrdinalIgnoreCase), .. always ? Array.Empty<string>() : [""]];
    }

    private static readonly Dictionary<(string, bool), bool> Known = [];

    /// <summary>引擎不认识的行会悄悄跳过，写在 #IF 里也不算条件，所以先去掉再走。</summary>
    private static List<Part> Real(IReadOnlyList<string> lines)
    {
        var parts = Split(lines);
        foreach (var part in parts)
        {
            part.Checks.RemoveAll(c => !Knows(lines[c.Line], false));
            part.Acts.RemoveAll(a => !Knows(lines[a.Line], true));
            part.ElseActs.RemoveAll(a => !Knows(lines[a.Line], true));
        }
        return parts;

        static bool Knows(string line, bool action)
        {
            lock (Known)
            {
                if (Known.TryGetValue((line, action), out bool known)) return known;
                if (Known.Count > 50_000) Known.Clear();
                return Known[(line, action)] = EngineHost.Instance.Understand(line, action) == null;
            }
        }
    }

    /// <summary>玩家走到某一步时，我们知道的事。</summary>
    private sealed record State(IReadOnlyDictionary<string, string> Held, IReadOnlyDictionary<string, long> Net, string Known, string Records, bool Took, string Gave, bool Bag, bool Stopped, IReadOnlyList<string> Next)
    {
        public string Mark => $"{string.Join(',', Held.OrderBy(h => h.Key, StringComparer.Ordinal))}|{string.Join(',', Net.OrderBy(h => h.Key, StringComparer.Ordinal))}|{Known}|{Records}|{Took}{Bag}{Stopped}|{Gave}|{string.Join(',', Next)}";
    }

    /// <summary>
    /// 找会白送的写法。把条件成立、不成立的每一条路都走一遍：扣之前要在这条路上查过够不够，
    /// 给了东西的路上要扣过，或者先查后记过。跳去本文件别的页时接着走。Line 是在这一页里的第几行。
    /// </summary>
    public static List<Problem> Check(IReadOnlyList<string> body, Func<string, IReadOnlyList<string>?>? pageOf = null)
    {
        var problems = new Dictionary<(int, string), Problem>();
        var unseen = new List<string>();
        bool tooMany = false, variable = false;

        void Warn(int line, string text, bool leak = true) =>
            problems.TryAdd((line, text), new Problem(Level.Warning, line, text) { Leak = leak });

        var start = new State(new Dictionary<string, string>(), new Dictionary<string, long>(), "", "", false, "", false, false, []);
        var recorded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> given = [], taken = [];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Gather(body, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        var ends = Walk(body, [start], -1, "", 0, new HashSet<string>());
        foreach (int line in ends.SelectMany(e => Parts(e.Gave)).Distinct().Select(int.Parse))
        {
            // 走到这一行、又没扣东西的每一条路，都要因为同一个「还没领过」才进得来，而且进来就记上。
            // 领过的人换条路也能走到，那就等于没记
            var paths = ends.Where(e => (!e.Took || Profit(e)) && Parts(e.Gave).Contains(line.ToString())).ToList();
            HashSet<string>? reasons = null;
            foreach (var path in paths)
            {
                var own = Parts(path.Known).Where(k => Parts(path.Records).Any(r => Mentions(k, r)));
                if (reasons == null) reasons = own.ToHashSet(); else reasons.IntersectWith(own);
            }
            if (reasons is { Count: 0 })
                Warn(line, paths.All(Profit)
                    ? "扣的都还回来了，给的比扣的多，玩家一直点就一直赚"
                    : "这里给了东西，可是有一种情况没扣也没记「领过了」就能走到，玩家可以一直点一直拿。用「条件」里的「每人只领一次」，或者加一样要扣的。不够的那一边记得 BREAK");
        }
        if (Real(body).LastOrDefault() is { } final && final.AllActs.LastOrDefault(a => Is(a.Tokens, "BREAK")) is { Tokens: not null } stop)
            Warn(stop.Line, "最后一段不要写 BREAK。停下的记号会留在这一页上，下一个人点了没反应。删掉这一行就行，后面没有别的段，本来就会停", false);
        if (unseen.Count > 0) problems.TryAdd((-1, ""), new Problem(Level.Info, Math.Max(0, unseen.Select(Find).Max()), $"跳去的 {string.Join("、", unseen.Distinct())} 不在这个文件里，那边给什么、扣没扣，没有一起算"));
        if (variable) problems.TryAdd((-2, ""), new Problem(Level.Info, 0, "有的数字写成了变量，够不够扣看不出来，要自己核一遍"));
        if (tooMany) Warn(0, "这一页的条件太多，走不完每一种情况，会不会白送没有查完", false);
        return problems.Values.OrderBy(p => p.Line).ToList();

        // 扣是扣了，可是扣掉的又原样给回来，还多给了别的
        static bool Profit(State end) => end.Took && end.Net.Values.All(n => n >= 0) && end.Net.Values.Any(n => n > 0);
        static string[] Parts(string set) => set.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        static string Add(string set, string one) => Parts(set).Contains(one) ? set : string.Join('\n', Parts(set).Append(one).Order(StringComparer.Ordinal));
        static IEnumerable<string> Own(string[] tokens) => tokens.Skip(1).Where(t => Regex.IsMatch(t, @"^[NS]\$\S+$", RegexOptions.IgnoreCase));
        static bool Mentions(string check, string key) => Regex.IsMatch(check, $@"(?<!\w){Regex.Escape(key)}(?!\w)", RegexOptions.IgnoreCase);

        // 这一页和跳去的页里会记下来的名字。只有查这些名字的条件才值得一路记着，不然页一长就走不完
        void Gather(IReadOnlyList<string> lines, HashSet<string> visited)
        {
            foreach (var (_, tokens) in Real(lines).SelectMany(p => p.AllActs))
            {
                if (Recorded(tokens) is { Length: > 0 } key) recorded.Add(key);
                if (Trade(tokens) is { } trade) (trade.Take ? taken : given).Add(trade.Key);
                foreach (string page in Targets(tokens))
                    if (visited.Add(page) && pageOf?.Invoke(page) is { } target) Gather(target, visited);
            }
        }

        // 扣掉的东西这几页里都不会再给回来，这条路就是付过钱的，后面给什么都不用再分开记
        State Settle(State s) => !s.Took || !s.Net.Any(n => n.Value < 0 && !given.Contains(n.Key)) ? s
            : s with { Net = new Dictionary<string, long> { ["付过"] = -1 }, Gave = "", Known = "", Records = "" };

        static bool IsJump(string[] tokens) => Targets(tokens).Length > 0;
        int Find(string page) => Enumerable.Range(0, body.Count).FirstOrDefault(i => body[i].Contains(page, StringComparison.OrdinalIgnoreCase));

        // from 是从哪一行跳过来的，-1 就是这一页自己
        List<State> Walk(IReadOnlyList<string> lines, List<State> states, int from, string via, int depth, IReadOnlySet<string> visited)
        {
            var parts = Real(lines);
            bool jumping = from >= 0 || parts.SelectMany(p => p.AllActs).Any(a => IsJump(a.Tokens));
            for (int at = 0; at < parts.Count; at++)
            {
                var part = parts[at];
                // 后面不会再扣的东西，够不够就不用记着了。跳是这一页跑完才跳，有跳的就都留着
                var later = jumping ? taken : parts.Skip(at + 1).SelectMany(p => p.AllActs).Select(a => Trade(a.Tokens)).Where(t => t is { Take: true }).Select(t => t!.Value.Key).ToHashSet();
                var next = new Dictionary<string, State>();
                foreach (var state in states)
                {
                    if (state.Stopped) { next.TryAdd(state.Mark, state); continue; }
                    foreach (bool pass in part.Checks.Count > 0 ? new[] { true, false } : [true])
                    {
                        var after = Act(pass ? part.Acts : part.ElseActs, Learn(state, part, pass), from, via);
                        after = Settle(after) with { Held = after.Held.Where(h => later.Contains(h.Key)).ToDictionary() };
                        next.TryAdd(after.Mark, after);
                    }
                }
                states = [.. next.Values];
                int most = clock.ElapsedMilliseconds > 200 ? 20 : 3000;
                if (states.Count > most) { tooMany = true; states = [.. states.Take(most)]; }
            }

            var done = new Dictionary<string, State>();
            foreach (var state in states)
            {
                // GOTO 是这一页跑完才跳，前面写了 BREAK 也照样跳
                List<State> now = [state with { Next = [], Stopped = false }];
                foreach (string jump in state.Next)
                {
                    int at = int.Parse(jump[..jump.IndexOf(':')]);
                    string[] pages = jump[(jump.IndexOf(':') + 1)..].Split('|');
                    var after = new Dictionary<string, State>();
                    foreach (string page in pages)
                    {
                        var ended = now;
                        if (page.Length == 0 || visited.Contains(page.ToUpperInvariant())) { }
                        else if (depth >= 4 || pageOf?.Invoke(page) is not { } target) unseen.Add(page);
                        else
                            ended = Walk(target, now, from >= 0 ? from : at, $"跳到 {page} 以后，", depth + 1, visited.Append(page.ToUpperInvariant()).ToHashSet());
                        // 随机跳的，去哪一页各是一条路
                        foreach (var end in ended) after.TryAdd(end.Mark, end);
                    }
                    now = [.. after.Values];
                }
                foreach (var state2 in now) done.TryAdd(state2.Mark, state2);
            }
            return [.. done.Values];
        }

        State Learn(State state, Part part, bool pass)
        {
            var held = new Dictionary<string, string>(state.Held);
            bool bag = state.Bag;
            string outcomes = state.Known;
            // 这一页自己刚写过的数，再查就不是「上次领过没有」了
            string[] touched = Parts(state.Records);
            foreach (var (_, raw) in part.Checks)
            {
                bool not = Is(raw, "NOT") && raw.Length > 1;
                string[] tokens = not ? raw[1..] : raw;
                // 成立时每一条都成立；不成立时只有一条的那种才知道是哪条
                bool known = pass ? !part.Any || part.Checks.Count == 1 : part.Checks.Count == 1;
                if (!known) continue;
                bool holds = pass != not;
                if (tokens[0].Contains("BAG", StringComparison.OrdinalIgnoreCase)) bag = true;
                if (Holding(tokens) is { } have) { if (have.Enough == holds) held[have.Key] = have.Amount; }
                else if (string.Join(' ', tokens) is var text && recorded.Any(r => Mentions(text, r) && !touched.Contains(r) && !touched.Contains("?" + r))) outcomes = Add(outcomes, (holds ? "是 " : "否 ") + string.Join(' ', tokens));
            }
            return state with { Held = held, Bag = bag, Known = outcomes };
        }

        State Act(List<(int Line, string[] Tokens)> acts, State state, int from, string via)
        {
            var held = new Dictionary<string, string>(state.Held);
            var net = new Dictionary<string, long>(state.Net);
            var jumps = state.Next.ToList();
            bool took = state.Took, stopped = false;
            string gave = state.Gave, records = state.Records;
            foreach (var (row, tokens) in acts)
            {
                int line = from >= 0 ? from : row;
                string command = tokens[0].ToUpperInvariant();
                if (Trade(tokens) is { } trade)
                {
                    bool exact = long.TryParse(trade.Amount, out long amount);
                    if (!exact && trade.Amount?.Contains('<') == true) variable = true;
                    if (trade.Take)
                    {
                        if (trade.Key == "珍珠" && !held.ContainsKey(trade.Key)) Warn(line, $"{via}引擎没有查珍珠够不够的条件。不够的人会停在这一行，只在聊天栏看到一句收取失败。前面已经给的收不回来，后面别的段照样执行");
                        else if (!held.TryGetValue(trade.Key, out var have)) Warn(line, $"{via}扣{trade.Name}以前，有一种情况没有查够不够就走到这里。不够的人会停在这一行，只在聊天栏看到一句收取失败。前面已经给的收不回来，后面别的段照样执行");
                        else if (exact && long.TryParse(have, out long left))
                        {
                            if (left < amount) Warn(line, $"{via}{trade.Name}查的数不够扣，还差 {amount - left}。身上刚好在这中间的人会停在这一行，只在聊天栏看到一句收取失败");
                            held[trade.Key] = Math.Max(0, left - amount).ToString();
                        }
                        took = true;
                    }
                    else
                    {
                        gave = Add(gave, line.ToString());
                        if (trade.Key.StartsWith("物品") && !state.Bag && $"{via}给物品以前没有查背包。背包满了会寄到邮箱，玩家要自己去领" is var note)
                            problems.TryAdd((line, note), new Problem(Level.Info, line, note));
                    }
                    // 数目看不出来的，不拿来比谁多谁少
                    net[trade.Key] = net.GetValueOrDefault(trade.Key) + (exact ? trade.Take ? -amount : amount : trade.Take ? -1_000_000_000 : 0);
                    continue;
                }
                if (Recorded(tokens) is { Length: > 0 } key)
                {
                    records = Add(records, key);
                    continue;
                }
                // 收走背包里一批装备、收走框里的东西这一类，收了多少由命令自己算
                if (command.StartsWith("TAKE") || command.StartsWith("DELITEM")) { took = true; net["收走"] = -1; continue; }
                if (command == "BREAK") { stopped = true; continue; }
                foreach (string name in Own(tokens)) records = Add(records, "?" + name);
                if (command is "CALLEX" or "CALL" && pageOf?.Invoke(Word(tokens, 1)) is { } called)
                    foreach (string name in Real(called).Where(p => p.Checks.Count == 0).SelectMany(p => p.Acts).SelectMany(a => Own(a.Tokens))) records = Add(records, "?" + name);
                if (IsJump(tokens)) jumps.Add($"{line}:{string.Join('|', Targets(tokens))}");
            }
            return state with { Held = held, Net = net, Records = records, Took = took, Gave = gave, Stopped = stopped, Next = jumps };
        }
    }
}
