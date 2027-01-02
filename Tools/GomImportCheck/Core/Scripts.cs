using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Server.MirObjects;

namespace GomImportCheck;

public enum ScriptKind { Npc, Global, Diary, Robot }

public sealed class ScriptPage(string label, int line)
{
    /// <summary>带方括号，例如 [@main]。</summary>
    public string Label { get; } = label;
    public int Line { get; } = line;
    public List<(int Line, string Text)> Lines { get; } = [];
}

/// <summary>一个脚本文件拆成的页面。</summary>
public sealed class ScriptDoc
{
    public required TextFile File { get; init; }
    public required ScriptKind Kind { get; init; }
    public string Name => File.Name;
    public List<(int Line, string Text)> Header { get; } = [];
    /// <summary>转好的脚本第一行的记号。再拿来扫的时候，对话一行就是一行，照抄。</summary>
    public const string Mark = "; 已经是雄哥引擎的写法（GOM 版本导入检查转好的），再检查时对话照抄。要按 GOM 的写法重新转，删掉这一行";
    public bool Converted => File.Lines.Take(3).Any(l => l.Contains("GOM 版本导入检查转好的"));
    public List<ScriptPage> Pages { get; } = [];

    public static ScriptDoc Parse(TextFile file, ScriptKind kind)
    {
        var doc = new ScriptDoc { File = file, Kind = kind };
        ScriptPage? page = null;
        for (int i = 0; i < file.Lines.Length; i++)
        {
            string line = file.Lines[i].Trim('\uFEFF', ' ', '\t', '\u3000');
            var label = Regex.Match(line, @"^\[([^\[\]]+)\]\s*(;.*|//.*)?$");
            if (label.Success && (label.Groups[1].Value.TrimStart('~')[..1] == "@" || label.Groups[1].Value.Equals("goods", StringComparison.OrdinalIgnoreCase)))
                doc.Pages.Add(page = new("[" + label.Groups[1].Value.Trim() + "]", i + 1));
            else (page?.Lines ?? doc.Header).Add((i + 1, line));
        }
        return doc;
    }
}

/// <summary>整个版本的脚本检查和改写。</summary>
public sealed partial class ScriptConverter
{
    private readonly Engine _engine;
    private readonly Rewriter _rewriter;
    private readonly ScanResult _result;
    private readonly GameVersion _version;
    private readonly HashSet<string> _maps;
    private readonly Dictionary<string, ScriptDoc> _docs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _constants = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>被 #CALL 的（文件，页面）→ 放进调用者脚本后的页面名。</summary>
    private readonly Dictionary<(string File, string Label), string> _callNames = new();
    /// <summary>每个（文件，页面）里又调用了谁。</summary>
    private readonly Dictionary<(string File, string Label), List<(string File, string Label)>> _calls = new();
    private readonly HashSet<string> _lists = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>这一页里认不出、又会影响后面的地方。</summary>
    private readonly Dictionary<(string File, string Label), List<Stop>> _stops = new();
    /// <summary>这一页在哪里 #CALL 了谁：那一页停用了，这里也不能往下走。</summary>
    private readonly Dictionary<(string File, string Label), List<(int Line, int At, (string File, string Label) Target, bool Jump)>> _callSites = new();
    /// <summary>不带页名的 TIMERECALL 要补一个空页。</summary>
    private readonly HashSet<string> _needBlank = new(StringComparer.OrdinalIgnoreCase);
    private const string BlankPage = "[@到点]";

    /// <param name="At">所在的 #IF 段在输出里从哪一行开始。</param>
    /// <param name="Whole">扣东西的认不出，整页都不能留。</param>
    /// <param name="Check">认不出的是条件。只说话的页可以光去掉这一段。</param>
    private sealed record Stop(int Line, string Text, string Why, bool Whole, int At, bool Check = false);
    private readonly Dictionary<string, string> _userCommands = new();
    private readonly Dictionary<string, int> _notes = [];

    /// <summary>引擎的功能页面（买卖、修理、仓库……），从引擎自己的常量表里读。</summary>
    private static readonly HashSet<string> FunctionPages = typeof(NPCScript).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue()!)
        .Where(v => v.StartsWith("[@")).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> PageNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["@s_repair"] = "@SREPAIR", ["@getback"] = "@STORAGE", ["@makedrug"] = "@CRAFT", ["@upgradenow"] = "@REFINE", ["@getbackupgnow"] = "@REFINECOLLECT",
    };

    private static readonly Dictionary<string, (string To, string Note, bool Confirm)> TriggerNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Login"] = ("_Login", "上线触发", false),
        ["OnKillMob"] = ("_KillMob", "杀怪触发", false), ["KillMon"] = ("_KillMob", "杀怪触发", false),
        ["AttackDamage"] = ("_AttackDamage", "攻击伤害触发", true), ["StruckDamage"] = ("_StruckDamage", "被攻击伤害触发", true),
        ["BeginTakeOn"] = ("_TakeOnBefore", "穿装备前触发", false), ["BeginTakeOff"] = ("_TakeOffBefore", "脱装备前触发", false),
        ["TakeOnEx"] = ("_Equip", "穿上装备触发", false), ["TakeOffEx"] = ("_Unequip", "脱下装备触发", false),
    };

    public ScriptConverter(Engine engine, Rewriter rewriter, ScanResult result, HashSet<string> maps)
    {
        (_engine, _rewriter, _result, _version, _maps) = (engine, rewriter, result, result.Version, maps);
    }

    private Rewrite? EtPickupNameSpaceCheck(string raw, string line)
    {
        // 原脚本用末尾全角空格判断拾取物品名。普通的缩进和行尾空白仍是分隔符。
        var check = Regex.Match(raw, @"^[ \t]*(?:NOT[ \t]+)?CHECKCONTAINSTEXT[ \t]+<\$G_CURRTEMNAME>[ \t]+(\u3000+)[ \t]*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!check.Success) return null;
        string converted = $"{line} \"{check.Groups[1].Value}\"";
        return _engine.Probe(converted, true).Verdict == Verdict.Ok
            ? new(Outcome.Auto, "CHECKCONTAINSTEXT", [converted], "保留原拾取物品名条件中的全角空格")
            : null;
    }

    // ---------- 读文件 ----------

    private TextFile? Open(string name, string path, bool script)
    {
        var file = TextFile.Read(path, name, script);
        if (file.State == FileState.Encrypted) { _result.Encrypted.Add(file); return null; }
        if (file.State == FileState.Unreadable) { _result.Unreadable.Add(file); return null; }
        _result.Encodings[file.Encoding] = _result.Encodings.GetValueOrDefault(file.Encoding) + 1;
        if (file.BadCharacters > 0) _result.Warnings.Add($"{name} 里有 {file.BadCharacters} 个字读不出来，原文件里可能就是坏的");
        return file;
    }

    public void Read()
    {
        foreach (string folder in new[] { "Defines", "QuestDiary" })
            foreach (var (name, path) in _version.Files.Where(f => f.Name.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)))
                if (Open(name, path, false) is { } file) ReadConstants(file.Lines);
        if (_version.Find("UserCmd.txt") is { } commands && Open("UserCmd.txt", commands, false) is { } list)
            foreach (string line in list.Lines.Where(l => !TextFile.Skip(l)))
                if (TextFile.Columns(line) is [var text, var number, ..]) _userCommands.TryAdd(number, text);

        foreach (var (folder, kind) in new[] { ("Market_Def", ScriptKind.Npc), ("Npc_def", ScriptKind.Npc), ("MapQuest_def", ScriptKind.Npc), ("Robot_def", ScriptKind.Robot), ("QuestDiary", ScriptKind.Diary) })
            foreach (var (name, path) in _version.TextsIn(folder))
            {
                bool diary = kind == ScriptKind.Diary;
                // QuestDiary 里脚本和名单混放：加密检查只对别处的脚本从严，名单里一行一个长串是正常的
                if (Open(name, path, !diary) is not { } file) continue;
                if (diary && !file.Lines.Any(l => l.TrimStart().StartsWith("[@")))
                {
                    var again = TextFile.Read(path, name, true);
                    if (again.State == FileState.Encrypted && again.Lines.Length == 0 && file.Lines.Count(l => l.Trim().Length > 40) > 3) { _result.Encrypted.Add(again); continue; }
                    AddList(name, file);
                    continue;
                }
                // QuestDiary 里也会放爆率用的公共页面，那个归爆率检查
                if (diary && file.Lines.Count(l => Regex.IsMatch(l, @"^\s*(\d+/\d+\s|#CHILD)", RegexOptions.IgnoreCase)) * 2 > file.Lines.Count(l => !TextFile.Skip(l) && l.Trim() is not ("{" or "}" or "(" or ")") && !l.TrimStart().StartsWith("[@"))) continue;
                _docs[name] = ScriptDoc.Parse(file, ScriptResultKind(name, kind));
            }
        _result.ScriptFiles = _docs.Count;
    }

    private static ScriptKind ScriptResultKind(string name, ScriptKind kind) => ScanResult.IsGlobal(name) ? ScriptKind.Global : kind;

    private void ReadConstants(IEnumerable<string> lines)
    {
        foreach (string line in lines)
            if (Regex.Match(line.Trim(), @"^#\s*define\s+(\$\S+)\s+(.*)$", RegexOptions.IgnoreCase) is { Success: true } m)
                _constants[m.Groups[1].Value] = TextFile.StripComment(m.Groups[2].Value);
    }

    private void AddList(string name, TextFile file)
    {
        _lists.Add(name);
        _result.Output["Envir/" + name] = string.Join("\r\n", file.Lines);
    }

    /// <summary>脚本开头 %100 写的价格倍率。</summary>
    public int Rate(string name) => _docs.TryGetValue(name, out var doc) &&
        doc.Header.Select(l => Regex.Match(l.Text, @"%(\d{1,4})")).FirstOrDefault(m => m.Success) is { } m ? Math.Clamp(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), 1, 9999) : 100;

    // ---------- 检查和改写 ----------

    /// <summary>机器人把别处的页面抄进来时再过一遍，已经报过的不重复报，只报机器人才有的问题。</summary>
    private bool _again;

    private void Report(string category, string name, Outcome outcome, string file, int line, string before, string after = "", string note = "", bool confirm = false)
    {
        if (_again && !note.StartsWith("机器人")) return;
        _result.Findings.Add(new(category, name, outcome, file, line, before, after, note, confirm));
        if (outcome != Outcome.Ok) _result.Changes.Add(new("", file, line, before, after.Length > 0 ? after : "（停用）", note, confirm));
    }

    private void Miss(string kind, string name, string file, int line, string detail) { if (!_again) _result.Missing.Add(new(kind, name, file, line, detail)); }

    private string Constant(string text) => _constants.Count == 0 || !text.Contains("($") ? text :
        Regex.Replace(text, @"\((\$[^()\s]+)\)", m => _constants.GetValueOrDefault(m.Groups[1].Value, m.Value));

    private IEnumerable<string> VariableDeclarations()
    {
        foreach (var page in _docs.Values.SelectMany(doc => doc.Pages))
        {
            bool inActions = false;
            foreach (var (_, text) in page.Lines)
            {
                switch (First(TextFile.StripComment(text)).ToUpperInvariant())
                {
                    case "#ACT" or "#ELSEACT": inActions = true; break;
                    case "#IF" or "#OR" or "#SAY" or "#ELSESAY": inActions = false; break;
                    case "VAR" when inActions: yield return text; break;
                }
            }
        }
    }

    public void Convert(string? server = null)
    {
        // 输入框：引擎把玩家填的字放进同号的 S 变量
        foreach (var (_, text) in _docs.Values.SelectMany(d => d.Pages).SelectMany(p => p.Lines))
            foreach (Match m in Regex.Matches(text, @"@@InputString(\d+)", RegexOptions.IgnoreCase)) _rewriter.InputVariables.Add("S" + int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
        _rewriter.ReadGlobalDeclarations(VariableDeclarations());
        _rewriter.Items = _result.Database.ItemNames;
        foreach (var doc in _docs.Values) ReadConstants(doc.Header.Select(l => l.Text).Concat(doc.Pages.SelectMany(p => p.Lines).Select(l => l.Text)));
        _rewriter.ReserveNames(_docs.Values.SelectMany(doc => doc.File.Lines).Concat(_constants.Values));
        _rewriter.Skills.ReadServer(server);
        ReadConfiguredTitles(server);
        ReadApprovedSocketGems(server);
        PrepareButtons(server);
        PrepareOnlineNames();
        NameCalls();
        ReadDefaultDiaryPageNames(server);
        PrepareEquipmentSkills();
        ReadMetrics();
        SpreadWindows();
        Measure();

        var bodies = new Dictionary<ScriptDoc, List<(ScriptPage Page, string Label, List<string> Lines)>>();
        foreach (var doc in _docs.Values)
        {
            var links = Links(doc);
            var pages = new List<(ScriptPage, string, List<string>)>();
            foreach (var page in doc.Pages)
            {
                if (page.Label.Equals("[goods]", StringComparison.OrdinalIgnoreCase)) { pages.Add((page, "[TRADE]", Goods(doc, page))); continue; }
                string label = Label(doc, page, links);
                pages.Add((page, label, Checked(doc, page, links)));
                // 既是触发点又有别的页面跳过来：两个名字都留着
                if (doc.Kind == ScriptKind.Global && label != page.Label && links.Contains(Bare(page.Label)) && !PageNames.ContainsKey(Bare(page.Label)))
                {
                    pages[^1] = (page, page.Label, pages[^1].Item3);
                    pages.Add((page, label, ["#ACT", "GOTO " + Bare(page.Label)]));
                }
            }
            bodies[doc] = pages;
        }
        ProtectSkillRanks();
        ProtectGrants();
        ProtectSplitTitles();
        SpreadStops();
        foreach (var (doc, pages) in bodies)
        {
            var links = Links(doc);
            for (int i = 0; i < pages.Count; i++)
                if (_stops.TryGetValue(Key(doc, pages[i].Page), out var stops) && pages[i].Lines is not ["#ACT", ['G', 'O', 'T', 'O', ..]])
                    pages[i] = (pages[i].Page, pages[i].Label, Seal(doc, pages[i].Page, pages[i].Lines, stops, IsTrigger(doc, pages[i].Page, links), true));
        }

        ProtectRebirths(bodies);
        ProtectEtCreditExchanges(bodies);
        ReadTradePages(bodies);
        ProtectEtPointRecycling(bodies, server);
        ProtectEtPointPool(bodies, server);
        foreach (var (doc, pages) in bodies.Where(b => b.Key.Kind == ScriptKind.Npc))
            for (int i = 0; i < pages.Count; i++) pages[i] = (pages[i].Page, pages[i].Label, ClearOnOpen(doc, pages[i].Page, pages[i].Lines));
        foreach (var (doc, pages) in bodies.Where(b => b.Key.Kind == ScriptKind.Diary)) WriteDiary(doc, pages);
        foreach (var (doc, pages) in bodies.Where(b => b.Key.Kind == ScriptKind.Npc)) WriteNpc(doc, pages);
        WriteGlobal(bodies);
        WriteRobots(bodies.Where(b => b.Key.Kind == ScriptKind.Robot));
        CopyLists();
        if (_notes.Count > 0) _result.Warnings.Add($"有 {_notes.Values.Sum()} 行夹在命令里的说明文字（在 {_notes.Count} 个文件里），GOM 本来就不执行，改好的里面加了分号");
    }

    /// <summary>一个脚本里能走到的页面：对话链接、GOTO 一类命令、#CALL 目标。</summary>
    private static HashSet<string> Links(ScriptDoc doc)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "@main" };
        foreach (var (_, text) in doc.Pages.SelectMany(p => p.Lines))
            if (!TextFile.Skip(text))
                foreach (Match m in Regex.Matches(text, @"@[^\s/<>\[\]{}|:;,\\]+"))
                    found.Add(Regex.Replace(m.Value, @"\(.*", ""));
        return found;
    }

    private HashSet<string>? _dropPages;
    /// <summary>爆率文件里“物品|@页面”指过来的页面（claude/gom-cmd5-small）。</summary>
    private HashSet<string> DropPages => _dropPages ??= _version.TextsIn("MonItems").SelectMany(text => TextFile.Read(text.Path, text.Name).Lines)
        .Select(line => Regex.Match(line, @"^\s*\d+/\d+\s+[^|\s]+\|(@[^|@\s\[\]]+)")).Where(m => m.Success).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static string Bare(string label) => label.Trim('[', ']', '~').Trim();

    private string PageLink(string page)
    {
        var parts = Regex.Match(page, @"^(~?)(@[^(]+)(.*)$");
        return parts.Success && PageNames.TryGetValue(parts.Groups[2].Value, out string? mapped) ? mapped + parts.Groups[3].Value : page;
    }

    private string Label(ScriptDoc doc, ScriptPage page, HashSet<string> links)
    {
        string bare = Bare(page.Label), name = bare.TrimStart('@');
        string mapped = PageLink(bare);
        if (mapped != bare && !page.Label.StartsWith("[~"))
        {
            Report("功能页面", bare, Outcome.Auto, doc.Name, page.Line, page.Label, $"[{mapped}]", "功能页面的名字和引擎不一样");
            return $"[{mapped}]";
        }
        bool linked = links.Contains(bare);
        if (doc.Kind != ScriptKind.Global) return page.Label;

        // 全局脚本里没有别的页面跳过来的，就是等引擎触发的
        if (MenuCallback(page.Label) is { } callback) return Mapped(callback, "主界面按钮点击后执行", false);
        if (!linked && _onlineNames.Contains(name))
            return Mapped($"[@_Online({name})]", "定时通知在线角色时，按各自的条件更新称号或头顶显示", true);
        if (!linked && TitlePage(name) is { } title)
            return Mapped(title, "换上或卸下称号后触发，请核对称号编号或名称", true);
        if (name.Equals("ChangeingHumName", StringComparison.OrdinalIgnoreCase) && !IsRenameProgressDisplay(page))
        {
            Report("触发点", bare, Outcome.No, doc.Name, page.Line, page.Label, "",
                "改名进度页只支持显示文字和关闭链接，其他内容保持停用");
            return page.Label;
        }
        if (_engine.AutoLoadsPage($"[{bare}]"))
        {
            Report("触发点", bare, Outcome.Ok, doc.Name, page.Line, page.Label);
            return page.Label;
        }
        if (TriggerNames.TryGetValue(name, out var trigger)) return Mapped($"[@{trigger.To}]", trigger.Note, trigger.Confirm);
        if (Regex.Match(name, @"^StdModeFunc(\d+)$", RegexOptions.IgnoreCase) is { Success: true } use)
            return Mapped($"[@_UseItem({use.Groups[1].Value})]", $"双击物品触发。物品导入后要设成“脚本”类型，外观编号（Shape）填 {use.Groups[1].Value}", true);
        if (Regex.Match(name, @"^UserCmd(\d+)$", RegexOptions.IgnoreCase) is { Success: true } command)
        {
            if (_userCommands.TryGetValue(command.Groups[1].Value, out string? text)) return Mapped($"[@_CustomCommand({text})]", "玩家输入命令触发", false);
            Report("触发点", bare, Outcome.No, doc.Name, page.Line, page.Label, "", "UserCmd.txt 里没有这个编号，不知道玩家要输入什么");
            return page.Label;
        }
        if (linked) return page.Label;
        if (DropPages.Contains(bare))
        {
            Report("触发点", bare, Outcome.Ok, doc.Name, page.Line, page.Label);
            return page.Label;
        }
        Report("触发点", bare, Outcome.No, doc.Name, page.Line, page.Label, "", "引擎没有这个触发点，也没有别的页面跳到这里，不会执行");
        return page.Label;

        string Mapped(string label, string note, bool confirm)
        {
            Report("触发点", bare, Outcome.Auto, doc.Name, page.Line, page.Label, label, note, confirm);
            return label;
        }
    }

    private static bool IsRenameProgressDisplay(ScriptPage page) =>
        page.Lines.Select(row => row.Text).Where(text => !TextFile.Skip(text)).All(text =>
            (!text.StartsWith('#') || text.Equals("#SAY", StringComparison.OrdinalIgnoreCase)) &&
            Regex.Matches(text, @"/(@[^<>\s]+)>").All(link =>
                link.Groups[1].Value.Equals("@EXIT", StringComparison.OrdinalIgnoreCase) ||
                link.Groups[1].Value.Equals("@CLOSE", StringComparison.OrdinalIgnoreCase)));

    private const int LongestLine = 8000;
    // ---------- 认不出的地方不能让后面的奖励照给 ----------

    private static (string, string) Key(ScriptDoc doc, ScriptPage page) => (doc.Name, Bare(page.Label).ToLowerInvariant());

    /// <summary>等引擎触发的页，不是玩家点进来的。双击物品和自定义命令是玩家自己要做的事，按点进来的算。</summary>
    private static bool IsTrigger(ScriptDoc doc, ScriptPage page, HashSet<string> links) =>
        doc.Kind == ScriptKind.Robot || doc.Kind == ScriptKind.Global && !links.Contains(Bare(page.Label)) && !Asked.IsMatch(page.Label);

    private static readonly Regex Asked = new(@"^\[@(StdModeFunc\d|ButtonClick\d|UserCmd\d|_UseItem\(|_CustomCommand\()", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private List<string> Checked(ScriptDoc doc, ScriptPage page, HashSet<string> links)
    {
        var stops = new List<Stop>();
        var lines = Body(doc, page, stops, IsTrigger(doc, page, links));
        // 同名的页 GOM 只用第一个，后面的不该影响它
        if (stops.Count > 0) _stops.TryAdd(Key(doc, page), stops);
        return lines;
    }

    /// <summary>
    /// 调用的、跳去的那一页停用了，这一页也跟着停用，一层层往上。
    /// 自己只说话、点进去也没有白给的页，照开：停用的那一页自己会说“还没搬好”。
    /// </summary>
    private void SpreadStops()
    {
        for (bool more = true; more;)
        {
            more = false;
            // 隔着几层调用、跳转才到停用的页，也算没做成
            var lost = _stops.Keys.Concat(_undone).ToHashSet();
            while (_callSites.Any(c => !lost.Contains(c.Key) && c.Value.Any(s => lost.Contains(s.Target)) && lost.Add(c.Key))) { }
            foreach (var (caller, sites) in _callSites)
                foreach (var (line, at, target, jump) in sites)
                    if (lost.Contains(target) && !_stops.GetValueOrDefault(caller, []).Any(s => s.Line == line) && PageAt(caller) is { } page &&
                        (DoesThings(page) || MarksForLater(caller, Marks(page)) || !jump && (sites.Any(s => s.Target != target && PageAt(s.Target) is { } other && DoesThings(other)) || LeadsToGift(caller))))
                    {
                        if (!_stops.TryGetValue(caller, out var list)) _stops[caller] = list = [];
                        list.Add(new(line, (jump ? "跳到 " : "#CALL ") + target.Label, jump ? $"它要跳去的 [{target.Label}] 停用了，或者里面有一步停用了" : $"它调用的 {target.File} 的 [{target.Label}] 停用了，或者里面有一步停用了", false, at));
                        more = true;
                    }
        }
    }

    /// <summary>
    /// 停用一页。引擎的 BREAK 只挡后面的段，挡不住同一段下面的行，所以认不出条件或者扣除时只能整页停。
    /// 触发页（上线、杀怪）里常有好几件不相干的事，前面那几段照留，从出问题的那一段往后停。
    /// </summary>
    private List<string> Seal(ScriptDoc doc, ScriptPage page, List<string> lines, List<Stop> stops, bool trigger, bool report)
    {
        int cut = !trigger || stops.Any(s => s.Whole) ? 0 : Math.Min(lines.Count, stops.Min(s => s.At));
        var first = stops.OrderBy(s => s.Line).First();
        string why = $"第 {first.Line} 行“{first.Text}”{first.Why}" + (stops.Count > 1 ? $"，一共 {stops.Count} 处" : "");
        List<string> output = [.. lines[..cut]];
        if (!trigger) output.AddRange(["#ACT", $"LOCALMESSAGE \"{StoppedMessage}\" System"]);
        // 双击的物品引擎用掉就没了，停用的时候要退
        if (Regex.Match(page.Label, @"^\[@(?:StdModeFunc(\d+)|_UseItem\((\d+)\))\]", RegexOptions.IgnoreCase) is { Success: true } use && !Links(doc).Contains(Bare(page.Label)))
        {
            int number = int.Parse(use.Groups[1].Success ? use.Groups[1].Value : use.Groups[2].Value, CultureInfo.InvariantCulture);
            var used = _result.Database.Items.Where(i => i.StdMode is 2 or 31 && i.AniCount == number).Select(i => i.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (used is [var one]) output.Add($"GIVE {one} 1");
            else why += used.Count == 0 ? "。双击的物品用掉就没了，不知道是哪一件，退不了" : $"。双击的物品用掉就没了，{string.Join("、", used.Take(4))}{(used.Count > 4 ? " 这些" : "")}都用这一页，分不清退哪一件，先别发给玩家";
        }
        output.Add($"; ---- {(cut > 0 ? "从这里往后停用" : "整页停用")}：{why}。补好以后去掉每行开头的分号 ----");
        output.AddRange(lines[cut..].Select(l => l.StartsWith(';') ? l : "; " + l));
        if (report) _result.Stopped.Add(new(doc.Name, page.Label, first.Line, cut > 0 ? Stopping.Rest : Stopping.Whole, why));
        // 垫在最后的空段也被停用了，留下的前半截里有 BREAK 就要再垫一个
        if (cut > 0) Pad(output);
        return output;
    }

    /// <summary>引擎的老毛病：最后一段执行了 BREAK，这一页下一次会整页不跑。后面垫一个空段就好了。</summary>
    private static void Pad(List<string> lines)
    {
        if (lines.Any(l => Regex.IsMatch(l, @"^(BREAK|TAKEW|TAKEDLGITEM)\b", RegexOptions.IgnoreCase))) lines.AddRange(["#IF", "#ACT"]);
    }

    private const string AfterBreak = "写在 BREAK 后面，引擎照样会跑，GOM 跑不跑拿不准";
    public const string StoppedMessage = "这个功能还没搬好";
    public const string PartMessage = "这里有一部分还没搬好";

    /// <summary>这些命令认不出时，后面的判断和奖励会用错的数，或者走到不该走的地方。</summary>
    private static readonly Regex Risky = new(@"^(?!CLEARDELAYGOTO)(H\.)?(MOV|MOVR|MOVEX|INC|DEC|SUM|MUL|DIV|MOD|PERCENT|CALC\w*|FORMULA\w*|SET|SETFLAG|SETVAR|SETRANDOM\w*|SETSTRING|RESET\w*|CLEARVAR|GET\w*|READ\w*|WRITE\w*|QUERY\w*|\w*VAR|(ADD|DEL|CLEAR|SAVE|SORT)\w*(LIST|DATE|TEXT|FILE)\w*|CREATEFILE|\w*GOTO\w*|GOTOLABEL\w*|BREAK\w*|EXIT|RETURN|WHILE|END\w*|LOCK\w*)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private enum Section { Say, If, Or, Act, ElseAct, ElseSay }

    private List<string> Body(ScriptDoc doc, ScriptPage page, List<Stop> stops, bool trigger)
    {
        int block = 0;
        if (!_again && IsUse(page)) RecordCost(Key(doc, page), 0);
        List<Stop> unknown = [];
        List<(Stop Issue, bool Otherwise)> missing = [];
        HashSet<(int At, bool Otherwise)> given = [], registered = [];
        List<int> blocks = [0];
        // 有收有给的段；做了说话以外的事的段；挡人的段
        HashSet<int> stakes = [], heavy = [], guards = [], done = [];
        // 哪一段记了哪些临时变量
        List<(int At, string Name)> marks = [];
        var output = new List<string>();
        var say = new List<(int Line, string Text)>();
        var section = Section.Say;
        string? boxType = null;
        int? luckSlot = _rewriter.UsesEtItemAttributes ? LuckBoxFromEntrance(doc, page) : null;
        var emptyRank = RankEmptySuffixes(page);
        bool robot = doc.Kind == ScriptKind.Robot, broke = false;
        // 要按坐标排的页，先整页排好
        var plan = Plan(doc, page);

        void FlushSay()
        {
            if (say.Count == 0) return;
            output.AddRange(plan != null && plan.TryGetValue(say[0].Line, out var laid) ? laid : Dialog(doc, say, IsWritten(doc, page)));
            say.Clear();
        }

        for (int index = 0; index < page.Lines.Count; index++)
        {
            var (number, raw) = page.Lines[index];
            string line = Constant(raw);
            if (line.Length == 0) continue;
            if (line[0] == ';' || line.StartsWith("//") || line is "{" or "}")
            {
                if (line is not ("{" or "}")) { FlushSay(); output.Add(line[0] == ';' ? line : ";" + line); }
                continue;
            }
            if (line.Length > LongestLine)
            {
                // 引擎处理对话的时间按长度的平方涨，几十万字的一行会让服务端开服时卡死
                FlushSay();
                output.Add($"; [不支持] 这一行有 {line.Length:N0} 个字，太长了，没有搬");
                Report("段落", "太长的行", Outcome.No, doc.Name, number, line[..60] + "…", "", $"一行有 {line.Length:N0} 个字，引擎载入会卡住。多半是文件坏了，或者忘了换行");
                continue;
            }
            if (line[0] == '#')
            {
                FlushSay();
                if (!Regex.IsMatch(line, @"^#\s*[A-Za-z]")) { output.Add("; " + line); continue; } // 用井号画的分隔线
                Directive(line, number, index);
                continue;
            }
            if (!robot && section == Section.Act && SocketPair(page, index, line) is { } pair)
            {
                var (nextNumber, nextText) = page.Lines[pair.Peer];
                Report("命令", First(line), Outcome.Auto, doc.Name, number, line, pair.Move, "已核实同一件宝石，由引擎一次转移实物");
                Report("命令", First(nextText), Outcome.Auto, doc.Name, nextNumber, nextText, pair.Move, "并入同一笔实物转移");
                output.Add(pair.Move);
                done.Add(block);
                heavy.Add(block);
                while (++index < pair.Peer)
                {
                    var (noticeNumber, notice) = page.Lines[index];
                    if (TextFile.Skip(TextFile.StripComment(notice))) output.Add(notice);
                    else Command(Constant(notice), noticeNumber, false);
                }
                continue;
            }
            switch (section)
            {
                case Section.Say or Section.ElseSay: say.Add((number, line)); break;
                case Section.If or Section.Or: Command(line, number, true); break;
                default: Command(line, number, false); break;
            }
        }
        FlushSay();
        if (missing.Count > 0)
        {
            if (!_again) _missingGrants.TryAdd(Key(doc, page), missing[0].Issue);
            // 还要登记领取的，不能一件也没发就把领取次数记掉。
            foreach (var (miss, otherwise) in missing)
                if (registered.Contains((miss.At, otherwise)) && !given.Contains((miss.At, otherwise)))
                    stops.Add(miss with { Why = miss.Why + "。这一支没有可以发出的奖励，不能登记领取" });
        }
        // 用途不明的动作仍按原规则停用，不能把未识别的扣除、判断或计算当作缺奖。
        done.UnionWith(stakes);
        stops.AddRange(unknown.Where(s => trigger && !Stake.IsMatch(First(s.Text)) ? done.Contains(s.At) || Later(s.At) : done.Count > 0 || Later(null)));
        if (unknown.Count > 0) _undone.Add(Key(doc, page));
        if (!trigger && stops.Count > 0 && stops.All(s => s.Check) && done.Count == 0 && !stops.Any(s => heavy.Contains(s.At)) &&
            !(stops.Any(s => guards.Contains(s.At)) && (doc.Kind == ScriptKind.Diary || LeadsToGift(Key(doc, page))))) output = Part(output);
        Pad(output);
        return output;

        bool Later(int? at) => MarksForLater(Key(doc, page), marks.Where(m => at == null || m.At == at).Select(m => m.Name), trigger);

        // 这一页只说话，不收不给：去掉认不出条件的那几段，别的照开
        List<string> Part(List<string> lines)
        {
            var first = stops[0];
            foreach (int at in stops.Select(s => s.At).Distinct().OrderDescending())
            {
                int end = blocks.Where(b => b > at).DefaultIfEmpty(lines.Count).Min();
                lines = [.. lines[..at], "#IF", "#ACT", $"LOCALMESSAGE \"{PartMessage}\" Hint", "; ---- 这一段停用：条件认不出。补好以后去掉每行开头的分号 ----", .. lines[at..end].Select(l => l.StartsWith(';') ? l : "; " + l), .. lines[end..]];
            }
            if (!_again) _result.Stopped.Add(new(doc.Name, page.Label, first.Line, Stopping.Part, $"第 {first.Line} 行“{first.Text}”{first.Why}" + (stops.Count > 1 ? $"，一共 {stops.Count} 处" : "") + "。这一页只有对话，不收也不给，别的段照开"));
            stops.Clear();
            return lines;
        }

        bool OrFollows(int from)
        {
            bool conditions = false;
            for (int i = from + 1; i < page.Lines.Count; i++)
            {
                string next = Constant(page.Lines[i].Text);
                if (next.Length == 0 || next[0] == ';' || next.StartsWith("//") || next is "{" or "}") continue;
                if (next[0] != '#') { conditions = true; continue; }
                return conditions && Regex.IsMatch(next, @"^#\s*OR\b", RegexOptions.IgnoreCase);
            }
            return false;
        }

        // 转满以后引擎转不动，钱却照收：在这一段的条件里加一条“还没转满”
        bool LeaveRoom()
        {
            if (section != Section.Act) return false;
            if (block >= output.Count || output[block] != "#IF")
            {
                // 没写 #IF，直接 #ACT 的
                int act = output.LastIndexOf("#ACT");
                if (act < block || output.Skip(block).Any(l => l.StartsWith("#IF") || l == "#OR")) return false;
                output.InsertRange(act, ["#IF", Rewriter.RebirthRoom]);
            }
            else if (!output.Skip(block).Contains(Rewriter.RebirthRoom)) output.Insert(block + 1, Rewriter.RebirthRoom);
            return _rewriter.CapsRebirth = true;
        }

        void Halt(int number, string text, string why, bool whole = false, bool check = false) => stops.Add(new(number, text, why, whole, block, check));

        void Start() { block = output.Count; blocks.Add(block); }

        void Directive(string line, int number, int index)
        {
            string upper = Regex.Replace(line.ToUpperInvariant(), @"^#\s+", "#");
            string word = Regex.Match(upper, @"^#[A-Z]*").Value;
            if (word != "#ACT" || section != Section.If) boxType = null;
            broke &= word is "#CALL" or "#CALLEX";
            switch (word)
            {
                case "#IF":
                    if (section == Section.Or) Halt(number, line, "前面 #OR 的条件还没接上 #ACT，又写了一个 #IF，不知道算不算在一起");
                    Start();
                    section = Section.If;
                    bool some = Regex.IsMatch(upper, @"^#IF\s*\(\d+\)");
                    if (OrFollows(index))
                    {
                        // 引擎里 #IF 后面直接跟 #OR，#IF 的条件会丢掉。合成一个 #OR 段，前后的条件任意一个成立就行
                        if (some) Halt(number, line, "后面直接跟着 #OR，引擎没有这种写法");
                        section = Section.Or;
                        output.Add("#OR");
                        Report("段落", "#IF 后面跟 #OR", some ? Outcome.No : Outcome.Auto, doc.Name, number, line, some ? "" : "#OR", some ? "引擎没有这种写法" : "合成一个 #OR 段：前后的条件任意一个成立就行", true);
                        return;
                    }
                    output.Add(some ? Regex.Replace(TextFile.StripComment(upper), @"\s", "") : "#IF");
                    return;
                case "#OR":
                    // 引擎每碰到一个 #OR 就另开一段，前面的条件会丢。连着写几个 #OR 的，条件都放进同一段
                    if (section == Section.Or) return;
                    Start();
                    section = Section.Or;
                    output.Add("#OR");
                    return;
                case "#ACT": section = Section.Act; output.Add("#ACT"); return;
                case "#SAY": section = Section.Say; output.Add("#SAY"); return;
                case "#ELSEACT": section = Section.ElseAct; output.Add("#ELSEACT"); return;
                case "#ELSESAY": section = Section.ElseSay; output.Add("#ELSESAY"); return;
                case "#DEFINE": output.Add("; 常量已经直接换进脚本：" + line); return;
                case "#CALL" or "#CALLEX": Call(line, number, index); return;
                case "#AUTORUN" when robot: return;
                case "#INCLUDE" when line.Contains(".ini", StringComparison.OrdinalIgnoreCase): output.Add("; 常量已经直接换进脚本：" + line); return;
                default:
                    Report("段落", word, Outcome.No, doc.Name, number, line, "", "引擎不认识这个段落标记");
                    Halt(number, line, "是引擎不认识的段落标记");
                    output.Add("; [不支持] " + line);
                    return;
            }
        }

        void Call(string line, int number, int index)
        {
            var target = CallTarget(line);
            if (target == null || !_docs.TryGetValue(target.Value.File, out var called) || !called.Pages.Any(p => Bare(p.Label).Equals(target.Value.Label, StringComparison.OrdinalIgnoreCase)))
            {
                string why = target == null ? "写法不完整" : _docs.ContainsKey(target.Value.File) ? $"文件里没有 [{target.Value.Label}]"
                    : _result.Encrypted.Any(e => e.Name.Equals(target.Value.File, StringComparison.OrdinalIgnoreCase)) ? "这个文件是加密的" : "没有这个文件";
                Miss("脚本文件", target?.File ?? line, doc.Name, number, why);
                Report("脚本调用", "#CALL", Outcome.No, doc.Name, number, line, "", "调用的脚本" + why);
                Halt(number, line, "调用的脚本" + why);
                output.Add("; [不支持] " + line);
                return;
            }
            var key = (called.Name, target.Value.Label.ToLowerInvariant());
            string name = _callNames.GetValueOrDefault(key, target.Value.Label);
            var from = (doc.Name, Bare(page.Label).ToLowerInvariant());
            if (!_calls.TryGetValue(from, out var list)) _calls[from] = list = [];
            if (!list.Contains(key)) list.Add(key);
            // 和 GOM 的做法一样：当场跑那一页，跑完接着往下。引擎的 GOTO 要等这一页全跑完才去，顺序会反。页面内容附在脚本最后
            if (section is not (Section.Act or Section.ElseAct)) { output.Add("#ACT"); section = Section.Act; }
            string go = $"LOOPGOTO {name} 1";
            // 定时脚本没有玩家，引擎的 LOOPGOTO 用不了
            bool late = robot && !_engine.Probe(go, false).WithoutPlayer;
            // 引擎只认当前这一页的按钮，LOOPGOTO 进来的点不动。那一页有话要说、本页又没有别的事了，就跳过去
            var body = PageAt(key)!;
            bool dialog = !robot && HasDialog(body), jump = dialog && (LastThing(page, index) || OnlyTalks(body));
            if (late || jump) go = "GOTO " + name;
            output.Add(go);
            if (broke && Arrives(key)) Halt(number, line, AfterBreak);
            if (HasStakes(body)) stakes.Add(block);
            if (DoesThings(body)) done.Add(block);
            marks.AddRange(Marks(body).Select(m => (block, m)));
            if (!OnlyTalks(body)) heavy.Add(block);
            if (jump) guards.Add(block);
            if (!robot && !jump && !_again && Depth(key) > MaxDepth) Halt(number, line, $"一层套一层超过 {MaxDepth} 层，引擎不跑后面的");
            if (!_again)
            {
                if (!_callSites.TryGetValue(from, out var sites)) _callSites[from] = sites = [];
                sites.Add((number, block, key, false));
            }
            Report("脚本调用", "#CALL", Outcome.Auto, doc.Name, number, line, $"{go}（页面从 {called.Name} 引进来）", late ? "引擎的定时脚本要等这一页跑完才去那一页，看一眼先后要不要紧"
                : dialog && !jump ? "那一页是菜单，本页后面还有别的事。菜单出得来，但里面的按钮点不动，要手工改：把后面的事挪到前面，或者搬进那一页" : "引擎用 #INCLUDE 引用文件", late || dialog && !jump);
        }

        void Command(string line, int number, bool check)
        {
            // -1 优先指向已关联的物品。只认页首先无条件清关联或关联零号框，下一段先核对框里类型的写法。
            // 中间插入其他动作、转去别的分支或调用其他页，都不能再据此判断。
            if (boxType != null && !Regex.IsMatch(line, @"^(?:(?:NOT\s+|!\s*)?CHECK|GET|CHANGE)ITEMADDVALUE\s", RegexOptions.IgnoreCase)) boxType = null;
            if (!check && !robot && WindowCommand(doc, page, line, number, output)) return;
            if (!Regex.IsMatch(line, @"^(NOT\s+|!)?[A-Za-z][\w.]*(\s|$|\[|"")", RegexOptions.IgnoreCase) && _rewriter.Line(line, check).Outcome == Outcome.No)
            {
                // 分隔线、说明文字，GOM 自己也不会执行
                output.Add("; " + line);
                if (!_again) _notes[doc.Name] = _notes.GetValueOrDefault(doc.Name) + 1;
                return;
            }
            if (!check && Jump.IsMatch(line))
                foreach (Match link in Regex.Matches(line, @"(?<=[\s:|])~?@[^\s:|<>]+")) CheckPage(doc, number, PageLink(link.Value), line);
            if (robot && !check && Regex.IsMatch(line, @"^GMEXECUTE(?:\s|$)", RegexOptions.IgnoreCase))
            {
                var call = OnlineCall.Match(line);
                if (call.Success && _onlineNames.Contains(call.Groups[1].Value))
                {
                    string notify = "NOTIFYONLINE " + call.Groups[1].Value;
                    Report("命令", "GMEXECUTE", Outcome.Auto, doc.Name, number, line, notify,
                        "机器人只通知在线角色，按指定页核对称号和显示，不执行管理命令", true);
                    output.Add(notify);
                }
                else
                {
                    const string why = "机器人只认 GMEXECUTE TRIGGER @独立全局页，缺页、重名、其他动作或参数不明时整页停用";
                    Report("命令", "GMEXECUTE", Outcome.No, doc.Name, number, line, "", why);
                    output.Add("; [不支持] " + line);
                    Halt(number, line, why, whole: true);
                }
                return;
            }
            line = FixLinks(line);
            if (!check && !robot && emptyRank.TryGetValue(number, out var rank) &&
                _rewriter.Line(Constant(rank), false) is { Outcome: not Outcome.No } folded)
            {
                Report("命令", folded.Name, Outcome.Auto, doc.Name, number, line, string.Join(" ⏎ ", folded.Lines),
                    "去掉本页入口明确清空且未再写入的文字尾部，公开格式仍用原有的变量限制");
                output.AddRange(folded.Lines);
                return;
            }
            var pickupNameCheck = check && !robot && !doc.Converted && _rewriter.UsesEtItemAttributes
                ? EtPickupNameSpaceCheck(doc.File.Lines[number - 1], line) : null;
            if (pickupNameCheck != null && (HasStakes(page) || LeadsToGift(Key(doc, page))))
                Halt(number, line, "全角空格条件已转换；原拾取奖励仍需核对入账和重复领取", whole: true);
            var rewrite = (!check ? MenuAction(line, robot || MenuStartup(page)) : null)
                ?? (check && luckSlot.HasValue ? EtLuckCheck(line, luckSlot.Value) : null)
                ?? pickupNameCheck
                ?? (section == Section.Act && !robot ? FreeEtThirdStoragePage(doc, page, number, line) : null)
                ?? _rewriter.Line(line, check, robot, section == Section.Or, boxType);
            if (rewrite.Lines.Any(l => l.EndsWith(BlankPage.Trim('[', ']'), StringComparison.Ordinal))) _needBlank.Add(doc.Name);
            References(doc, number, line, check);
            foreach (Match token in Regex.Matches(line, @"<\$[^<>]+>")) Token(doc, number, token.Value, line);
            string note = rewrite.Note;
            string category = check ? "检测" : "命令";
            string trouble = rewrite.Outcome == Outcome.No ? "" : Trouble(line, check);
            if (!check && rewrite.Name == "SOCKETABLEITEM")
                trouble = "镶嵌没有可确认的同一宝石收发组合";
            bool grant = !check && (IsGrant(rewrite.Name) || EquipmentSkill(rewrite.Name, Key(doc, page)));
            if (!check && trouble.Length == 0 && _result.Database.ItemNames.Count > 0 &&
                ItemCommands.Match(TextFile.StripComment(line)) is { Success: true } item && Unknown(item.Groups[3].Value))
                trouble = $"物品表里没有“{item.Groups[3].Value}”，无法发放";
            if (!check && rewrite.Name is ("CONFERTITLE" or "GIVETITLE" or "DELTITLE" or "TAKETITLE" or "WEARTITLE") &&
                !Regex.IsMatch(line, @"^\S+\s+\S+$"))
                trouble = rewrite.Name == "CONFERTITLE" && TryWornTitle(line, out string title)
                    ? _configuredTitles.Contains(title) ? trouble : "立即佩戴的称号未在底板称号表唯一确认"
                    : "称号动作只认符合写法的名称或编号，请先核对参数含义";
            if (!check && !robot && rewrite.Name is ("SETICON" or "SETRANKLEVELNAME") &&
                (rewrite.Outcome == Outcome.No || trouble.Length > 0))
            {
                Report(category, rewrite.Name, Outcome.No, doc.Name, number, line, "",
                    "仅跳过显示，保留本段其他动作。" + (trouble.Length > 0 ? trouble : note), true);
                output.Add($"; [仅跳过显示] {line}");
                return;
            }
            if (!check)
            {
                if (!Talk.IsMatch(rewrite.Name) && !Harmless.IsMatch(rewrite.Name)) heavy.Add(block);
                if (Regex.IsMatch(rewrite.Name, "^(BREAK|EXIT|CLOSE)$", RegexOptions.IgnoreCase) || Jump.IsMatch(line)) guards.Add(block);
            }
            if (rewrite.Outcome == Outcome.No || trouble.Length > 0)
            {
                string reason = trouble.Length > 0 ? trouble : note;
                bool skip = grant && !Deducts(rewrite.Name, line);
                Report(category, rewrite.Name, Outcome.No, doc.Name, number, line, skip ? "（跳过本句）" : "",
                    skip ? reason + "。免费发奖跳过这一句，涉及扣费或消耗则停用交易" : reason, skip);
                output.Add($"; [不支持] {line}");
                if (skip) missing.Add((new(number, line, reason, false, block), section == Section.ElseAct));
                else if (rewrite.Name == "SOCKETABLEITEM") Halt(number, line, "镶嵌收发与宝石身份无法合并核对", whole: true);
                else if (rewrite.Name == "SKILLLEVEL") Halt(number, line, reason);
                else if (check) Halt(number, line, trouble.Length > 0 ? trouble : "这个条件认不出，成不成立不知道", check: true);
                else if (Deducts(rewrite.Name, line)) Halt(number, line, trouble.Length > 0 ? trouble : "是扣东西的，认不出就没扣", true);
                else if (Risky.IsMatch(rewrite.Name)) Halt(number, line, trouble.Length > 0 ? trouble : "认不出，后面会用错的数或者走错地方");
                else if (!Harmless.IsMatch(rewrite.Name)) unknown.Add(new(number, line, "认不出，这件事没做成，旁边的东西却照收照给", false, block));
                return;
            }
            if (!check)
            {
                var write = ClassifyWrite(rewrite.Name, line);
                bool deducts = write == WriteKind.Cost;
                if (!_again && !robot) TitlePart(Key(doc, page), block, section == Section.ElseAct, number, rewrite.Name, deducts, line);
                if (deducts && !_again && !robot) CheckRoomBefore(Key(doc, page), block, number, line, section == Section.ElseAct);
                // 临时编号可能借用 U、G 等存放，原来的运算按改写前的作用域判断。
                if (!_again)
                {
                    bool cost = deducts || write == WriteKind.Other && rewrite.Lines.Any(l => Deducts(First(l), l));
                    if (cost) RecordCost(Key(doc, page), block);
                    if (!robot) RecordRankPart(Key(doc, page), block, section == Section.ElseAct, number, rewrite, cost);
                }
                if (grant)
                {
                    given.Add((block, section == Section.ElseAct));
                    if (!_again) _firstGrantLine.TryAdd(Key(doc, page), number);
                }
                if (write == WriteKind.Register || rewrite.Name is "SET" or "SETFLAG" or "ADDNAMELIST" or "ADDTEXTLIST" or "SETVAR")
                    registered.Add((block, section == Section.ElseAct));
                if (deducts || Stake.IsMatch(rewrite.Name)) stakes.Add(block);
                if (broke && (deducts || Stake.IsMatch(rewrite.Name))) Halt(number, line, AfterBreak);
                broke |= rewrite.Name.Equals("BREAK", StringComparison.OrdinalIgnoreCase);
                if (Works(line)) done.Add(block);
                if (Mark(line) is { } mark) marks.Add((block, mark));
                if (AutoJump.IsMatch(line))
                    foreach (Match link in Regex.Matches(line, @"(?<=[\s:|])~?@[^\s:|<>()]+"))
                        if (Sibling(doc.Name, link.Value) is { } target && target != Key(doc, page) && PageAt(target) is { } there)
                        {
                            if (broke && Arrives(target)) Halt(number, line, AfterBreak);
                            if (HasStakes(there)) stakes.Add(block);
                            if (DoesThings(there)) done.Add(block);
                            marks.AddRange(Marks(there).Select(m => (block, m)));
                            if (_again) continue;
                            if (!_callSites.TryGetValue(Key(doc, page), out var sites)) _callSites[Key(doc, page)] = sites = [];
                            sites.Add((number, block, target, true));
                        }
            }
            string after = string.Join(" ⏎ ", rewrite.Lines);
            if (rewrite.Name == "RENEWLEVEL" && rewrite.Lines.Count > 1)
            {
                bool guarded = LeaveRoom();
                if (!_again && !robot)
                {
                    var key = Key(doc, page);
                    _lastRebirth[key] = block;
                    if (!guarded) CheckRoomBefore(key, block, number, line, section == Section.ElseAct);
                }
            }
            Report(category, rewrite.Name, rewrite.Outcome, doc.Name, number, line, rewrite.Outcome == Outcome.Ok ? "" : after, note, rewrite.Confirm);
            if (!robot && section == Section.If && rewrite.Name == "CHECKOKITEMTYPE" &&
                output is ["#ACT", _, "#IF"] or ["#IF", "#ACT", _, "#IF"] &&
                Regex.IsMatch(output[^2], @"^(CLEARLINKITEM|SETUPGRADEITEM\s+0)$", RegexOptions.IgnoreCase) &&
                rewrite.Lines is [var typeCheck] &&
                Regex.Match(typeCheck, @"^CHECKOKITEMTYPE\s+(武器|衣服|盔甲|头盔|项链|手镯|戒指|首饰)$", RegexOptions.IgnoreCase) is { Success: true } kind)
                boxType = kind.Groups[1].Value == "盔甲" ? "衣服" : kind.Groups[1].Value;
            output.AddRange(rewrite.Lines);
        }
    }

    private enum WriteKind { Other, Temporary, Register, Cost }

    public static bool Deducts(string name, string line) => ClassifyWrite(name, line) == WriteKind.Cost;

    private static WriteKind ClassifyWrite(string name, string line)
    {
        static bool Zero(string value)
        {
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"') value = value[1..^1];
            return long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number) && number == 0;
        }

        name = name.ToUpperInvariant();
        if (name.StartsWith("H.", StringComparison.Ordinal)) name = name[2..];
        if (name is "MOV" or "DEC" or "INC" or "CALC" or "CALCVAR" or "CHANGEVAR")
        {
            string[] parts = TextFile.Columns(TextFile.StripComment(line));
            bool named = name is "CALCVAR" or "CHANGEVAR";
            // 命名变量的名字也可以叫 N1。只有原文里明确的临时编号才豁免。
            if (!named && parts.Length > 1 && Regex.IsMatch(parts[1], @"^[PDMNSI][0-9]{1,4}$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return WriteKind.Temporary;
            if (name == "MOV") return parts.Length > 2 && Zero(parts[2]) ? WriteKind.Cost : WriteKind.Register;
            int op = named ? 3 : 2;
            if (name == "DEC" || (name != "INC" && parts.Length <= op) || parts.Skip(op).Any(p => p.Contains('-')))
                return WriteKind.Cost;
            if (name != "INC" && parts.Length > op + 1 && parts[op] == "=" && Zero(parts[op + 1]))
                return WriteKind.Cost;
            return WriteKind.Register;
        }
        if (name is "GAMEGOLD" or "GAMEGOLDEX" or "SETCURRENCY" or "设置货币" || Server.MirEnvir.CurrencySystem.IsLegacyCode(name))
        {
            string[] parts = TextFile.Columns(TextFile.StripComment(line));
            if (parts.Length == 3 && (parts[1] == "=" || name is "SETCURRENCY" or "设置货币") && Zero(parts[2]))
                return WriteKind.Cost;
        }
        if (Regex.IsMatch(name, @"^(TAKE(?!ON|OFF)|DELITEM|SUB|RECLAIM|REDUCE|AUTOSUB|USEBONUSPOINT|(?:DEL|CLEAR)[A-Z]*LIST|DELTEXT$)") ||
            Regex.IsMatch(line, @"^\S+\s+-\s*\S")) return WriteKind.Cost;
        return WriteKind.Other;
    }

    private string FixLinks(string line) => Regex.Replace(line, @"(?<=\s)~?@[A-Za-z_]\w*(?=\s|$)", m => PageLink(m.Value));

    private static readonly Regex Jump = new(@"^(GOTO|DELAYGOTO|DELAYCALL|TIMERECALL|RANDOMGOTO|LOOPGOTO|GROUPGOTO|MESSAGEBOX|SETONTIMER)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // ---------- #CALL ----------

    private static (string File, string Label)? CallTarget(string line)
    {
        var m = Regex.Match(line, @"\[([^\]]+)\]\s*(@\S+)");
        return m.Success ? (GameVersion.Normalize(m.Groups[1].Value, "QuestDiary"), m.Groups[2].Value.TrimEnd(';')) : null;
    }

    /// <summary>不同文件里的同名页面引到同一个脚本会撞名，撞上的加编号。</summary>
    private void NameCalls()
    {
        var own = _docs.Values.Where(d => d.Kind != ScriptKind.Diary).SelectMany(d => d.Pages).Select(p => Bare(p.Label)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var targets = _docs.Values.SelectMany(d => d.Pages).SelectMany(p => p.Lines)
            .Where(l => Regex.IsMatch(l.Text, @"^#\s*CALL", RegexOptions.IgnoreCase)).Select(l => CallTarget(l.Text)).Where(t => t.HasValue).Select(t => t!.Value)
            .Where(t => _docs.ContainsKey(t.File)).Select(t => (_docs[t.File].Name, Label: t.Label)).GroupBy(t => (t.Name, Label: t.Label.ToLowerInvariant()))
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Name, StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var target in targets)
        {
            string label = target.First().Label, name = label;
            for (int i = 2; own.Contains(name) || !used.Add(name); i++) name = label + "_" + i;
            _callNames[(target.Key.Name, target.Key.Label)] = name;
        }
    }

    /// <summary>这些页面（直接或间接）调用到的外部页面。</summary>
    private List<(string File, string Label)> Closure(IEnumerable<(string File, string Label)> start)
    {
        var found = new List<(string, string)>();
        var queue = new Queue<(string, string)>(start.SelectMany(s => _calls.GetValueOrDefault(s, [])));
        while (queue.TryDequeue(out var next))
        {
            if (found.Contains(next)) continue;
            found.Add(next);
            foreach (var deeper in _calls.GetValueOrDefault(next, [])) queue.Enqueue(deeper);
        }
        return found;
    }

    private static string OutputPath(string name) => name.Contains(' ') ? name.Replace(' ', '_') : name;

    private void Append(StringBuilder text, IEnumerable<(string File, string Label)> start)
    {
        var targets = Closure(start);
        var caller = text.ToString();
        foreach (var target in targets)
        {
            string name = _callNames.GetValueOrDefault(target, target.Label);
            string original = Bare(_docs[target.File].Pages.First(p => Bare(p.Label).Equals(target.Label, StringComparison.OrdinalIgnoreCase)).Label);
            WriteDiaryReference(text, target.File, name, original);
        }
        AppendDiaryDisplayJumps(text, caller, targets);
    }

    // ---------- 对话 ----------

    private static readonly Regex Inline = new(@"\{([^{}|]+)/(?:F|S)COLOR=([^{}/;]+)[^{}]*\}|<([^<>/@|]+)/(?:F|S)COLOR=([^<>/;]+)>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex AutoColour = new(@"[\{<]([^{}<>|/]+)/AUTOCOLOR=(\d+)[^{}<>]*[\}>]", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex OldColour = new(@"\{([^{}|/]+)\|(\d{1,3})(?::(\d{1,3}))?(?::([01]))?\}", RegexOptions.Compiled);
    private static readonly Regex OtherTag = new(@"<([A-Za-z&][A-Za-z]*):((?:<\$[^<>]*>|[^<>])*)>", RegexOptions.Compiled);

    /// <param name="written">这一页已经有引擎的排版标签：带标签的行照抄。</param>
    private List<string> Dialog(ScriptDoc doc, List<(int Line, string Text)> source, bool written = false)
    {
        var output = new List<string>();
        var current = new StringBuilder();
        foreach (var (number, text) in source)
        {
            if (written && (doc.Converted || Written.IsMatch(text) || NpcAdvancedLayout.HasWidgets(text)))
            {
                if (current.Length > 0) output.Add(current.ToString());
                current.Clear();
                output.Add(text);
                Keep(doc, number, text);
                continue;
            }
            string line = _rewriter.Tokens(text, doc.Kind == ScriptKind.Robot);
            if (!_again && Regex.Match(line, @"<(?!\$)(?:<\$[^<>]*>|[^<>/])*/(~?@(?:<\$[^<>]*>|[^<>/])*)") is { Success: true } moving && DialogLayout.Moves(moving.Groups[1].Value))
                Report("对话标签", "<文字/@变量>", Outcome.Auto, doc.Name, number, text, "（照写，点了没反应）", DialogLayout.MovesNote, true);
            line = Tags(doc, number, line);
            foreach (Match link in Regex.Matches(line, @"/(~?@[^<>/\s:|]+)"))
            {
                string page = link.Groups[1].Value;
                if (PageLink(page) != page) line = line.Replace("/" + page, "/" + PageLink(page));
                else CheckPage(doc, number, page, text);
            }
            foreach (Match token in Regex.Matches(line, @"<\$[^<>]+>")) Token(doc, number, token.Value, text);
            bool slash = line.Contains('\\');
            string[] pieces = line.Split('\\');
            for (int i = 0; i < pieces.Length; i++)
            {
                current.Append(pieces[i]);
                if (i == pieces.Length - 1) break;
                output.Add(current.Length == 0 ? " " : current.ToString());
                current.Clear();
            }
            if (_again) continue;
            if (slash || line != text)
                _result.Findings.Add(new("对话", "对话排版", Outcome.Auto, doc.Name, number, text, line.Replace("\\", " ⏎ "), slash ? "GOM 用 \\ 换行，引擎一行就是一行" : "颜色和坐标换成引擎的写法", false));
            else _result.Findings.Add(new("对话", "对话排版", Outcome.Ok, doc.Name, number, text, "", "", false));
        }
        if (current.Length > 0) output.Add(current.ToString());
        while (output.Count > 0 && string.IsNullOrWhiteSpace(output[^1])) output.RemoveAt(output.Count - 1);
        return output;
    }

    /// <summary>不用按坐标排的页：一行里的颜色和标签。带坐标和图片的页在 Scripts.Dialogs.cs 里整页排。</summary>
    private string Tags(ScriptDoc doc, int number, string line)
    {
        // 按钮里外套着颜色，引擎拆不开，客户端也会乱：按钮上的颜色都去掉
        line = Regex.Replace(line, @"\{(<(?!\$)[^<>]*/~?@[^<>]*>)[|/][^{}]*\}", "$1");
        line = Regex.Replace(line, @"<(?!\$)[^<>]*/~?@[^<>]*>", m => Regex.Replace(m.Value, @"\{([^{}|/]*)[|/][^{}]*\}", "$1"));
        line = Regex.Replace(line, @"(/@[^<>/]+)/(?:F|S|AUTO)COLOR=[^<>]*>", "$1>", RegexOptions.IgnoreCase);
        line = AutoColour.Replace(line, m => $"{{{m.Groups[1].Value}/{ColourName(m.Groups[2].Value)}}}");
        line = Inline.Replace(line, m => m.Groups[1].Success ? $"{{{m.Groups[1].Value}/{ColourName(m.Groups[2].Value)}}}" : $"{{{m.Groups[3].Value}/{ColourName(m.Groups[4].Value)}}}");
        line = OldColour.Replace(line, m => $"{{{m.Groups[1].Value}/{ColourName(m.Groups[2].Value)}}}");
        return OtherTag.Replace(line, m =>
        {
            string tag = m.Groups[1].Value;
            if (NpcAdvancedLayout.HasWidgets(m.Value)) { Report("对话标签", $"<{tag}:>", Outcome.Ok, doc.Name, number, m.Value, "", "引擎有同名标签，参数顺序进游戏看一眼", true); return m.Value; }
            string link = Regex.Match(m.Groups[2].Value, @"/(@[^/<>\s]+)").Groups[1].Value;
            string shown = link.Length == 0 ? "" : $"<点这里/{link}>";
            Report("对话标签", $"<{tag}:>", Outcome.No, doc.Name, number, m.Value, shown, "引擎对话框没有这个标签" + (link.Length > 0 ? "，先换成文字按钮，还能点" : "，先去掉了") + "。界面图要用引擎的 <Img|…> 重新摆");
            return shown;
        });
    }

    /// <summary>GOM 的 0–255 色号换成最接近的颜色名。</summary>
    private static string ColourName(string text)
    {
        text = text.Split(',')[0].Trim();
        var known = text switch { "249" => "Red", "250" => "Lime", "251" => "Yellow", "252" => "Blue", "253" => "Magenta", "254" => "Cyan", "255" => "White", _ => null };
        if (known != null) return known;
        if (text.StartsWith('$') && text.Length == 7) text = "#" + text[5..7] + text[3..5] + text[1..3];
        if (NpcLayout.ParseColour(text) is not { } colour) return "White";
        return Enum.GetValues<System.Drawing.KnownColor>().Select(System.Drawing.Color.FromKnownColor).Where(c => !c.IsSystemColor && c.A == 255)
            .MinBy(c => (c.R - colour.R) * (c.R - colour.R) + (c.G - colour.G) * (c.G - colour.G) + (c.B - colour.B) * (c.B - colour.B)).Name;
    }

    private void Token(ScriptDoc doc, int number, string token, string line)
    {
        string name = Regex.Match(token, @"^<\$([^(<>]+)").Groups[1].Value.Trim();
        if (token.Contains('-'))
        {
            _rewriter.VariableTokens(token, out bool refused);
            if (refused)
            {
                Report("显示变量", token, Outcome.No, doc.Name, number, line, token, "变量名过长、无效或改名后重名，请核对。");
                return;
            }
        }
        if (name.Equals("STR", StringComparison.OrdinalIgnoreCase)) return;
        if (_again) return;
        bool known = _engine.SupportsToken(token);
        if (!known) _result.Changes.Add(new("", doc.Name, number, token, "（没改，会原样显示出来）", "引擎没有这个变量", false));
        _result.Findings.Add(new("显示变量", $"<${name}>", known ? Outcome.Ok : Outcome.No, doc.Name, number, line, "", known ? "" : "引擎没有这个变量，会原样显示出来", false));
    }

    private void CheckPage(ScriptDoc doc, int number, string page, string text)
    {
        string bare = Regex.Replace(page.TrimStart('~'), @"\(.*", "");
        if (doc.Kind == ScriptKind.Diary || bare.StartsWith("@@") || bare.Contains("<$") || bare.Equals("@exit", StringComparison.OrdinalIgnoreCase) || FunctionPages.Contains($"[{bare}]")) return;
        var scope = doc.Kind == ScriptKind.Global ? _docs.Values.Where(d => d.Kind == ScriptKind.Global) : [doc];
        if (scope.SelectMany(d => d.Pages).Any(p => Regex.Replace(Bare(p.Label), @"\(.*", "").Equals(bare, StringComparison.OrdinalIgnoreCase))) return;
        if (_callNames.Any(c => c.Key.Label.Equals(bare, StringComparison.OrdinalIgnoreCase))) return;
        Miss("脚本页面", $"[{bare}]", doc.Name, number, text);
    }

    // ---------- 引用检查 ----------

    private static readonly Regex ItemCommands = new(@"^(NOT\s+)?(GIVE|GIVEITEM|GIVEEX|TAKE|TAKEW|CHECKITEM|CHECKITEMW|THROWITEM2|GIVESTATEITEM)\s+(\S+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex MonsterCommands = new(@"^(MONGEN|MOB|RECALLMOB|MOBPLACE)\s+(\S+)|^(?:MONGENEX)\s+\S+\s+\S+\s+\S+\s+(\S+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex MapCommands = new(@"^(?:NOT\s+)?(MAP|MAPMOVE|MOVE|MONGENEX|GROUPMAPMOVE|PARAM1|ISONMAP|CHECKMAP|CHECKMONMAP|CHECKHUM|CLEARMAPMON|MONCLEAR|GUILDMAPMOVE)\s+(\S+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>脚本里没写 ..\ 开头的：引擎有的命令从 Envir 找，有的从 Envir\NameLists 找，两个地方都要放。</summary>
    private readonly HashSet<string> _nameLists = new(StringComparer.OrdinalIgnoreCase);

    private void References(ScriptDoc doc, int number, string line, bool check)
    {
        line = TextFile.StripComment(line);
        if (_result.Database.ItemNames.Count > 0 && ItemCommands.Match(line) is { Success: true } item)
            Look("物品", item.Groups[3].Value, _result.Database.ItemNames, "金币", "经验", "声望", "元宝", "荣誉");
        if (_result.Database.Monsters.Count > 0 && MonsterCommands.Match(line) is { Success: true } monster)
            Look("怪物", (monster.Groups[2].Success ? monster.Groups[2] : monster.Groups[3]).Value, _result.Database.Monsters);
        if (_maps.Count > 0 && MapCommands.Match(line) is { Success: true } map)
            Look("地图", map.Groups[2].Value, _maps, "SELF", "=", ">", "<");
        foreach (Match file in Regex.Matches(line, @"[^\s""\[\]<>|*?]+\.txt", RegexOptions.IgnoreCase))
        {
            if (file.Index > 0 && line[file.Index - 1] == '>') continue; // 文件名里有变量，运行时才知道是哪个
            string name = GameVersion.Normalize(file.Value);
            if (name.Contains(':')) { Miss("名单文件", file.Value, doc.Name, number, "写的是硬盘上的完整路径，引擎只能读 Envir 里面的文件"); continue; }
            if (!file.Value.TrimStart('"').StartsWith("..", StringComparison.Ordinal)) _nameLists.Add(name);
            if (_version.Find(name) != null) { _lists.Add(name); continue; }
            if (!check && Regex.IsMatch(line, @"^(ADD|CREATE|WRITE|SAVE|SORT|CLEAR|DEL)", RegexOptions.IgnoreCase)) { _lists.Add(name); continue; }
            if (_lists.Add(name)) Miss("名单文件", name, doc.Name, number, "已在改好的文件夹里建了空的，不然引擎会跳过这个条件");
        }

        void Look(string kind, string name, HashSet<string> known, params string[] skip)
        {
            if (name.StartsWith('<') || Regex.IsMatch(name, @"^[A-Za-z]\d+$") && kind != "地图" || skip.Contains(name)) return;
            string literal = known.Contains(name) ? name : name.Split(['|', ','])[0];
            if (known.Contains(literal))
            {
                if (kind is "物品" or "怪物") _result.Sources.References.Add((kind, literal, doc.Name, number));
                return;
            }
            if (kind == "地图" && (Regex.IsMatch(name, @"^[UTGNSPDMAI]\$") )) return;
            Miss(kind, name, doc.Name, number, line);
        }
    }

    // ---------- 写出改好的脚本 ----------

    private List<string> Goods(ScriptDoc doc, ScriptPage page)
    {
        var output = new List<string>();
        foreach (var (number, line) in page.Lines)
        {
            if (TextFile.Skip(line)) continue;
            string name = TextFile.Columns(line)[0];
            if (_result.Database.ItemNames.Count > 0 && !_result.Database.ItemNames.Contains(name)) { Miss("物品", name, doc.Name, number, "NPC 出售：" + line); output.Add("; [数据库里没有] " + name); continue; }
            output.Add(name);
            _result.Sources.References.Add(("物品", name, doc.Name, number));
            _result.Findings.Add(new("NPC 商店", "[goods] 出售物品", Outcome.Auto, doc.Name, number, line, name, "引擎的商店不限库存，补货数量和时间去掉", false));
        }
        return output;
    }

    private static void Write(StringBuilder text, string label, List<string> lines)
    {
        text.Append(label).Append("\r\n");
        foreach (string line in lines) text.Append(line).Append("\r\n");
        text.Append("\r\n");
    }

    private void WriteDiary(ScriptDoc doc, List<(ScriptPage Page, string Label, List<string> Lines)> pages)
    {
        var text = new StringBuilder();
        foreach (var (page, label, lines) in pages)
        {
            text.Append(label).Append("\r\n{\r\n");
            foreach (string line in lines) text.Append(line).Append("\r\n");
            text.Append("}\r\n\r\n");
        }
        _result.Output["Envir/" + OutputPath(doc.Name)] = text.ToString();
    }

    private void WriteNpc(ScriptDoc doc, List<(ScriptPage Page, string Label, List<string> Lines)> pages)
    {
        var text = new StringBuilder();
        if (!doc.Converted) text.Append(ScriptDoc.Mark).Append("\r\n");
        var types = new SortedSet<int>();
        foreach (var (number, line) in doc.Header)
        {
            if (TextFile.Skip(line)) { if (line.Length > 0) text.Append(line).Append("\r\n"); continue; }
            foreach (Match type in Regex.Matches(line, @"\+(\d+)"))
                if (GomDatabase.EngineType(int.Parse(type.Groups[1].Value, CultureInfo.InvariantCulture)) is > 0 and var engine) types.Add(engine);
                else _result.Changes.Add(new("", doc.Name, number, type.Value, "（去掉）", "收购类型引擎没有对应的", false));
            text.Append("; ").Append(line).Append("\r\n");
        }
        foreach (var (_, label, lines) in pages) Write(text, label, lines);
        if (_needBlank.Contains(doc.Name)) Write(text, BlankPage, ["#ACT"]);
        if (types.Count > 0) Write(text, "[TYPES]", types.Select(t => t.ToString(CultureInfo.InvariantCulture)).ToList());
        Append(text, pages.Select(p => (doc.Name, Bare(p.Page.Label).ToLowerInvariant())));
        _result.Output[NpcPath(doc.Name)] = text.ToString();
    }

    /// <summary>引擎的 NPC 脚本都放在 Envir\NPCs。Market_Def 的放最外面，别的保留文件夹名，不会互相盖掉。</summary>
    public static string NpcPath(string name) =>
        "Envir/NPCs/" + (name.StartsWith("Market_Def/", StringComparison.OrdinalIgnoreCase) ? name["Market_Def/".Length..] : name);

    private void WriteGlobal(Dictionary<ScriptDoc, List<(ScriptPage Page, string Label, List<string> Lines)>> bodies)
    {
        var order = new List<string>();
        var merged = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var starts = new List<(string, string)>();
        void Add(string label, List<string> lines, bool first = false)
        {
            if (!merged.TryGetValue(label, out var list)) { merged[label] = list = []; order.Add(label); }
            var (before, after) = first ? (lines, list) : (list, lines);
            // 接在后面的内容另起一段，不受前面条件的影响
            string? head = before.Count > 0 ? after.FirstOrDefault(l => !l.StartsWith(';')) : null;
            string[] join = head == null || head.StartsWith("#IF") || head == "#OR" ? [] : head.StartsWith('#') ? ["#IF"] : ["#IF", "#SAY"];
            merged[label] = [.. before, .. join, .. after];
        }
        var docs = bodies.Where(b => b.Key.Kind == ScriptKind.Global)
            .OrderBy(b => b.Key.Name.Contains("QManage", StringComparison.OrdinalIgnoreCase) ? 0 : 1);
        foreach (var (doc, pages) in docs)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var repeated = new List<string>();
            foreach (var (page, label, lines) in pages)
            {
                starts.Add((doc.Name, Bare(page.Label).ToLowerInvariant()));
                if (!seen.Add(label) && !label.StartsWith("[@_")) { repeated.Add($"{page.Label}（第 {page.Line} 行）"); continue; }
                if (merged.ContainsKey(label)) _result.Changes.Add(new("", doc.Name, page.Line, page.Label, label, "两个地方都有这个页面，内容接在一起", false));
                Add(label, lines);
            }
            if (repeated.Count > 0) _result.Warnings.Add($"{doc.Name} 里有 {repeated.Count} 个页面写重复了，GOM 只用第一个，改好的也只留第一个：{string.Join("、", repeated.Take(8))}{(repeated.Count > 8 ? " 等" : "")}");
        }
        MapQuests(bodies, merged.Keys, Add);
        ResetMenu(Add);
        ResetVariables(Add);
        if (merged.Count == 0) return;
        if (!merged.ContainsKey("[@Main]")) { order.Insert(0, "[@Main]"); merged["[@Main]"] = ["#ACT", "BREAK"]; }
        var text = new StringBuilder("; 由 GOM版本导入检查 从 QManage.txt 和 QFunction-0.txt 合成\r\n");
        foreach (string label in order) Write(text, label, merged[label]);
        if (starts.Any(s => _needBlank.Contains(s.Item1))) Write(text, BlankPage, ["#ACT"]);
        Append(text, starts);
        _result.Output["Envir/NPCs/00Default.txt"] = text.ToString();
    }

    /// <summary>GOM 的临时变量会自己清零，引擎的不会，在上线、每天、开服时补上清零。</summary>
    private void ResetVariables(Action<string, List<string>, bool> add)
    {
        // M 换地图就清。J 每天清：引擎的“每天”按世界时，人不在线还会漏，所以记下日期，上线时也对一次
        foreach (var (page, letters) in new[] { ("[@_Login]", "PDMNS"), ("[@EnterMap]", "M"), ("[@_Login]", "J"), ("[@_Daily]", "J"), ("[@Startup]", "I") })
        {
            var lines = Zero(letters);
            if (lines.Count == 0) continue;
            List<string> head = ["; GOM 的临时变量到点自动清零，引擎不会，这里补上"];
            if (letters == "J")
            {
                head.AddRange(["#IF", $"NOT EQUAL {DayMark} <$TIME(yyyyMMdd)>"]);
                lines.Add($"MOV {DayMark} <$TIME(yyyyMMdd)>");
            }
            lines = [.. head, "#ACT", .. lines];
            add(page, lines, true);
        }
        // 要放在上线页最前面，后面的“新人”判断才对
        if (_rewriter.CapsRebirth) add("[@Startup]", ["; 引擎最多转几次。改了 Configs\\RebirthTitle.ini 的 MaxRebirth，这个数也要改成一样", "#ACT", $"MOV {Rewriter.RebirthLimit} {Rewriter.DefaultRebirths}"], true);
        if (_rewriter.CountsLogins) add("[@_Login]", ["; 数上线次数，第一次上线的算新人", "#ACT", $"INC {Rewriter.LoginCount} 1"], true);
    }

    /// <summary>J 变量上次是哪天清的。</summary>
    private const string DayMark = "U9998";

    private List<string> Zero(string letters) => _rewriter.Variables.Where(v => letters.Contains(v.Key[0]))
        .Select(v => v.Key[0] == 'S' ? $"MOV {v.Value} \"\"" : $"MOV {v.Value} 0").ToList();

    /// <summary>
    /// GOM 关掉对话框，P 变量就没了；引擎一直留着，再点一次会接着上次的数加。打开 NPC 时清掉。
    /// 首页自己要读 P 的不动：那是点“加一”再回首页看数的做法，清了就永远是 0。
    /// </summary>
    private List<string> ClearOnOpen(ScriptDoc doc, ScriptPage page, List<string> lines)
    {
        // 数字输入框填的在 N 变量里，页面里的 N 都换成了 U，进来先抄过去
        if (Regex.Match(Bare(page.Label), @"^@InputInteger(\d{1,2})$", RegexOptions.IgnoreCase) is { Success: true } asked &&
            _rewriter.Variables.TryGetValue("N" + int.Parse(asked.Groups[1].Value, CultureInfo.InvariantCulture), out string? copy))
            return ["; 玩家填的数字在 N 变量里，抄到换过名的变量", "#ACT", $"MOV {copy} <$STR(N{int.Parse(asked.Groups[1].Value, CultureInfo.InvariantCulture)})>", .. Joined(lines), .. lines];
        if (doc.Kind != ScriptKind.Npc || !Bare(page.Label).Equals("@main", StringComparison.OrdinalIgnoreCase)) return lines;
        string file = string.Join('\n', doc.Pages.SelectMany(p => p.Lines).Select(l => l.Text)), main = string.Join('\n', page.Lines.Select(l => l.Text));
        var used = _rewriter.Variables.Where(v => v.Key[0] == 'P' && Uses(file, v.Key)).ToList();
        if (used.Count == 0 || used.Any(v => Uses(main, v.Key))) return lines;
        return ["; GOM 关掉对话框 P 变量就清零，引擎不会，打开时补上", "#ACT", .. used.Select(v => $"MOV {v.Value} 0"), .. Joined(lines), .. lines];

        static string[] Joined(List<string> lines) => lines.FirstOrDefault(l => !l.StartsWith(';')) switch
        {
            null or "#OR" => [],
            var head when head.StartsWith("#IF") => [],
            var head => head.StartsWith('#') ? ["#IF"] : ["#IF", "#SAY"],
        };

        static bool Uses(string text, string variable) => Regex.IsMatch(text, $@"(?<![A-Za-z0-9_\$]){variable}(?![A-Za-z0-9_])", RegexOptions.IgnoreCase);
    }

    private void WriteRobots(IEnumerable<KeyValuePair<ScriptDoc, List<(ScriptPage Page, string Label, List<string> Lines)>>> docs)
    {
        var schedule = new List<string>();
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var body = new StringBuilder();
        var all = docs.ToList();
        var starts = new List<(string, string)>();
        foreach (var (doc, pages) in all)
            foreach (var (page, label, lines) in pages)
            {
                if (!labels.Add(label)) { _result.Warnings.Add($"{doc.Name} 第 {page.Line} 行：机器人页面 {label} 重复，只留第一个"); continue; }
                Write(body, label, lines.All(l => l.StartsWith(';')) ? ["#ACT", .. lines] : lines);
                starts.Add((doc.Name, Bare(page.Label).ToLowerInvariant()));
            }
        // 机器人文件不能用 #INCLUDE，把调用到的页面整段放进来
        foreach (var target in Closure(starts))
        {
            string label = $"[{_callNames.GetValueOrDefault(target, target.Label)}]";
            var doc = _docs[target.File];
            if (!labels.Add(label)) continue;
            _again = true;
            var robotDoc = new ScriptDoc { File = doc.File, Kind = ScriptKind.Robot };
            var called = doc.Pages.First(p => Bare(p.Label).Equals(target.Label, StringComparison.OrdinalIgnoreCase));
            var stops = new List<Stop>();
            var lines = Body(robotDoc, called, stops, true);
            if (_stops.TryGetValue(target, out var known)) stops.AddRange(known.Where(s => !stops.Any(o => o.Line == s.Line)).Select(s => s with { Whole = true }));
            if (stops.Count > 0) lines = Seal(robotDoc, called, lines, stops, true, !_stops.ContainsKey(target));
            Write(body, label, lines.All(l => l.StartsWith(';')) ? ["#ACT", .. lines] : lines);
            _again = false;
        }
        foreach (var (doc, _) in all)
            foreach (var (number, line) in doc.Header.Concat(doc.Pages.SelectMany(p => p.Lines)))
                if (Regex.IsMatch(line, @"^#\s*AutoRun", RegexOptions.IgnoreCase)) Schedule(doc, number, line, schedule, labels);
        if (schedule.Count == 0 && body.Length == 0) return;
        _result.Output["Envir/Robot_def/RobotManage.txt"] = ";!RobotSchedulesEnabled=True\r\n" + string.Join("\r\n", schedule) + "\r\n\r\n" + body;
    }

    private void Schedule(ScriptDoc doc, int number, string line, List<string> schedule, HashSet<string> labels)
    {
        string[] p = TextFile.Columns(TextFile.StripComment(line));
        string page = p.Length > 4 ? p[4] : "";
        string unit = p.Length > 2 ? p[2].ToUpperInvariant() : "";
        List<string>? lines = null;
        if (p.Length >= 5 && page.StartsWith('@'))
        {
            string[] time = p[3].Split(':');
            if (unit is "SEC" or "MIN" or "HOUR" or "DAY" && int.TryParse(p[3], out int every) && every > 0) lines = [$"#AutoRun NPC {unit} {every} {page}"];
            else if (unit == "RUNONWEEK" && time.Length >= 3 && Clock(time[1], time[2]) && time[0] is ['0' or '1' or '2' or '3' or '4' or '5' or '6' or '7'])
                lines = [Weekly(int.Parse(time[0]), int.Parse(time[1]), int.Parse(time[2]))];
            else if (unit is "RUNONDAY" or "RUNONTIME" && time.Length >= 2 && Clock(time[0], time[1]))
                lines = Enumerable.Range(1, 7).Select(d => Weekly(d, int.Parse(time[0]), int.Parse(time[1]))).ToList();
        }
        if (lines == null) { Report("机器人定时", "#AutoRun " + unit, Outcome.No, doc.Name, number, line, "", "引擎的定时只认秒、分、时、天和每周几点"); return; }
        if (!labels.Contains($"[{page}]"))
        {
            Miss("脚本页面", $"[{page}]", doc.Name, number, line);
            Report("机器人定时", "#AutoRun " + unit, Outcome.No, doc.Name, number, line, "", "找不到要执行的页面，引擎会整个文件都不载入，所以去掉了这一条");
            return;
        }
        var fresh = lines.Where(l => !schedule.Contains(l, StringComparer.OrdinalIgnoreCase)).ToList();
        schedule.AddRange(fresh);
        bool same = lines.Count == 1 && string.Join(' ', p).Equals(lines[0], StringComparison.OrdinalIgnoreCase);
        Report("机器人定时", "#AutoRun " + unit, same ? Outcome.Ok : Outcome.Auto, doc.Name, number, line, same ? "" : string.Join(" ⏎ ", lines),
            same ? "" : unit == "RUNONWEEK" ? "引擎的定时按世界时，比北京时间早 8 小时，换算好了" : unit.StartsWith("RUNON") ? "每天几点改成周一到周日各一条；引擎按世界时，时间减了 8 小时" : "");

        // 版本里写的是北京时间
        string Weekly(int day, int hour, int minute)
        {
            hour -= 8;
            if (hour < 0) { hour += 24; day--; }
            return $"#AutoRun NPC RUNONWEEK {(day <= 0 ? day + 7 : day)}:{hour}:{minute:00} {page}";
        }
    }

    private static bool Clock(string hour, string minute) => int.TryParse(hour, out int h) && int.TryParse(minute, out int m) && h is >= 0 and < 24 && m is >= 0 and < 60;

    /// <summary>名单按引擎读的位置放好，全部转成 UTF-8。</summary>
    private void CopyLists()
    {
        foreach (string name in _lists.ToList())
        {
            string text = "";
            if (_result.Output.TryGetValue("Envir/" + name, out string? ready)) text = ready;
            else if (_version.Find(name) is { } path)
            {
                if (ListFile(name) is { State: not FileState.Normal } bad)
                {
                    if (!_result.BrokenLists.Any(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) _result.BrokenLists.Add(bad);
                    continue;
                }
                if (Open(name, path, false) is not { } file) continue;
                text = string.Join("\r\n", file.Lines);
            }
            _result.Output["Envir/" + name] = text;
            // CHECKNAMELIST 一类从 Envir\NameLists 开始找，GOM 从 Envir 开始找
            if (!name.Contains('/') || _nameLists.Contains(name)) _result.Output["Envir/NameLists/" + name] = text;
        }
    }
}
