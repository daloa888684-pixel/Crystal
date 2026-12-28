// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;

namespace ScriptCheckup;

public sealed partial class Rules
{
    // ---------------- 不花钱、也没记“领过了”，可以一直点一直拿 ----------------
    // 走法和界面编辑器（Tools/UiEditor 的 PageGuard）一样：条件成立、不成立的每一条路都走一遍，
    // 给了东西的路上要扣过，或者先查后记过。两边要改一起改，测试里拿假玩家连点来对。

    private static readonly HashSet<string> Valuables = [.. ItemGives, "GIVESTATEITEM", "BONUSPOINT", "GIVEGOLD", "GIVECREDIT", "GIVEPEARLS", "GIVECURRENCY", "加货币", "GIVEEXP", "GIVEGUILDGOLD"];

    /// <summary>玩家走到某一步时，我们知道的事。Known 是查过的条件，Records 是记下来的名字，Gave 是给过东西的行。</summary>
    private sealed record Path(bool Took, bool Left, bool Stopped, string Known, string Records, string Gave, string Net, string Next)
    {
        /// <summary>前面查过钱或者东西够不够。</summary>
        public bool Asked { get; init; }
        /// <summary>有一次没查够不够就扣，身上没有的人等于没扣。</summary>
        public bool Shaky { get; init; }
        /// <summary>各样钱和东西，这时候身上最少有多少、最多有多少。只记会收、收不够又会停的那几样。</summary>
        public string Stock { get; init; } = "";
        /// <summary>哪一行没收够，那一段停在了那里。</summary>
        public string Failed { get; init; } = "";

        public const long Endless = long.MaxValue / 4;
        public (long Least, long Most) Has(string key)
        {
            foreach (string part in Parts(Stock)) if (part.Split('\t') is var p && p[0] == key) return (long.Parse(p[1]), long.Parse(p[2]));
            return (0, Endless);
        }
        public Path Holding(string key, long least, long most) => (least, most) == Has(key) ? this : this with
            { Stock = string.Join('\n', Parts(Stock).Where(p => p.Split('\t')[0] != key).Append($"{key}\t{Math.Clamp(least, 0, Endless)}\t{Math.Clamp(most, 0, Endless)}").Order(StringComparer.Ordinal)) };

        public static string Add(string set, string one) => Parts(set).Contains(one) ? set : string.Join('\n', Parts(set).Append(one).Order(StringComparer.Ordinal));
        public static string[] Parts(string set) => set.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        public string With(string key, long amount)
        {
            var net = Sums();
            net[key] = net.GetValueOrDefault(key) + amount;
            return string.Join('\n', net.OrderBy(n => n.Key, StringComparer.Ordinal).Select(n => $"{n.Key}\t{n.Value}"));
        }
        private Dictionary<string, long> Sums() => Parts(Net).Select(n => n.Split('\t')).ToDictionary(n => n[0], n => long.Parse(n[1]));
        /// <summary>扣是扣了，可是扣掉的又原样给回来，还多给了。</summary>
        public bool Profit => Swaps || Took && Sums() is var net && net.Values.All(n => n >= 0) && net.Values.Any(n => n > 0);
        /// <summary>单走一次是亏的，和这一页另一种走法来回换着走就赚。</summary>
        public bool Swaps { get; init; }

        /// <summary>两种走法各走一次，合起来样样不亏、还有多的。</summary>
        public static bool Beats(Path one, Path two)
        {
            var sum = one.Sums();
            foreach (var (key, amount) in two.Sums()) sum[key] = sum.GetValueOrDefault(key) + amount;
            return sum.Values.All(n => n >= 0) && sum.Values.Any(n => n > 0);
        }

        /// <summary>两种走法各走几次，合起来样样不亏、还有多的。比如这一边一百金币换两个元宝，那一边一个元宝换六十金币。</summary>
        public static bool Pay(Path one, Path two)
        {
            var (a, b) = (one.Sums(), two.Sums());
            // 走法一每走 times 次，走法二走一次：先算 times 最少、最多能是多少
            double low = 0, high = double.PositiveInfinity;
            var keys = a.Keys.Union(b.Keys).Select(k => (A: (double)a.GetValueOrDefault(k), B: (double)b.GetValueOrDefault(k))).ToList();
            foreach (var (x, y) in keys)
                if (x > 0) low = Math.Max(low, -y / x);
                else if (x < 0) high = Math.Min(high, y / -x);
                else if (y < 0) return false;
            if (low > high || high <= 0) return false;
            double times = double.IsInfinity(high) ? low + 1 : (low + high) / 2;
            return times > 0 && keys.Any(k => k.A * times + k.B > 1e-6);
        }
    }

    /// <summary>给的是值钱的东西。给别人的也算：两个小号站一起，一样能一直拿。</summary>
    private static bool Worth(Command c) => Signed(c) ? c.Arg(0) == "+" :
        Bare(c) is var name && Valuables.Contains(name) && (name != "BONUSPOINT" || c.Arg(0).StartsWith('+'));

    /// <summary>给和扣的是哪一样，多少。写成变量的算不出来，给的当 0，扣的当很多。自己的和别人的算在一起：扣自己的给别人，两边加起来没有多。</summary>
    private (string Key, bool Take, long Amount)? Trade(Command c)
    {
        string name = Bare(c);
        bool take = name.StartsWith("TAKE") || name == "减货币" || SignedTake(c);
        (string Key, string Amount)? trade = name switch
        {
            "GIVEEXP" => ("经验", c.Arg(0)),
            "CHANGEEXP" when Signed(c) => ("经验", c.Arg(1)),
            _ when Signed(c) => ("货币" + (CurrencyKey(c) ?? c.Name), c.Arg(1)),
            "TAKEGOLD" or "GIVEGOLD" => ("金币", c.Arg(0)),
            "TAKECREDIT" or "GIVECREDIT" => ("元宝", c.Arg(0)),
            "TAKEPEARLS" or "GIVEPEARLS" => ("珍珠", c.Arg(0)),
            "TAKEGUILDGOLD" or "GIVEGUILDGOLD" => ("行会金币", c.Arg(0)),
            "TAKECURRENCY" or "GIVECURRENCY" or "减货币" or "加货币" => ("货币" + (CurrencyKey(c) ?? c.Arg(0)), c.Arg(1)),
            "TAKE" or "TAKEITEM" or "GIVE" or "GIVEITEM" => ("物品" + (_engine.HasDatabase && _engine.Item(c.Arg(0)) is { } item ? item.Name : c.Arg(0).ToUpperInvariant()), c.Args.Length > 1 ? c.Arg(1) : "1"),
            _ when Worth(c) => (name, "1"),
            _ when Takes.Contains(name) => ("收走", "1"),
            _ => null,
        };
        if (trade is not { } t) return null;
        return (t.Key, take || Takes.Contains(name), Number(t.Amount, out long amount) ? take ? -amount : amount : take ? -1_000_000_000 : 0);
    }

    /// <summary>收不够就停的一行：收哪一样、要多少。算不出要多少的是空，写错了怎么都收不到的是 -1。</summary>
    private (string Key, long? Need)? Due(Command c)
    {
        if (c.Engine.Any(Unusable)) return ("收走", -1);
        if (!Halts(c) || Trade(c) is not { } trade) return null;
        if (Price(c) is not var (subject, amount, _, _)) return (trade.Key, Number(c.Arg(0), out long some) ? some : null);
        if (Number(amount, out long need)) return (trade.Key, need < 0 || Unknown() ? -1 : need);
        return (trade.Key, Flow.IsConstant(amount) || Unknown() ? -1 : null);

        bool Unknown() => c.Name is "TAKE" or "TAKEITEM" && _engine.HasDatabase && Flow.IsConstant(subject) && !subject.Contains('*') && !c.Engine.Any(e => e.Type.StartsWith("ClassicGom")) && _engine.Item(subject.Trim('"')) == null;
    }

    /// <summary>这条判断查的是哪一样够不够：比较符和数。数是变量就给空。</summary>
    private (string Op, long? Number)? Weighs(Command check, string key, Command take)
    {
        if (Price(take) is not var (subject, _, _, _))
            return Regex.IsMatch(Text(check), take.Name switch { "TAKEPEARLS" => "PEARL", "TAKEGUILDGOLD" => "GUILD.*GOLD|GOLD.*GUILD", "TAKEW" => "ITEM|G_", "TAKEMINE" => "MINE", "TAKECASTLEGOLD" => "CASTLEGOLD", _ => "ITEM|BOX|DLG|STORAGE" }, RegexOptions.IgnoreCase) ? (">=", null) : null;
        if (take.Name is "TAKE" or "TAKEITEM" && !Counted(check, subject))
        {
            if (!check.Args.Any(a => _engine.SameItem(a, subject) || !Flow.IsConstant(a) && Flow.Variable(a) == Flow.Variable(subject))) return null;
            return check.Name != "CHECKITEM" ? (">=", null) : (">=", check.Args.Length < 2 ? 1 : Number(check.Arg(1), out long some) ? some : null);
        }
        if (take.Name is not ("TAKE" or "TAKEITEM") && !About(check, take.Name, subject)) return null;
        return new Fact(check, true).Comparison is { } c ? (c.Op == "==" ? "=" : c.Op == "<>" ? "!=" : c.Op, Number(c.Value, out long number) ? number : null) : (">=", null);
    }

    /// <summary>
    /// 记下来的是什么：标志位、存得住的变量、名单、状态、定时器。临时变量下线就没了，不算。
    /// Op 是怎么记的：= 改成，+ 加，- 减，进 进了名单，出 出了名单，? 算不出来。
    /// </summary>
    private static (string Key, string Op, string Value)? Recorded(Command c)
    {
        string name = c.Name, first = c.Arg(0).Trim('"');
        static string Sign(string op) => op is "=" or "+" or "-" ? op : "?";
        if (name == "SET") return (first, "=", c.Arg(1));
        if (name is "GIVEBUFF" or "ADDCUSTOMBUFF") return (first, "进", "");
        if (name is "GETTIME" or "SETTIMER") return (first, "?", "");
        if (name == "CALCVAR") return (c.Arg(1), Sign(c.Arg(2)), c.Arg(3));
        if (name is "MOV" or "INC" or "DEC" or "CALC" or "MUL" or "DIV")
        {
            first = Flow.Variable(first);
            if (!Regex.IsMatch(first, @"^([UTGA]\d+|[NS]\$.+)$", RegexOptions.IgnoreCase)) return null;
            return name switch
            {
                "MOV" => (first, "=", c.Arg(1)),
                "INC" => (first, "+", c.Args.Length > 1 ? c.Arg(1) : "1"),
                "DEC" => (first, "-", c.Args.Length > 1 ? c.Arg(1) : "1"),
                "CALC" => (first, Sign(c.Arg(1)), c.Arg(2)),
                _ => (first, "?", ""),
            };
        }
        if ((name.StartsWith("ADD") || name.StartsWith("DEL")) && name.Contains("LIST")) return (first, name[0] == 'A' ? "进" : "出", "");
        return null;
    }

    private static bool Speaks(string check, string key) => Regex.IsMatch(check, $@"(?<![\w.\\/]){Regex.Escape(key)}(?![\w.\\/])", RegexOptions.IgnoreCase);

    private static string Text(Command check) => check.Name + " " + string.Join(' ', check.Args);

    /// <summary>known 是“是 CHECK [500] 0”“否 CHKVAR HUMAN 领过 == 0”这样的一条。记上以后它还成不成立；说不准的返回空。</summary>
    private static bool? Holds(string known, string[] record)
    {
        string[] words = known.Split(' ');
        if (words.Length < 3) return null;
        var (yes, name, op, value) = (words[0] == "是", words[1], record[1], Flow.Variable(record[2]));
        if (name == "CHECK") return op == "=" && words.Length == 4 ? (value == words[3]) == yes : null;
        if (op is "进" or "出") return name.StartsWith("CHECK") && (name.EndsWith("LIST") || name.EndsWith("BUFF")) && words.Length == 3 ? op == "进" == yes : null;
        if (Compared(words, record[0]) is not { } compared || value.Length == 0) return null;
        var (compare, want) = (yes ? compared.Op : Opposite(compared.Op), compared.Want);
        bool numbers = Number(want, out long right) & Number(value, out long amount);
        if (op == "=")
        {
            if (want.Equals(value, StringComparison.OrdinalIgnoreCase)) return compare is "=" or ">=" or "<=";
            // 自己刚改成 0，再和一个变量比相不相等：要的数量、价钱不会是 0
            if (value == "0" && !Flow.IsConstant(want) && compare is "=" or "!=") return compare == "!=";
            if (numbers) return compare switch { "=" => amount == right, "!=" => amount != right, ">" => amount > right, ">=" => amount >= right, "<" => amount < right, _ => amount <= right };
            return null;
        }
        if (op is "+" or "-" && amount == 0 && long.TryParse(value, out _)) return true; // 加了又减回来，等于没记
        if (op == "?" || !numbers || amount <= 0) return null;
        // 一直加，总有一天够得着上面的数；够不着的那一边就永远成立
        bool up = op == "+";
        return compare switch { "=" => false, ">" or ">=" => up, "<" or "<=" => !up, _ => true };
    }

    /// <summary>另一条路这样记过以后，known 能不能又成立。</summary>
    private static bool Restores(string known, string[] record)
    {
        string[] words = known.Split(' ');
        if (record[1] is not ("+" or "-") || Compared(words, record[0]) is not { } compared) return Holds(known, record) == true;
        string op = words[0] == "是" ? compared.Op : Opposite(compared.Op);
        bool up = record[1] == "+", number = Number(compared.Want, out long want);
        return op switch { "!=" => true, "=" => !number || !up || want > 0, ">" or ">=" => up, _ => !up };
    }

    /// <summary>变量在左边、比的数在右边的判断，拆出比较符和数。</summary>
    private static (string Op, string Want)? Compared(string[] words, string key)
    {
        string? op = words[1] switch { "EQUAL" => "=", "LARGE" => ">", "SMALL" => "<", _ => null };
        int at = op != null ? 2 : Array.FindIndex(words, 2, w => w is ">" or "<" or ">=" or "<=" or "=" or "==" or "!=" or "<>");
        if (at < 0) return null;
        string left = op != null ? words[2] : string.Join(' ', words[2..at]), right = at + 1 < words.Length ? string.Join(' ', words[(at + 1)..]) : "";
        op ??= words[at] switch { "==" => "=", "<>" => "!=", var same => same };
        return right.Length > 0 && Speaks(left, key) && !Speaks(right, key) ? (op, Flow.Variable(right)) : null;
    }

    private static string Opposite(string op) => op switch { "=" => "!=", "!=" => "=", ">" => "<=", ">=" => "<", "<" => ">=", _ => ">" };

    /// <summary>同一样东西在一条路上记了两次，合成一次。</summary>
    private static string[] Merge(string[]? before, (string Key, string Op, string Value) now)
    {
        if (before != null && now.Op is "+" or "-")
        {
            bool known = before![1] is "=" or "+" or "-" & long.TryParse(before[2], out long had) & long.TryParse(now.Value, out long change);
            if (!known) return [now.Key, "?", ""];
            long sum = (before[1] == "-" ? -had : had) + (now.Op == "-" ? -change : change);
            return before[1] == "=" ? [now.Key, "=", sum.ToString()] : [now.Key, sum >= 0 ? "+" : "-", Math.Abs(sum).ToString()];
        }
        return [now.Key, now.Op, now.Value];
    }

    private static IEnumerable<string[]> Records(Path path) => Path.Parts(path.Records).Select(r => r.Split('\t'));

    /// <summary>
    /// 只能走有限次的那些路：靠一条“还没领过”才进得来，进来就记上，下次就不成立了，而且没有别的路能一直把它改回去。
    /// 路很多，查过什么、记了什么一样的归成一组算。
    /// </summary>
    private static HashSet<Path> Once(List<Path> free, IEnumerable<Path> shaky)
    {
        var groups = free.GroupBy(p => (p.Known, p.Records)).Select(g => (Paths: g.ToList(), Records: Records(g.First()).ToList(), Known: Path.Parts(g.Key.Known))).ToList();
        // 没查就扣的路，一分钱没有的人也能走，照样可能把“领过了”改回去
        var others = shaky.Select(p => p.Records).Distinct().Select(r => Path.Parts(r).Select(x => x.Split('\t')).ToList()).ToList();
        var facts = groups.SelectMany(g => g.Known).Distinct().ToList();
        // 有的路减、有的路加，来回倒就又回到原来的数
        var lowered = groups.SelectMany(g => g.Records).Where(r => r[1] == "-").Select(r => r[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var asked = new Dictionary<(string, string), (bool Reason, bool Undoes)>();
        (bool Reason, bool Undoes) Ask(string fact, string[] record)
        {
            if (asked.TryGetValue((fact, string.Join('\t', record)), out var answer)) return answer;
            return asked[(fact, string.Join('\t', record))] = Speaks(fact, record[0]) ? (Holds(fact, record) != true, Restores(fact, record) || record[1] == "+" && lowered.Contains(record[0]) && Holds(fact, record) == false) : (false, false);
        }
        var reasons = groups.ConvertAll(g => g.Known.Where(k => g.Records.Any(r => Ask(k, r).Reason)).ToList());
        var undone = groups.ConvertAll(g => facts.Where(k => g.Records.Any(r => Ask(k, r).Undoes)).ToHashSet());
        var always = facts.Where(k => others.Any(o => o.Any(r => Ask(k, r).Undoes))).ToHashSet();
        var limited = new HashSet<int>();
        for (bool more = true; more;)
        {
            more = false;
            for (int i = 0; i < groups.Count; i++)
            {
                if (limited.Contains(i) || !reasons[i].Any(k => !always.Contains(k) && !Enumerable.Range(0, groups.Count).Any(o => o != i && !limited.Contains(o) && undone[o].Contains(k)))) continue;
                limited.Add(i);
                more = true;
            }
        }
        return limited.SelectMany(i => groups[i].Paths).ToHashSet();
    }

    /// <summary>跳去同一个文件里的哪一页。DELAYGOTO 过几秒才跳，拿到的东西一样算。</summary>
    private Page? Jump(Command c)
    {
        string to = c.Name is "GOTO" or "CALLEX" or "LOOPGOTO" ? c.Arg(0) : c.Name == "DELAYGOTO" ? c.Arg(1) : "";
        return to.Trim('"', '[').StartsWith('@') ? Named(Flow.Target(to)) : null;
    }
    private Page? Named(string page) => _script.Find("[" + page + "]") ?? _script.Pages.FirstOrDefault(p => p.Name.Split('(')[0].Equals(page.Split('(')[0], StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 普通玩家想点几次就点几次的页：对话里的按钮、窗口和常驻图标上的按钮、自己打字就能叫的 @命令。
    /// 只给管理员看的按钮不算。双击物品的页不算，物品引擎已经收走了。
    /// </summary>
    private HashSet<Page> Open()
    {
        static bool Typed(Page p) => p.Name.StartsWith("@_CUSTOMCOMMAND(", StringComparison.OrdinalIgnoreCase);
        var buttons = _script.Pages.Where(p => HowOften(p) != null && _script.Kind != ScriptKind.Called ? p.Reachable : _script.Kind == ScriptKind.Default ? p.Reachable && Typed(p) : p.Name.Equals("@Main", StringComparison.OrdinalIgnoreCase)).ToHashSet();
        var open = new HashSet<Page>();
        var queue = new Queue<Page>(buttons.Concat(_script.Pages.Where(p => p.Door)));
        while (queue.TryDequeue(out var page))
        {
            if (!open.Add(page)) continue;
            foreach (var segment in page.Segments)
            {
                bool admin = segment.Checks.Any(c => c.Name == "ISADMIN" && !c.Not), others = segment.Checks.Any(c => c.Name == "ISADMIN" && c.Not);
                foreach (var line in (admin ? [] : segment.Say).Concat(others ? [] : segment.ElseSay))
                    foreach (Match m in Regex.Matches(line.Text, @"/(@[^<>/(),]+)[^<>/]*>")) Click(m.Groups[1].Value.Trim());
                foreach (var act in (admin ? [] : segment.Acts).Concat(others ? [] : segment.ElseActs))
                    if (Jump(act) is { } next) queue.Enqueue(next);
                    // 按下去会跑哪一页，写在这一行的最后
                    else if (act.Name is "UIBUTTON" or "UIICON" && act.Args.LastOrDefault()?.Trim('"', '[', ']') is ['@', ..] page2) Click(Flow.Target(page2));
            }
        }
        return buttons;

        // 按钮写 @@InputInteger1，页名写 [@InputInteger1]
        void Click(string name) { if ((Named(name) ?? (name.StartsWith("@@") ? Named(name[1..]) : null)) is { } to) { buttons.Add(to); queue.Enqueue(to); } }
    }

    private void FreeGifts()
    {
        if (_script.Kind is ScriptKind.Monster or ScriptKind.Robot) return;
        var told = new HashSet<Command>();
        var clicked = Open();
        foreach (var page in _script.Pages)
        {
            if (!page.Reachable || !clicked.Contains(page)) continue;
            var gives = new List<Command>();
            var recorded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unseen = new List<Command>();
            var together = new HashSet<Page>();
            Gather(page, together, gives, recorded, unseen);
            if (gives.Count == 0) continue;
            // 记了又从来不查的，记不记都一样
            var asked = together.SelectMany(p => p.AllChecks).Select(Text).Distinct().ToList();
            recorded.RemoveWhere(r => !asked.Any(c => Speaks(c, r)));

            // 收不够会停在那一行的：要分“够”和“不够”两种人走
            var dues = together.SelectMany(p => p.AllActs).Where(a => a.Verdict is Verdict.Taken or Verdict.Complained && !a.Engine.Any(Unusable) && Due(a) != null).GroupBy(a => Due(a)!.Value.Key).Select(g => (g.Key, Take: g.First())).ToList();
            var weighed = new Dictionary<Command, List<(string Key, string Op, long? Number)>>();

            // 先什么都记着走一遍；情况太多走不完的，再换成一次只盯两样东西，能说清楚“走不通”的就不报
            bool all = true;
            int work = 0, budget = 20_000;
            HashSet<string> tracked = recorded;
            var weighty = new Dictionary<Page, bool>();
            // 判断里提到了哪几个会记的名字，一样的话不用每条路都再认一遍
            var topics = new Dictionary<Command, (string Text, string[] Keys)>();
            var found = Free(recorded) ?? FreeByPairs();
            for (int i = 0; i < gives.Count; i++)
            {
                var paths = found[i];
                if (paths == null) { Unfinished(gives[i].Line, "条件太多，每一种情况走不完", ""); break; }
                if (paths.Count == 0 || !told.Add(gives[i])) continue;
                string? failed = paths.All(p => p.Failed.Length > 0) ? paths[0].Failed : null;
                if (failed != null && _toldGifts.Contains(gives[i])) continue;
                // 还去了工具看不到的地方，扣没扣说不准
                if (unseen.Count > 0) { Unfinished(gives[i].Line, $"还会去 {string.Join("、", unseen.Select(u => u.Line.Text.Trim()).Distinct().Take(3))}", "，那边扣没扣、记没记，这里看不到"); break; }
                // 领完就被送走的，多半是副本出口，要重新打一遍才能再来，只提一句
                bool left = paths.All(p => p.Left), profit = paths.All(p => p.Profit);
                if (HowOften(page) is { } how)
                {
                    Report(profit || !left ? Severity.严重 : Severity.重要, "226", "玩家自己就能反复触发的页里给东西", gives[i].Line, $"{page.Key} {how}。", "这一页只放提示和标记，奖励写到别处。一定要在这里给，就先查、先记“领过了”，或者限好每天几次。", page);
                    continue;
                }
                Report(left ? Severity.提醒 : profit ? Severity.严重 : Severity.重要, "224", left ? "领完就送走，走回来还能再领" : "不花钱、也没记“领过了”，可以一直点", gives[i].Line,
                    left ? "没有扣东西、也没有记“领过了”，给完把人送走。要是玩家能自己走回来，就能再领一次。" : profit && paths.All(p => p.Swaps) ? "这一页收东西的走法不止一种，换着来回点，收掉的能全换回来还有多，玩家一直点就一直赚。" : profit ? "扣的都还回来了，给的比扣的多，玩家一直点就一直赚。" : failed != null ? $"“{failed}”收不够的时候，只停它自己那一段，已经给了的不退，别的段照样执行。没收到东西的人也能拿到这一样，可以一直点一直拿。" : "有一种情况没有扣东西、也没有记“领过了”就能走到这里，玩家可以一直点一直拿。",
                    left ? "副本出口、走不回来的不用管。走得回来的，#IF 加一行 CHECK [编号] 0，#ACT 最前面写 SET [编号] 1。" : failed != null ? "收和给写在同一段 #ACT 里，先收再给；#IF 里先查够不够，不够的在 #ELSEACT 里提示，再写 BREAK。" : "只想给一次的：#IF 加一行 CHECK [编号] 0，#ACT 最前面写 SET [编号] 1，编号换成没用过的。要收钱的加上查和扣。本来就想随便领的不用管。", page);
            }

            // 每件东西各有哪几条路，不花钱、又能一直走。没走完返回空
            List<Path>?[]? Free(HashSet<string> keys)
            {
                (all, work, tracked) = (true, 0, keys);
                topics.Clear();
                weighty.Clear();
                var ends = Walk(page, [new Path(false, false, false, "", "", "", "", "")], 0, [page]);
                if (!all) return null;
                // 一种走法亏一样、赚一样，看能不能和另一种凑成净赚
                var nets = ends.Where(e => e.Took && !e.Profit).GroupBy(e => e.Net).Select(g => g.First()).Take(200).ToList();
                var swaps = nets.Where(one => nets.Any(two => two != one && Path.Pay(one, two))).Select(e => e.Net).ToHashSet();
                ends = ends.ConvertAll(e => e.Took && swaps.Contains(e.Net) ? e with { Swaps = true } : e);
                var free = ends.Where(e => !e.Took || e.Profit).ToList();
                // 花一点钱就能把“领过了”改回去，领到的又比花的多，等于没记
                var gains = free.Where(e => e.Gave.Length > 0).GroupBy(e => e.Net).Select(g => g.First()).Take(200).ToList();
                var cheap = nets.Where(two => gains.Any(one => Path.Beats(one, two))).Select(e => e.Net).ToHashSet();
                var once = Once(free, ends.Where(e => e.Took && (e.Shaky || !e.Profit && cheap.Contains(e.Net))));
                return Enumerable.Range(0, gives.Count).Select(i => (List<Path>?)free.Where(e => !once.Contains(e) && Path.Parts(e.Gave).Contains(i.ToString())).ToList()).ToArray();
            }

            // 少盯几样只会多报，不会漏。所以只要有一次说这件东西拿不到第二回，就是真的拿不到
            List<Path>?[] FreeByPairs()
            {
                var result = new List<Path>?[gives.Count];
                static bool Passing(string key) => key.Length > 1 && key[1] == '$';
                var temporary = recorded.Where(Passing).ToList();
                var beside = together.SelectMany(p => p.Segments).SelectMany(g => g.Lists).Where(l => l.List.Any(gives.Contains)).SelectMany(l => l.List).Select(Recorded).OfType<(string Key, string Op, string Value)>()
                    .Select(r => r.Key).Where(k => recorded.Contains(k) && !Passing(k)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                budget = 40_000;
                int tries = 0;
                foreach (string one in beside)
                    foreach (string two in recorded.Where(k => !Passing(k)))
                    {
                        if (Enumerable.Range(0, gives.Count).All(i => result[i] != null) || ++tries > 12) return result;
                        if (Free(new HashSet<string>([one, two, .. temporary], StringComparer.OrdinalIgnoreCase)) is not { } part) continue;
                        for (int i = 0; i < gives.Count; i++) if (part[i]!.Count == 0) result[i] = part[i];
                    }
                return result;
            }

            void Unfinished(SourceLine line, string why, string more) => Report(Severity.提醒, "225", "会不会白送，没有查完", line, $"这一页{why}{more}。工具说不准玩家能不能不花钱一直拿。",
                "自己核对一遍：给东西的这一行，每一种走法前面是不是都扣过，或者查过、记过“领过了”。", page);

            // 会给什么、会记什么。跳去别的文件的看不到那边扣没扣
            void Gather(Page at, HashSet<Page> seen, List<Command> gifts, HashSet<string> marks, List<Command>? elsewhere = null)
            {
                if (!seen.Add(at)) return;
                foreach (var act in at.AllActs.Where(a => a.Verdict is Verdict.Taken or Verdict.Complained))
                {
                    if (Worth(act)) gifts.Add(act);
                    if (Recorded(act) is { Key.Length: > 0 } mark) marks.Add(mark.Key);
                    if (Jump(act) is { } to) Gather(to, seen, gifts, marks, elsewhere);
                    else if (act.Name is "CALL" or "CALLEX" or "DELAYGOTO" or "DELAYCALL" or "GROUPGOTO") elsewhere?.Add(act);
                }
            }

            List<Path> Walk(Page at, List<Path> states, int depth, HashSet<Page> visited)
            {
                foreach (var segment in at.Segments)
                {
                    if (!all) return [];
                    var checks = segment.Checks.Where(c => c.Verdict is Verdict.Taken or Verdict.Complained || !_now.UnknownCheckPasses).ToList();
                    var next = new HashSet<Path>();
                    foreach (var state in states)
                    {
                        if (state.Stopped) { next.Add(state); continue; }
                        if (++work > budget) { all = false; return []; }
                        // 只给管理员用的不算
                        var (can, cannot) = Possible(state, segment, checks);
                        if (can && !checks.Any(c => c.Name == "ISADMIN" && !c.Not)) next.UnionWith(Act(segment.Acts, Learn(state, segment, checks, true), depth, visited));
                        if (cannot) next.UnionWith(Act(segment.ElseActs, Learn(state, segment, checks, false), depth, visited));
                    }
                    states = [.. next];
                    if (states.Count > 2000) { all = false; return []; }
                }
                var done = new HashSet<Path>();
                foreach (var state in states)
                {
                    if (!all) return [];
                    // GOTO 是这一页跑完才跳，前面写了 BREAK 也照样跳
                    List<Path> now = [state with { Next = "", Stopped = false }];
                    foreach (string jump in Path.Parts(state.Next))
                    {
                        if (Named(jump) is not { } to || visited.Contains(to) || !Matters(to)) continue;
                        if (depth >= 4) { all = false; return []; }
                        now = Walk(to, now, depth + 1, [.. visited, to]);
                    }
                    done.UnionWith(now);
                }
                return [.. done];
            }

            // 这一次点击里自己刚记的，再查一定是什么结果，另一边就走不到
            (bool Pass, bool Fail) Possible(Path state, Segment segment, List<Command> checks)
            {
                if (checks.Count == 0) return (true, false);
                int yes = 0, no = 0, need = segment.Need == 0 ? checks.Count : segment.Need;
                foreach (var check in checks)
                {
                    // 引擎不认的、写错的，都按不成立算
                    if (check.Verdict != Verdict.Taken) { no++; continue; }
                    var (text, keys) = Topic(check);
                    bool? sure = Weighed(check).Select(w => Sure(w.Op, w.Number, state.Has(w.Key))).FirstOrDefault(h => h != null) ?? Records(state).Where(r => r[1] is "=" or "进" or "出" && keys.Contains(r[0], StringComparer.OrdinalIgnoreCase)).Select(r => Holds("是 " + text, r)).FirstOrDefault(h => h != null);
                    if (sure is { } known) { if (known != check.Not) yes++; else no++; }
                }
                return (checks.Count - no >= need, yes < need);
            }

            List<(string Key, string Op, long? Number)> Weighed(Command check) => weighed.TryGetValue(check, out var known) ? known
                : weighed[check] = dues.Select(d => (d.Key, Weighs: Weighs(check, d.Key, d.Take))).Where(d => d.Weighs != null).Select(d => (d.Key, d.Weighs!.Value.Op, d.Weighs.Value.Number)).ToList();

            // 身上最少、最多有多少都知道的时候，查出来一定成立，或者一定不成立
            static bool? Sure(string op, long? number, (long Least, long Most) has) => number is not { } n ? null : op switch
            {
                ">=" => has.Least >= n ? true : has.Most < n ? false : null, ">" => has.Least > n ? true : has.Most <= n ? false : null,
                "<" => has.Most < n ? true : has.Least >= n ? false : null, "<=" => has.Most <= n ? true : has.Least > n ? false : null,
                "=" => has.Least > n || has.Most < n ? false : null, "!=" => has.Least > n || has.Most < n ? true : null, _ => null,
            };

            // 查过以后，最少、最多有多少就更清楚了。和变量比的，查过就当够
            static Path Weigh(Path state, string key, string op, long? number)
            {
                var (least, most) = state.Has(key);
                if (number is not { } n) return op is ">=" or ">" or "=" ? state.Holding(key, Path.Endless, Path.Endless) : state;
                return op switch
                {
                    ">=" => state.Holding(key, Math.Max(least, n), most), ">" => state.Holding(key, Math.Max(least, n + 1), most),
                    "<=" => state.Holding(key, least, Math.Min(most, n)), "<" => state.Holding(key, least, Math.Min(most, n - 1)),
                    "=" => state.Holding(key, n, n), _ => state,
                };
            }

            (string Text, string[] Keys) Topic(Command check) => topics.TryGetValue(check, out var topic) ? topic : topics[check] = (Text(check), tracked.Where(r => Speaks(Text(check), r)).ToArray());

            Path Learn(Path state, Segment segment, List<Command> checks, bool pass)
            {
                if (checks.Any(c => Regex.IsMatch(Text(c), "GOLD|CREDIT|ITEM|PEARL|CURRENCY|货币|\\$", RegexOptions.IgnoreCase))) state = state with { Asked = true };
                foreach (var check in checks)
                {
                    // 成立时每一条都成立；不成立时只有一条的那种才知道是哪条
                    if (checks.Count > 1 && !(pass ? segment.Need == 0 : segment.Need == 1)) continue;
                    foreach (var (key, op, number) in Weighed(check)) state = Weigh(state, key, pass != check.Not ? op : Opposite(op), number);
                    var (text, keys) = Topic(check);
                    // 这一次点击里自己刚记的，查出来的不算数
                    if (keys.Length > 0 && Records(state).Select(r => r[0]).ToHashSet(StringComparer.OrdinalIgnoreCase) is var mine && keys.Any(k => !mine.Contains(k))) state = state with { Known = Path.Add(state.Known, (pass != check.Not ? "是 " : "否 ") + text) };
                }
                return state;
            }

            // 只显示东西、不给不扣也不记的页，不用跟过去
            bool Matters(Page to)
            {
                if (weighty.TryGetValue(to, out bool known)) return known;
                var near = new HashSet<Page>();
                Gather(to, near, [], []);
                return weighty[to] = near.SelectMany(p => p.AllActs).Any(a => Trade(a) != null || a.Name.StartsWith("DELITEM") || Moves.Contains(a.Name) || Recorded(a) is { Key.Length: > 0 } mark && tracked.Contains(mark.Key));
            }

            List<Path> Act(List<Command> acts, Path state, int depth, HashSet<Page> visited)
            {
                // 收不够停在半路的
                var halted = new HashSet<Path>();
                for (int n = 0; n < acts.Count; n++)
                {
                    var act = acts[n];
                    // CALLEX 和带括号的 GOTO 是当场跑完那一页，再接着往下
                    if (act.Verdict is Verdict.Taken or Verdict.Complained && (act.Name == "CALLEX" || act.Name is "GOTO" or "LOOPGOTO" && act.Arg(0).Contains('(')) && Jump(act) is { } called)
                    {
                        if (visited.Contains(called) || !Matters(called)) continue;
                        if (depth >= 4) { all = false; return []; }
                        var rest = acts.Skip(n + 1).ToList();
                        var back = new HashSet<Path>();
                        foreach (var after in Walk(called, [state with { Next = "" }], depth + 1, [.. visited, called])) back.UnionWith(Act(rest, after with { Next = state.Next }, depth, visited));
                        return [.. back, .. halted];
                    }
                    if (act.Verdict is Verdict.Dropped or Verdict.Refused) continue;
                    var due = Due(act);
                    if (due is var (key, need))
                    {
                        // 不够的人停在这里，这一段下面的都不执行；够的人接着往下
                        var (least, most) = state.Has(key);
                        if (need is { } want ? least < want || want < 0 : least == 0) halted.Add((need > 0 ? state.Holding(key, least, Math.Min(most, need.Value - 1)) : state) with { Failed = Halts(act) ? act.Line.Text.Trim() : state.Failed });
                        if (need < 0 || need > most) return [.. halted];
                    }
                    // 收别人的，没查过他有没有，等于没收
                    if (Trade(act) is { } trade && (state.Asked || !trade.Take || act.Name == Bare(act)))
                    {
                        state = state with { Net = state.With(trade.Key, trade.Amount), Took = state.Took || trade.Take, Shaky = state.Shaky || trade.Take && !state.Asked && due == null };
                        if (dues.Any(d => d.Key == trade.Key))
                        {
                            var (least, most) = state.Has(trade.Key);
                            long amount = trade.Take ? due?.Need ?? 0 : trade.Amount;
                            state = !trade.Take ? state.Holding(trade.Key, least + amount, amount == 0 ? Path.Endless : most + amount)
                                : state.Holding(trade.Key, least >= Path.Endless ? least : Math.Max(least, amount) - (due?.Need == null ? Math.Max(least, amount) : amount), most >= Path.Endless ? most : most - amount);
                        }
                        if (Worth(act)) state = state with { Gave = Path.Add(state.Gave, gives.IndexOf(act).ToString()) };
                    }
                    else if (Recorded(act) is { Key.Length: > 0 } mark && tracked.Contains(mark.Key))
                    {
                        // 还要看最后记成了几：又改回去的等于没记
                        var before = Records(state).FirstOrDefault(r => r[0].Equals(mark.Key, StringComparison.OrdinalIgnoreCase));
                        state = state with { Records = Path.Add(string.Join('\n', Path.Parts(state.Records).Where(r => !r.Split('\t')[0].Equals(mark.Key, StringComparison.OrdinalIgnoreCase))), string.Join('\t', Merge(before, mark))) };
                    }
                    else if (act.Name.StartsWith("DELITEM")) state = state with { Took = true, Net = state.With("收走", -1) };
                    else if (act.Name == "BREAK") state = state with { Stopped = true };
                    else if (Moves.Contains(act.Name)) state = state with { Left = true };
                    else if (Jump(act) is { } to) state = state with { Next = state.Next + "\n" + to.Name };
                }
                return [state, .. halted];
            }
        }
    }
}
