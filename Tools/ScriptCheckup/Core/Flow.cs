// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.RegularExpressions;

namespace ScriptCheckup;

/// <summary>执行到某一行时，一定已经成立（或者一定不成立）的一条判断。</summary>
public readonly record struct Fact(Command Check, bool Holds)
{
    /// <summary>查的时候，前面已经走过几段。那以后扣掉的要从查到的数里减。</summary>
    public int Born { get; init; }

    private static readonly HashSet<string> Operators = [">", "<", ">=", "<=", "=", "==", "!=", "<>"];

    /// <summary>“名字 比较符 数”这一类判断拆开。CHKVAR HUMAN 名字 > 1 的名字带上 HUMAN。</summary>
    public (string Subject, string Op, string Value)? Comparison
    {
        get
        {
            var (name, args) = (Check.Name, Check.Args);
            if (name is "EQUAL" or "LARGE" or "SMALL" && args.Length >= 2) return (args[0], name == "EQUAL" ? "=" : name == "LARGE" ? ">" : "<", args[1]);
            int at = Array.FindIndex(args, Operators.Contains);
            if (at < 0 || at + 1 >= args.Length) return null;
            string subject = at == 0 ? "" : string.Join(' ', args[..at]);
            return (subject, args[at], args[at + 1]);
        }
    }

    /// <summary>这条判断保证了“至少是多少”。写的是变量就给出变量名。</summary>
    public (long? Number, string Text)? AtLeast => Bound(low: true);
    public (long? Number, string Text)? AtMost => Bound(low: false);

    private (long?, string)? Bound(bool low)
    {
        if (Comparison is not { } c) return null;
        string op = c.Op;
        if (!Holds) op = op switch { ">" => "<=", "<" => ">=", ">=" => "<", "<=" => ">", "=" or "==" => "!=", _ => "=" };
        int more = op switch { ">=" when low => 0, ">" when low => 1, "<=" when !low => 0, "<" when !low => -1, "=" or "==" => 0, _ => int.MinValue };
        if (more == int.MinValue) return null;
        string value = Flow.Variable(c.Value);
        return long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number) ? (number + more, value) : (null, value);
    }
}

/// <summary>一条动作，连同执行到它时已经成立的判断。</summary>
public sealed record Step(Page Page, Segment Segment, List<Command> List, int Index, IReadOnlyList<Fact> Facts)
{
    /// <summary>走到这一段以前，前面每一段里可能已经执行过的动作；一段里的两边只会走一边。</summary>
    public IReadOnlyList<(List<Command> Yes, List<Command> No)> Earlier { get; init; } = [];

    public Command Command => List[Index];
    public IEnumerable<Command> Before => List.Take(Index);
    public IEnumerable<Command> After => List.Skip(Index + 1);
}

/// <summary>算每一行动作执行时有哪些判断一定成立，以及页和页之间怎么跳。</summary>
public sealed class Flow
{
    public Script Script { get; }
    public List<Step> Steps { get; } = [];
    private readonly Dictionary<Page, List<Fact>> _entry = [];
    private readonly ILookup<string, Page> _into;

    /// <summary>“&lt;$STR(U1)&gt;”“%U1”“"U1"” 都看成 U1，方便比较是不是同一个变量。</summary>
    public static string Variable(string text)
    {
        text = text.Trim().Trim('"');
        var m = Regex.Match(text, @"^<\$STR\((?<v>[^)]*)\)>$", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups["v"].Value.ToUpperInvariant() : text.StartsWith('%') && Regex.IsMatch(text, @"^%[A-Za-z]\d+$") ? text[1..].ToUpperInvariant()
            : Regex.IsMatch(text, @"^[A-Za-z]\d+$") ? text.ToUpperInvariant() : text;
    }

    /// <summary>写死的数，不是变量也不是标记。</summary>
    public static bool IsConstant(string text) => !text.Contains("<$") && !text.Contains('%') && !Regex.IsMatch(text.Trim('"'), @"^([A-Za-z]\d+|[NSns]\$.+)$");

    public Flow(Script script)
    {
        Script = script;
        _into = script.Pages.SelectMany(p => p.Targets.Select(t => (Page: p, Target: t))).ToLookup(x => x.Target, x => x.Page, StringComparer.OrdinalIgnoreCase);
        foreach (var page in script.Pages) Walk(page, record: true);
    }

    /// <summary>这一页开头就成立的判断：只有靠 GOTO 才能来的页，跳过来的地方查过的也算数。</summary>
    private List<Fact> Entry(Page page, HashSet<Page> visiting)
    {
        if (_entry.TryGetValue(page, out var known)) return known;
        // 往回看三层就够了，再远的当成没查过
        if (visiting.Count > 2 || !visiting.Add(page)) return [];
        List<Fact>? common = null;
        bool open = page.Name.StartsWith("@_") || page.Name.Equals("@Main", StringComparison.OrdinalIgnoreCase);
        foreach (var from in _into[page.Key])
        {
            if (open) break;
            var jumps = Walk(from, record: false, visiting).Where(s => Jumps(s.Command, page)).ToList();
            // 按钮、延时跳转：点的时候情况可能已经变了，前面查过的不算
            if (jumps.Count == 0 || ClickableFrom(from, page)) { open = true; break; }
            foreach (var step in jumps)
                common = common == null ? step.Facts.ToList() : common.Where(f => step.Facts.Any(g => g.Holds == f.Holds && g.Check.ToString() == f.Check.ToString())).ToList();
        }
        visiting.Remove(page);
        var result = open || common == null ? [] : common;
        if (visiting.Count == 0) _entry[page] = result;
        return result;
    }

    /// <summary>当场跳过去的，不隔时间。</summary>
    private static bool Jumps(Command command, Page page) => command.Name is "GOTO" or "LOOPGOTO" or "CALLEX" or "RANDOMGOTO" or "GOTOLABEL" or "ETLOOPGOTO" &&
        command.Args.Any(a => Target(a).Equals(page.Name, StringComparison.OrdinalIgnoreCase));

    private static bool ClickableFrom(Page from, Page page)
    {
        string name = page.Name;
        bool In(string text) => Regex.IsMatch(text, Regex.Escape(name) + @"(?![\p{L}\p{N}_])", RegexOptions.IgnoreCase);
        return from.Segments.Any(s => s.Say.Concat(s.ElseSay).Any(l => In(l.Text)) || s.Acts.Concat(s.ElseActs).Any(c => !Jumps(c, page) && In(c.Line.Text)));
    }

    public static string Target(string text) => text.Trim('"', '[', ']').Split('(')[0];

    private List<Step> Walk(Page page, bool record, HashSet<Page>? visiting = null)
    {
        var steps = new List<Step>();
        var facts = new List<Fact>(Entry(page, visiting ?? []).Select(f => f with { Born = 0 }));
        var earlier = new List<(List<Command>, List<Command>)>();
        foreach (var segment in page.Segments)
        {
            // 引擎扔掉的判断等于没写，不能算数
            var checks = segment.Checks.Where(c => c.Verdict is Verdict.Taken or Verdict.Complained).ToList();
            var yes = segment.Need == 0 || checks.Count == 1 ? checks.Select(c => new Fact(c, !c.Not)).ToList() : [];
            var no = segment.Need == 1 ? checks.Select(c => new Fact(c, c.Not)).ToList() : checks.Count == 1 ? [new Fact(checks[0], checks[0].Not)] : [];
            yes = yes.ConvertAll(f => f with { Born = earlier.Count });
            no = no.ConvertAll(f => f with { Born = earlier.Count });
            var before = earlier.ToList();
            Add(segment.Acts, [.. facts, .. yes]);
            Add(segment.ElseActs, [.. facts, .. no]);
            // 一边写了 BREAK，能走到下面的就是另一边
            if (Stops(segment.ElseActs)) facts.AddRange(yes);
            if (Stops(segment.Acts)) facts.AddRange(no);
            earlier.Add((Stops(segment.Acts) ? [] : segment.Acts, Stops(segment.ElseActs) ? [] : segment.ElseActs));

            void Add(List<Command> list, List<Fact> known)
            {
                for (int i = 0; i < list.Count; i++) steps.Add(new Step(page, segment, list, i, known) { Earlier = before });
            }
        }
        if (record) Steps.AddRange(steps);
        return steps;
    }

    private static bool Stops(List<Command> list) => list.Any(c => c.Name == "BREAK");
}
