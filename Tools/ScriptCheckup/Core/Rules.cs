// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.RegularExpressions;

namespace ScriptCheckup;

/// <summary>一个脚本一个脚本地查。每条规则只报有把握的；拿不准的宁可不报，或者标成“提醒”。</summary>
public sealed partial class Rules
{
    private readonly EngineHost _engine;
    private readonly Script? _defaultScript;
    private readonly Behaviour _now;
    private readonly Hints _hints;
    /// <summary>还没合进这一版引擎的命令。</summary>
    public Upcoming Later { get; }
    private readonly HashSet<string> _madeByScript;
    private readonly HashSet<string> _mirrorMaps;
    private readonly IReadOnlyDictionary<string, string[]> _files;
    private readonly List<Finding> _found = [];
    private Script _script = null!;
    private Flow _flow = null!;

    public Rules(EngineHost engine, IReadOnlyDictionary<string, string[]> files, IEnumerable<Script> scripts)
    {
        (_engine, _files) = (engine, files);
        _now = new Behaviour(engine);
        _hints = new Hints(engine);
        Later = new Upcoming { Known = engine.IsCommand, HasMap = m => !engine.HasDatabase || engine.HasMap(m) || engine.MapByTitle(m) != null };
        var loaded = scripts.ToList();
        _defaultScript = loaded.FirstOrDefault(s => s.Kind == ScriptKind.Default);
        var acts = loaded.SelectMany(s => s.Pages).SelectMany(p => p.AllActs).ToList();
        RememberNames(acts);
        _madeByScript = acts.Where(c => c.Name is "ADDNAMELIST" or "ADDGUILDNAMELIST").Select(c => ListName(c)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _mirrorMaps = acts.Where(c => c.Name is "ADDMIRRORMAP" or "CREATEMIRRORMAP").SelectMany(c => c.Args).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public List<Finding> Check(Script script)
    {
        _found.Clear();
        _script = script;
        _flow = new Flow(script);
        Layout();
        foreach (var page in script.Pages)
        {
            Page(page);
            foreach (var segment in page.Segments) Conditions(page, segment);
            Talk(page);
        }
        foreach (var step in _flow.Steps) Action(step);
        foreach (var group in _flow.Steps.GroupBy(s => s.List)) Block(group.ToList());
        Jumps();
        _toldGifts.Clear();
        OldGom();
        FreeGifts();
        if (script.Kind == ScriptKind.Robot) Robots();
        return _found.ToList();
    }

    private void Report(Severity severity, string id, string title, SourceLine line, string what, string fix, Page? page = null)
    {
        if (page is { Reachable: false })
        {
            // 引擎不读没有入口的页，里面写错了也不会出事
            what += "（这一页现在没有入口，引擎不会读它，所以没按严重的算。）";
            if (severity < Severity.一般) severity = Severity.一般;
        }
        _found.Add(new Finding(severity, id, title, line.File, line.Number, line.Text.Trim(), what, fix) { Page = page?.Key ?? "" });
    }

    // ---------------- 命令分类 ----------------

    private static readonly HashSet<string> ItemGives = ["GIVE", "GIVEITEM", "GIVEEX", "ETGIVEEX", "ETGIVEEXA"];
    private static readonly HashSet<string> Gives = [.. ItemGives, "GIVESTATEITEM", "GIVEGOLD", "GIVECREDIT", "GIVEPEARLS", "GIVECURRENCY", "加货币", "GIVEHUMITEM", "GIVEEXP", "CHANGEEXP", "GIVESKILL", "GIVEPET", "CHANGELEVEL",
        "GIVETITLE", "GIVEFASHION", "GIVEWING", "CONFERTITLE", "GIVEGUILDGOLD", "REBIRTH", "RENEWLEVEL", "SETREBIRTH", "GIVEBUFF", "ADDCUSTOMBUFF", "ADDMAILITEM", "ADDMAILGOLD", "THROWITEM", "SETSTRENGTHEN"];
    /// <summary>不够就一点不收、后面的动作也停下的，不用先查。</summary>
    private static readonly HashSet<string> StopsShort = ["TAKEW", "TAKEMINE", "TAKECASTLEGOLD", "DELBOXITEM", "DELLINKITEM"];
    private static readonly HashSet<string> Recycles = ["TAKEBAGITEM", "TAKEBAGITEMEX", "TAKEBAGITEMCOLOR"];
    private static readonly HashSet<string> Takes = ["TAKEGOLD", "TAKECREDIT", "TAKEPEARLS", "TAKECURRENCY", "减货币", "TAKE", "TAKEITEM", "TAKEGUILDGOLD", "TAKEOKITEM", "TAKEEX", "TAKEDLGITEM", "TAKESTORAGEITEM", "DELITEMBYMAKEINDEX", .. StopsShort, .. Recycles];
    /// <summary>只是说话、放声音、关窗口，钱不够也不会占到便宜。</summary>
    private static readonly HashSet<string> Harmless = ["LOCALMESSAGE", "GLOBALMESSAGE", "SENDMSG", "PLAYSOUND", "BREAK", "GOTO", "MOV", "CALC", "GETTIME", "UICLOSE", "UISHOW", "UISETTEXT", "GETITEMSNUMBER", "REFRESHEFFECTS", "CLOSE"];
    /// <summary>记在身上的“已经领过”。</summary>
    private static readonly HashSet<string> Marks = ["SET", "ADDNAMELIST", "ADDTEXTLIST", "ADDTEXTLISTEX", "ADDACCOUNTLIST", "ADDIPLIST"];
    private static readonly HashSet<string> Moves = ["MAP", "MAPMOVE", "MOVE", "INSTANCEMOVE", "GROUPMAPMOVE", "GROUPMOVE", "GROUPTELEPORT", "MOVEMAPPLAY", "ENTERDUNGEON", "ENTERMAP", "GOHOME"];

    /// <summary>P.GIVEGOLD、S1.GIVE 是给别人，去掉前面那一截。</summary>
    private static string Bare(Command c) => Someone.Match(c.Name) is { Success: true } other ? other.Groups["name"].Value.ToUpperInvariant() : c.Name;
    // 用引擎解析后的货币名，GAMEGIRD 和 GAMETOKEN 这样的别名要算在一起。
    private static string? CurrencyKey(Command c) =>
        c.Engine.FirstOrDefault(e => e.Type == "CustomCurrency").Params?.FirstOrDefault()?.ToUpperInvariant();

    // 同一个命令可以加也可以扣，只有减号算收取。老货币名沿用引擎的识别规则。
    private static bool Signed(Command c) => c.Arg(0) is "-" or "+" &&
        (c.Name is "CHANGEEXP" or "GAMEGOLDEX" || Server.MirEnvir.CurrencySystem.IsLegacyCode(c.Name));

    private static bool SignedTake(Command c) => c.Arg(0) == "-" && Signed(c) && (!Number(c.Arg(1), out long amount) || amount != 0);

    private static bool Is(Command c, HashSet<string> set)
    {
        if (c.Verdict is Verdict.Dropped or Verdict.Refused) return false;
        if (Signed(c))
        {
            if (set == Takes) return SignedTake(c);
            if (set == Gives) return c.Arg(0) == "+";
        }
        return set.Contains(set == Gives ? Bare(c) : c.Name);
    }
    private static bool MentionsInput(string text) => text.Contains("%INPUTSTR", StringComparison.OrdinalIgnoreCase);
    private static string ListName(Command c) => (Regex.Match(c.Line.Text, "\"([^\"]*)\"") is { Success: true } m ? m.Groups[1].Value : c.Arg(0)).Replace('\\', '/');
    private static bool Number(string text, out long value) => long.TryParse(text.Trim('"'), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

    // ---------------- 格式 ----------------

    private void Layout()
    {
        SourceLine? header = null;
        bool inPage = false;
        var seen = new Dictionary<string, SourceLine>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _script.Lines.Count; i++)
        {
            var line = _script.Lines[i];
            string text = line.Text;
            if (text[0] == ';') continue;
            string trimmed = text.Trim(' ', '\t', '\u3000');
            var page = header == null ? null : _script.Pages.FirstOrDefault(p => ReferenceEquals(p.Header, header));

            if (text[0] == '[' && Loader.IsHeader(trimmed) && (trimmed.StartsWith("[@") || EngineHost.Sections.Contains(trimmed) || text == trimmed))
            {
                if (text != trimmed && !trimmed.StartsWith("[@"))
                    Report(Severity.重要, "104", "页名后面多了空格", line, $"{trimmed} 后面有看不见的空格或者 Tab，引擎不认为上一页到这里结束，下面的货物、材料会当成对话显示给玩家。", $"把 {trimmed} 后面的空格删掉。");
                if (text != trimmed && trimmed.StartsWith("[@"))
                    Report(Severity.严重, "104", "页名后面多了空格", line, $"{trimmed} 后面有看不见的空格，引擎不认为这里是新的一页。玩家点上一页时，会把这一页的内容一起跑掉，里面有给东西的就等于白送。", $"把 {trimmed} 后面的空格删掉。");
                if (trimmed.StartsWith("[@") && !seen.TryAdd(trimmed, line) && !(_script.Kind != ScriptKind.Npc && trimmed.Equals("[@MAIN]", StringComparison.OrdinalIgnoreCase)))
                    Report(Severity.一般, "105", "同一个页名写了两遍", line, $"{trimmed} 在前面第 {seen[trimmed].Number} 行{(seen[trimmed].File == line.File ? "" : "（" + seen[trimmed].File + "）")}已经写过，引擎只用前面那个，这一个永远不会执行。" + (trimmed.StartsWith("[@_") && _script.Find(trimmed)?.Copies > 1 ? "而且前面那个触发一次会执行好几遍。" : ""), "两个留一个，或者把其中一个改名。");
                // 页名下面紧跟着又是页名：引擎会把后面那页从第二段开始当成这一页的内容
                if (trimmed.StartsWith("[@") && i + 1 < _script.Lines.Count && _script.Lines[i + 1].Text.StartsWith("[@") && Loader.IsHeader(_script.Lines[i + 1].Text) &&
                    _script.Pages.FirstOrDefault(p => ReferenceEquals(p.Header, _script.Lines[i + 1])) is { Segments.Count: > 1 } spilled)
                    Report(spilled.Segments.Skip(1).Any(s => s.Acts.Concat(s.ElseActs).Any(c => Is(c, Gives))) ? Severity.严重 : Severity.重要, "106", "空的一页，会跑到下一页里去", line,
                        $"{trimmed} 下面什么都没写。引擎不会当它是空的，点它的人会执行下一页 {spilled.Key} 里从第二个 #IF 开始的内容。", $"在 {trimmed} 下面至少写一行，比如 #SAY 再写一句话；用不上就把这个页名删掉。");
                inPage = trimmed.StartsWith("[@");
                header = inPage ? line : null;
                continue;
            }
            if (!inPage) continue;

            bool section = Regex.IsMatch(trimmed, @"^#(IF|OR|ACT|SAY|ELSESAY|ELSEACT)\b", RegexOptions.IgnoreCase);
            if (section && text[0] != '#')
                Report(Severity.重要, "107", "# 前面多了空格", line, $"{trimmed} 前面有全角空格，引擎不认得这是新的一段，会把它和下面的命令当成上一段的内容，或者直接显示在对话框里。", $"把 {trimmed} 顶到最前面写。");
            else if (text.StartsWith("#if", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("#IF") && i > 0 && !ReferenceEquals(_script.Lines[i - 1], header))
                Report(Severity.重要, "108", "#IF 要用大写", line, "写成小写，引擎不会另开一段，这里会和上面那一段并在一起，两段的条件要同时满足才行。", "改成大写的 #IF。");
            else if (text[0] == '#' && !Regex.IsMatch(text, @"^#(INSERT|INCLUDE)\b", RegexOptions.IgnoreCase) && _engine.BadSection(text) is var fate && fate != SectionFate.Fine)
            {
                string word = text.Split(' ', '\t')[0].ToUpperInvariant();
                bool stops = fate == SectionFate.Stops, alone = Behaviour.LoadsGuarded && _script.Kind is ScriptKind.Npc or ScriptKind.Called;
                Report(stops && !alone ? Severity.严重 : Severity.重要, "401", !stops ? "引擎不认识的 # 段落" : alone ? "引擎不认识的 # 段落，整个 NPC 都不出来" : "引擎不认识的 # 段落，服务端会开不起来", line,
                    $"引擎不认识 {word}，" + (!stops ? "这一段不起作用。" : alone ? "读到这一行就放弃整个文件，开服时用它的 NPC 都不出来；开着服重新加载，用的还是改以前的内容。" : "读到这一行就当场停下，服务端会开不起来。"), word switch
                {
                    "#AUTORUN" => _script.Kind == ScriptKind.Robot ? "#AutoRun 要写在文件最前面，所有 [@页] 的上面，而且只能写在 Envir\\Robot_def\\RobotManage.txt 里。" : "#AutoRun 只能写在 Envir\\Robot_def\\RobotManage.txt 里，在 M2 的「重新加载」→「Robot 机器人脚本」那一页改。",
                    "#ELSE" => "对话写 #ELSESAY，动作写 #ELSEACT。",
                    "#CALL" => "换成 #ACT 下面写一行 CALLEX 文件夹/文件.txt @页名，路径从 Envir 算起。",
                    _ => "只能写 #IF、#OR、#ACT、#SAY、#ELSEACT、#ELSESAY、#CALLEX、#INSERT、#INCLUDE。是注释就在最前面加分号 ;",
                }, page);
            }
        }
    }

    // ---------------- 一页 ----------------

    private void Page(Page page)
    {
        string name = page.Name.ToUpperInvariant();
        if (_script.Kind == ScriptKind.Default)
        {
            if (page.Reachable && name is "@BUY" or "@BUYSELL")
                Report(Severity.严重, "402", "00Default 里不能开商店页", page.Header, $"{page.Key} 要靠真的 NPC 才能开。写在 00Default 里，玩家一点就可能让服务端停掉。", "卖东西的页写到真的 NPC 脚本里，货物写在同一个文件的 [TRADE]。想随身买，就用 TAKEGOLD 加 GIVE 自己写购买页。", page);
            if (name.StartsWith("@_") && Regex.Match(name, @"^@_([^()]+)") is { Success: true } m && !KnownTrigger(m.Groups[1].Value))
                Report(Severity.一般, "501", "没有这个触发", page.Header, $"引擎里没有叫 {m.Groups[1].Value} 的触发，这一页永远不会执行。", "照手册核对触发的名字。", page);
            else if (!page.Reachable && Later.Page(page.Name[1..]) is { } wait)
                Report(Severity.一般, "521", "这个触发页要等引擎更新才会跑", page.Header, $"这一版引擎还不认得 {page.Key}，写了也不会跑。要等{wait}合进来。", Upcoming.Fix(wait, null));
            else if (!page.Reachable && _engine.WantsNumber(page.Name))
                Report(Severity.一般, "502", "触发的名字后面少了编号", page.Header, $"{page.Key} 不会自动执行。这个触发要在名字后面直接写编号，引擎按编号来找。", $"改成 [{page.Name}0]、[{page.Name}1] 这样，一个编号写一页。每个编号管什么，手册里有。");
            else if (!page.Reachable && Underlined(page.Name[1..].Split('(')[0]))
                Report(Severity.一般, "502", "触发的名字前面少了下划线", page.Header, $"{page.Key} 不会自动执行。这里的触发名前面有一条下划线。", $"改成 [@_{page.Name[1..]}]。");
            else if (!page.Reachable) Orphan(page);
        }
        else if (!page.Reachable && _script.Kind != ScriptKind.Robot) Orphan(page);

        if (_now.DailyMissed && name.StartsWith("@_DAILY") && page.AllActs.Any(c => Is(c, Gives)))
            Report(Severity.一般, "601", "每天的奖励只靠 [@_Daily] 会漏发", page.Header, "过了零点以后只要重启过服务端，还没上线的人当天就收不到。每天凌晨重启的服，天天都会漏。", "放到 [@_Login] 里，用一个 U 变量记日期：#IF 写 NOT EQUAL U55 <$TIME(yyyyMMdd)>，成立就先 MOV U55 <$TIME(yyyyMMdd)> 再发奖。U55 换成没用过的编号。", page);

        if (page.Copies > 1 && page.Reachable && ReferenceEquals(_script.Find(page.Key), page)) Shared(page);

        // “进背包”触发里又给物品，会自己触发自己
        if (Regex.IsMatch(name, @"^@_ADDBAG$"))
            foreach (var segment in page.Segments)
                if (segment.Checks.Count(c => c.Verdict == Verdict.Taken) == 0 && segment.Acts.FirstOrDefault(c => Is(c, ItemGives)) is { } give)
                    Report(Severity.严重, "201", "进背包的触发里又给物品", give.Line, "脚本给的东西也算“进背包”，又会触发这一页，一直给到背包满。", "上面加一条 #IF，只认某一件东西，比如 CHKSTR \"<$ITEMNAME>\" = \"屠龙\"。给的东西不能就是这一件。", page);

        for (int i = 0; i + 1 < page.Segments.Count; i++)
        {
            var (here, next) = (page.Segments[i], page.Segments[i + 1]);
            bool nothing = here.Acts.Count + here.ElseActs.Count + here.Say.Count + here.ElseSay.Count == 0;
            if (nothing && here.Checks.Count > 0 && next.Head is { } head && !next.StartsWithIf)
                Report(next.Acts.Any(c => Is(c, Gives)) ? Severity.严重 : Severity.重要, "202", "#OR 上面的条件不起作用", head, "这里的 #OR 是“另开一段，下面的满足一条就行”。写在 #IF 的条件后面，#IF 那几条就作废了，只看 #OR 下面的。", "把要“或”的条件全放到 #OR 下面，不写 #IF。", page);
            else if (nothing && here.Checks.Count > 0 && here.Head is { } alone)
                Report(Severity.提醒, "503", "#IF 下面只有条件，没有动作", alone, "查完什么都不做，下面又开了新的一段，等于没查。", "是漏写了 #ACT，还是想让条件合在一起？合在一起就写在同一个 #IF 下面，去掉后面那个 #IF。", page);
        }

        if (_now.BreakLeaks && page.Segments[^1] is var last && last.Acts.Concat(last.ElseActs).LastOrDefault(c => c.Name == "BREAK") is { } stop && _script.Kind is not (ScriptKind.Robot or ScriptKind.Monster) && page.Segments.Count > 0)
            Report(Severity.一般, "504", "最后一段不要写 BREAK", stop.Line, "BREAK 的记号要到下一段才会清掉，最后一段没有下一段，就留给下一个点这一页的人：那个人点了没反应。看起来是时好时坏。", "这一段是最后一段，后面本来就没有东西了，把 BREAK 删掉。一定要留着，就在这一页最后再加两行：#IF 和 #ACT。", page);
    }

    /// <summary>从几个触发页都能走到的页，引擎会存好几份。点对话框按钮、GOTO 过来的几份都执行，CALLEX 和自定义窗口的按钮过来的只执行一份。</summary>
    private void Shared(Page page)
    {
        var from = _script.Pages.Where(p => p != page && p.Reachable && p.Lines.Any(l => l.Text[0] != ';' && !Regex.IsMatch(l.Text, @"^\s*(CALLEX|UI[A-Z]+)\s", RegexOptions.IgnoreCase) &&
            Regex.IsMatch(l.Text, Regex.Escape(page.Name) + @"(?![\w\p{L}\-])", RegexOptions.IgnoreCase))).Select(p => p.Key).ToList();
        if (from.Count == 0 && (!page.Entry || _script.Pages.Count(p => p.Key.Equals(page.Key, StringComparison.OrdinalIgnoreCase)) >= page.Copies)) return;
        var inside = page.AllActs.Where(c => c.Name == "CALLEX").SelectMany(c => _script.Find("[" + c.Arg(0).Split('(')[0] + "]")?.AllActs ?? []).ToList();
        if (page.AllActs.Concat(inside).FirstOrDefault(c => c.Verdict == Verdict.Taken && c.Name != "CALLEX" && !Harmless.Contains(c.Name) && !Is(c, Moves)) is not { } repeated) return;
        Report(page.AllActs.Any(c => Is(c, Gives)) ? Severity.严重 : page.AllActs.Concat(inside).Any(c => Is(c, Gives) || Is(c, Takes) || c.Name is "INC" or "DEC") ? Severity.重要 : Severity.一般, "223", "几个触发页共用一页，会执行好几遍", page.Header,
            $"有 {page.Copies} 个触发页能走到这一页，引擎就存了 {page.Copies} 份。" + (from.Count > 0 ? $"从{string.Join("、", from.Take(3))}{(from.Count > 3 ? "这些页" : "")}过来一次，" : "触发一次，") + $"里面的 {repeated.Name} 这些会执行 {page.Copies} 遍。",
            "给每个触发页写一页自己用的，或者把内容直接写进触发页。只有 GOTO 过来的，可以把 GOTO 换成 CALLEX。", page);
    }

    /// <summary>引擎里有 [@_名字] 这个触发。中文页名是自己起的，碰巧和引擎里的文字一样不算。</summary>
    private bool Underlined(string name) => name.All(char.IsAscii) && !Regex.IsMatch(name, "Marry|Master") && (Enum.TryParse<DefaultNPCType>(name, true, out _) || _engine.HasLiteral("[@_" + name) || _engine.HasLiteral("@_" + name) || _engine.HasLiteral(name) && !_engine.HasLiteral("[@" + name + "]"));

    private bool KnownTrigger(string name) => Enum.TryParse<DefaultNPCType>(name, true, out _) || _engine.HasLiteral(name) || _engine.HasLiteral("[@_" + name) || _engine.HasLiteral("@_" + name) || name.Contains('*');

    private void Orphan(Page page)
    {
        // 引擎自己会用的页名、问玩家输入的页，不一定有按钮指过来
        if (page.Key.EndsWith("]]"))
        {
            Report(Severity.一般, "505", "这一页没有入口", page.Header, $"{page.Key} 的中括号多写了一个，引擎当成另外一页，不会读它。", $"改成 {page.Key[..^1]}。");
            return;
        }
        if (EngineHost.BuiltInPages.Contains(page.Key) || page.Lines.Count == 0) return;
        if (_script.Kind == ScriptKind.Npc && Regex.IsMatch(page.Name, @"^@Item(Into|Out)Box\d+$", RegexOptions.IgnoreCase) && Later.Page(page.Name[1..]) is { } wait)
        {
            Report(Severity.一般, "521", "这个触发页要等引擎更新才会跑", page.Header, $"这一版引擎还不认得 {page.Key}，写了也不会跑。要等{wait}合进来。", Upcoming.Fix(wait, null));
            return;
        }
        Report(Severity.提醒, "505", "这一页没有入口", page.Header, $"没有按钮、也没有命令指到 {page.Key}，引擎不会读它。", "页名是不是打错了一个字？确实不用了就不用管。");
    }

    // ---------------- 条件 ----------------

    private void Conditions(Page page, Segment segment)
    {
        var acts = segment.Acts;
        bool gives = acts.Any(c => Is(c, Gives) || Is(c, Takes)), does = gives || acts.Count > 0;
        foreach (var check in segment.Checks)
        {
            string text = check.Line.Text;
            if (check.Verdict is Verdict.Dropped or Verdict.Refused)
            {
                // 注释前面多了空格、行尾的花括号之类，不是条件
                if (!Regex.IsMatch(check.Name, @"[\p{L}]")|| check.Name.StartsWith(';') || check.Name.StartsWith("//")) continue;
                var later = OddSpace(text) != null || NoSuchList(check) != null ? null : NotYet(check, true);
                string why = OddSpace(text) ?? NoSuchList(check) ?? (_engine.IsCommand(check.Name, true) ? $"{check.Name} 后面的写法引擎不收" : later != null ? $"这一版引擎还不认得 {check.Name}，要等{later}合进来" : $"引擎里没有 {check.Name} 这条判断");
                string fix = OddSpace(text) != null ? SpaceFix : NoSuchList(check) != null ? "先手工建好这个空文件；或者换成 CHECKTEXTLIST，它没有文件时按“不在名单里”算。" : later != null ? Upcoming.Fix(later, Instead(check, true)) : _hints.For(check, true);
                if (check.Message.Length > 0) why += "（引擎说：" + check.Message + "）";
                if (!_now.UnknownCheckPasses)
                {
                    Report(does ? Severity.重要 : Severity.一般, "203", "这条判断引擎不认", check.Line, why + "，按不成立算，条件里有它的这一段谁都过不去。", fix, page);
                    continue;
                }
                Report(gives ? Severity.严重 : does ? Severity.重要 : Severity.一般, "203", "这条判断没起作用，谁都能过", check.Line, why + "，这一行会被当成没写。" + (gives ? "下面又给东西或者扣东西，等于不查条件。" : ""), fix, page);
                continue;
            }
            if (check.Verdict == Verdict.Complained)
            {
                Report(Severity.重要, "506", "这条判断写法不对，永远不成立", check.Line, "引擎说：" + Reason(check.Message) + "。", _hints.Direct(check, true) ?? Usage(check.Message) ?? _hints.For(check, true), page);
                continue;
            }
            CheckValues(page, segment, check, gives);
        }
    }

    /// <summary>引擎不认的这一行，是不是等哪一批合进来就行。</summary>
    private Upcoming.Batch? NotYet(Command c, bool check) => _engine.IsCommand(c.Name, check) ? Later.Form(c.Name, c.Args) : Later.Command(c.Name, check, c.Args);

    /// <summary>现在就能用的换法。没有就返回空，不拿“查手册”这种话凑数。</summary>
    private string? Instead(Command c, bool check) => _hints.For(c, check) is var fix && (fix.StartsWith("换成") || !char.IsAscii(fix[0]) && fix.StartsWith("先")) ? fix : null;

    /// <summary>执行时出错会怎样。引擎加了出错保护以后，只停这一次。</summary>
    private string Crash => _now.RunsGuarded ? "脚本会报错停在这里，玩家看到“没有执行完”，前面扣过的不退" : "整个服务端会停掉";
    private string Dies(string when) => when + (_now.RunsGuarded ? "就报错" : "服务端就停");
    private Severity Fatal => _now.RunsGuarded ? Severity.重要 : Severity.严重;

    internal const string SpaceFix = "把全角空格换成普通空格。";

    private static string? OddSpace(string text)
    {
        string bare = Regex.Replace(text.TrimEnd(), "\"[^\"]*\"", "\"\"");
        return bare.Contains('\u3000') ? "命令里有全角空格，引擎只认普通空格" : null;
    }

    private string? NoSuchList(Command c)
    {
        if (!_now.MissingListDropped || !c.Name.EndsWith("NAMELIST")) return null;
        string name = ListName(c);
        if (name.Length == 0 || _files.ContainsKey("NameLists/" + name)) return null;
        return $"名单文件 Envir\\NameLists\\{name.Replace('/', '\\')} 还没有" + (_files.ContainsKey("NameLists/" + name + ".txt") ? "，是不是漏写了 .txt" : _madeByScript.Contains(name) ? "，要等脚本第一次读完才会自己建出来" : "");
    }

    private void CheckValues(Page page, Segment segment, Command check, bool gives)
    {
        var line = check.Line;
        if (check.Args.Any(MentionsInput))
            Report(Severity.重要, "204", "#IF 里不能直接写 %INPUTSTR", line, "%INPUTSTR 只在 #ACT 里会换成玩家填的内容，写在 #IF 里比的是这几个字本身，永远对不上。", "先在 #ACT 里存进变量：MOV T1 \"%INPUTSTR\"（要带双引号），下面再开 #IF 拿 T1 去比。", page);
        if (check.Name.StartsWith("CHECKTEXT") || check.Name.StartsWith("CHECKCONTAINSTEXT")) NameNeedsQuotes(page, check);

        foreach (var (type, args) in check.Engine)
        {
            if (Operator(type, args) is { } op && Flow.IsConstant(op) && !GoodOperator(op))
            {
                bool stops = _now.BadOperatorStops && type is "CheckHum" or "CheckMon" or "CheckExactMon" or "GroupCount" or "PetCount" or "PetLevel";
                Report(stops ? Fatal : Severity.重要, stops ? "403" : "507", stops ? Dies("比较符写错，玩家一点") : _now.BadOperatorSkips ? "比较符写错，整段都不执行" : "比较符写错，这条判断永远不成立", line,
                    $"“{op}”不是引擎认识的比较符。" + (stops ? $"这条命令碰到不认识的比较符，{Crash}。" : _now.BadOperatorSkips ? "这一段不管够不够条件，两边都不会执行，玩家点了没反应。" : "这一行不管够不够条件都按不成立算。"),
                    "只能用 >  <  >=  <=  =  !=，都是半角，大于等于是 >= 不是 =>。", page);
                return;
            }
            foreach (var (value, kind) in Expect(CheckShapes, type, args))
                if (Wrong(value, kind, check) is { } why)
                    Report(Severity.一般, "508", "这条判断永远不成立", line, why.What + "，这条判断永远不成立，条件里有它的这一段谁都过不去。", why.Fix, page);
        }

        switch (check.Name)
        {
            case "CHECK" when Regex.Match(check.Arg(0), @"^\[(\d+)\]$") is { Success: true } m && int.Parse(m.Groups[1].Value) is var flag && flag >= Globals.FlagIndexCount:
                Report(flag == Globals.FlagIndexCount && _now.LastFlagStops ? Fatal : Severity.一般, "404", "标志位的编号太大", line, $"标志位只有 0 到 {Globals.FlagIndexCount - 1}，写 {flag} " + (flag == Globals.FlagIndexCount && _now.LastFlagStops ? $"的话，{Crash}。" : "这条判断永远不成立。"), $"换成 0 到 {Globals.FlagIndexCount - 1} 里没用过的编号。", page);
                break;
            case "RANDOM" when Number(check.Arg(0), out long chance):
                if (chance < 0 && _now.RandomNegativeStops) Report(Fatal, "405", "RANDOM 后面是负数", line, $"RANDOM 后面写负数，{Crash}。", "写 1 以上的整数，RANDOM 100 就是百分之一。", page);
                else if (chance == 0 && _now.RandomZeroAlwaysHits) Report(gives ? Severity.严重 : Severity.一般, "205", "RANDOM 0 每次都中", line, "RANDOM 0 不是“不中”，是每次都中。", "写 1 以上的整数，RANDOM 100 就是百分之一。", page);
                break;
            case "RANDOM" when !Flow.IsConstant(check.Arg(0)) && (_now.RandomNegativeStops || _now.RandomZeroAlwaysHits):
                string variable = Flow.Variable(check.Arg(0));
                bool guarded = segment.Checks.TakeWhile(c => c != check).Any(c => new Fact(c, !c.Not) is { AtLeast.Number: >= 1 } f && Flow.Variable(f.Comparison!.Value.Subject) == variable);
                if (!guarded && !AssignedPositive(page, segment, variable))
                    Report(Severity.重要, "406", "RANDOM 用变量，要先查它大于 0", line, $"{variable} 要是减成了负数，{Crash}；是 0 就每次都中。", $"在 RANDOM 上面加一行 CHKVAR {variable} >= 1，顺序不能反。", page);
                break;
            case "CHECKTIMER" when _now.TimerNeverHolds:
                bool leak = check.Not ? gives : segment.ElseActs.Any(c => Is(c, Gives));
                Report(leak ? Severity.严重 : Severity.重要, "206", "CHECKTIMER 现在永远不成立", line, "引擎这条判断有毛病，写什么都不成立，拿它当冷却等于没有冷却。", "冷却用时间差：GETTIME U21，DEC U21 U20，再 #IF 写 CHKVAR U21 >= 60，成立就 GETTIME U20 并发奖。U20、U21 换成没用过的编号。", page);
                break;
            case "PETLEVEL" when _now.PetLevelPassesAlone && !segment.Checks.Any(c => c.Name is "PETCOUNT" or "CHECKSLAVECOUNT" or "CHECKPET"):
                Report(gives ? Severity.严重 : Severity.重要, "207", "没带宝宝的人也能过 PETLEVEL", line, "它是一只一只看，没带宝宝就一只都没看，结果按满足算。", "上面加一行 PETCOUNT = 1。", page);
                break;
            // 新一点的引擎可以写 HOUR >= 20，比较符会单独记下来
            case "HOUR" when check.Args.Length > 1 && !(GoodOperator(check.Args[0]) && check.Engine.Any(e => e.Params.Length > 1)):
                Report(Severity.重要, "602", "HOUR 不能写一段时间", line, $"HOUR {string.Join(' ', check.Args)} 不是“{check.Args[0]} 点到 {check.Args[1]} 点”，引擎只看第一个数，只等于 {check.Args[0]} 点。而且按世界时算，比北京时间慢 8 小时。", $"换成 CHKTIME {check.Args[0]}:00 {check.Args[1]}:59，默认按北京时间。", page);
                break;
            case "HOUR" or "DAYOFWEEK" when check.Name == "HOUR" || Hints.Weekday(check.Arg(0)) > 0:
                Report(Severity.提醒, "603", check.Name + " 按世界时算", line, $"{check.Name} 按世界时算，比北京时间慢 8 小时" + (check.Name == "HOUR" ? !int.TryParse(check.Arg(0), out int utc) ? "。" : $"，写 {utc} 等于北京时间 {(utc + 8) % 24} 点。" : "，换日子的时间在北京早上 8 点。"), check.Name == "HOUR" ? int.TryParse(check.Arg(0), out _) ? $"国内玩家用就换成 CHKTIME {check.Arg(0)}:00 {check.Arg(0)}:59，默认按北京时间。" : "国内玩家用就换成 CHKTIME 20:00 20:59 这种写法，默认按北京时间。" : $"国内玩家用就换成 CHKWEEKDAY {Hints.Weekday(check.Arg(0))}，默认按北京时间。", page);
                break;
            case "CHECKBUFF" when check.Not && gives && segment.Acts.Any(c => c.Name == "GIVEBUFF" && c.Arg(0).Equals(check.Arg(0), StringComparison.OrdinalIgnoreCase)) && segment.Acts.Any(c => Is(c, Gives) && c.Name != "GIVEBUFF"):
                Report(Severity.严重, "208", "拿状态当冷却靠不住", line, "状态玩家自己就能去掉，去掉以后马上又能领。", "冷却用时间差：GETTIME U21，DEC U21 U20，再 #IF 写 CHKVAR U21 >= 60，成立就 GETTIME U20 并发奖。", page);
                break;
        }
    }

    /// <summary>这一页前面刚把变量设成了写死的正数。</summary>
    private static bool AssignedPositive(Page page, Segment until, string variable)
    {
        bool sure = false;
        foreach (var act in page.Segments.TakeWhile(s => s != until).SelectMany(s => s.Acts.Concat(s.ElseActs)))
            if (act.Args.Length > 0 && Flow.Variable(act.Arg(0)) == variable)
                sure = act.Name is "MOV" or "INC" && Number(act.Arg(1), out long value) && value > 0 && (act.Name == "MOV" || sure);
        return sure;
    }

    private void NameNeedsQuotes(Page page, Command c)
    {
        foreach (string arg in c.Args.Skip(1))
            if (Regex.IsMatch(arg, @"^<\$(USERNAME|GUILDNAME)>$", RegexOptions.IgnoreCase))
                Report(Severity.重要, "209", "名字要加双引号", c.Line, $"{arg} 不加双引号，引擎会先按变量去认，个别角色名、行会名会记错，名单就挡不住人。", $"改成 \"{arg}\"，加英文双引号。查名单、加名单、删名单三处都要加。", page);
    }

    // ---------------- 数值对不对 ----------------

    internal enum Kind { Int, UInt, UShort, Byte, Long, Count, Chat, Class, Spell, Buff, Gender, Day, Flag, Map, Monster }

    private static readonly Dictionary<string, (int Index, Kind Kind)[]> CheckShapes = new()
    {
        ["Level"] = [(1, Kind.UShort)], ["CheckGold"] = [(1, Kind.UInt)], ["CheckCredit"] = [(1, Kind.UInt)], ["CheckPkPoint"] = [(1, Kind.Int)], ["CheckItem"] = [(1, Kind.Count)],
        ["CheckGender"] = [(0, Kind.Gender)], ["CheckClass"] = [(0, Kind.Class)], ["CheckDay"] = [(0, Kind.Day)], ["CheckHour"] = [(0, Kind.UInt)], ["CheckMinute"] = [(0, Kind.UInt)],
        ["CheckMap"] = [(0, Kind.Map)], ["CheckHum"] = [(1, Kind.Int), (2, Kind.Map)], ["CheckMon"] = [(1, Kind.Int), (2, Kind.Map)], ["CheckExactMon"] = [(0, Kind.Monster), (2, Kind.Int), (3, Kind.Map)],
        ["Random"] = [(0, Kind.Int)], ["GroupCount"] = [(1, Kind.Int)], ["PetCount"] = [(1, Kind.Int)], ["PetLevel"] = [(1, Kind.Int)], ["HasBagSpace"] = [(1, Kind.Int)],
        ["CheckQuest"] = [(0, Kind.Int)], ["CheckRange"] = [(0, Kind.Int), (1, Kind.Int), (2, Kind.Int)],
    };

    /// <summary>这些动作的参数读不懂时，引擎直接结束整段 #ACT，下面的都不执行。</summary>
    private static readonly Dictionary<string, (int Index, Kind Kind)[]> ActShapes = new()
    {
        ["Move"] = [(0, Kind.Map), (1, Kind.Int), (2, Kind.Int)], ["InstanceMove"] = [(0, Kind.Map), (1, Kind.Int), (2, Kind.Int), (3, Kind.Int)],
        ["GiveGold"] = [(0, Kind.UInt)], ["TakeGold"] = [(0, Kind.UInt)], ["GiveCredit"] = [(0, Kind.UInt)], ["TakeCredit"] = [(0, Kind.UInt)], ["GivePearls"] = [(0, Kind.UInt)], ["TakePearls"] = [(0, Kind.UInt)],
        ["GiveExp"] = [(0, Kind.UInt)], ["GiveHP"] = [(0, Kind.Int)], ["GiveMP"] = [(0, Kind.Int)], ["ChangeLevel"] = [(0, Kind.UShort)], ["ChangeClass"] = [(0, Kind.Class)],
        ["SetPkPoint"] = [(0, Kind.Int)], ["ReducePkPoint"] = [(0, Kind.Int)], ["IncreasePkPoint"] = [(0, Kind.Int)], ["LocalMessage"] = [(1, Kind.Chat)], ["GlobalMessage"] = [(1, Kind.Chat)],
        ["GiveSkill"] = [(0, Kind.Spell)], ["RemoveSkill"] = [(0, Kind.Spell)], ["Set"] = [(0, Kind.Flag), (1, Kind.UInt)], ["Param1"] = [(1, Kind.Int)], ["Param2"] = [(0, Kind.Int)], ["Param3"] = [(0, Kind.Int)],
        ["Mongen"] = [(0, Kind.Monster), (1, Kind.Byte)], ["GivePet"] = [(0, Kind.Monster)], ["TimeRecall"] = [(0, Kind.Long)], ["TimeRecallGroup"] = [(0, Kind.Long)], ["DelayGoto"] = [(0, Kind.Long)],
        ["MonClear"] = [(0, Kind.Map), (1, Kind.Int)], ["GroupTeleport"] = [(0, Kind.Map), (1, Kind.Int), (2, Kind.Int), (3, Kind.Int)], ["GiveBuff"] = [(0, Kind.Buff)], ["RemoveBuff"] = [(0, Kind.Buff)],
        ["PlaySound"] = [(0, Kind.Int)], ["SetTimer"] = [(1, Kind.Int), (2, Kind.Byte)],
    };

    private static IEnumerable<(string Value, Kind Kind)> Expect(Dictionary<string, (int, Kind)[]> shapes, string type, string[] args) =>
        shapes.TryGetValue(type, out var shape) ? shape.Where(s => s.Item1 < args.Length && Flow.IsConstant(args[s.Item1])).Select(s => (args[s.Item1], s.Item2)) : [];

    private static string? Operator(string type, string[] args)
    {
        int at = type switch { "Level" or "CheckGold" or "CheckCredit" or "CheckPkPoint" or "HasBagSpace" or "PetCount" or "PetLevel" or "GroupCount" or "CheckHum" or "CheckMon" => 0, "CheckExactMon" or "CheckCalc" => 1, _ => -1 };
        return at >= 0 && at < args.Length ? args[at] : null;
    }

    private static bool GoodOperator(string op) => op is ">" or "<" or ">=" or "<=" or "=" or "==" or "!=" or "<>";

    /// <summary>写死的值引擎读不懂时，说清楚哪里不对、怎么改。读得懂返回 null。</summary>
    private (string What, string Fix)? Wrong(string value, Kind kind, Command command)
    {
        if (value[0] != '"' && value.Contains('\u3000')) return ("命令里有全角空格，引擎不把它当空格，只认普通空格，把前后两段当成了一段", SpaceFix);
        value = value.Trim('"');
        (string, string) Range(string limit) => ($"“{value}”这里要写{limit}", Regex.IsMatch(value, @"^[+\-]$") ? "这里不用写加号减号，直接写最后要变成多少。" : value.StartsWith(';') ? "注释不要写在命令后面，单独占一行，前面加分号。" : $"换成{limit}。");
        switch (kind)
        {
            case Kind.Int: return int.TryParse(value, out _) ? null : Range("整数");
            case Kind.Long: return long.TryParse(value, out _) ? null : Range("整数");
            case Kind.UInt: return uint.TryParse(value, out _) ? null : Range(" 0 到 4294967295 的整数");
            case Kind.UShort: return ushort.TryParse(value, out _) ? null : Range(" 0 到 65535 的整数");
            case Kind.Byte: return byte.TryParse(value, out _) ? null : Range(" 0 到 255 的整数");
            case Kind.Count: return ushort.TryParse(value, out ushort count) && count > 0 ? null : command.Args.Length > 2 || !Regex.IsMatch(value, @"[\d一二两三四五六七八九十]") ? ($"“{value}”这里要写数量，物品名里是不是有空格", "物品名里的空格去掉，比如“大 还丹”写成“大还丹”。") : Range(" 1 到 65535 的整数");
            case Kind.Chat: return Enum.TryParse<ChatType>(value, true, out _) ? null : ($"最后的“{value}”引擎不认识" + (value.StartsWith('"') || command.Line.Text.TrimEnd().EndsWith('"') ? "，好像漏写了颜色" : ""), "最后写 System（红字）、Hint（绿字）或者 Announcement（公告）。后面不要跟注释。");
            case Kind.Class: return Enum.TryParse<MirClass>(value, true, out _) ? null : ($"没有“{value}”这个职业", "写英文：Warrior 战 Wizard 法 Taoist 道 Assassin 刺 Archer 弓。");
            case Kind.Gender: return Enum.TryParse<MirGender>(value, false, out _) ? null : ($"性别不能写“{value}”", "男写 Male，女写 Female，大小写要一样。");
            case Kind.Spell: return Enum.TryParse<Spell>(value, true, out _) ? null : ($"没有叫“{value}”的技能", EngineHost.SkillByChineseName(value) is { } english ? $"技能要写英文名，“{value}”是 {english}。" : "技能要写英文名，比如烈火剑法是 FlamingSword，在 M2 的技能列表里能查到。");
            case Kind.Buff: return Enum.IsDefined(typeof(BuffType), value) ? null : ($"没有叫“{value}”的状态" + (Enum.TryParse<BuffType>(value, true, out _) ? "，大小写也要一样" : ""), Enum.TryParse<BuffType>(value, true, out var buff) ? "写成 " + buff + "。" : "照手册核对状态的英文名。");
            case Kind.Day: return Enum.TryParse<DayOfWeek>(value, true, out _) && !char.IsDigit(value[0]) ? null : ($"星期不能写“{value}”", Hints.Weekday(value) is > 0 and var day ? $"应写 {((DayOfWeek)(day % 7)).ToString().ToUpperInvariant()}；国内玩家用就直接换成 CHKWEEKDAY {day}。" : "写英文全名，比如 SUNDAY；或者换成 CHKWEEKDAY 7。");
            case Kind.Flag: return int.TryParse(value, out int flag) && flag >= 0 && flag < Globals.FlagIndexCount ? null : Range($" 0 到 {Globals.FlagIndexCount - 1} 的编号");
            case Kind.Map:
                if (!_engine.HasDatabase || _engine.HasMap(value) || _mirrorMaps.Contains(value) || value is "." or "SELF") return null;
                return ($"没有文件名叫“{value}”的地图", _engine.MapByTitle(value) is { } map ? $"要写地图的文件名，“{value}”是 {map.FileName}。" : "要写地图的文件名，在 M2 的地图列表里能查到。");
            case Kind.Monster:
                if (!_engine.HasDatabase || _engine.HasMonster(value)) return null;
                return ($"数据库里没有叫“{value}”的怪", _engine.MonsterByChineseName(value) is { } monster ? $"要写数据库里的名字，“{value}”是 {monster.Name.Replace(" ", "")}。" : "要写数据库里的名字，在 M2 的怪物列表里能查到。");
        }
        return null;
    }
}
