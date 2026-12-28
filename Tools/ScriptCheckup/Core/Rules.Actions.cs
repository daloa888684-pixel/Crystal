// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;

namespace ScriptCheckup;

public sealed partial class Rules
{
    // ---------------- 一条动作 ----------------

    private void Action(Step step)
    {
        var (page, act) = (step.Page, step.Command);
        string text = act.Line.Text;
        bool givesAfter = step.After.Any(c => Is(c, Gives));

        if (act.Verdict is Verdict.Dropped or Verdict.Refused)
        {
            if (act.Name.StartsWith(';') || act.Name.StartsWith("//") || act.Name is "{" or "}") return;
            bool take = Takes.Contains(act.Name) || act.Name.StartsWith("TAKE"), give = Gives.Contains(act.Name);
            string? odd = OddSpace(text), list = NoSuchList(act);
            bool talk = act.Name[0] is '<' or '{' or '(' || act.Name[0] > 127 && !_engine.IsCommand(act.Name, false);
            var severity = take && givesAfter ? Severity.严重 : take || give ? Severity.重要 : Severity.一般;
            var later = odd != null || list != null || talk ? null : NotYet(act, false);
            string why = odd ?? list ?? (talk ? "这一行像是要给玩家看的话，但是写在 #ACT 下面" : act.Name == "CALL" ? $"要叫的脚本文件 {act.Arg(0)}.txt 找不到"
                : _engine.IsCommand(act.Name, false) ? $"{act.Name} 后面的写法引擎不收" : later != null ? $"这一版引擎还不认得 {act.Name}，要等{later}合进来" : $"引擎里没有 {act.Name} 这个命令");
            if (act.Message.Length > 0) why += "（引擎说：" + act.Message + "）";
            Report(severity, take && givesAfter ? "210" : "509", take && givesAfter ? "扣东西这一行没起作用，下面照样给" : "这一行没有执行", act.Line,
                why + "，这一行会跳过。" + (take && givesAfter ? "东西没扣，下面的奖励照样给，可以一直点。" : ""),
                odd != null ? SpaceFix : list != null ? "先手工建好这个空文件，再重新加载脚本。" : talk ? "在这一行上面加一行 #SAY。" : act.Name == "CALL" ? "核对文件名，路径从 Envir\\NPCs 算起，不用写 .txt。" : later != null ? Upcoming.Fix(later, Instead(act, false)) : _hints.For(act, false), page);
            return;
        }
        if (act.Verdict == Verdict.Complained)
            if (act.Engine.Any(Unusable)) Report(givesAfter || step.Before.Any(c => Is(c, Takes)) ? Severity.重要 : Severity.一般, "301", "从这一行往后都不执行", act.Line, "引擎说：" + Reason(act.Message) + "。这一段 #ACT 会从这里停掉" + (step.After.Any() ? $"，下面还有 {step.After.Count()} 行都不执行。" : "。") + (step.Before.Any(c => Is(c, Takes)) ? "前面已经扣了东西，不会退。" : ""), Usage(act.Message) ?? _hints.For(act, false), page);
            else Report(Severity.一般, "510", "引擎对这一行有意见", act.Line, "引擎说：" + act.Message.TrimEnd('。') + "。", _hints.For(act, false), page);

        if (WithoutPlayer(step)) return;

        // 行尾注释
        int comment = Regex.Replace(text, "\"[^\"]*\"", m => new string('_', m.Length)).IndexOf(" ;", StringComparison.Ordinal);
        bool stopped = false;
        foreach (var (type, args) in act.Engine)
            foreach (var (value, kind) in Expect(ActShapes, type, args))
            {
                if (stopped || Wrong(value, kind, act) is not { } why) continue;
                stopped = true;
                // 同一段里一样的毛病说一次就够
                bool Same(Command c) => c.Engine.Any(e => e.Type == type) && c.Engine.SelectMany(e => Expect(ActShapes, e.Type, e.Params)).Any(x => x.Kind == kind && Wrong(x.Value, x.Kind, c) != null);
                if (step.Before.Any(Same)) continue;
                int again = step.After.Count(Same);
                bool paid = step.Before.Any(c => Is(c, Takes)), more = step.After.Any(c => !Harmless.Contains(c.Name)) || Is(act, Moves) || Is(act, Gives);
                Report(paid && more || givesAfter ? Severity.重要 : Severity.一般, "301", "从这一行往后都不执行", act.Line,
                    why.What + "。引擎读不懂这一行，会把这一段 #ACT 从这里停掉" + (step.After.Any() ? $"，下面还有 {step.After.Count()} 行都不执行。" : "。") + (again > 0 ? $"这一段里还有 {again} 行一样的毛病。" : "") + (paid && more ? "前面已经扣了东西，不会退。" : ""),
                    (comment >= 0 ? "命令后面不要跟注释，注释单独占一行。" : why.Fix) + (paid && step.After.Any(c => !Harmless.Contains(c.Name)) ? "顺序也改一下：先扣，马上给，提示和传送放最后。" : ""), page);
            }
        // 老 GOM 那套命令自己会去掉行尾的注释
        if (comment >= 0 && !stopped && !act.Engine.Any(e => e.Type.StartsWith("ClassicGom")))
            Report(Is(act, Takes) && givesAfter ? Severity.重要 : Severity.一般, "511", "命令后面跟了注释", act.Line, "引擎不认行尾的注释，会把它当成命令的一部分，有的命令会因此不执行。", "注释单独占一行，前面加分号 ;", page);

        if (ItemGives.Contains(act.Name) || act.Name is "TAKE" or "TAKEITEM") ItemName(step, givesAfter);
        if (Is(act, Takes)) Payment(step, givesAfter);
        PlayerInput(step);
        if (act.Name.EndsWith("TEXTLIST") || act.Name.EndsWith("TEXTLISTEX") || act.Name.EndsWith("GUILDLIST")) NameNeedsQuotes(page, act);

        switch (act.Name)
        {
            case "TIMERECALL" or "TIMERECALLGROUP" when act.Args.Length < 2:
                Report(Severity.重要, "211", act.Name + " 要写到点去哪一页", act.Line, "不写页名，人传回来以后，点按钮时的检查会不准，不该点到的页也可能点得到。", $"改成 {act.Name} {act.Arg(0)} @到点，再写一页 [@到点]，里面放一句提示就行。", page);
                break;
            case "GIVEBUFF":
                if (act.Arg(0).ToUpperInvariant() is "TRANSFORM" or "MENTALSTATE" or "GAMEMASTER")
                    Report(Severity.重要, "701", "这个状态不能用 GIVEBUFF 给", act.Line, $"{act.Arg(0)} 要多带一个数，GIVEBUFF 没地方写。给了以后玩家的客户端会卡住，重新登录还是卡。", $"变身用换外观的命令。已经卡住的角色，用脚本执行 REMOVEBUFF {act.Arg(0)} 解开。", page);
                if (Number(act.Arg(1), out long seconds) && seconds > int.MaxValue / 1000)
                    Report(Severity.重要, "302", "状态的时间太长，当场就没", act.Line, $"{seconds} 秒超过约 24 天，引擎存不下，会变成马上到期。", "别超过 2073600 秒（24 天）。要更久就用 ADDCUSTOMBUFF。", page);
                break;
            case "MAPEFFECT" when act.Args.Length >= 10 && Number(act.Args[9].Split('|')[0], out long light) && light > 4:
                Report(Severity.重要, "702", "MAPEFFECT 的亮度最多写 4", act.Line, "写 5，天黑的地图上整张图的人画面都会定住。白天看不出来，很容易漏掉。", "把 " + act.Args[9] + " 开头的数改成 4 或更小。", page);
                break;
            case "MONGEN":
                if (new[] { "PARAM1", "PARAM2", "PARAM3" }.FirstOrDefault(p => step.Before.All(c => c.Name != p)) is { } missing && !stopped)
                    Report(Severity.一般, "512", "刷怪的位置没写全", act.Line, $"这一段 #ACT 里 MONGEN 前面没有 {missing}。PARAM 记的坐标只在同一段 #ACT 里有用，怪刷不出来，下面的行也不执行。", "PARAM1 地图、PARAM2 X、PARAM3 Y 和 MONGEN 写在同一个 #ACT 里。或者用一行写完的 MONGENEX 地图 X Y 怪名 范围 数量 颜色。", page);
                break;
            case "LOCALMESSAGE" or "GLOBALMESSAGE":
                Message(step);
                break;
            case "CALC" when act.Arg(1) == "/" && act.Engine.Any(e => e.Type == "Calc") && _now.DivideByZeroStops:
                string by = act.Arg(2);
                if (Number(by, out long divisor) ? divisor == 0 : !MentionsInput(by) && !step.Facts.Any(f => f.AtLeast?.Number >= 1 && Flow.Variable(f.Comparison!.Value.Subject) == Flow.Variable(by)) && !AssignedPositive(page, step.Segment, Flow.Variable(by)) && !SetBefore(step, Flow.Variable(by)))
                    Report(Severity.重要, "407", "除数可能是 0", act.Line, $"{(Number(by, out _) ? "除数写的" : by)}是 0，{Crash}。", $"上面 #IF 先查 CHKVAR {Flow.Variable(by)} >= 1。或者换成 DIV U3 U1 U2，它碰到 0 只报错，不会停。", page);
                break;
            case "GETRANDOMTEXT" when _files.FirstOrDefault(f => f.Key.EndsWith("/" + act.Arg(0).Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)) is { Value: { } lines } && !lines.Any(l => l.Trim().Length > 0):
                Report(Fatal, "408", "抽文字的文件是空的", act.Line, $"{act.Arg(0)} 里一行字都没有，执行到这里{Crash}。", "文件里至少写一行。", page);
                break;
        }

        if (act.Name == "BREAK" && step.After.FirstOrDefault(c => !Harmless.Contains(c.Name)) is { } still)
            Report(step.After.Any(c => Is(c, Gives)) ? Severity.严重 : Severity.一般, "212", "BREAK 后面的行照样执行", act.Line, $"BREAK 只挡住后面的 #IF 段，同一段 #ACT 里它下面的 {still.Name} 还是会执行。", "BREAK 放到这一段 #ACT 的最后一行。不想执行的行直接删掉。", page);

        foreach (Match token in Regex.Matches(text, @"<\$[^<>]+>")) Token(page, act.Line, token.Value);
    }

    private static bool SetBefore(Step step, string variable) =>
        step.Before.LastOrDefault(c => c.Args.Length > 0 && Flow.Variable(c.Arg(0)) == variable) is { Name: "MOV" } mov && Number(mov.Arg(1), out long value) && value > 0;

    /// <summary>机器人和怪物脚本里没有玩家。</summary>
    private bool WithoutPlayer(Step step)
    {
        if (_script.Kind is not (ScriptKind.Robot or ScriptKind.Monster)) return false;
        var act = step.Command;
        if (act.Engine.Count == 0 || act.Engine.All(e => EngineHost.RunsWithoutPlayer(e.Type, _script.Kind))) return false;
        string who = _script.Kind == ScriptKind.Robot ? "定时脚本" : "怪物脚本";
        Report(Gives.Contains(act.Name) ? Severity.重要 : Severity.一般, "604", who + "里没有玩家，这条不执行", act.Line, $"{who}执行的时候没有哪个玩家在场，{act.Name} 会被跳过，也不报错。",
            _script.Kind == ScriptKind.Robot ? "给奖励的放到玩家能触发的页里，比如 [@_Login] 或者 NPC 按钮。定时脚本只负责打开开关：把一个 G 变量设成 1，发奖的页去查它。" : "给东西写到 00Default 的 [@_KillMob(怪名)] 里。", step.Page);
        return true;
    }

    private void ItemName(Step step, bool givesAfter)
    {
        var act = step.Command;
        string name = act.Arg(0).Trim('"');
        if (act.Engine.Any(e => e.Type.StartsWith("ClassicGom"))) return; // 按几个字找、按改过的名字找，物品库里本来就查不到
        if (!Flow.IsConstant(name) || name.Length == 0) return;
        bool take = act.Name.StartsWith("TAKE"), free = take && givesAfter && !Halts(act);
        string then = !take ? "" : free ? "下面的奖励照样给，等于白送。" : Halts(act) && step.After.Any() ? "这一段会停在这一行，下面的都不执行。" : "";
        if (Halts(act) && step.Before.Any(c => Is(c, Takes))) then += "前面已经扣的不退。";
        if (act.Arg(0)[0] != '"' && OddSpace(act.Arg(0)) != null)
        {
            Report(free ? Severity.严重 : Severity.重要, "214", "数据库里没有这件物品", act.Line, $"命令里有全角空格，引擎只认普通空格，把“{name}”整个当成了物品名，{(take ? "收不到东西" : "什么都不会给")}。" + then, SpaceFix, step.Page);
            return;
        }
        string? money = name switch { "金币" or "金幣" => "GOLD", "元宝" or "元寶" => "CREDIT", "声望" or "聲望" => "CURRENCY 声望", _ => null };
        bool known = _engine.HasDatabase && _engine.Item(name) != null;
        if (known) { }
        else if (money != null)
            Report(free ? Severity.严重 : Severity.重要, "213", $"{name}不是物品", act.Line, $"这里的{name}不是物品，{act.Name} {name} 找不到东西，{(take ? "一分都扣不到" : "什么都不给")}。" + then, $"换成 {(take ? "TAKE" : "GIVE")}{money} {act.Arg(1)}。", step.Page);
        else if (_engine.HasDatabase)
        {
            string joined = string.Concat(act.Args.TakeWhile(a => !Number(a, out _)));
            Report(free ? Severity.严重 : Severity.重要, "214", "数据库里没有这件物品", act.Line, $"物品库里找不到“{name}”，{(take ? "收不到东西" : "什么都不会给")}。" + then,
                joined != name && _engine.Item(joined) != null ? $"物品名里的空格去掉，写成“{joined}”。" : "照 M2 物品列表里的名字写。", step.Page);
        }
        if (take && act.Args.Length > 1 && Flow.IsConstant(act.Arg(1)) && !act.Arg(1).StartsWith(';') && Wrong(act.Arg(1), Kind.Count, act) is { } why)
            Report(free ? Severity.严重 : Severity.重要, "215", "收物品的数量写错了", act.Line, why.What + "，东西收不到。" + then, why.Fix, step.Page);
        if (!take && act.Name.StartsWith("GIVE") && act.Name is "GIVE" or "GIVEITEM" && act.Args.Skip(2).FirstOrDefault(a => Flow.IsConstant(a) && !a.Contains('=') && !Number(a, out _)) is null &&
            act.Args.Length == 3 && act.Args[2] is "0" or "1")
            Report(Severity.重要, "303", "GIVE 后面多了一个数，东西不会给", act.Line, "这里不能用第三个数表示绑定，引擎会报错，什么都不给。", $"要给绑定的写成 {act.Name} {act.Arg(0)} {act.Arg(1)} BIND=1，不绑定就把最后的数删掉。", step.Page);
    }

    // ---------------- 扣东西 ----------------

    /// <summary>扣的是什么、扣多少、该拿哪条判断先查。没有对应判断的返回空。</summary>
    private static (string Subject, string Amount, string Check, string Noun)? Price(Command act) => act.Name switch
    {
        "CHANGEEXP" when SignedTake(act) => ("EXP", act.Arg(1), "CHECKEXP", "经验"),
        _ when SignedTake(act) => (CurrencyKey(act) ?? act.Name, act.Arg(1), "CHECK" + act.Name, act.Name),
        "TAKEGOLD" => ("", act.Arg(0), "CHECKGOLD", "金币"),
        "TAKECREDIT" => ("", act.Arg(0), "CHECKCREDIT", "元宝"),
        "TAKECURRENCY" or "减货币" => (act.Arg(0), act.Arg(1), "CHECKCURRENCY " + act.Arg(0), act.Arg(0)),
        "TAKE" or "TAKEITEM" => (act.Arg(0), act.Args.Length > 1 ? act.Arg(1) : "1", "CHECKITEM " + act.Arg(0), act.Arg(0)),
        _ => null,
    };

    private void Payment(Step step, bool givesAfter)
    {
        var act = step.Command;
        if (!_now.GivesAfterFailedTake || act.Engine.Any(e => e.Type.StartsWith("ClassicGom"))) return; // 收不够会停下的，在“老 GOM 命令”那边一起查
        // 查的那一行引擎没认出来，已经单独报过了，改好那一行就行
        if (step.Segment.Checks.Any(c => c.Verdict is Verdict.Dropped or Verdict.Refused)) return;
        // 给的东西不在同一段里也算：前面已经给了的，和后面还会走到的
        var list = step.List;
        bool givesElsewhere = step.Before.Any(c => Is(c, Gives)) || step.Earlier.Any(e => e.Yes.Concat(e.No).Any(c => Is(c, Gives))) ||
            !list.Any(c => c.Name == "BREAK") && step.Page.Segments.SkipWhile(s => s != step.Segment).Skip(1).Any(s => s.Acts.Concat(s.ElseActs).Any(c => Is(c, Gives)));
        bool below = givesAfter;
        givesAfter |= givesElsewhere;
        // 扣完以后什么好处都没有，扣不够也没关系
        if (!givesAfter && !step.After.Any(c => c.Verdict == Verdict.Taken && !Harmless.Contains(c.Name) && !Takes.Contains(c.Name))) return;
        // 珍珠没有对应的条件，怎么写都查不了
        if (act.Name == "TAKEPEARLS")
            Report(givesAfter ? Severity.严重 : Severity.重要, "216", "扣珍珠以前没法查够不够", act.Line, "引擎没有查珍珠够不够的条件。不够的人只扣掉剩下的，后面照样执行。", "换成金币、元宝或者一件物品来收，这几样都能先查。", step.Page);
        if (Price(act) is not var (subject, amount, check, noun)) return;
        // 有多少扣多少，再给成一个新的数，等于“改成多少”
        if (act.Name is "TAKEGOLD" or "TAKECREDIT" && Regex.IsMatch(amount, @"^<\$(CREDIT|GAMEGOLD|GOLD|GOLDCOUNT)>$", RegexOptions.IgnoreCase) && step.List.Where(c => Is(c, Gives)).All(c => c.Name == "GIVE" + act.Name[4..])) return;
        bool item = act.Name is "TAKE" or "TAKEITEM";
        if (Asked(step, subject, amount) is not var (seen, best, repeated)) return;
        // 用过“先数、再扣、再数”的写法：给东西的那一段查的是扣了几件
        if (item && step.Earlier.SelectMany(e => e.Yes).Concat(step.Before).Any(c => c.Name == "GETITEMSNUMBER") && step.After.Any(c => c.Name == "GETITEMSNUMBER") && !below) return;

        string rest = below ? "下面的东西照样给" : givesAfter ? "这一页给的东西照样给" : "下面的好处照样有";
        Report(givesAfter ? Severity.严重 : Severity.重要, "216", seen ? "查的比扣的少" : "没先查够不够就扣", act.Line,
            Short(seen, best, amount, noun) + $"引擎扣不够也不会停，{(act.Name is "TAKEGOLD" or "TAKECREDIT" ? "有多少扣多少，" : "")}{rest}。", AskFirst(act, seen, repeated), step.Page);
    }

    private static string Short(bool seen, long? best, string amount, string noun) => !seen ? $"扣{noun}以前没有查够不够。"
        : best <= 0 ? $"上面查过的已经在前面扣掉了，这里又要扣 {amount}。" : $"上面查的减去前面扣掉的，只保证有 {best}，这里要扣 {amount}。";

    private static string AskFirst(Command act, bool seen, bool repeated)
    {
        var (_, amount, check, _) = Price(act)!.Value;
        string want = act.Name is "TAKE" or "TAKEITEM" ? $"{check} {amount}" : $"{check} >= {amount}";
        return repeated ? "上面 #IF 里查的数，要够这几次一共扣的。" : seen ? $"上面 #IF 里改成 {want}。" : $"在这一段的 #IF 里加一行 {want}，不够的写到 #ELSEACT 里提示。";
    }

    /// <summary>
    /// 走到这里以前查过没有、查的减去已经扣掉的还保证有多少、是不是因为扣了好几次才不够。查够了的返回空。
    /// </summary>
    private (bool Seen, long? Best, bool Repeated)? Asked(Step step, string subject, string amount)
    {
        var act = step.Command;
        bool item = act.Name is "TAKE" or "TAKEITEM";
        long? best = null;
        bool seen = false;
        foreach (var fact in step.Facts)
        {
            if (item && Counted(fact.Check, subject))
            {
                if (fact.AtLeast is { } some) Seen(some.Number - Spent(fact));
                continue;
            }
            if (item)
            {
                if (!fact.Holds || !fact.Check.Args.Any(a => _engine.SameItem(a, subject) || !Flow.IsConstant(a) && Flow.Variable(a) == Flow.Variable(subject))) continue;
                if (fact.Check.Name != "CHECKITEM") return null;
                if (fact.Check.Args.Length < 2) { Seen(1 - Spent(fact)); continue; }
                Seen(Number(fact.Check.Arg(1), out long have) ? have - Spent(fact) : null);
                continue;
            }
            if (!About(fact.Check, act.Name, subject) || fact.AtLeast is not { } least) continue;
            // 有一边是变量就比不了大小，查过就算数
            Seen(least.Number - Spent(fact));
        }
        if (seen && (best == null || !Number(amount, out long need) || best >= need)) return null;
        return (seen, best, seen && step.Facts.Any(f => Spent(f) > 0));

        // 查完以后，走到这里以前已经扣掉的
        long Spent(Fact fact)
        {
            bool SameTake(Command c) => SignedTake(act) ? SignedTake(c) && Price(c)?.Subject == subject :
                c.Name == act.Name && (act.Name is "TAKEGOLD" or "TAKECREDIT" || (item ? _engine.SameItem(c.Arg(0), subject) : c.Arg(0) == subject));
            long Sum(IEnumerable<Command> list) => list.Where(c => c.Verdict == Verdict.Taken && SameTake(c))
                .Sum(c => Number(Price(c)!.Value.Amount, out long gone) ? gone : 0);
            return step.Earlier.Skip(fact.Born).Sum(e => Math.Max(Sum(e.Yes), Sum(e.No))) + Sum(step.Before);
        }
        void Seen(long? number)
        {
            best = !seen ? number : number == null || best == null ? null : Math.Max(best.Value, number.Value);
            seen = true;
        }
    }

    /// <summary>判断里比的那个变量，是前面 GETITEMSNUMBER 数出来的这件东西有几件。</summary>
    private bool Counted(Command check, string item) => new Fact(check, true).Comparison is { } c && Flow.Variable(c.Subject) is var name &&
        _script.Pages.SelectMany(p => p.AllActs).Any(a => a.Name == "GETITEMSNUMBER" && Flow.Variable(a.Arg(1)) == name && (_engine.SameItem(a.Arg(0), item) || Flow.Variable(a.Arg(0)) == Flow.Variable(item)));

    /// <summary>这条判断查的是不是要扣的那一样钱。先把余额存进变量再比的也算。</summary>
    private bool About(Command check, string take, string subject)
    {
        bool Mentions(string word) => new Fact(check, true).Comparison is { } c && (Told(c.Subject, word) || Flow.Variable(c.Subject) is var name && !Flow.IsConstant(name) && _script.Pages.SelectMany(p => p.AllActs).Any(a => a.Name == "MOV" && Flow.Variable(a.Arg(0)) == name && Told(a.Arg(1), word)));
        static bool Told(string text, string word) => text.Contains("<$") && !text.StartsWith("<$STR(", StringComparison.OrdinalIgnoreCase) && text.Contains(word, StringComparison.OrdinalIgnoreCase);
        return take switch
        {
            "CHANGEEXP" => check.Name == "CHECKEXP" || Mentions("EXP"),
            _ when take == "GAMEGOLDEX" || Server.MirEnvir.CurrencySystem.IsLegacyCode(take) =>
                CurrencyKey(check) == subject || check.Name == "CHECK" + take || Mentions(take),
            "TAKEGOLD" => check.Name == "CHECKGOLD" || Mentions("GOLD"),
            "TAKECREDIT" => check.Name == "CHECKCREDIT" || Mentions("CREDIT"),
            _ => check.Name.StartsWith("CHECK") && check.Args.Contains(subject) || Mentions(subject),
        };
    }

    // ---------------- 玩家填的内容 ----------------

    private static readonly HashSet<string> Arithmetic = ["CALC", "INC", "DEC", "MUL", "DIV", "PERCENT", "CALCPER", "CALCUMOD", "FORMULATION"];

    private void PlayerInput(Step step)
    {
        var act = step.Command;
        var page = step.Page;
        if (act.Args.Any(MentionsInput))
        {
            string target = act.Arg(0);
            if (act.Name == "MOV")
            {
                if (act.Args.Skip(1).Any(a => MentionsInput(a) && !a.StartsWith('"')))
                    Report(Severity.重要, "217", "玩家填的内容要加双引号再存", act.Line, "不加双引号，引擎会先按变量去认玩家填的字，存进去的可能不是他填的内容，拿去比对就不准。", $"改成 MOV {target} \"%INPUTSTR\"。", page);
                else if (Regex.IsMatch(target, @"^[UG]\d+$", RegexOptions.IgnoreCase) && step.Before.All(c => Flow.Variable(c.Arg(0)) != Flow.Variable(target)))
                    Report(Severity.一般, "218", "存玩家填的数以前，先清零", act.Line, $"玩家没填数字的时候，这一行不会改 {target}，里面还是上一次的数。", $"在上面加一行 MOV {target} 0。", page);
            }
            else if (act.Name == "LOOPGOTO")
                Report(Severity.严重, "219", "次数直接用玩家填的，填 0 也会发一份", act.Line, "次数是 0 或者负数的时候，引擎当成 1 次。", "先 MOV U1 0，再 MOV U1 \"%INPUTSTR\"，#IF 里查 CHKVAR U1 >= 1 和 CHKVAR U1 <= 20，再用 <$STR(U1)> 当次数。", page);
            else if (Arithmetic.Contains(act.Name))
            {
                bool safe = act.Name is "MUL" or "DIV" or "PERCENT" && step.Before.LastOrDefault(c => Flow.Variable(c.Arg(0)) == Flow.Variable(target)) is { Name: "MOV" };
                if (!safe) Report(act.Name is "CALC" or "FORMULATION" ? Severity.严重 : Severity.重要, "409", "玩家填的内容直接拿去算", act.Line, "玩家填 0、负数、很大的数或者乱写的时候，算出来的不对，有的写法还会让服务端停掉。", "先 MOV U1 0，再 MOV U1 \"%INPUTSTR\"，#IF 里限制最小和最大（CHKVAR U1 >= 1、CHKVAR U1 <= 100），再拿 U1 去算。", page);
            }
            else if (Is(act, Gives) || Is(act, Takes))
                Report(Severity.重要, "220", "玩家填的数直接拿去给或者扣", act.Line, "没有查过玩家填的是不是数字、够不够、有没有超。", "先 MOV U1 0，再 MOV U1 \"%INPUTSTR\"，#IF 里限制最小和最大，再写 <$STR(U1)>。", page);
            return;
        }

        // 存进变量以后，用之前要限制最小和最大
        bool counts = act.Name is "LOOPGOTO" or "MUL" or "CALC" or "DIV" or "FORMULATION" or "INC" or "DEC";
        if (!counts && !Is(act, Gives) && !Is(act, Takes)) return;
        foreach (string variable in act.Args.Skip(act.Name is "MUL" or "CALC" or "DIV" or "INC" or "DEC" or "LOOPGOTO" ? 1 : 0).SelectMany(Variables).Distinct())
        {
            if (!Typed(page, variable)) continue;
            var about = step.Facts.Where(f => f.Comparison is { } c && Flow.Variable(c.Subject) == variable).ToList();
            bool low = about.Any(f => f.AtLeast != null), high = about.Any(f => f.AtMost != null);
            if (low && (high || act.Name is not ("LOOPGOTO" or "MUL" or "CALC" or "FORMULATION"))) continue;
            Report(!low && act.Name is not ("INC" or "DEC") ? Severity.严重 : Severity.重要, "221", low ? "玩家填的数没有限制最大" : "玩家填的数没有限制最小", act.Line,
                low ? $"{variable} 是玩家填的，太大的时候会算错，或者超过循环上限少发。" : $"{variable} 是玩家填的，可能是 0 或者负数。",
                $"上面 #IF 里加上 CHKVAR {variable} >= 1 和 CHKVAR {variable} <= 100（最大的数自己定）。", page);
            return;
        }
    }

    private static IEnumerable<string> Variables(string text)
    {
        if (Flow.Variable(text) is var whole && Regex.IsMatch(whole, @"^[A-Z]\d+$")) return [whole];
        return Regex.Matches(text, @"<\$STR\(([^)]+)\)>|%([A-Za-z]\d+)", RegexOptions.IgnoreCase).Select(m => (m.Groups[1].Success ? m.Groups[1] : m.Groups[2]).Value.ToUpperInvariant());
    }

    /// <summary>这个变量是不是在这一页里存过玩家填的内容。</summary>
    private static bool Typed(Page page, string variable) => Regex.Match(page.Name, @"^@Input(Integer|String)(\d+)$", RegexOptions.IgnoreCase) is { Success: true } box && variable == (box.Groups[1].Value.Equals("Integer", StringComparison.OrdinalIgnoreCase) ? "N" : "S") + box.Groups[2].Value || page.AllActs.Any(c => c.Name == "MOV" && Flow.Variable(c.Arg(0)) == variable && c.Args.Skip(1).Any(MentionsInput));

    // ---------------- 一段动作放在一起看 ----------------

    private void Block(List<Step> steps)
    {
        var page = steps[0].Page;
        var acts = steps[0].List;
        var facts = steps[0].Facts;

        // 背包放不下的会寄到邮箱，只提醒一声
        var give = steps.FirstOrDefault(s => Is(s.Command, ItemGives));
        if (give != null && _script.Kind is not (ScriptKind.Robot or ScriptKind.Monster) && !facts.Any(f => f.Check.Name is "HASBAGSPACE" or "CHECKBAGSIZE" or "CHECKBAGGAGE" or "CHECKHUMBAG"))
        {
            var paid = acts.FirstOrDefault(c => c.Name is "TAKEGOLD" or "TAKECREDIT" or "TAKECURRENCY" or "TAKEPEARLS" && c.Verdict == Verdict.Taken);
            var marked = acts.FirstOrDefault(c => Is(c, Marks) || c.Name is "MOV" or "INC" && Regex.IsMatch(c.Arg(0), @"^U\d+$", RegexOptions.IgnoreCase));
            if ((paid ?? marked) is { } lost)
                Report(Severity.提醒, "304", "给物品以前没查背包有没有空格", give.Command.Line, $"背包放不下的会寄到邮箱，{(paid != null ? "扣掉的不会白扣" : "东西不会丢")}，只是玩家要自己去领。", $"想让玩家当场拿到，#IF 里加一行 HASBAGSPACE >= {Math.Max(1, acts.Count(c => Is(c, ItemGives)))}，#ELSEACT 里提示背包满了。", page);
        }

        // 先扣，过几秒再给
        if (acts.FirstOrDefault(c => c.Name is "DELAYGOTO" or "DELAYCALL") is { } wait && acts.FirstOrDefault(c => Is(c, Takes)) is { } took && !acts.Any(c => Is(c, Gives) || c.Name is "INC" or "SET") &&
            _script.Find("[" + wait.Args.FirstOrDefault(a => a.StartsWith('@')) + "]") is { } later && later.AllActs.Any(c => Is(c, Gives)))
            Report(Severity.重要, "305", "扣完要等几秒才给，掉线就白扣", wait.Line, $"{took.Name} 已经扣了，奖励写在 {later.Key} 里，要等几秒。玩家这时候掉线、小退或者用回城卷，那一页就取消了，扣的不退。", "不需要等的就直接给。一定要等，扣的时候用 U 变量记一笔，再在 [@_Login] 里补发。", page);

        // GOTO 之后，本页剩下的段照样执行
        var jump = acts.FirstOrDefault(c => c.Name == "GOTO");
        if (jump != null && !acts.Any(c => c.Name == "BREAK"))
        {
            var after = page.Segments.SkipWhile(s => s != steps[0].Segment).Skip(1).FirstOrDefault(s => s.Checks.Count == 0 && s.Acts.Any(c => Is(c, Gives) || Is(c, Takes)));
            if (after != null)
                Report(Severity.严重, "222", "GOTO 后面没写 BREAK，下面照样执行", jump.Line, $"GOTO 只是记下来等会儿跳，这一页下面的段会先跑完。下面第 {after.Acts.First(c => Is(c, Gives) || Is(c, Takes)).Line.Number} 行没有条件，谁都会执行到。", "在 GOTO 下面加一行 BREAK。", page);
        }

        // 循环写了头没写尾
        int open = 0;
        Command? head = null;
        foreach (var act in acts)
            if (act.Name is "WHILE" or "ETWHILE") { open++; head ??= act; }
            else if (act.Name is "ENDWHILE" or "ETENDWHILE") open--;
        if (open > 0) Report(Severity.重要, "513", "WHILE 没写 ENDWHILE", head!.Line, "循环没有结尾，条件不成立的时候，这一段 #ACT 后面的都不执行。", "在循环最后加一行 ENDWHILE。", page);

        // 换了地图，对话框里的按钮就点不动了
        if (_script.Kind == ScriptKind.Npc && acts.FirstOrDefault(c => Is(c, Moves)) is { } move)
        {
            var say = ReferenceEquals(acts, steps[0].Segment.Acts) ? steps[0].Segment.Say : steps[0].Segment.ElseSay;
            if (say.FirstOrDefault(l => Regex.IsMatch(l.Text, @"/@(?!exit\b|close\b)[^>]+>", RegexOptions.IgnoreCase)) is { } button)
                Report(Severity.一般, "514", "传送以后按钮点不动", button, $"这一段先执行了 {move.Name}，人到了别的地图，再点这个 NPC 的按钮没反应。", "要给的东西放在传送前面给。传送的这一段不要再放按钮。", page);
        }
    }

    // ---------------- 页和页之间 ----------------

    private void Jumps()
    {
        var pages = _script.Pages.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var edges = new List<(Page From, Page To, Step Step, bool Loop)>();
        foreach (var step in _flow.Steps)
        {
            var act = step.Command;
            if (act.Verdict != Verdict.Taken || act.Name is not ("GOTO" or "LOOPGOTO" or "DELAYGOTO" or "GROUPGOTO" or "TIMERECALL" or "TIMERECALLGROUP")) continue;
            if (act.Args.Skip(act.Name.StartsWith("TIME") || act.Name == "DELAYGOTO" ? 1 : 0).FirstOrDefault() is not { } raw) continue;
            string target = raw.Trim('"', '[', ']');
            if (target.Contains("<$") || target.Contains('%'))
            {
                string prefix = Regex.Split(target, @"<\$|%")[0];
                if (prefix.Length > 1 && _script.Pages.FirstOrDefault(p => !p.Reachable && p.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) is { } lost)
                    Report(Severity.重要, "515", "用变量拼页名，跳不过去", act.Line, $"引擎开服时顺着写死的页名去读页面，拼出来的它不知道，{lost.Key} 这样的页没有读进来，跳过去没反应。", "一个一个写：#IF 查变量等于几，#ACT 里 GOTO 写死的页名。", step.Page);
                continue;
            }
            if (!target.StartsWith('@')) target = "@" + target;
            string bare = target.Split('(')[0];
            var to = _script.Find("[" + target + "]") ?? _script.Pages.FirstOrDefault(p => p.Name.Split('(')[0].Equals(bare, StringComparison.OrdinalIgnoreCase));
            if (to == null) { Missing(step.Page, act.Line, target, pages); continue; }
            if (act.Name is "GOTO" or "LOOPGOTO") edges.Add((step.Page, to, step, act.Name == "LOOPGOTO"));
        }
        foreach (var page in _script.Pages)
            foreach (var line in page.Segments.SelectMany(s => s.Say.Concat(s.ElseSay)))
                foreach (Match m in Regex.Matches(line.Text, @"<[^<>]*?/(?<page>@[^<>/]+)>"))
                    if (m.Groups["page"].Value is var link && !link.Contains('$') && _script.Find("[" + link + "]") == null && _script.Pages.All(p => !p.Name.Split('(')[0].Equals(link.Split('(', ',')[0], StringComparison.OrdinalIgnoreCase)))
                        Missing(page, line, link, pages);

        // 一次点击里跳回自己
        foreach (var group in edges.Where(e => e.From == e.To && !e.Loop).GroupBy(e => e.From))
        {
            var always = group.FirstOrDefault(e => e.Step.Segment.Checks.Count == 0);
            if (group.Count() >= 2)
                Endless("410", "一页里两次跳回自己", "全服会卡死", group.ElementAt(1).Step.Command.Line, "每跳一次又多排两次", "，永远跑不完，全服所有人都动不了，只能强行关掉。", "要重复做，用有次数的循环：MOV U9 0，WHILE U9 < 10，……，INC U9 1，ENDWHILE。", group.Key);
            else if (always.Step != null)
                Endless("411", "页面不停地跳回自己", "", always.Step.Command.Line, "没有条件地 GOTO 自己", "，会一直执行下去停不下来。", "加上条件，或者用有次数的 WHILE 循环。", group.Key);
        }
        foreach (var edge in edges.Where(e => e.Loop && e.From == e.To))
            Endless("412", "LOOPGOTO 自己套自己", "全服会卡死", edge.Step.Command.Line, "每一层都再循环一遍，次数是一层一层乘起来的", "，全服都会动不了。", "要循环的内容单独写一页，LOOPGOTO 指到那一页去。", edge.From);
        // 两页没有条件地互相跳
        var sure = edges.Where(e => !e.Loop && e.From != e.To && e.Step.Segment.Checks.Count == 0).ToList();
        foreach (var edge in sure)
            if (sure.FirstOrDefault(e => e.From == edge.To && e.To == edge.From) is { Step: not null } back && string.CompareOrdinal(edge.From.Key, back.From.Key) < 0)
                Endless("413", "两页互相跳，停不下来", "", edge.Step.Command.Line, $"{edge.From.Key} 跳到 {back.From.Key}，那边又跳回来，都没有条件", "，会一直跑下去。", "去掉其中一个 GOTO，或者加上条件。", edge.From);
    }

    /// <summary>绕起来没有尽头的。引擎有了一次执行的上限以后，到了上限会停，但是停下以前做过的都算数。</summary>
    private void Endless(string id, string title, string hangs, SourceLine line, string what, string forever, string fix, Page page)
    {
        if (!_now.RunsGuarded) { Report(Severity.严重, id, title + (hangs.Length > 0 ? "，" + hangs : ""), line, what + forever, fix, page); return; }
        bool trades = page.AllActs.Any(c => Is(c, Gives) || Is(c, Takes));
        Report(trades ? Severity.严重 : Severity.重要, id, title, line, what + "。要跑到一次执行的上限（Configs\\ScriptLimits.ini），引擎才把它停下，玩家看到“没有执行完”。" + (trades ? "停下以前已经给了、扣了好多遍，都不会退回来。" : ""), fix, page);
    }

    private readonly HashSet<string> _missing = [];

    private void Missing(Page page, SourceLine line, string target, HashSet<string> pages)
    {
        string bare = target.Split('(', ',')[0];
        if (bare.StartsWith("@@") || EngineHost.BuiltInPages.Contains("[" + bare + "]") || bare.ToUpperInvariant() is "@EXIT" or "@CLOSE" or "@BACK") return;
        // 引用进来的公共文件会被很多脚本用到，同一行只说一次
        if (!_missing.Add(line.File + line.Number + bare)) return;
        string? near = pages.Select(p => (Name: p, Far: EngineHost.Distance(p.ToUpperInvariant(), bare.ToUpperInvariant()))).Where(p => p.Far <= (bare.Length > 5 ? 2 : 1)).OrderBy(p => p.Far).Select(p => p.Name).FirstOrDefault();
        Report(Severity.一般, "516", "要去的页不存在", line, $"没有 [{bare}] 这一页，点了、跳了都没反应，也不报错。", near != null ? $"是不是想写 {near}？" : $"补上 [{bare}] 这一页，或者改成已经有的页名。", page);
    }
}
