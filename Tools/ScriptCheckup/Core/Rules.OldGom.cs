// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;

namespace ScriptCheckup;

public sealed partial class Rules
{
    // ---------------- 老 GOM 命令，用错了会白送、白扣的写法 ----------------
    // 引擎还没认得的命令不会走到这里，前面已经报过“要等合并”。

    /// <summary>引擎留着这一行，但是走到这里一定停下。</summary>
    private static bool Unusable((string Type, string[] Params) e) => e.Type == "InvalidCost" || e.Type.StartsWith("ClassicGom") && e.Params is ["INVALID", ..];

    /// <summary>收不够就停在这一行、后面的动作都不执行的。</summary>
    private bool HaltingTake(Command c) => _now.HaltingTakes.Contains(c.Name) || SignedTake(c);
    private bool Halts(Command c) => HaltingTake(c) || StopsShort.Contains(c.Name) || c.Name == "TAKE" && c.Engine.Any(e => e.Type.StartsWith("ClassicGom"));

    /// <summary>前面已经单独报过“先给后收”“分两段给”的那些给东西的行。</summary>
    private readonly HashSet<Command> _toldGifts = [];

    /// <summary>引擎报错时自己带着正确写法，直接拿来用。</summary>
    private static string? Usage(string message) => Regex.Match(message, @"正确写法：(.+)$") is { Success: true } m ? "正确的写法：" + m.Groups[1].Value.TrimEnd('。') + "。" : null;

    private static string Reason(string message) => Regex.Replace(message, @"。?正确写法：.+$", "").TrimEnd('。');

    /// <summary>玩家自己想触发几次就几次的页，和他是怎么做到的。</summary>
    private static readonly (Regex Page, string How)[] Repeatable =
    [
        (Match("Walk|Run"), "走一步就触发一次，来回走就能一直拿"),
        (Match("TakeOnEx|TakeOffEx|BeginTakeOn|BeginTakeOff"), "脱了再穿就触发一次，能一直拿"),
        (Match(@"(Hum)?DropItem|_(DropItemBefore|PickUp)(\(.*\))?"), "丢下再捡起来就触发一次，能一直拿"),
        (Match(@"_(Equip|Unequip|TakeOnBefore|TakeOffBefore)(\(.*\))?"), "脱了再穿就触发一次，能一直拿"),
        (Match(@"_(Attack|AttackDamage|StruckDamage)(\(.*\))?|ItemDamage"), "打中一下、挨打一下就触发一次，两个号互相打就能一直拿"),
        (Match(@"_(Magic|BeginMagic|BuffAdd|BuffEnd)(\(.*\))?|Mag(Self|Tag|Mon)Func(Ex)?\d*|Buff2(Open|Close)"), "放一次技能就触发一次，能一直拿"),
        (Match("ProtectHP"), "血少了就触发一次，两个号互相打就能一直拿"),
        (Match("BeginWeaponUnlock"), "点一次取回武器就触发，还没取走也算，能一直拿"),
        (Match("BeginBuyUserItem"), "买别人摊位的东西以前触发，两个小号来回买卖就能一直拿"),
        (Match("ChangeHumNameOK"), "改一次名字就触发一次，改来改去能一直拿"),
        (Match("ConfirmMasterRecall"), "师徒两个号召一次就触发一次，能一直拿"),
        (Match("OnHorse|OffHorse"), "上马、下马就触发一次，能一直拿"),
        (Match("WeaponRefineBroke|WeaponRefineFail"), "升级可以不放材料，拿最便宜的武器去升，一次只花一千多金币就来领一回"),
        (Match("GetBackupgWeapon"), "取回武器就触发，不管升没升成，过期退回来也算，能一直拿"),
        (Match("Attack|MagicAttack|Struck|MagicStruck|SlaveAttack|SlaveMagicAttack|SlaveStruck|SlaveMagicStruck"), "打中一下、挨打一下就触发一次，两个号互相打就能一直拿"),
        (Match(@"Magic\d+"), "放一次技能就触发一次，对着空地放也算，能一直拿"),
        (Match("BuffClose"), "隐身、魔法盾没了就触发，自己再放一次又来，能一直拿"),
        (Match("StartAutoPlayGame|StopAutoPlayGame"), "开、关挂机就触发一次，能一直拿"),
        (Match("QueryHumNameOK|HumNameExists|HumNameFilter|NameLengthFail|ChangeHumNameFail"), "查一次名字就触发一次，能一直拿"),
        (Match("StartMyShop|ConfirmShopItemUp|ConfirmShopItemDown"), "上架再下架就触发一次，能一直拿"),
        (Match("BuyUserShopItem|GetUserShopItemMoney"), "两个小号来回买卖就触发一次，能一直拿"),
        (Match(@"ItemIntoBox\d+|ItemOutBox\d+"), "放进格子、再取出来就触发一次，能一直拿"),
    ];
    private static Regex Match(string names) => new($"^@({names})$", RegexOptions.IgnoreCase);
    private static string? HowOften(Page page) => Repeatable.FirstOrDefault(r => r.Page.IsMatch(page.Name)).How;

    /// <summary>只在这几页里有用的命令，写到别处引擎报错停下，或者不起作用。</summary>
    private static readonly Dictionary<string, (Regex Page, string Shown)> OnlyIn = new()
    {
        ["UNALLOWITEMINTOBOX"] = (Match(@"ItemIntoBox\d+"), "[@ItemIntoBox编号]"), ["MAGICDISABLED"] = (Match(@"Magic\d+"), "[@Magic技能号]"),
        ["STOPTAKEON"] = (Match("BeginTakeOn"), "[@BeginTakeOn]"), ["STOPTAKEOFF"] = (Match("BeginTakeOff"), "[@BeginTakeOff]"),
        ["STOPWEAPONUNLOCK"] = (Match("BeginWeaponUnlock"), "[@BeginWeaponUnlock]"), ["FORBIDMYSHOP"] = (Match("StartMyShop"), "[@StartMyShop]"),
        ["CONFIRMSHOPITEMUP"] = (Match("ConfirmShopItemUp"), "[@ConfirmShopItemUp]"), ["CONFIRMSHOPITEMDOWN"] = (Match("ConfirmShopItemDown"), "[@ConfirmShopItemDown]"),
        ["STOPOP"] = (Match("BeginBuyUserItem"), "[@BeginBuyUserItem]"), ["CHANGEHUMNAMEFILE"] = (Match("ChangeHumNameOK"), "[@ChangeHumNameOK]"),
        ["CHANGEDAMAGEVALUE"] = (Match(@"_AttackDamage|_StruckDamage"), "[@_AttackDamage]、[@_StruckDamage]"),
    };

    /// <summary>做不成会停在这一行的命令，和做之前该先查什么。空的就是查不了，只能先做、再扣。</summary>
    private static readonly Dictionary<string, (Regex? Guard, string Why, string Fix)> MayStop = new()
    {
        ["CHANGEHUMNAME"] = (null, "名字有人用了、人在队伍里，都改不成", "把 CHANGEHUMNAME 挪到扣钱的前面：没改成会停在那一行，后面的就不扣。"),
        ["CHANGEBAGCOUNT"] = (new("BAGMAXCOUNT", RegexOptions.IgnoreCase), "背包到顶了就加不上", "扣钱以前先查：#IF 写 CHECKCALC <$BAGMAXCOUNT> >= 86，成立就提示“已经最大了”再 BREAK。"),
        ["AUTOTAKEOFFITEM"] = (new("BAG", RegexOptions.IgnoreCase), "背包满了、装备脱不下来就停", "先脱，再扣钱；或者 #IF 里加一行 HASBAGSPACE >= 1。"),
        ["ADDGUILDMEMBER"] = (new("GUILD", RegexOptions.IgnoreCase), "对方不在线、有行会了、行会满了都加不进去", "先加人，再扣钱。"),
        ["BAGITEMINTOBOX"] = (new("ITEM", RegexOptions.IgnoreCase), "背包里没有、格子占着就停", "先放进去，再扣钱。"),
        ["ADDSHOPITEM"] = (null, "东西不够、摊位满了都上不了架", "先上架，再扣钱。"),
        ["DELSHOPITEM"] = (null, "数量对不上就下不了架", "先下架，再扣钱。"),
        ["TAKEMINE"] = (new("MINE", RegexOptions.IgnoreCase), "矿石不够就停", "#IF 里先用 CHECKMINE 查够不够。"),
        ["TAKECASTLEGOLD"] = (new("CASTLEGOLD", RegexOptions.IgnoreCase), "金库不够就停", "#IF 里先用 CHECKCASTLEGOLD 查够不够。"),
        ["DELBOXITEM"] = (new("BOXITEM", RegexOptions.IgnoreCase), "格子里没有、数量不够就停", "#IF 里先用 CHECKBOXITEMCOUNT 查格子里有没有。"),
        ["SETUPGRADEITEM"] = (new("BOXITEM", RegexOptions.IgnoreCase), "格子里没有东西就停", "#IF 里先用 CHECKBOXITEMCOUNT 查格子里有没有；或者先写这一行，再扣钱。"),
        ["LINKBAGITEM"] = (new("ITEM", RegexOptions.IgnoreCase), "背包里没有那件东西就停", "先写这一行，关联上了再扣钱。"),
        ["LINKITEMBYMAKEINDEX"] = (new("ITEM", RegexOptions.IgnoreCase), "背包里没有那件东西就停", "先写这一行，关联上了再扣钱。"),
        ["DELLINKITEM"] = (null, "没有关联物品、东西不在背包里了就停", "先收走东西，再扣钱。"),
        ["TAGMAPMOVE"] = (new("TAGMAP", RegexOptions.IgnoreCase), "那个编号没记过位置、这张图不让传送，都会停", "#IF 里先查记过没有：NOT EQUAL <$TAGMAPNAME1> \"\"，编号跟着改；或者先传送，再扣钱。"),
        ["TAKEW"] = (new("CHECKITEMW|USEITEM|G_|CHECKUSEITEM", RegexOptions.IgnoreCase), "身上没穿就停", "#IF 里先查身上穿没穿。"),
    };

    private static readonly Regex Someone = new(@"^(?<who>P|S\d+|<\$STR\(S\d+\)>)\.(?<name>[A-Z].*)$", RegexOptions.IgnoreCase);

    private readonly HashSet<string> _renamed = new(StringComparer.OrdinalIgnoreCase);
    private bool _renames;

    /// <summary>有没有脚本让玩家改名，改名时换了哪几个文件里的名字。</summary>
    private void RememberNames(List<Command> acts)
    {
        _renames = acts.Any(c => c.Name == "CHANGEHUMNAME" && c.Verdict == Verdict.Taken);
        foreach (var act in acts.Where(c => c.Name == "CHANGEHUMNAMEFILE")) _renamed.Add(BareFile(act.Arg(0)));
    }

    /// <summary>
    /// 按名字往文件里记的，记在哪个文件。Envir\NameLists 里的 txt 改名时引擎自己会换，不算；ini 要同一页里给东西才算，别的多半只是排行、资料。
    /// </summary>
    private string? NamedByPlayer(Command act)
    {
        bool name = act.Line.Text.Contains("<$USERNAME>", StringComparison.OrdinalIgnoreCase);
        string? file = act.Name switch
        {
            "ADDTEXTLIST" or "ADDTEXTLISTEX" when name => act.Args.FirstOrDefault(a => a.Contains(".txt", StringComparison.OrdinalIgnoreCase)),
            "ADDNAMELIST" => "NameLists\\" + ListName(act).Replace('/', '\\'),
            "WRITECONFIGFILEITEM" when name && act.Args.Skip(1).Take(2).Any(a => a.Contains("<$USERNAME>", StringComparison.OrdinalIgnoreCase)) && _script.Pages.FirstOrDefault(p => p.AllActs.Contains(act)) is { } page && page.AllActs.Any(c => Is(c, Gives)) => act.Arg(0),
            _ => null,
        };
        if (file == null) return null;
        // ..\ 开头的从 Envir 算起；NameLists\..\QuestDiary 就是 QuestDiary
        var parts = new List<string>();
        foreach (string part in file.Trim('"').Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries))
            if (part == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else if (part != ".") parts.Add(part);
        return parts.Count == 0 || parts.Count > 1 && parts[0].Equals("NameLists", StringComparison.OrdinalIgnoreCase) && parts[^1].EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ? null : "..\\" + string.Join('\\', parts);
    }

    private static string BareFile(string path) => path.Trim('"').Replace('\\', '/').Split('/')[^1];

    private void OldGom()
    {
        _reportedTimers.Clear();
        HashSet<Page> clicked = _script.Kind is (ScriptKind.Monster or ScriptKind.Robot) ? [] : Open();
        foreach (var step in _flow.Steps)
        {
            var (page, act) = (step.Page, step.Command);
            if (act.Verdict != Verdict.Taken) continue;
            WrongPage(page, act);
            Stopping(step);
            Upgrading(step);
            Recycling(step);
            if (clicked.Contains(page)) ForNothing(step);
            if (act.Name == "GOTOLABEL") Crowd(step);
            if (act.Name == "STARTATTACK" && !step.Before.Concat(step.Earlier.SelectMany(e => e.Yes.Concat(e.No))).Any(c => c.Name == "SETATTACKRANGE"))
                Report(Severity.重要, "523", "没先写切哪里", act.Line, "同一页里 STARTATTACK 前面没有 SETATTACKRANGE，引擎不知道切哪里，报错停在这一行，下面的都不执行。", "在上面加一行 SETATTACKRANGE <$X> <$Y> 3 2 0 10，要和 STARTATTACK 写在同一页，中间不能有延时。", page);
            if (_renames && NamedByPlayer(act) is { } kept && !_renamed.Contains(BareFile(kept)))
                Report(Severity.严重, "227", "改个名字就能再来一次", act.Line, $"你的脚本里有在线改名（CHANGEHUMNAME），{BareFile(kept)} 是按名字记的，改名时没有跟着换。玩家改个名字，这里记的就对不上他了，能再领一次。", $"在 00Default.txt 的 [@ChangeHumNameOK] 里加一行 CHANGEHUMNAMEFILE {kept}。", page);
        }
        foreach (var page in _script.Pages.Where(p => p.Reachable))
        {
            // 放进格子时记“放好了”，关框、换页都不会清。记在标志位里、变量里都一样
            if (Regex.IsMatch(page.Name, @"^@ItemIntoBox\d+$", RegexOptions.IgnoreCase) && page.AllActs.FirstOrDefault(c => (c.Name is "SET" or "MOV" && Flow.Variable(c.Arg(1)) == "1" || c.Name == "INC") && c.Verdict == Verdict.Taken) is { } mark)
                foreach (var use in _flow.Steps.Where(s => s.Page != page && (Is(s.Command, Gives) || s.Command.Name == "CHANGEITEMADDVALUE") && s.Facts.Any(f => mark.Name == "SET" ? f.Holds && f.Check.Name == "CHECK" && f.Check.Arg(0) == mark.Arg(0) : (f.AtLeast ?? f.AtMost) != null && Flow.Variable(f.Comparison!.Value.Subject) == Flow.Variable(mark.Arg(0))) && !s.Facts.Any(f => f.Check.Name.Contains("BOXITEM") || f.Check.Line.Text.Contains("BOXITEM", StringComparison.OrdinalIgnoreCase)) && !s.List.Any(c => c.Name == "DELBOXITEM")).Take(1))
                    Report(Severity.严重, "228", "拿“放好了”的记号当东西还在", use.Command.Line, $"{mark.Arg(0)} 是在 {page.Key} 里记的。玩家放进去以后关掉框、换一页，或者把东西卖掉丢掉，记号还在，东西已经不在格子里了，这里照样给。", "这里的 #IF 当场再查一次：CHECKBOXITEMCOUNT 0，再比 <$BOXITEM[0].NAME> 是不是要的那件，然后用 DELBOXITEM 收走。", use.Page);
            foreach (var line in page.Segments.SelectMany(s => s.Say.Concat(s.ElseSay)))
            {
                if (Regex.Match(line.Text, @"/@[^<>/()]+\([^)]*<\$") is { Success: true })
                    Report(Severity.重要, "524", "按钮带的参数只能写死", line, "按钮括号里写了 <$…> 这种变量，客户端点不动这个按钮。", "一种情况写一个按钮，参数写死；或者先把数存进变量，点进去以后再拿变量用。", page);
                foreach (System.Text.RegularExpressions.Match tag in Regex.Matches(line.Text, @"<ITEMBOX:(\d+)", RegexOptions.IgnoreCase))
                    if (!_engine.IsCommand("CHECKBOXITEMCOUNT", true))
                    {
                        if (Later.Page("ItemIntoBox") is { } wait) Report(Severity.重要, "522", "物品框的标签要等引擎更新才认得", line, $"这一版引擎还不认得 <ITEMBOX:…>，框弹不出来，玩家看到的是一串乱字。要等{wait}合进来。", Upcoming.Fix(wait, null), page);
                        break;
                    }
                    else if (!int.TryParse(tag.Groups[1].Value, out int slot) || slot >= ItemBoxSlotLimits.MaxSlots)
                    {
                        const int last = ItemBoxSlotLimits.MaxSlots - 1;
                        Report(Severity.重要, "522", $"物品框的编号最多到 {last}", line, $"编号 {tag.Groups[1].Value} 太大，最多开 {ItemBoxSlotLimits.MaxSlots} 格。", $"编号写 0 到 {last}。后面 CHECKBOXITEMCOUNT、DELBOXITEM、[@ItemIntoBox编号] 里的编号跟着改。", page);
                    }
            }
        }
    }

    /// <summary>爆率文件里“物品|@页面”，页面在不在、这个文件能不能这样写。</summary>
    public List<Finding> Drops(IEnumerable<(string File, int Line, string Text, string Page)> rows, IEnumerable<Script> scripts)
    {
        _found.Clear();
        var common = scripts.FirstOrDefault(s => s.Kind == ScriptKind.Default);
        foreach (var (file, number, text, name) in rows)
        {
            var line = new SourceLine(text, file, number);
            string bare = System.IO.Path.GetFileNameWithoutExtension(file.Replace('\\', '/'));
            if (!_engine.IsCommand("ALLOWDROP", false))
            {
                if (Later.Command("ALLOWDROP", false) is { } wait) Report(Severity.重要, "527", "爆率里的“物品|@页面”没有用", line, $"这一版引擎不认得这种写法，会说没有这件物品，这一行不掉东西。要等{wait}合进来。", Upcoming.Fix(wait, "把 | 和后面的页名删掉，就是普通的爆率。"));
            }
            else if (bare.StartsWith("00Strongbox", StringComparison.OrdinalIgnoreCase) || bare.StartsWith("00Blackstone", StringComparison.OrdinalIgnoreCase) || bare.StartsWith("00Awakening", StringComparison.OrdinalIgnoreCase))
                Report(Severity.重要, "527", "爆率里的“物品|@页面”没有用", line, "宝箱、黑铁盒、分解的爆率文件不能这样写，引擎启动时报错，这一行不用，永远开不出来。", "把 | 和后面的页名删掉。要限制总数，换成怪物掉落。");
            else if (common?.Find(name) is not { } page)
                Report(Severity.重要, "527", "爆率里的“物品|@页面”没有用", line, $"00Default.txt 里没有 {name} 这一页，这件东西永远不掉，也不报错。", $"在 00Default.txt 里写上 {name}，里面放 ALLOWDROP 1。");
            else if (!page.AllActs.Any(c => c.Name == "ALLOWDROP" && c.Arg(0) != "0"))
                Report(Severity.重要, "527", "爆率里的“物品|@页面”没有用", page.Header, $"{file} 第 {number} 行要问这一页掉不掉，这一页里没有写 ALLOWDROP 1，那件东西永远不掉。", "该掉的那一段 #ACT 里加一行 ALLOWDROP 1。");
        }
        return _found.ToList();
    }

    private void WrongPage(Page page, Command act)
    {
        if (act.Name is "CHANGEBAGCOUNT" or "SETSTORAGEOPEN" && Regex.IsMatch(page.Name, "^@BeginTake(On|Off)$", RegexOptions.IgnoreCase))
            Report(Severity.重要, "525", "写错了页，这一行不起作用", act.Line, $"{act.Name} 不能写在 {page.Key} 里，引擎会报错停下。", "写到 NPC 的页里，或者双击物品的页里。", page);
        // 触发页用 CALLEX 叫过来的，当场就跑，写在这里也算
        if (!OnlyIn.TryGetValue(act.Name, out var only) || only.Page.IsMatch(page.Name) || !page.Reachable && !only.Page.IsMatch(page.Name) && page.Name.StartsWith("@_")) return;
        if (_script.Kind == ScriptKind.Called || _script.Pages.Any(p => only.Page.IsMatch(p.Name) && p.AllActs.Any(c => c.Name == "CALLEX" && Flow.Target(c.Arg(0)).Equals(page.Name, StringComparison.OrdinalIgnoreCase)))) return;
        Report(Severity.重要, "525", "写错了页，这一行不起作用", act.Line, $"{act.Name} 只在 {only.Shown} 里有用。写在 {page.Key} 里拦不住，后面的动作也可能停下。用 GOTO 从那一页跳过来也不行，跳过来的时候已经晚了。", $"直接写到 {only.Shown} 那一页里。", page);
    }

    /// <summary>先扣了、先给了，再碰到一条可能停下来的。</summary>
    private void Stopping(Step step)
    {
        var act = step.Command;
        (Regex? Guard, string Why, string Fix) may;
        if (Someone.Match(act.Name) is { Success: true } other)
        {
            string who = other.Groups["who"].Value;
            may = (new(@"^(NOT\s+)?" + Regex.Escape(who) + @"\.", RegexOptions.IgnoreCase), who.Equals("P", StringComparison.OrdinalIgnoreCase) ? "面前没有人就停在这里" : "那个人不在线就停在这里", $"#IF 里先加一行 {who}.CHECKLEVELEX > 0，对方在才往下走。");
        }
        else if (!MayStop.TryGetValue(act.Name, out may) &&
            !(act.Name == "TAKE" && act.Engine.Any(e => e.Type.StartsWith("ClassicGom")) && Fuzzy(act, out may)) && !TooLittle(step, out may)) return;
        if (may.Guard != null && step.Facts.Any(f => may.Guard.IsMatch(f.Check.Line.Text.Trim()))) return;
        if (Halts(act)) TimerBeforeCharge(step);
        // 前面刚关联上的，不用担心收不到
        if (act.Name == "DELLINKITEM" && step.Before.Any(c => c.Name is "SETUPGRADEITEM" or "LINKBAGITEM" or "LINKITEMBYMAKEINDEX" or "LINKGIVEITEM")) return;
        if ((Halts(act) || Someone.IsMatch(act.Name) && act.Name.Contains(".TAKE", StringComparison.OrdinalIgnoreCase)) && step.Before.FirstOrDefault(c => Is(c, Gives)) is { } gave)
        {
            _toldGifts.UnionWith(step.Before.Where(c => Is(c, Gives)));
            Report(Severity.严重, "229", "先给了，后面才收", act.Line, $"上面 {gave.Name} 已经给了，到这一行才收，{may.Why}，给出去的拿不回来，等于白送。", "把收东西的这一行挪到最前面，收到了才往下给。" + may.Fix, step.Page);
        }
        // 两条都会停，互相挡不住；钱和东西先扣了的才算亏
        else if (Due(act)?.Need == -1 && Halts(act)) return; // 怎么都收不到的，前面已经单独报过
        else if ((PaidIn(step.Before) ?? PaidBefore(step)) is { } paid)
            Report(Severity.重要, "306", "先扣了，后面这一步没做成就白扣", act.Line, $"{(step.Before.Contains(paid) ? "上面" : $"前面第 {paid.Line.Number} 行")} {paid.Name} 已经扣了，这一行{may.Why}，后面的不执行，扣掉的不退。", may.Fix, step.Page);
        else if (Halts(act) && !step.List.Any(c => Is(c, Gives)) && Afterwards(step) is { } still && _toldGifts.Add(still))
            Report(Severity.严重, "234", "没收到，后面那一段照样给", still.Line, $"上面第 {act.Line.Number} 行 {act.Name}，{may.Why}。停的只是那一段，这一段照样执行，一样没收到的人也能拿。", "把这一行挪到第 " + act.Line.Number + " 行下面，和收东西的写在同一段 #ACT 里，先收再给。" + may.Fix, step.Page);
    }

    // 定时回调已经记在玩家身上。收取失败只会停下当前段，不能撤销已开的定时器。
    private void TimerBeforeCharge(Step step)
    {
        if (Due(step.Command)?.Need == 0) return;
        var active = new Dictionary<string, (Command Start, Script Script, Page Page)>();
        var earlier = step.Earlier.Where((_, i) => step.Page.Segments[i].Checks.Count == 0).SelectMany(e => e.Yes);
        foreach (var c in earlier.Concat(step.Before).Where(c => c.Verdict == Verdict.Taken))
        {
            if (c.Name == "BREAK") return;
            if (c.Name == "BREAKTIMERECALL") { active.Remove("召回"); continue; }
            if (c.Name is "TIMERECALL" or "TIMERECALLGROUP")
            {
                active.Remove("召回");
                if (_script.Find("[" + Flow.Target(c.Arg(1)) + "]") is { } page) active["召回"] = (c, _script, page);
                continue;
            }
            if (c.Name is not ("SETONTIMER" or "ETSETONTIMER" or "SETOFFTIMER" or "ETSETOFFTIMER")) continue;
            bool et = c.Name.StartsWith("ET");
            if (!Number(c.Arg(0), out long index) || index < 0 || index > (et ? 30 : 255)) continue;
            string key = $"[@{(et ? "ETOnTimer" : "OnTimer")}{index}]";
            if (c.Name.EndsWith("OFFTIMER")) { active.Remove(key); continue; }
            if (Number(c.Arg(1), out long delay) && delay <= 0) continue;
            if (et && c.Args.Length > 2 && !c.Arg(2).Equals("QF", StringComparison.OrdinalIgnoreCase)) continue;
            var source = et && c.Args.Length == 2 ? _script : _defaultScript;
            if (source?.Find(key) is { } target) active[key] = (c, source, target);
        }
        foreach (var (start, script, target) in active.Values)
        {
            if (_reportedTimers.Contains(start) || !TimerGives(script, target)) continue;
            _reportedTimers.Add(start);
            string file = step.Command.Line.File == start.Line.File ? "" : step.Command.Line.File + " ";
            Report(Severity.重要, "235", "收取之前就开了发奖定时器", start.Line,
                $"{start.Name} 已经开了定时器。{file}第 {step.Command.Line.Number} 行 {step.Command.Name} 收取失败时，{target.Key} 仍可能到点发奖。",
                "把开定时器的命令挪到收取的下面，写在同一段 #ACT 里，收到了再开。", step.Page);
        }
    }

    private readonly HashSet<Command> _reportedTimers = [];

    // 只跟同一份脚本里写明页名的跳转。回调里自己先收取的，不当作白送。
    private static bool TimerGives(Script script, Page start)
    {
        var seen = new HashSet<Page>();
        var pending = new Stack<Page>();
        pending.Push(start);
        while (pending.TryPop(out var page))
        {
            if (!seen.Add(page)) continue;
            foreach (var segment in page.Segments)
            {
                foreach (var (list, other) in segment.Lists)
                {
                    if (other && segment.Checks.Count == 0) continue;
                    foreach (var c in list.Where(c => c.Verdict == Verdict.Taken))
                    {
                        if (c.Name == "BREAK" || Is(c, Takes)) break;
                        if (Worth(c)) return true;
                        if (c.Name is "GOTO" or "CALLEX" or "LOOPGOTO" && script.Find("[" + Flow.Target(c.Arg(0)) + "]") is { } next)
                            pending.Push(next);
                    }
                }
                if (segment.Checks.Count == 0 && segment.Acts.Any(c => c.Name == "BREAK" && c.Verdict == Verdict.Taken)) break;
            }
        }
        return false;
    }

    /// <summary>收钱收东西的，不够就停在那一行。先查过够不够的不会停。</summary>
    private bool TooLittle(Step step, out (Regex? Guard, string Why, string Fix) may)
    {
        var act = step.Command;
        may = default;
        // 查的那一行引擎没认出来，已经单独报过了，改好那一行就行
        if (!HaltingTake(act) || step.Segment.Checks.Any(c => c.Verdict is Verdict.Dropped or Verdict.Refused)) return false;
        if (step.Segment.Checks.Count == 0 && step.List == step.Segment.ElseActs) return false; // 没有条件，走不到 #ELSEACT
        if (Price(act) is var (subject, amount, _, noun))
        {
            if (Asked(step, subject, amount) is not var (seen, best, repeated)) return false;
            may = (null, Short(seen, best, amount, noun).TrimEnd('。') + "，不够就停在这一行", AskFirst(act, seen, repeated));
        }
        else may = act.Name switch
        {
            "TAKEPEARLS" => (new("PEARL", RegexOptions.IgnoreCase), "珍珠不够就停在这一行", "珍珠够不够没有现成的条件可以先查，只能靠这一行自己停下。"),
            "TAKEGUILDGOLD" => (new("GUILD.*GOLD|GOLD.*GUILD", RegexOptions.IgnoreCase), "行会资金不够就停在这一行", ""),
            _ => (new("ITEM|BOX|DLG|STORAGE", RegexOptions.IgnoreCase), "没有东西可收就停在这一行", ""),
        };
        return true;
    }

    /// <summary>这一段没收到就停了，后面哪一段不看收没收到，照样给东西。</summary>
    private Command? Afterwards(Step step)
    {
        if (step.Before.Any(c => c.Name == "BREAK")) return null;
        // 收到了才会记的，后面的段拿它当条件就没事
        var marks = step.After.Select(Recorded).Where(r => r != null).Select(r => r!.Value.Key).Concat(step.After.Where(c => c.Args.Length > 0).Select(c => Flow.Variable(c.Arg(0)))).Where(k => k.Length > 0).ToHashSet();
        foreach (var next in step.Page.Segments.SkipWhile(s => s != step.Segment).Skip(1))
        {
            if (next.Checks.Any(c => marks.Any(m => Speaks(Text(c), m)) || Price(step.Command) is var (subject, _, check, _) && (c.Name == check.Split(' ')[0] || About(c, step.Command.Name, subject))))
            {
                // 在这里拦下了，后面的段没收到的人走不到；没拦的，它记下来的一样当条件看
                var acts = next.Acts.Concat(next.ElseActs).ToList();
                if (acts.Any(c => c.Name == "BREAK")) return null;
                marks.UnionWith(acts.Where(c => c.Args.Length > 0).Select(c => Flow.Variable(c.Arg(0))).Where(k => k.Length > 0));
                continue;
            }
            foreach (var (list, other) in next.Lists)
                if ((!other || next.Checks.Count > 0) && list.TakeWhile(c => !Is(c, Takes)).FirstOrDefault(c => Is(c, Gives)) is { } gift) return gift;
            if (next.Checks.Count == 0 && next.Acts.Any(c => c.Name == "BREAK")) return null;
        }
        return null;
    }

    private static Command? PaidIn(IEnumerable<Command> list) => list.LastOrDefault(c => Is(c, Takes) && !Recycles.Contains(c.Name));

    /// <summary>钱在上一段扣，或者在 GOTO 过来的那一页扣，扣完没有给过别的东西。</summary>
    private Command? PaidBefore(Step step)
    {
        static bool Only(IEnumerable<Command> list) => list.All(c => Is(c, Takes) || Harmless.Contains(c.Name) || Recorded(c) != null);
        for (int i = step.Earlier.Count - 1; i >= 0; i--)
        {
            // 一段收金币、一段收元宝，看条件只走其中一段的，不算扣过
            var before = step.Page.Segments[i];
            if (HaltingTake(step.Command) && before.Checks.Count > 0 && !before.Acts.Concat(before.ElseActs).Any(c => c.Name == "BREAK")) continue;
            foreach (var list in new[] { step.Earlier[i].Yes, step.Earlier[i].No })
                if (PaidIn(list) is { } paid && Only(list)) return paid;
        }
        return _flow.Steps.Where(s => s.Page != step.Page && s.Command.Name is "GOTO" or "CALLEX" && s.Command.Verdict == Verdict.Taken && Jump(s.Command) == step.Page && Only(s.List)).Select(s => PaidIn(s.Before)).FirstOrDefault(p => p != null);
    }

    /// <summary>TAKE 名字 数量 模糊 改名：不够就一件不收，停在这一行。</summary>
    private static bool Fuzzy(Command act, out (Regex? Guard, string Why, string Fix) may)
    {
        may = (new("ITEM", RegexOptions.IgnoreCase), "数量不够就停", $"#IF 里先查 CHECKITEM {string.Join(' ', act.Args)}。");
        return true;
    }

    private void Upgrading(Step step)
    {
        var act = step.Command;
        if (act.Name != "CHANGEITEMADDVALUE" || !act.Args.Contains("+") || _script.Kind is not (ScriptKind.Npc or ScriptKind.Default or ScriptKind.Called)) return;
        // 刚给的新东西、升级成功才有的，不会越加越高；查过加了多少的、只来一次的也不算
        if (Regex.IsMatch(step.Page.Name, "^@WeaponRefineSuccess$", RegexOptions.IgnoreCase) || step.Before.Any(c => c.Name == "LINKGIVEITEM") && step.Before.Any(c => Is(c, ItemGives))) return;
        if (step.Facts.Any(f => Caps(f, act)) || step.Page.AllActs.Any(c => c.Name is "GETITEMADDVALUE" or "GETUPGRADECOUNT" or "GETITEMFIELDVALUE")) return;
        if (HowOften(step.Page) is { } how)
        {
            Report(Severity.严重, "230", "加属性没有写上限", act.Line, $"{step.Page.Key} {how.Replace("能一直拿", "能一直往上加").Replace("就来领一回", "就来加一次")}。", "只在升级成功时加，就写到 [@WeaponRefineSuccess]；这一页只放提示。", step.Page);
            return;
        }
        bool pays = step.Before.Concat(step.Earlier.SelectMany(e => e.Yes.Concat(e.No))).Any(c => Is(c, Takes));
        Report(pays ? Severity.提醒 : Severity.重要, "230", "加属性没有写上限", act.Line, pays ? "没有查已经加了多少，只要付得起就能一直往上加。" : "没有扣东西，也没有查已经加了多少，玩家一直点就一直加。",
            $"#IF 里加一行 CHECKITEMADDVALUE {act.Arg(0)} {act.Arg(1)} < 5，5 换成你要的上限。", step.Page);
    }

    /// <summary>这条判断管住了“最多加到多少”：查的是同一样属性，而且限的是最大。</summary>
    private static bool Caps(Fact fact, Command act)
    {
        if (fact.Comparison is not { } c || fact.AtMost == null && c.Op is not ("=" or "==")) return false;
        if (fact.Check.Name.Contains("ADDVALUE")) return fact.Check.Name != "CHECKITEMADDVALUE" || SameStat(fact.Check.Arg(1), act.Arg(1));
        // 用变量记加了几次，或者直接拿加了多少来比
        return Regex.IsMatch(c.Subject, @"ADDVALUE|UPGRADE|BOXITEM|USEITEM", RegexOptions.IgnoreCase) || c.Subject.Split(' ').Any(w => Variables(w).Any() || w.Contains('$') && !w.Contains("<$")) || fact.Check.Name is "CHKVAR" or "CHECKVAR" or "EQUAL" or "SMALL";
    }

    private static bool SameStat(string a, string b)
    {
        static HashSet<Stat> Read(string name) => Server.MirEnvir.StrengthenSystem.ParseStats(name.Trim('"') + ":1").Values.Keys.ToHashSet();
        var (one, two) = (Read(a), Read(b));
        return a.Equals(b, StringComparison.OrdinalIgnoreCase) || one.Count == 0 || two.Count == 0 || one.Overlaps(two); // 认不出是哪一样的，不乱说
    }

    private void Recycling(Step step)
    {
        var act = step.Command;
        if (!Recycles.Contains(act.Name)) return;
        string colours = act.Name == "TAKEBAGITEMCOLOR" ? act.Arg(0) : act.Arg(9);
        if (!colours.StartsWith('*') && colours.Split('|').Any(c => Regex.Match(c, @"^(\d+)(?:-(\d+))?$") is { Success: true } m && int.TryParse(m.Groups[1].Value, out int from) && (m.Groups[2].Success ? int.TryParse(m.Groups[2].Value, out int to) && from <= 255 && to >= 255 : from == 255)))
            Report(Severity.重要, "307", "按颜色 255 回收，神装会一起收走", act.Line, "颜色只看脚本改过的名字颜色。没改过颜色的东西都算 255，最好的装备也在里面，玩家一点就没了。", "把 255 去掉，只写你自己改过的颜色；或者改成按名字、按编号回收。", step.Page);
        // 收了几件放在第七项。后面不看它就给写死的数，一件没收也照样给
        string count = Flow.Variable(act.Arg(6));
        if (act.Arg(6).Length > 0 && step.Before.All(c => !Is(c, Takes)) && (Fixed(step.After.TakeWhile(c => c.Name != "BREAK")) ?? Below()) is { } gift)
            Report(Severity.严重, "231", "一件没收也照样给", gift.Line, $"{act.Name} 背包里没有要收的，不会停，也不报错，下面这一行照样给，可以一直点。", $"每件给多少直接写在 {act.Name} 里。另外要给的，下面另开一段 #IF 查 LARGE {count} 0，成立才给。", step.Page);

        // 给的数写死，或者前面刚存进去一个写死的数
        Command? Fixed(IEnumerable<Command> list) => list.FirstOrDefault(c => Is(c, Gives) && c.Args.All(a => Flow.IsConstant(a) || Flow.Variable(a) != count &&
            step.List.Concat(list).TakeWhile(b => b != c).LastOrDefault(b => b.Args.Length > 1 && Flow.Variable(b.Arg(0)) == Flow.Variable(a)) is { Name: "MOV" } put && Flow.IsConstant(put.Arg(1))));

        // 下面另开的一段什么都没查，照样会走到
        Command? Below()
        {
            if (step.List.Any(c => c.Name is "BREAK")) return null;
            foreach (var next in step.Page.Segments.SkipWhile(s => s != step.Segment).Skip(1))
                if (next.Checks.Count > 0) { if (next.Acts.Concat(next.ElseActs).Any(c => c.Name == "BREAK")) return null; }
                else if (Fixed(next.Acts) is { } given) return given;
                else if (next.Acts.Any(c => c.Name == "BREAK")) return null;
            return null;
        }
    }

    /// <summary>按钮点了就有、一点条件都没有的好处。</summary>
    private void ForNothing(Step step)
    {
        var act = step.Command;
        if (step.List.Any(c => Is(c, Takes)) || step.Facts.Any(f => !f.Check.Name.Contains("SAFEZONE")) || step.Page.AllActs.Any(c => c.Name == "GOTO" || Is(c, Takes))) return;
        string? what = act.Name switch
        {
            "STARTATTACK" or "DELMONHPEX" => "站着一直点就能一直切，不花力气打死首领",
            "CHANGEDAMAGE" when act.Args.Length > 2 && Number(act.Arg(1), out long times) && times > 100 => "加倍的时间到了再点一次又有，等于一直开着",
            "STRUCKDAMAGEABSORB" when act.Args.Length > 2 && Number(act.Arg(1), out long less) && less > 0 => "减伤的时间到了再点一次又有，等于一直开着",
            "PROTECTHP" when Number(act.Arg(2), out long seconds) && seconds != 0 => "防秒杀的时间到了再点一次又有，等于一直开着",
            "CHANGEHUMNEWVALUE" when act.Args.Length == 3 && Number(act.Arg(1), out long more) && more > 0 => "加的属性时间到了再点一次又有，等于一直开着",
            "AUTOADDGAMEGOLD" when act.Arg(0).Equals("START", StringComparison.OrdinalIgnoreCase) => "谁都能点，挂着不动就一直有元宝，小号也有",
            "OFFLINEPLAY" or "OFFLINE" when Number(act.Arg(1), out long exp) && exp > 0 => "谁都能点，下线挂着就有经验，次数不限",
            _ => null,
        };
        if (what != null) Report(act.Name is "STARTATTACK" or "DELMONHPEX" ? Severity.重要 : Severity.提醒, "232", "不花钱、不限次数，一直点一直有", act.Line, what + "。", act.Name is "STARTATTACK" or "DELMONHPEX" ? "写到双击物品的页里（00Default 的 [@_UseItem(编号)]），用一次少一个；或者先查、先扣再切。" : "想收钱、限次数的，#IF 里加上查，#ACT 最前面加上扣。本来就想白给的不用管。", step.Page);
    }

    /// <summary>GOTOLABEL 叫一群人跑同一页。</summary>
    private void Crowd(Step step)
    {
        if (step.Command.Args.FirstOrDefault(a => a.Trim('"', '[').StartsWith('@')) is not { } to || Named(Flow.Target(to)) is not { } page) return;
        var seen = new HashSet<Page>();
        Follow(page);
        if (page.AllActs.FirstOrDefault(c => c.Name == "GOTOLABEL" && c.Verdict == Verdict.Taken) is { } again && _crowded.Add(again))
            Report(Severity.重要, "526", "被叫来的页里又叫人", again.Line, $"{page.Key} 是 GOTOLABEL 叫来的，里面又写了 GOTOLABEL。引擎会报错停在这一行，不然越叫越多，没完没了。", "叫人只写在最开头那一页，被叫的页里只做自己的事。", page);

        // 查过、记过、扣过的，每个人只算一次。叫来的页里再 GOTO 去给的，一样是每人一份
        void Follow(Page at)
        {
            if (!seen.Add(at)) return;
            foreach (var (list, _) in at.Segments.SelectMany(s => s.Lists))
            {
                if (list.Any(c => Is(c, Takes) || Recorded(c) != null)) continue;
                if (list.FirstOrDefault(c => Worth(c) && c.Verdict is Verdict.Taken or Verdict.Complained) is { } gift && _crowded.Add(gift))
                    Report(Severity.重要, "233", "叫来的人每人领一份，小号也有", gift.Line, $"{step.Page.Key} 用 GOTOLABEL 叫一群人来跑 {page.Key}，来几个人就给几份。带几个小号组个队，一次就领几份。", "通知和提示放在这一页。奖励只给真正做了事的那个人；一定要人人有，就每个人先查、先记“领过了”。", at);
                foreach (var act in list) if (Jump(act) is { } next) Follow(next);
            }
        }
    }

    private readonly HashSet<Command> _crowded = [];
}
