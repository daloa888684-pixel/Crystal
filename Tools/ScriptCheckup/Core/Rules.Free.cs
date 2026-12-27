// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;

namespace ScriptCheckup;

public sealed partial class Rules
{
    // ---------------- 不花钱、也没记“领过了”，可以一直点一直拿 ----------------
    // 走法和界面编辑器（Tools/UiEditor 的 PageGuard）一样：条件成立、不成立的每一条路都走一遍，
    // 给了东西的路上要扣过，或者先查后记过。两边要改一起改，测试里拿假玩家连点来对。

    private static readonly HashSet<string> Valuables = [.. ItemGives, "GIVEGOLD", "GIVECREDIT", "GIVEPEARLS", "GIVECURRENCY", "加货币", "GIVEEXP", "GIVEGUILDGOLD"];

    /// <summary>玩家走到某一步时，我们知道的事。Known 是查过的条件，Records 是记下来的名字，Gave 是给过东西的行。</summary>
    private sealed record Path(bool Took, bool Left, bool Stopped, string Known, string Records, string Gave, string Net, string Next)
    {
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
        public bool Profit => Took && Sums() is var net && net.Values.All(n => n >= 0) && net.Values.Any(n => n > 0);
    }

    /// <summary>给和扣的是哪一样，多少。写成变量的算不出来，给的当 0，扣的当很多。</summary>
    private (string Key, bool Take, long Amount)? Trade(Command c)
    {
        bool take = c.Name.StartsWith("TAKE") || c.Name == "减货币";
        (string Key, string Amount)? trade = c.Name switch
        {
            "TAKEGOLD" or "GIVEGOLD" => ("金币", c.Arg(0)),
            "TAKECREDIT" or "GIVECREDIT" => ("元宝", c.Arg(0)),
            "TAKEPEARLS" or "GIVEPEARLS" => ("珍珠", c.Arg(0)),
            "TAKEGUILDGOLD" or "GIVEGUILDGOLD" => ("行会金币", c.Arg(0)),
            "TAKECURRENCY" or "GIVECURRENCY" or "减货币" or "加货币" => ("货币" + c.Arg(0), c.Arg(1)),
            "TAKE" or "TAKEITEM" or "GIVE" or "GIVEITEM" => ("物品" + (_engine.HasDatabase && _engine.Item(c.Arg(0)) is { } item ? item.Name : c.Arg(0).ToUpperInvariant()), c.Args.Length > 1 ? c.Arg(1) : "1"),
            _ when Valuables.Contains(c.Name) => (c.Name, "1"),
            _ when Takes.Contains(c.Name) => ("收走", "1"),
            _ => null,
        };
        if (trade is not { } t) return null;
        return (t.Key, take || Takes.Contains(c.Name), Number(t.Amount, out long amount) ? take ? -amount : amount : take ? -1_000_000_000 : 0);
    }

    /// <summary>记下来的是什么：标志位、存得住的变量、名单、状态、定时器。临时变量下线就没了，不算。</summary>
    private static string? Recorded(Command c)
    {
        string name = c.Name, first = c.Arg(0).Trim('"');
        if (name is "SET" or "GETTIME" or "SETTIMER" or "GIVEBUFF" or "ADDCUSTOMBUFF") return first;
        if (name == "CALCVAR") return c.Arg(1);
        if (name is "MOV" or "INC" or "DEC" or "CALC" or "MUL" or "DIV") return Regex.IsMatch(first, @"^([UTGA]\d+|[NS]\$.+)$", RegexOptions.IgnoreCase) ? first : null;
        if ((name.StartsWith("ADD") || name.StartsWith("DEL")) && name.Contains("LIST")) return first;
        return null;
    }

    private static bool Speaks(string check, string key) => Regex.IsMatch(check, $@"(?<!\w){Regex.Escape(key)}(?!\w)", RegexOptions.IgnoreCase);
    /// <summary>known 是“是 CHECK [500] 0”这样的，值又记成原来那样，下次还进得来。</summary>
    private static bool SameFlag(string known, string value) => known.Split(' ') is ["是" or "否", "CHECK", _, var want] && (want == value) == known.StartsWith('是');
    /// <summary>这条路是靠哪几条“还没领过”进来的，而且进来就记上了。</summary>
    private static HashSet<string> Reasons(Path path)
    {
        var records = Path.Parts(path.Records).Select(r => r.Split('\t')).ToList();
        return Path.Parts(path.Known).Where(k => records.Any(r => Speaks(k, r[0]) && (r.Length == 1 || !SameFlag(k, r[1])))).ToHashSet();
    }
    /// <summary>走完这条路，标志位又变回“还没领过”。</summary>
    private static bool Undoes(Path path, string known) => Path.Parts(path.Records).Select(r => r.Split('\t')).Any(r => r.Length == 2 && Speaks(known, r[0]) && SameFlag(known, r[1]));
    private static bool LocalJump(Command c) => c.Name is "GOTO" or "CALLEX" or "LOOPGOTO" && c.Arg(0).StartsWith('@');

    /// <summary>普通玩家点得到的页：从 [@MAIN] 开始，顺着按钮和跳转走。只给管理员看的按钮不算。</summary>
    private HashSet<Page> Open()
    {
        var open = new HashSet<Page>();
        var queue = new Queue<Page>(_script.Pages.Where(p => p.Name.Equals("@Main", StringComparison.OrdinalIgnoreCase)).Take(1));
        var buttons = new HashSet<Page>(queue);
        while (queue.TryDequeue(out var page))
        {
            if (!open.Add(page)) continue;
            foreach (var segment in page.Segments)
            {
                bool admin = segment.Checks.Any(c => c.Name == "ISADMIN" && !c.Not), others = segment.Checks.Any(c => c.Name == "ISADMIN" && c.Not);
                foreach (var line in (admin ? [] : segment.Say).Concat(others ? [] : segment.ElseSay))
                    foreach (Match m in Regex.Matches(line.Text, @"/(@[^<>/(),]+)[^<>/]*>"))
                        foreach (var to in _script.Pages.Where(p => p.Name.Split('(')[0].Equals(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase)).Take(1)) { buttons.Add(to); queue.Enqueue(to); }
                foreach (var act in (admin ? [] : segment.Acts).Concat(others ? [] : segment.ElseActs))
                    if (LocalJump(act) && _script.Find("[" + Flow.Target(act.Arg(0)) + "]") is { } next) queue.Enqueue(next);
            }
        }
        return buttons;
    }

    private void FreeGifts()
    {
        if (_script.Kind != ScriptKind.Npc) return;
        var told = new HashSet<Command>();
        var clicked = Open();
        foreach (var page in _script.Pages)
        {
            if (!page.Reachable || !clicked.Contains(page)) continue;
            var gives = new List<Command>();
            var recorded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool outside = Gather(page, [], gives, recorded);
            if (gives.Count == 0 || outside) continue;

            bool all = true;
            var ends = Walk(page, [new Path(false, false, false, "", "", "", "", "")], 0, [page]);
            if (!all) continue;
            // 每条不花钱的路，都要靠一个“还没领过”才进得来，进来就记上，而且没有别的路能一直把它改回去
            var free = ends.Where(e => !e.Took || e.Profit).ToList();
            var once = new HashSet<Path>();
            while (free.FirstOrDefault(e => !once.Contains(e) && Reasons(e).Any(k => !free.Any(o => o != e && !once.Contains(o) && Undoes(o, k)))) is { } limited) once.Add(limited);
            for (int i = 0; i < gives.Count; i++)
            {
                var paths = free.Where(e => !once.Contains(e) && Path.Parts(e.Gave).Contains(i.ToString())).ToList();
                if (paths.Count == 0 || !told.Add(gives[i])) continue;
                // 领完就被送走的，多半是副本出口，要重新打一遍才能再来，只提一句
                bool left = paths.All(p => p.Left), profit = paths.All(p => p.Profit);
                Report(left ? Severity.提醒 : profit ? Severity.严重 : Severity.重要, "224", left ? "领完就送走，走回来还能再领" : "不花钱、也没记“领过了”，可以一直点", gives[i].Line,
                    left ? "没有扣东西、也没有记“领过了”，给完把人送走。要是玩家能自己走回来，就能再领一次。" : profit ? "扣的都还回来了，给的比扣的多，玩家一直点就一直赚。" : "有一种情况没有扣东西、也没有记“领过了”就能走到这里，玩家可以一直点一直拿。",
                    left ? "副本出口、走不回来的不用管。走得回来的，#IF 加一行 CHECK [编号] 0，#ACT 最前面写 SET [编号] 1。" : "只想给一次的：#IF 加一行 CHECK [编号] 0，#ACT 最前面写 SET [编号] 1，编号换成没用过的。要收钱的加上查和扣。本来就想随便领的不用管。", page);
            }

            // 会给什么、会记什么。跳去别的文件的看不到那边扣没扣，不报
            bool Gather(Page at, HashSet<Page> seen, List<Command> gifts, HashSet<string> marks)
            {
                if (!seen.Add(at)) return false;
                bool unseen = false;
                foreach (var act in at.AllActs.Where(a => a.Verdict is Verdict.Taken or Verdict.Complained))
                {
                    if (Valuables.Contains(act.Name)) gifts.Add(act);
                    if (Recorded(act) is { Length: > 0 } key) marks.Add(key);
                    if (LocalJump(act) && Target(act) is { } to) unseen |= Gather(to, seen, gifts, marks);
                    else if (act.Name is "CALL" or "CALLEX" or "DELAYGOTO" or "DELAYCALL" or "GROUPGOTO") unseen = true;
                }
                return unseen;
            }

            Page? Target(Command jump) => _script.Find("[" + Flow.Target(jump.Arg(0)) + "]");

            List<Path> Walk(Page at, List<Path> states, int depth, HashSet<Page> visited)
            {
                foreach (var segment in at.Segments)
                {
                    var checks = segment.Checks.Where(c => c.Verdict is Verdict.Taken or Verdict.Complained).ToList();
                    var next = new HashSet<Path>();
                    foreach (var state in states)
                    {
                        if (state.Stopped) { next.Add(state); continue; }
                        // 只给管理员用的不算
                        if (!checks.Any(c => c.Name == "ISADMIN" && !c.Not)) next.Add(Act(segment.Acts, Learn(state, segment, checks, true)));
                        if (checks.Count > 0) next.Add(Act(segment.ElseActs, Learn(state, segment, checks, false)));
                    }
                    states = [.. next];
                    if (states.Count > 2000) { all = false; return []; }
                }
                var done = new HashSet<Path>();
                foreach (var state in states)
                {
                    // GOTO 是这一页跑完才跳，前面写了 BREAK 也照样跳
                    List<Path> now = [state with { Next = "", Stopped = false }];
                    foreach (string jump in Path.Parts(state.Next))
                    {
                        if (_script.Find("[" + jump + "]") is not { } to || visited.Contains(to)) continue;
                        if (depth >= 4) { all = false; return []; }
                        now = Walk(to, now, depth + 1, [.. visited, to]);
                    }
                    done.UnionWith(now);
                }
                return [.. done];
            }

            Path Learn(Path state, Segment segment, List<Command> checks, bool pass)
            {
                foreach (var check in checks)
                {
                    // 成立时每一条都成立；不成立时只有一条的那种才知道是哪条
                    if (checks.Count > 1 && !(pass ? segment.Need == 0 : segment.Need == 1)) continue;
                    string text = check.Name + " " + string.Join(' ', check.Args);
                    // 这一次点击里自己刚记的，查出来的不算数
                    if (recorded.Any(r => Speaks(text, r) && !Path.Parts(state.Records).Any(m => m.Split('\t')[0] == r))) state = state with { Known = Path.Add(state.Known, (pass != check.Not ? "是 " : "否 ") + text) };
                }
                return state;
            }

            Path Act(List<Command> acts, Path state)
            {
                foreach (var act in acts)
                {
                    if (act.Verdict is Verdict.Dropped or Verdict.Refused) continue;
                    if (Trade(act) is { } trade)
                    {
                        state = state with { Net = state.With(trade.Key, trade.Amount), Took = state.Took || trade.Take };
                        if (Valuables.Contains(act.Name)) state = state with { Gave = Path.Add(state.Gave, gives.IndexOf(act).ToString()) };
                    }
                    else if (Recorded(act) is { Length: > 0 } key)
                        // 标志位还要看最后记成了几：又改回去的等于没记
                        state = state with { Records = Path.Add(string.Join('\n', Path.Parts(state.Records).Where(r => r.Split('\t')[0] != key)), act.Name == "SET" ? key + "\t" + act.Arg(1) : key) };
                    else if (act.Name.StartsWith("DELITEM")) state = state with { Took = true, Net = state.With("收走", -1) };
                    else if (act.Name == "BREAK") state = state with { Stopped = true };
                    else if (Moves.Contains(act.Name)) state = state with { Left = true };
                    else if (LocalJump(act)) state = state with { Next = state.Next + "\n" + Flow.Target(act.Arg(0)) };
                }
                return state;
            }
        }
    }
}
