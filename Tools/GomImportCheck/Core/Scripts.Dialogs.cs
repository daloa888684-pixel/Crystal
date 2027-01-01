using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace GomImportCheck;

/// <summary>NPC 窗口排版：哪一页用大对话框、哪几页要按坐标排，排好以后交给改写脚本的地方。</summary>
public sealed partial class ScriptConverter
{
    /// <summary>大对话框开着还是关着。Window 空的是关掉了。</summary>
    private sealed record Opened(BigWindow? Window);
    /// <summary>自己没写 OPENMERCHANTBIGDLG，是从开着大对话框的那一页点过来、跳过来的。</summary>
    private readonly Dictionary<(string File, string Label), Opened> _windows = new();
    private readonly HashSet<(string File, string Label)> _mixed = [];
    /// <summary>量大小那一遍发现放不下的列表，第二遍改用滚动区。</summary>
    private readonly Dictionary<(string File, string Label), HashSet<string>> _full = new();
    private DialogLayout.Metrics _metrics = new();
    private static readonly Regex OpenWindow = new(@"^(?:OPENMERCHANTBIGDLG|OPENBIGDIALOGBOX)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex CloseWindow = new(@"^(?:CLOSEMERCHANTBIGDLG|CLOSEBIGDIALOGBOX)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>没有图的底图，用它的几页里东西最多摆到哪里。几页用同一个大小的框，点来点去窗口不会忽大忽小。</summary>
    private readonly Dictionary<(string Library, int Index), (int Right, int Bottom)> _reach = new();
    /// <summary>先量一遍大小，不报告。</summary>
    private bool _measuring;

    private void Measure()
    {
        _measuring = true;
        foreach (var doc in _docs.Values)
            foreach (var page in doc.Pages) Plan(doc, page);
        // 有滚动区的页，东西收进滚动区以后窗口没那么大，重新量
        if (_full.Count > 0)
        {
            _reach.Clear();
            foreach (var doc in _docs.Values)
                foreach (var page in doc.Pages) Plan(doc, page);
        }
        _measuring = false;
        _result.Pictures.Uses.Clear();
    }

    /// <summary>一段话。</summary>
    /// <param name="Block">第几个 #IF。</param>
    /// <param name="Else">是不是 #ELSESAY 那边的。</param>
    /// <param name="Only">按条件出现的，不一定看得到。</param>
    private sealed record Talk1(List<(int Line, string Text)> Lines, int Block, bool Else, bool Only, BigWindow? Window);
    /// <summary>执行到这些命令，后面的段就不出现了，或者换成别的页了。</summary>
    private static readonly Regex Halt = new(@"^(?:BREAK|CLOSE|EXIT|GOTO)(?=\s|$)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    /// <summary>已经是引擎的排版标签：转好的脚本又拿来扫了一遍，或者服主自己写的。</summary>
    private static readonly Regex Written = new(@"<(?:Text|Img|Button|Layout|Panel)\|", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>M2 里“NPC 对话框文字坐标微调”，存在 !Setup.txt。</summary>
    private void ReadMetrics()
    {
        string path = Path.Combine(Path.GetDirectoryName(_version.Envir)!, "!Setup.txt");
        if (!File.Exists(path)) return;
        var lines = TextFile.Read(path, "!Setup.txt", false).Lines;
        int One(string key) => lines.Select(l => Regex.Match(l, $@"^\s*{key}\s*=\s*(-?\d{{1,3}})\s*$", RegexOptions.IgnoreCase)).FirstOrDefault(m => m.Success) is { } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        _metrics = new(ShiftX: One("NpcMemoOffSetX"), ShiftY: One("NpcMemoOffSetY"));
    }

    // ---------- 变量 ----------

    /// <summary>
    /// 图库序号、坐标常先放进变量：mov N$资源编号 24，标签里再写 &lt;$STR(N$资源编号)&gt;。
    /// 这一页里只放过一个固定的数，就按那个数算；这一页没放过，整个文件里只有一个数的也算。放过几个不同的，或者加减过的，不猜。
    /// </summary>
    private string Resolve(ScriptDoc doc, ScriptPage page, string text) => Regex.Replace(text, @"<\$STR\(\s*([^()<>]+?)\s*\)>", m =>
        (Fixed(page, [page]).GetValueOrDefault(m.Groups[1].Value) ?? Fixed(doc, doc.Pages).GetValueOrDefault(m.Groups[1].Value)) is { Length: > 0 } value ? value : m.Value, RegexOptions.IgnoreCase);

    /// <summary>每一页、每个文件只翻一遍，记下哪个变量放过什么。</summary>
    private readonly Dictionary<object, Dictionary<string, string>> _fixed = new(ReferenceEqualityComparer.Instance);

    /// <returns>变量 → 固定的数；空字是放过好几个；没有的是没放过。</returns>
    private Dictionary<string, string> Fixed(object key, IEnumerable<ScriptPage> pages)
    {
        if (_fixed.TryGetValue(key, out var found)) return found;
        found = _fixed[key] = new(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, raw) in pages.SelectMany(p => p.Lines))
        {
            var parts = TextFile.Columns(TextFile.StripComment(Constant(raw)));
            if (parts.Length < 2 || !Regex.IsMatch(parts[0], @"^(MOV|MOVR|INC|DEC|MUL|DIV|MOD|SUM|CALC|FORMULA|GET\w*|READ\w*|QUERY\w*)$", RegexOptions.IgnoreCase)) continue;
            bool number = parts[0].Equals("MOV", StringComparison.OrdinalIgnoreCase) && parts.Length > 2 && Regex.IsMatch(parts[2], @"^-?\d+$");
            found[parts[1]] = number && (!found.TryGetValue(parts[1], out string? before) || before == parts[2]) ? parts[2] : "";
        }
        return found;
    }

    // ---------- 大对话框开到哪几页 ----------

    private BigWindow? Parse(ScriptDoc doc, ScriptPage page, int line, string text)
    {
        var p = TextFile.Columns(Resolve(doc, page, TextFile.StripComment(text)));
        if (p.Length < 2) return new("不知道", -1, 0, 0, line, text);
        // 图片可以写成 图片|1|宽|高，九宫格拉伸
        var picture = (p.Length > 2 ? p[2] : "").Split('|');
        int N(int i) => i < picture.Length && int.TryParse(picture[i], out int n) && n >= 0 ? n : -1;
        int At(int i) => i < p.Length && int.TryParse(p[i], out int n) ? n : 0;
        // 开在哪里：引擎用负数从右边、下边往回算，贴着边的写 -1；居中的不能再微调
        int right = Math.Min(-1, At(5)), bottom = Math.Min(-1, At(6)), left = Math.Max(0, At(5)), top = Math.Max(0, At(6));
        string place = At(4) switch { 1 => $"{right},{top}", 2 => $"{left},{bottom}", 3 => $"{right},{bottom}", 4 => "center", _ => left + top > 0 ? $"{left},{top}" : "" };
        string close = p.Length > 7 && p[7] == "0" ? "0" : p.Length > 9 && int.TryParse(p[8], out int cx) && int.TryParse(p[9], out int cy) && cx + cy != 0 ? $"{Math.Max(0, cx)},{Math.Max(0, cy)}" : "";
        return new(p[1].StartsWith('<') ? "不知道" : _result.Pictures.Library(p[1]), p[1].StartsWith('<') ? -1 : N(0), picture.Length == 4 && N(1) == 1 ? Math.Max(0, N(2)) : 0, picture.Length == 4 && N(1) == 1 ? Math.Max(0, N(3)) : 0, line, text, place, At(3) == 1, close);
    }

    private static readonly Regex AddPanel = new(@"^ADDDLG(?=\s|$)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private bool _panels;
    internal const string PanelFile = "Configs/ScriptPanels.ini";

    /// <summary>ADDDLG 编号 图库 图号 可移动 X:Y 文字X:文字Y 位置 @QF页 [同步:刷新]。写法不全返回空。</summary>
    private (BigWindow Window, string[] Parts, string Target)? ParsePanel(ScriptDoc doc, ScriptPage page, int line, string text)
    {
        var p = TextFile.Columns(Resolve(doc, page, TextFile.StripComment(text)));
        if (p.Length is < 9 or > 10 || !p[8].StartsWith('@')) return null;
        var from = Regex.Match(p[6], @"^(-?\d+):(-?\d+)$");
        if (!from.Success || !int.TryParse(from.Groups[1].Value, out int left) || !int.TryParse(from.Groups[2].Value, out int top)) return null;
        int index = int.TryParse(p[3], out int n) && n >= 0 && !p[2].StartsWith('<') ? n : -1;
        string library = p[2].StartsWith('<') ? "不知道" : _result.Pictures.Library(p[2]);
        return (new(library, index, 0, 0, line, text, Panel: (left, top)), p, p[8]);
    }

    /// <summary>面板的内容是 QFunction 里的页，不在写命令的那个文件里。</summary>
    private (string File, string Label)? PanelPage(string target) => _docs.Values.Where(d => d.Kind == ScriptKind.Global).SelectMany(d => d.Pages.Select(p => (Doc: d, Page: p)))
        .Where(x => Bare(x.Page.Label).Equals(Regex.Replace(target, @"\(.*", ""), StringComparison.OrdinalIgnoreCase)).Select(x => ((string, string)?)Key(x.Doc, x.Page)).FirstOrDefault();

    /// <summary>挂面板的命令。底图写进内容那一页里，和大对话框一样用导出的图，命令本身只管挂在哪里。</summary>
    private bool PanelCommand(ScriptDoc doc, ScriptPage page, string line, int number, List<string> output)
    {
        if (!AddPanel.IsMatch(line)) return false;
        if (ParsePanel(doc, page, number, line) is not { } panel)
        {
            Report("命令", "ADDDLG", Outcome.No, doc.Name, number, line, "", "写法不全，或者文字偏移写的是变量，面板没有搬", true);
            output.Add("; [仅跳过显示] " + line);
            return true;
        }
        var (window, p, target) = panel;
        if (!byte.TryParse(p[7], out byte place) || !ScriptPanelPlace.Supported(place))
        {
            Report("命令", "ADDDLG", Outcome.No, doc.Name, number, line, "", $"面板挂的位置是 {p[7]}，引擎还挂不到那个窗口上。能挂的是 {ScriptPanelPlace.Names}", true);
            output.Add("; [仅跳过显示] " + line);
            return true;
        }
        if (PanelPage(target) == null) Miss("脚本页面", $"[{target}]", doc.Name, number, "面板的内容要写在 QFunction 里");
        string after = $"ADDDLG {_rewriter.Tokens(p[1])} 0 -1 {p[4]} {_rewriter.Tokens(p[5])} 0:0 {p[7]} {PageLink(target)}{(p.Length > 9 ? " " + p[9] : "")}";
        _panels = true;
        output.Add(after);
        Report("命令", "ADDDLG", Outcome.Auto, doc.Name, number, line, after, window.Index < 0 ? "底图写的是变量，认不出是哪张，面板先没有底图" : "底图写在内容那一页里，导出来就有", window.Index < 0);
        return true;
    }

    /// <summary>用到面板就把开关打开，别的设置照底板。</summary>
    private void OpenPanels(string? server)
    {
        if (!_panels) return;
        const string file = PanelFile;
        string text = ScriptPanels.Default;
        if (server != null && File.Exists(Path.Combine(server, file)))
        {
            var old = TextFile.Read(Path.Combine(server, file), file, false);
            if (old.State != FileState.Normal) { _result.Warnings.Add("底板的 ScriptPanels.ini 读不出来，面板的开关没有改，要自己把 Enabled 改成 True"); return; }
            text = string.Join("\r\n", old.Lines);
        }
        _result.Output[file] = Regex.Replace(text.Replace("\r\n", "\n"), @"^(\s*Enabled\s*=).*$", "$1True", RegexOptions.Multiline | RegexOptions.IgnoreCase).Replace("\n", "\r\n").TrimEnd() + "\r\n";
    }

    /// <summary>从开着大对话框的页，点过去、跳过去、调用的页，只要自己没开没关，看到的还是这个大对话框。首页不算，那是重新点开的。</summary>
    private void SpreadWindows()
    {
        var queue = new Queue<((string File, string Label) From, Opened State)>();
        var own = new HashSet<(string, string)>();
        foreach (var doc in _docs.Values.Where(d => d.Kind != ScriptKind.Robot))
            foreach (var page in doc.Pages)
            {
                BigWindow? last = null;
                bool any = false;
                foreach (var (line, raw) in page.Lines)
                {
                    string text = Constant(raw);
                    if (OpenWindow.IsMatch(text)) (last, any) = (Parse(doc, page, line, text), true);
                    else if (CloseWindow.IsMatch(text)) (last, any) = (null, true);
                }
                if (!any) continue;
                own.Add(Key(doc, page));
                if (last != null) queue.Enqueue((Key(doc, page), new(last)));
            }
        Spread();
        // 面板的内容页：谁挂的都算，几处挂法不一样就点名
        var panels = new Dictionary<(string File, string Label), Opened>();
        foreach (var doc in _docs.Values.Where(d => d.Kind != ScriptKind.Robot))
            foreach (var page in doc.Pages)
                foreach (var (line, raw) in page.Lines)
                {
                    string text = Constant(raw);
                    if (!AddPanel.IsMatch(text) || ParsePanel(doc, page, line, text) is not { } panel || PanelPage(panel.Target) is not { } to || own.Contains(to)) continue;
                    if (panels.TryGetValue(to, out var before))
                    {
                        if (before.Window is { } w && (w.Library, w.Index, w.Panel) != (panel.Window.Library, panel.Window.Index, panel.Window.Panel)) _mixed.Add(to);
                        continue;
                    }
                    if (_windows.ContainsKey(to)) _mixed.Add(to);
                    panels[to] = new(panel.Window);
                }
        if (panels.Count > 0)
        {
            // 从面板里点过去的页也是面板的样子。普通对话也点得到的不算，照普通对话排，不然平常点开也变了样
            var inside = Closure(panels.Keys, _ => true);
            var outside = Closure(_docs.Values.Where(d => d.Kind != ScriptKind.Robot).SelectMany(d => d.Pages.Select(p => Key(d, p))).Where(k => !inside.Contains(k)), to => !panels.ContainsKey(to));
            foreach (var (to, state) in panels)
            {
                _windows[to] = state;
                queue.Enqueue((to, state));
            }
            foreach (var both in inside.Where(k => outside.Contains(k) && !own.Contains(k)))
            {
                own.Add(both); // 下面不再往这里传
                if (PageAt(both) is { } page) _result.Windows.Add(new("面板和普通对话共用一页", both.File, both.Label, page.Line, "", "这一页按普通对话排，从面板点过来时没有面板的底图。要一样就另写一页给面板用"));
            }
            Spread();
        }

        HashSet<(string File, string Label)> Closure(IEnumerable<(string File, string Label)> from, Func<(string File, string Label), bool> follow)
        {
            var seen = from.ToHashSet();
            var next = new Queue<(string File, string Label)>(seen);
            while (next.TryDequeue(out var at))
                if (PageAt(at) is { } page)
                    foreach (var to in Reached(at.File, page))
                        if (to.Label != "@main" && follow(to) && seen.Add(to)) next.Enqueue(to);
            return seen;
        }
        void Spread()
        {
            while (queue.TryDequeue(out var next))
            {
                if (PageAt(next.From) is not { } page) continue;
                foreach (var to in Reached(next.From.File, page).Distinct())
                {
                    if (own.Contains(to) || to.Label == "@main") continue;
                    if (_windows.TryGetValue(to, out var before)) { if (before.Window is { } w && next.State.Window is { } now && (w.Library, w.Index) != (now.Library, now.Index)) _mixed.Add(to); continue; }
                    _windows[to] = next.State;
                    queue.Enqueue((to, next.State));
                }
            }
        }
        // 普通对话框的页也能点到这些页
        var files = _windows.Keys.Select(k => k.File).ToHashSet();
        foreach (var doc in _docs.Values.Where(d => d.Kind != ScriptKind.Robot && files.Contains(d.Name)))
            foreach (var page in doc.Pages.Where(p => !_windows.ContainsKey(Key(doc, p)) && !p.Lines.Any(l => OpenWindow.IsMatch(Constant(l.Text)))))
                foreach (var to in Reached(doc.Name, page))
                    if (_windows.ContainsKey(to)) _mixed.Add(to);

        IEnumerable<(string File, string Label)> Reached(string file, ScriptPage page)
        {
            foreach (var (_, raw) in page.Lines)
            {
                string text = Constant(raw);
                if (TextFile.Skip(text) || AddPanel.IsMatch(text)) continue;
                if (Regex.IsMatch(text, @"^#\s*CALL", RegexOptions.IgnoreCase)) { if (CallTarget(text) is { } call && _docs.ContainsKey(call.File)) yield return (_docs[call.File].Name, call.Label.ToLowerInvariant()); continue; }
                foreach (Match m in Regex.Matches(text, @"@[^\s/<>\[\]{}|:;,\\()]+"))
                    if (Sibling(file, m.Value) is { } to) yield return to;
            }
        }
    }

    // ---------- 一页 ----------

    /// <summary>
    /// 这一页要按坐标排的话，把每一段 #SAY 先排好：第一行的行号 → 排好的几行。
    /// 不用按坐标排的（只有文字和文字按钮，又不在大对话框里），返回 null，照原来的办法一行一行放。
    /// </summary>
    private Dictionary<int, List<string>>? Plan(ScriptDoc doc, ScriptPage page)
    {
        if (doc.Kind == ScriptKind.Robot) return null;
        var talks = new List<Talk1>();
        List<(int, string)>? current = null;
        _windows.TryGetValue(Key(doc, page), out var state);
        var window = state?.Window;
        bool say = true, condition = false, conditional = false, other = false;
        int block = 0;
        var halts = new HashSet<(int Block, bool Else)>();
        var opens = new List<(int Block, bool Else, bool Only)>();
        if (IsWritten(doc, page)) return null;
        // 开大对话框的命令写在话的后面也一样：整页跑完才显示
        BigWindow? first = page.Lines.Select(l => (l.Line, Text: Constant(l.Text))).Where(l => OpenWindow.IsMatch(l.Text)).Select(l => Parse(doc, page, l.Line, l.Text)).FirstOrDefault();
        window ??= page.Lines.Any(l => CloseWindow.IsMatch(Constant(l.Text))) ? null : first;
        foreach (var (line, raw) in page.Lines)
        {
            string text = Constant(raw);
            if (text.Length == 0) continue;
            if (text[0] == ';' || text.StartsWith("//") || text.Length > LongestLine) { current = null; continue; }
            if (text is "{" or "}") continue;
            if (text[0] == '#')
            {
                current = null;
                string word = Regex.Match(text.ToUpperInvariant(), @"^#\s*([A-Z]+)").Groups[1].Value;
                if (word.Length == 0) continue;
                say = word is "SAY" or "ELSESAY";
                if (word is "IF" or "OR") (condition, conditional, other, block) = (true, false, false, block + 1);
                else condition = false;
                if (word is "SAY" or "ACT" || word.StartsWith("ELSE")) other = word.StartsWith("ELSE");
                continue;
            }
            if (condition) conditional = true;
            else if (!say && Halt.IsMatch(text)) halts.Add((block, other));
            if (OpenWindow.IsMatch(text) && !say) { window = Parse(doc, page, line, text); opens.Add((block, other, conditional || other)); continue; }
            if (CloseWindow.IsMatch(text) && !say) { window = null; continue; }
            if (!say) continue;
            if (current == null) talks.Add(new(current = [], block, other, conditional || other, window));
            current.Add((line, text));
        }
        // 自己这一页才开的大窗口：说这句话的时候还没开、也不会开的，GOM 用普通对话框
        if (state?.Window == null && opens.Count > 0)
            for (int i = 0; i < talks.Count; i++)
            {
                var t = talks[i];
                if (opens.Any(o => o.Block < t.Block || o.Block == t.Block && (!o.Only || o.Else == t.Else))) continue;
                if (opens.Any(o => o.Block == t.Block) ? opens.All(o => o.Block == t.Block) || halts.Contains((t.Block, t.Else)) : halts.Contains((t.Block, t.Else))) talks[i] = t with { Window = null };
            }
        if (talks.Count == 0 || talks.All(t => t.Window == null) && !talks.Any(t => t.Lines.Any(l => DialogLayout.Needed.IsMatch(l.Text)))) return null;

        var plan = new Dictionary<int, List<string>>();
        foreach (var group in talks.GroupBy(t => (t.Window?.Library, t.Window?.Index)))
        {
            var layout = new DialogLayout(_result.Pictures, _result.Database, _metrics, group.First().Window, t => Resolve(doc, page, t), t => _rewriter.Tokens(t),
                (to, line) => { if (!_measuring) CheckPage(doc, line, PageLink(to), to); return PageLink(to).TrimStart('~'); }, doc.Name, page.Label, _full.GetValueOrDefault(Key(doc, page)));
            layout.Open();
            layout.Start();
            var parts = new List<(Talk1 Talk, List<string> Lines)>();
            bool blank = false, blanked = false;
            foreach (var same in group.GroupBy(t => t.Block))
            {
                // 同一个 #IF 的 #SAY 和 #ELSESAY 只会出现一边，从同一个地方开始；后面的段接着靠下的那边排。
                // 说完就停的那边，后面的段不会和它一起出现，不用给它让位置
                blanked |= blank;
                var start = layout.Here;
                DialogLayout.Mark? end = null;
                foreach (var side in same.GroupBy(t => t.Else))
                {
                    layout.Here = start;
                    foreach (var talk in side) parts.Add((talk, layout.Say(talk.Lines)));
                    if (halts.Contains((same.Key, side.Key))) continue;
                    var here = layout.Here;
                    blank |= side.First().Only && here.Y > start.Y && same.All(t => t.Else == side.Key) && !halts.Contains((same.Key, !side.Key));
                    end = end?.Lower(here) ?? here;
                }
                layout.Here = end ?? start;
            }
            if (group.First().Window is { } shared)
            {
                var (right, bottom) = _reach.GetValueOrDefault((shared.Library, shared.Index));
                var most = _reach[(shared.Library, shared.Index)] = (Math.Max(right, layout.Reach.Right), Math.Max(bottom, layout.Reach.Bottom));
                layout.Reach = most;
            }
            if (_measuring && layout.Full.Count > 0)
            {
                if (!_full.TryGetValue(Key(doc, page), out var full)) _full[Key(doc, page)] = full = new(StringComparer.OrdinalIgnoreCase);
                full.UnionWith(layout.Full);
            }
            if (_measuring) continue;
            var frame = layout.Frame();
            // 每一段都可能单独出现，都带上底；前面有一段一定会出现的带过了，就不用再带。两段一起出现时底叠两层，看着一样
            bool placed = false;
            var sides = new HashSet<(int, bool)>();
            foreach (var (talk, lines) in parts)
            {
                if (!placed && sides.Add((talk.Block, talk.Else))) lines.InsertRange(0, frame);
                placed |= !talk.Only;
                plan[talk.Lines[0].Line] = lines;
            }
            if (blanked) _result.Windows.Add(new("几段话按条件出现", doc.Name, page.Label, page.Line, "", "后面的话排在它们下面。条件不成立、那几行没出现时，中间会空着，GOM 里是往上顶的"));
            foreach (var r in layout.Reports.DistinctBy(r => (r.Line, r.Before, r.Note))) Report("对话标签", r.Name, r.Outcome, doc.Name, r.Line, r.Before, r.After, r.Note, r.Confirm);
            // 左上角的名字一个文件说一次就够，几页都是同一回事
            if (!_again) _result.Windows.AddRange(layout.Gaps.Where(g => g.What != DialogLayout.NameGap || !_result.Windows.Any(w => w.What == g.What && w.File == g.File)));
            foreach (var talk in group)
                foreach (var (line, text) in talk.Lines)
                {
                    foreach (Match token in Regex.Matches(_rewriter.Tokens(text), @"<\$[^<>]+>")) Token(doc, line, token.Value, text);
                    if (!_again && Regex.Replace(text, @"<(?!\$)(?:<\$[^<>]*>|[^<>])*>|\\", "").Trim().Length > 0)
                        _result.Findings.Add(new("对话", "窗口排版", Outcome.Auto, doc.Name, line, text, "", "这一页按坐标排，每段字都换成带位置的标签", false));
                }
        }
        if (_measuring) return null;
        if (!_again) _result.LaidPages.Add((doc.Name, page.Label, talks.Any(t => t.Window != null)));
        if (_mixed.Contains(Key(doc, page))) _result.Windows.Add(new("底图不止一种", doc.Name, page.Label, page.Line, "", "从几个不同底图的大对话框、面板，或者从普通对话框，都能到这一页。GOM 里是谁点过来用谁的底，改好的固定用第一种"));
        return plan;
    }

    /// <summary>这一页的话里已经有引擎的排版标签，不再排，照抄。</summary>
    private bool IsWritten(ScriptDoc doc, ScriptPage page) => doc.Converted || page.Lines.Any(l => Written.IsMatch(l.Text) && !TextFile.Skip(l.Text.Trim()));

    /// <summary>已经是引擎写法的一行：原样留着，只查页和变量有没有。</summary>
    private void Keep(ScriptDoc doc, int number, string text)
    {
        foreach (Match link in Regex.Matches(text, @"\|link=(~?@[^|<>]+)")) CheckPage(doc, number, link.Groups[1].Value, text);
        foreach (Match token in Regex.Matches(text, @"<\$[^<>]+>")) Token(doc, number, token.Value, text);
        if (!_again) _result.Findings.Add(new("对话", "引擎的排版标签", Outcome.Ok, doc.Name, number, text, "", "已经是引擎的写法，没有动", false));
    }

    /// <summary>开关大对话框的命令：窗口的大小和底图已经写进对话里，命令本身留成注释。</summary>
    private bool WindowCommand(ScriptDoc doc, ScriptPage page, string line, int number, List<string> output)
    {
        if (!_again && Regex.IsMatch(line, @"^(MOV|INC)\s", RegexOptions.IgnoreCase) && DialogLayout.Needed.IsMatch(line))
            _result.Windows.Add(new("标签拼在变量里", doc.Name, page.Label, number, line, "引擎不会把变量里的字当标签，会原样显示出来。要把这些标签直接写进 #SAY"));
        if (PanelCommand(doc, page, line, number, output)) return true;
        bool open = OpenWindow.IsMatch(line);
        if (!open && !CloseWindow.IsMatch(line)) return false;
        string name = Regex.Match(line, @"^\w+").Value.ToUpperInvariant();
        var p = TextFile.Columns(TextFile.StripComment(line));
        var notes = new List<string>();
        int Shift(int i) => i < p.Length && int.TryParse(p[i], out int n) ? n : 0;
        if (open && Shift(4) == 4 && (Shift(5) != 0 || Shift(6) != 0)) notes.Add($"窗口放在屏幕正中，不能再往旁边挪（原来挪 {Shift(5)},{Shift(6)}）");
        if (open && p.Length > 10 && p[10] == "1") notes.Add("不能和普通对话框同时开着");
        if (open && p.Length > 2 && p[2].Contains("|1|")) notes.Add("九宫格四条边留多宽说明书没写，按图的三分之一算，进游戏看一眼四个角");
        output.Add($"; {line}（{(open ? "大小和底图已经写在这一页的 <Panel|…> 和 <Img|bg=1|…> 里" : "引擎每一页自己带大小，不用关")}）");
        Report("命令", name, Outcome.Auto, doc.Name, number, line, open ? "<Panel|…> <Img|bg=1|…>" : "（不用写）", notes.Count > 0 ? "换成引擎的底图标签。" + string.Join("；", notes) : "换成引擎的底图标签", false);
        return true;
    }
}
