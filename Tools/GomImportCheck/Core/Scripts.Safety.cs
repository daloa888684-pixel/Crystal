using System.Text.RegularExpressions;

namespace GomImportCheck;

/// <summary>判断一页停用以后会不会白送、白收，要不要连带停用别的页。</summary>
public sealed partial class ScriptConverter
{
    /// <summary>改好的脚本里 LOOPGOTO 套 LOOPGOTO，引擎最多跑这么多层（Configs/GomScript.ini 的 LoopGotoDepth）。</summary>
    private const int MaxDepth = 8;

    // At 和停用检查用的是同一份输出里的段首位置。等停用范围定好了再插入新段。
    private readonly Dictionary<(string File, string Label), int> _lastRebirth = new();
    private readonly Dictionary<(string File, string Label), List<(int At, int Line, string Text, bool Otherwise)>> _roomChecks = new();

    private void CheckRoomBefore((string File, string Label) key, int at, int line, string text, bool otherwise)
    {
        if (!_roomChecks.TryGetValue(key, out var checks)) _roomChecks[key] = checks = [];
        if (checks.Count == 0 || checks[^1].At != at || checks[^1].Otherwise != otherwise)
            checks.Add((at, line, text, otherwise));
    }

    private void ProtectRebirths(Dictionary<ScriptDoc, List<(ScriptPage Page, string Label, List<string> Lines)>> bodies)
    {
        if (_lastRebirth.Count == 0 || _roomChecks.Count == 0) return;
        // 只沿自动跳转和调用回溯。菜单按钮得另点一次，不把条件带回菜单。每页只入队一次。
        var callers = _callSites.SelectMany(pair => pair.Value.Select(site => (From: pair.Key, site.At, site.Target)))
            .ToLookup(site => site.Target);
        var queue = new Queue<(string File, string Label)>(_lastRebirth.Keys);
        while (queue.TryDequeue(out var target))
            foreach (var site in callers[target])
                if (_lastRebirth.TryAdd(site.From, site.At)) queue.Enqueue(site.From);
                else _lastRebirth[site.From] = Math.Max(_lastRebirth[site.From], site.At);

        foreach (var (doc, pages) in bodies)
        foreach (var (page, _, lines) in pages)
        {
            var key = Key(doc, page);
            if (!_lastRebirth.TryGetValue(key, out int last) || !_roomChecks.TryGetValue(key, out var checks) ||
                lines is ["#ACT", ['G', 'O', 'T', 'O', ..]]) continue;
            foreach (var (at, number, text, otherwise) in checks)
            {
                if (at > last || at >= lines.Count) break;
                if (_stops.TryGetValue(key, out var stops) && (stops.Any(s => s.Whole) || stops.Min(s => s.At) <= at ||
                    !IsTrigger(doc, page, Links(doc)))) break;
                // 同一段普通 #ACT 里的转生已经加过条件。#ELSEACT 走的是另一条路。
                if (!otherwise && at + 1 < lines.Count && lines[at] == "#IF" && lines[at + 1] == Rewriter.RebirthRoom) continue;
                if (at < last && EndsBeforeNextBlock(lines, at, otherwise)) continue;
                _rewriter.CapsRebirth = true;
                string reason = AddRoomCheck(lines, at, otherwise);
                Report("段落", "转生上限", Outcome.Auto, doc.Name, number, text, Rewriter.RebirthRoom, reason, true);
                break;
            }
        }
    }

    private static bool StartsBlock(string line) => line.StartsWith("#IF", StringComparison.Ordinal) || line == "#OR";

    // 另一笔交易在本支就结束，后面的转生不会执行。跳转和调用仍可能另行转生。
    private static bool EndsBeforeNextBlock(List<string> lines, int at, bool otherwise)
    {
        bool alternate = false;
        for (int i = at; i < lines.Count; i++)
        {
            string line = lines[i];
            if (i > at && StartsBlock(line)) break;
            if (line is "#ACT" or "#SAY" or "#ELSEACT" or "#ELSESAY")
                alternate = line is "#ELSEACT" or "#ELSESAY";
            if (alternate != otherwise) continue;
            if (AutoJump.IsMatch(line) || line.StartsWith("RENEWLEVEL ", StringComparison.OrdinalIgnoreCase)) return false;
            if (line.Equals("BREAK", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static string AddRoomCheck(List<string> lines, int at, bool otherwise)
    {
        // 末段的另一支可以单独拆开。保留原来的判断和正支，只在另一支收取前判断上限。
        int alternate = otherwise ? lines.FindIndex(at, l => l is "#ELSEACT" or "#ELSESAY") : -1;
        if (alternate >= 0 && !lines.Skip(at + 1).Any(StartsBlock) &&
            !lines.GetRange(at, alternate - at).Any(l => Stake.IsMatch(First(l)) || AutoJump.IsMatch(l)))
        {
            for (int i = alternate; i < lines.Count; i++)
                if (lines[i] is "#ELSEACT" or "#ELSESAY") lines[i] = "#" + lines[i][5..];
            lines.InsertRange(alternate, ["#ACT", "BREAK", "#IF", Rewriter.RebirthRoom]);
            return "保留原来的判断，另一支转生前先查上限，满了就不收也不转";
        }

        // #OR 和 #IF(n) 都不能直接多塞一条条件。单独用一段拦在收费之前，避免只拦住最后的转生。
        bool boundary = StartsBlock(lines[at]);
        lines.InsertRange(at, ["#IF", Rewriter.RebirthRoom, "#ELSEACT", "BREAK"]);
        if (!boundary) lines.Insert(at + 4, "#IF");
        return "后面会转生，先查上限。转满时从这一段起不再往下跑，请核对同页还有没有别的用途";
    }

    /// <summary>只有看得见、听得见，少了也不影响输赢的命令。认不出时，只有这些可以光注释掉。</summary>
    private static readonly Regex Harmless = new(@"^(H\.)?(?!SET|ADD|CHANGE|GIVE|TAKE|PLAYDRINK)(\w*(MSG|MESSAGE|MUSIC|SOUND|EFFECT|EFFECTS|EFFECTEX|LOG)|PLAY(WAV|BGM|MP3)\w*|SHOW(SCREENMAGIC\w*|PHANTOM|MONITEM)|REFRESH\w*|RECALC\w*|LOCKRECALC\w*|PRINTUSETIME|CLOSE\w*|DELDLG|DELBUTTON)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>只管说话和走到哪一页的命令。</summary>
    private static readonly Regex Talk = new(@"^(BREAK|EXIT|GOTO|DELAYGOTO|MESSAGEBOX|LOCALMESSAGE|GLOBALMESSAGE)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>给东西、收东西、改等级的命令，GOM 和引擎的名字都算。</summary>
    private static readonly Regex Stake = new(@"^(H\.)?(GIVE\w*|TAKE(?!ON|OFF)\w*|DELITEM\w*|SUB\w*|RECLAIM\w*|REDUCE\w*|ADDSKILL|CONFERTITLE|(AUTO(ADD|SUB))?GAME(GOLD|POINT|DIAMOND|GIRD)|CREDITPOINT|CHANGELEVEL|CHANGEEXP|RENEWLEVEL|SETREBIRTH|THROWITEM\w*|(USE)?BONUSPOINT|CHANGEHUMNAME|\w*UPGRADEITEM\w*)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>下线就不算数的变量。光算它不算办事，除非别的页拿它决定给不给东西（见 <see cref="MarksForLater"/>）。</summary>
    private static readonly Regex Scratch = new(@"^(MOV|INC|DEC|MUL|DIV|MOVR|MOD|PERCENT|CALCPER)\s+[PDMNSI]\$?\d", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>真的办了一件事：给、收、加名单、记变量、传送、加属性……除了说话、特效和临时变量，别的都算。</summary>
    private static bool Works(string line) => !Talk.IsMatch(First(line)) && !Harmless.IsMatch(First(line)) && !AutoJump.IsMatch(line) && !Scratch.IsMatch(line);

    /// <summary>页里有认不出的命令，已经注释掉了：这一页要办的事缺了一步。</summary>
    private readonly HashSet<(string File, string Label)> _undone = [];

    /// <summary>当场或者一会儿就跑到别的页，不用玩家点。</summary>
    private static readonly Regex AutoJump = new(@"^(GOTO|DELAYGOTO|DELAYCALL|RANDOMGOTO|LOOPGOTO|GROUPGOTO|CALLEX)\s", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static string First(string line) => Regex.Match(line, @"^\S+").Value;

    private static bool Blank(string line) => line.Length == 0 || line[0] == ';' || line.StartsWith("//") || line is "{" or "}";

    /// <summary>一页里真正要执行的动作行（不含条件和对话）。</summary>
    private IEnumerable<string> Acts(ScriptPage page) => Branches(page).SelectMany(b => b);

    /// <summary>动作行按 #ACT、#ELSEACT 一支一支分开。</summary>
    private List<List<string>> Branches(ScriptPage page)
    {
        var branches = new List<List<string>>();
        bool act = false;
        foreach (var (_, raw) in page.Lines)
        {
            string line = Constant(raw);
            if (Blank(line)) continue;
            if (line[0] == '#') { if (act = Regex.IsMatch(line, @"^#\s*((ELSE)?ACT|CALL\w*)\b", RegexOptions.IgnoreCase)) branches.Add([]); continue; }
            if (act) branches[^1].Add(line);
        }
        return branches;
    }

    /// <summary>这一页除了说话还会办事。</summary>
    /// <summary>跳过去或者调用以后，不用玩家点，自己就会收、给、办事。</summary>
    private bool Arrives((string File, string Label) start)
    {
        var seen = new HashSet<(string, string)> { start };
        var queue = new Queue<(string File, string Label)>([start]);
        while (queue.TryDequeue(out var key))
        {
            if (PageAt(key) is not { } page) continue;
            if (HasStakes(page) || DoesThings(page)) return true;
            foreach (var next in Calls(page)) if (seen.Add(next)) queue.Enqueue(next);
            foreach (string line in Acts(page).Where(l => AutoJump.IsMatch(l)))
                foreach (Match m in Regex.Matches(line, @"(?<=[\s:|])@[^\s:|<>()]+"))
                    if (Sibling(key.File, m.Value) is { } link && seen.Add(link)) queue.Enqueue(link);
        }
        return false;
    }

    private bool DoesThings(ScriptPage page) => Acts(page).Any(Works);

    /// <summary>这一页自己会给、会收、会改等级。</summary>
    private bool HasStakes(ScriptPage page) => Acts(page).Any(l => Stake.IsMatch(First(l)) || Deducts(First(l), l));

    /// <summary>有对话，或者有要点“确定”的框。</summary>
    private bool HasDialog(ScriptPage page)
    {
        bool say = true;
        foreach (var (_, raw) in page.Lines)
        {
            string line = Constant(raw);
            if (Blank(line)) continue;
            if (line[0] == '#') { say = Regex.IsMatch(line, @"^#\s*(ELSE)?SAY\b", RegexOptions.IgnoreCase); continue; }
            if (say || First(line).Equals("MESSAGEBOX", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>只说话，什么都不改：早一点晚一点跑都一样。</summary>
    private bool OnlyTalks(ScriptPage page) => !Calls(page).Any() && Acts(page).All(l => Talk.IsMatch(First(l)) || Harmless.IsMatch(First(l)));

    private IEnumerable<(string File, string Label)> Calls(ScriptPage page) => page.Lines
        .Where(l => Regex.IsMatch(l.Text, @"^#\s*CALL", RegexOptions.IgnoreCase)).Select(l => CallTarget(l.Text)).Where(t => t.HasValue).Select(t => t!.Value)
        .Where(t => _docs.ContainsKey(t.File)).Select(t => (_docs[t.File].Name, t.Label.ToLowerInvariant()));

    private ScriptPage? PageAt((string File, string Label) key) =>
        _docs.TryGetValue(key.File, out var doc) ? doc.Pages.FirstOrDefault(p => Bare(p.Label).Equals(key.Label, StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>同一个脚本（全局脚本算在一起）里的一页。</summary>
    private (string File, string Label)? Sibling(string file, string label)
    {
        label = label.TrimStart('~').ToLowerInvariant();
        if (PageAt((file, label)) != null) return (file, label);
        if (!_docs.TryGetValue(file, out var doc) || doc.Kind != ScriptKind.Global) return null;
        foreach (var other in _docs.Values.Where(d => d.Kind == ScriptKind.Global))
            if (PageAt((other.Name, label)) != null) return (other.Name, label);
        return null;
    }

    /// <summary>从这一页点得到、跳得到的页里，有没有不收东西就办事的（白给、传送、加属性、开会员）。有的话，这一页挡人的条件就不能少。已经停用的页不算。</summary>
    private bool LeadsToGift((string File, string Label) start)
    {
        var seen = new HashSet<(string, string)> { start };
        var queue = new Queue<(string File, string Label)>([start]);
        while (queue.TryDequeue(out var key))
        {
            if (PageAt(key) is not { } page || key != start && _stops.ContainsKey(key)) continue;
            if (Branches(page).Any(b => b.Any(Works) && !b.Any(l => Deducts(First(l), l)))) return true;
            foreach (var next in Calls(page)) if (seen.Add(next)) queue.Enqueue(next);
            foreach (var (_, text) in page.Lines)
                if (!TextFile.Skip(text))
                    foreach (Match m in Regex.Matches(text, @"@[^\s/<>\[\]{}|:;,\\()]+"))
                        if (Sibling(key.File, m.Value) is { } link && seen.Add(link)) queue.Enqueue(link);
        }
        return false;
    }

    /// <summary>动作行改的是哪个临时变量。</summary>
    private static string? Mark(string line) => Scratch.IsMatch(line) ? Regex.Match(line, @"^\S+\s+([PDMNSI]\$?\d+)", RegexOptions.IgnoreCase).Groups[1].Value.Replace("$", "").ToUpperInvariant() : null;

    private IEnumerable<string> Marks(ScriptPage page) => Acts(page).Select(Mark).OfType<string>();

    private static readonly Regex MarkNames = new(@"(?<![A-Za-z0-9_])([PDMNSI])\$?(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static bool Mentions(string line, string mark) => MarkNames.Matches(line).Any(m => mark.Equals(m.Groups[1].Value + m.Groups[2].Value, StringComparison.OrdinalIgnoreCase));

    private Dictionary<string, List<(ScriptDoc Doc, ScriptPage Page)>>? _markPages;

    /// <summary>哪些页提到了这个临时变量。</summary>
    private List<(ScriptDoc Doc, ScriptPage Page)> MarkPages(string mark)
    {
        if (_markPages == null)
        {
            _markPages = [];
            foreach (var doc in _docs.Values)
                foreach (var page in doc.Pages)
                    foreach (string name in page.Lines.SelectMany(l => MarkNames.Matches(Constant(l.Text))).Select(m => (m.Groups[1].Value + m.Groups[2].Value).ToUpperInvariant()).Distinct())
                    {
                        if (!_markPages.TryGetValue(name, out var list)) _markPages[name] = list = [];
                        list.Add((doc, page));
                    }
        }
        return _markPages.GetValueOrDefault(mark, []);
    }

    /// <summary>
    /// 这一页记的临时变量，别的页拿去用，而那一页会办事：等于这一页也办了事。
    /// 临时变量关了对话还在，点别的按钮、找别的 NPC 都读得到，所以整个版本都找。别的页自己先重新算过的不算；算进另一个变量再用的，跟着那个变量找。
    /// 触发页里几段各管各的，自己这一页（<paramref name="own"/>）的别的段也要看。
    /// </summary>
    private bool MarksForLater((string File, string Label) start, IEnumerable<string> first, bool own = false)
    {
        var seen = first.ToHashSet();
        var queue = new Queue<string>(seen);
        while (queue.TryDequeue(out string? mark))
            foreach (var (doc, page) in MarkPages(mark))
            {
                var key = Key(doc, page);
                if (key == start ? !own : _stops.ContainsKey(key)) continue;
                if (!Reads(page, mark, key == start)) continue;
                if (DoesThings(page) || LeadsToGift(key)) return true;
                foreach (string next in Marks(page)) if (seen.Add(next)) queue.Enqueue(next);
            }
        return false;
    }

    /// <summary>这一页的条件或者动作用到这个变量。用之前无条件重新赋过值的，记过什么都不影响它。</summary>
    private bool Reads(ScriptPage page, string mark, bool always)
    {
        bool say = true, free = true, check = false;
        foreach (var (_, raw) in page.Lines)
        {
            string line = Constant(raw);
            if (Blank(line)) continue;
            if (line[0] == '#')
            {
                say = Regex.IsMatch(line, @"^#\s*(ELSE)?SAY\b", RegexOptions.IgnoreCase);
                if (check = Regex.IsMatch(line, @"^#\s*(IF|OR)\b", RegexOptions.IgnoreCase)) free = true;
                continue;
            }
            if (check) free = false;
            if (say || !Mentions(line, mark)) continue;
            if (!always && free && !check && Regex.Match(line, @"^(MOV|MOVR)\s+\S+\s*(.*)$", RegexOptions.IgnoreCase) is { Success: true } set && Mark(line) == mark && !Mentions(set.Groups[2].Value, mark)) return false;
            if (check || Mark(line) != mark && !Harmless.IsMatch(First(line))) return true;
        }
        return false;
    }

    /// <summary>#CALL 一层套一层，最深套了几层。绕圈的算很深。</summary>
    private int Depth((string File, string Label) key, int level = 1)
    {
        if (level > MaxDepth || PageAt(key) is not { } page) return level;
        return Calls(page).Select(next => Depth(next, level + 1)).DefaultIfEmpty(level).Max();
    }

    /// <summary>#CALL 以后，本页是不是没有别的事要做了。</summary>
    private bool LastThing(ScriptPage page, int index)
    {
        bool broke = false, other = false;
        for (int i = index + 1; i < page.Lines.Count; i++)
        {
            string line = Constant(page.Lines[i].Text);
            if (Blank(line)) continue;
            if (line[0] == '#')
            {
                if (broke) return true;
                if (!Regex.IsMatch(line, @"^#\s*ELSE(ACT|SAY)\b", RegexOptions.IgnoreCase)) return false;
                other = true; // 同一段的另一支，两支只走一支
                continue;
            }
            if (other) continue;
            string name = First(line);
            if (name.Equals("BREAK", StringComparison.OrdinalIgnoreCase)) broke = true;
            else if (!name.Equals("CLOSE", StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    // ---------- 名单 ----------

    private readonly Dictionary<string, TextFile?> _listFiles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>条件里用到的名单。版本里没有时返回空；加密、打不开的看 State。</summary>
    private TextFile? ListFile(string name)
    {
        if (_listFiles.TryGetValue(name, out var file)) return file;
        if (_version.Find(name) is not { } path) return _listFiles[name] = null;
        file = TextFile.Read(path, name);
        if (file.State == FileState.Normal && file.Lines.Count(l => l.Trim().Length > 40) > 3 && TextFile.Read(path, name, true) is { State: FileState.Encrypted } again) file = again;
        return _listFiles[name] = file;
    }

    /// <summary>
    /// 命令认得，但用到的东西有问题，照跑会出错：名单读不出来，引擎会把条件丢掉，人人都算在名单里；
    /// 库里没有的物品查不到也收不到，反着查就人人能领；随机文字的文件是空的，点一下会停服。
    /// </summary>
    private string Trouble(string line, bool check)
    {
        line = TextFile.StripComment(line);
        string name = First(Regex.Replace(line, @"^(NOT\s+|!)", "", RegexOptions.IgnoreCase));
        foreach (Match m in Regex.Matches(line, @"[^\s""\[\]<>|*?]+\.txt", RegexOptions.IgnoreCase))
        {
            if (m.Index > 0 && line[m.Index - 1] == '>' || m.Value.Contains(':')) continue;
            string path = GameVersion.Normalize(m.Value);
            var file = ListFile(path);
            if (file is { State: not FileState.Normal })
            {
                if (!_result.BrokenLists.Any(b => b.Name.Equals(path, StringComparison.OrdinalIgnoreCase))) _result.BrokenLists.Add(file);
                return $"用到的名单 {path} {(file.State == FileState.Encrypted ? "是加密的" : "打不开")}，引擎读不了";
            }
            if (Regex.IsMatch(name, @"^GETRANDOM\w*TEXT", RegexOptions.IgnoreCase) && file?.Lines.Any(l => l.Trim().Length > 0) != true) return $"随机文字的文件 {path} 是空的或者没有，引擎会出大错";
        }
        if (_result.Database.ItemNames.Count > 0 && ItemCommands.Match(line) is { Success: true } item && (check || Deducts(name, line)) && Unknown(item.Groups[3].Value))
            return $"数据库里没有“{item.Groups[3].Value}”这个物品，{(check ? "查出来的不算数" : "收不到")}";
        return "";
    }

    private bool Unknown(string item) => !item.StartsWith('<') && !Regex.IsMatch(item, @"^[A-Za-z]\$?\d+$") && !_result.Database.ItemNames.Contains(item) && !_result.Database.ItemNames.Contains(item.Split(['|', ','])[0]) &&
        item is not ("金币" or "经验" or "声望" or "元宝" or "荣誉");
}
