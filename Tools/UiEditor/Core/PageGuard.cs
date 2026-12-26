// SPDX-License-Identifier: GPL-3.0-only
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
/// 按钮那一页里收钱、收东西、给东西的先后。引擎扣不够的时候不会停下，只扣掉剩下的那些，后面照给，
/// 所以一定要先查够不够。插入时自动把这几行放对，写错了也能指出来。
/// </summary>
public static class PageGuard
{
    private const string AutoMessage = "LOCALMESSAGE \"不行，要：";
    private static readonly (string Take, string Check, string Name)[] Money = [("TAKEGOLD", "CHECKGOLD", "金币"), ("TAKECREDIT", "CHECKCREDIT", "元宝")];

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
    public static (List<string> Lines, int Row) Insert(IReadOnlyList<string> body, int row, Snippet item, string page)
    {
        var lines = body.ToList();
        string name = new(page.Where(c => char.IsLetterOrDigit(c) || c == '_').ToArray());
        string? action = item.Line?.Replace("{页}", name), check = item.Check?.Replace("{页}", name);
        while (lines.Count > 0 && lines[^1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
        row = Math.Clamp(row, 0, Math.Max(0, lines.Count - 1));
        if (lines.Count == 0) lines.Add("#ACT");

        Part Here() => Split(lines).Last(p => p.Start <= row || p.Start == 0);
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
        if (part.ElseActs.Count > 0) return;
        if (part.Else >= 0) lines.InsertRange(part.Else + 1, [message, "BREAK"]);
        else lines.InsertRange(Trim(lines, part), ["#ELSEACT", message, "BREAK"]);
    }

    // ---------------- 检查 ----------------

    /// <summary>找会白送的写法。Line 是在这一页里的第几行。</summary>
    public static List<Problem> Check(IReadOnlyList<string> body)
    {
        var problems = new List<Problem>();
        var parts = Split(body);
        void Warn(int line, string text) => problems.Add(new Problem(Level.Warning, line, text) { Leak = true });

        for (int n = 0; n < parts.Count; n++)
        {
            var part = parts[n];
            foreach (var (take, check, name) in Money)
                foreach (bool alternate in new[] { false, true })
                {
                    var takes = (alternate ? part.ElseActs : part.Acts).Where(a => Is(a.Tokens, take)).ToList();
                    if (takes.Count == 0) continue;
                    var own = part.Checks.Where(c => Is(c.Tokens, check)).ToList();
                    Judge(part, n, takes, own, name, alternate, $"<${(name == "金币" ? "GAMEGOLD" : "CREDIT")}>", check);
                }
            foreach (var group in part.AllActs.Where(a => Is(a.Tokens, "TAKEITEM")).GroupBy(a => (Name: Word(a.Tokens, 1).ToUpperInvariant(), Else: part.ElseActs.Contains(a))))
            {
                var own = part.Checks.Where(c => Is(c.Tokens, "CHECKITEM") && Word(c.Tokens, 1).Equals(group.Key.Name, StringComparison.OrdinalIgnoreCase)).ToList();
                Judge(part, n, group.ToList(), own, $"「{Word(group.First().Tokens, 1)}」", group.Key.Else, null, "CHECKITEM");
            }
        }

        var acts = parts.SelectMany(p => p.AllActs).OrderBy(a => a.Line).ToList();
        var gives = acts.Where(a => a.Tokens[0].ToUpperInvariant() is "GIVEITEM" or "GIVEGOLD" or "GIVECREDIT" or "GIVEEXP").ToList();
        // 扣过、记过、改过变量的都算有数。只说话、只动界面的不算
        bool counted = acts.Any(a => !gives.Contains(a) && !IsHarmless(a.Tokens[0]));
        if (gives.Count > 0 && !counted)
            Warn(gives[0].Line, "只给东西，没有扣，也没有记「领过了」，玩家可以一直点一直拿。用「条件」里的「每人只领一次」，或者加一样要扣的");
        if (gives.FirstOrDefault(a => Is(a.Tokens, "GIVEITEM")) is { Tokens: not null } first &&
            !parts.SelectMany(p => p.Checks).Any(c => c.Tokens[0].Contains("BAG", StringComparison.OrdinalIgnoreCase)))
            problems.Add(new Problem(Level.Warning, first.Line, "给物品以前没有查背包。背包满了就给不进去，扣掉的也不会退"));
        return problems;

        void Judge(Part part, int n, List<(int Line, string[] Tokens)> takes, List<(int Line, string[] Tokens)> own, string name, bool alternate, string? variable, string check)
        {
            int at = takes[0].Line;
            long? sum = takes.Aggregate((long?)0, (all, t) => all + (Is(t.Tokens, "TAKEITEM") ? Number(t.Tokens, 2) : Number(t.Tokens, 1)));
            if (own.Count == 0)
            {
                // 前面的段查过，不够就停下或跳走，也行
                bool Mentions((int Line, string[] Tokens) c) => Is(c.Tokens, check) && (check != "CHECKITEM" || Word(c.Tokens, 1).Equals(Word(takes[0].Tokens, 1), StringComparison.OrdinalIgnoreCase)) || variable != null && c.Tokens.Any(t => t.Contains(variable, StringComparison.OrdinalIgnoreCase));
                bool earlier = parts.Take(n).Any(p => p.Checks.Any(Mentions) && p.AllActs.Any(a => Is(a.Tokens, "BREAK") || Is(a.Tokens, "GOTO")));
                if (!earlier && !part.Checks.Any(Mentions))
                    Warn(at, $"扣{name}以前没有查够不够。不够的人只扣掉身上剩的，后面照样执行，等于白送");
                return;
            }
            if (part.Any && part.Checks.Count > 1) { Warn(at, $"这一段是「满足几条就行」，{name}不够的人也可能进来，等于白送"); return; }
            bool isItem = check == "CHECKITEM";
            var less = own.Where(c => !isItem && Word(c.Tokens, 1).StartsWith('<')).ToList();
            var more = own.Except(less).ToList();
            var right = alternate ? less : more;
            if (right.Count == 0) { Warn(at, $"条件写反了，{name}不够的时候反而会扣，等于白送"); return; }
            long? known = right.Max(c => isItem && c.Tokens.Length < 3 ? 1 : Number(c.Tokens, 2) + (!isItem && Word(c.Tokens, 1) is ">" or "<=" ? 1 : 0));
            if (sum != null && known != null && known < sum) Warn(at, $"只查了{name} {known}，却要扣 {sum}。身上在这中间的人扣不够也能拿到");
        }
    }

    private static bool IsHarmless(string command) => command.ToUpperInvariant() is
        "LOCALMESSAGE" or "GLOBALMESSAGE" or "SENDMSG" or "SENDCENTERMSG" or "BREAK" or "PLAYSOUND" ||
        command.StartsWith("UI", StringComparison.OrdinalIgnoreCase);
}
