// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;
using System.Drawing;
using System.Globalization;
using S = ServerPackets;

namespace UiEditor;

public enum Level { Error, Warning, Info }

public sealed record Problem(Level Level, int Line, string Text)
{
    /// <summary>服务端会因为这一行开不起来。</summary>
    public bool Fatal { get; init; }
    /// <summary>玩家能不花钱拿东西。</summary>
    public bool Leak { get; init; }
    public override string ToString() => (Line >= 0 ? $"第 {Line + 1} 行：" : "") + Text;
}

public sealed class UiControl
{
    public required UiWindow Window { get; init; }
    public required EngineAction Action { get; init; }
    public int Line => Action.Line;
    public string Command => Action.Command;
    public string[] Tokens => Action.Tokens;
    public bool Conditional => Action.Conditional;

    /// <summary>引擎发给客户端的位置和内容。引擎没收的，用行里的数字凑合显示。</summary>
    public Rectangle Bounds { get; set; }
    public string Shown { get; set; } = "";
    public string? Refused { get; set; }

    /// <summary>位置四段都是写死的数字才能用鼠标拖。写成变量的由脚本算，工具不改。</summary>
    public bool Movable => Tokens.Length > 6 && Tokens.Skip(3).Take(4).All(t => int.TryParse(t, out _)) && Editable;
    public bool Editable { get; set; } = true;
    public string Param(int index) => index < Tokens.Length ? ScriptDocument.Unquote(Tokens[index]) : "";
    public string Id => Param(2);
}

public sealed class UiWindow
{
    public required EnginePage Page { get; init; }
    public required EngineAction Action { get; init; }
    public int Line => Action.Line;
    public string[] Tokens => Action.Tokens;
    public bool Hud => Action.Command == "UIHUD";
    public string Id => ScriptDocument.Unquote(Tokens[1]);
    public string? Refused { get; set; }
    public EngineAction? Options { get; set; }
    public EngineAction? Persist { get; set; }
    public EngineAction? Show { get; set; }
    public List<UiControl> Controls { get; } = [];

    public int Width { get; set; }
    public int Height { get; set; }
    public ScriptUiAnchor Anchor { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public string Title { get; set; } = "";
    public bool Editable { get; set; } = true;
    public bool Movable => Editable && Tokens.Length > 6 && int.TryParse(Tokens[5], out _) && int.TryParse(Tokens[6], out _);

    /// <summary>标题栏占的高度。常驻窗口没有标题栏，引擎允许控件从 0 开始放。</summary>
    public int Top => Hud ? 0 : 30;
    public string Name => $"{(Hud ? "常驻" : "窗口")} {Id}　{(Title.Length > 0 ? Title : Page.Key.Trim('[', ']'))}";
}

public sealed class Analysis
{
    public List<UiWindow> Windows { get; } = [];
    public List<Problem> Problems { get; } = [];
    public List<string> Pages { get; } = [];
    public bool DefaultNpc { get; init; }
    public bool HasErrors => Problems.Any(p => p.Level == Level.Error);
}

/// <summary>把整份脚本交给引擎读一遍、跑一遍，收集引擎发出的窗口和不肯收的行。</summary>
public static class Analyzer
{
    private static readonly EngineHost Engine = EngineHost.Instance;

    public static Analysis Run(IReadOnlyList<string> source, bool defaultNpc, IReadOnlySet<string>? otherPages = null)
    {
        lock (Engine) return new Pass(source, defaultNpc, otherPages ?? new HashSet<string>()).Run();
    }

    /// <summary>没有人指定时猜一下：用了常驻窗口、跨图保留，或者页名是 @_ 开头，只能放在 00Default。</summary>
    public static bool GuessDefault(IReadOnlyList<string> lines, string? path) =>
        Path.GetFileNameWithoutExtension(path ?? "").Equals("00Default", StringComparison.OrdinalIgnoreCase) ||
        lines.Any(l => ScriptDocument.Tokens(l).FirstOrDefault()?.ToUpperInvariant() is "UIHUD" or "UIPERSIST");

    /// <summary>整份脚本读一遍。没指定放在哪里就自己猜，猜的时候说清楚是怎么猜的。</summary>
    public static Analysis Read(ScriptDocument document, bool? defaultNpc = null, IReadOnlySet<string>? otherPages = null)
    {
        bool named = Path.GetFileNameWithoutExtension(document.Path ?? "").Equals("00Default", StringComparison.OrdinalIgnoreCase);
        var analysis = Run(document.Lines, defaultNpc ?? GuessDefault(document.Lines, document.Path), otherPages);
        if (analysis.DefaultNpc && !named && document.Path != null && analysis.Windows.FirstOrDefault(w => w.Hud) is { } hud)
            analysis.Problems.Add(new Problem(Level.Info, hud.Line, "常驻窗口要放进 00Default 才有用（可以在 00Default 里写 #INSERT 引这个文件）。放在普通 NPC 脚本里引擎不收"));

        foreach (var window in analysis.Windows.Where(w => w.Hud && int.TryParse(w.Id, out int id) && id <= 100))
            analysis.Problems.Add(new Problem(Level.Info, window.Line, $"常驻窗口用了 {window.Id} 号。NPC 窗口大多从 1 号起，两边撞了号，点开 NPC 这个常驻窗口就没了。换成 60001 以后的号更稳"));

        // 按钮点进去的页也逐行看一遍。引擎碰到不认识的动作是悄悄跳过，不看就不知道
        var pages = document.Lines.Where(PageActions.IsHeader).Concat(otherPages ?? new HashSet<string>()).ToList();
        IReadOnlyList<string>? PageOf(string page) => PageActions.Body(document.Lines, page);
        var buttons = analysis.Windows.SelectMany(w => w.Controls).Where(c => c.Command is "UIBUTTON" or "UIICON").Select(c => c.Param(8)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // 文字链接 <买/@买> 点进去的页，只看会不会白送，别的不管，那不是这个工具写的
        var links = document.Lines.Where(l => !l.StartsWith(';')).SelectMany(l => Regex.Matches(l, @"<[^<>]*?/(@[^<>/]+)>").Select(m => m.Groups[1].Value)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string target in buttons.Concat(links.Except(buttons, StringComparer.OrdinalIgnoreCase)))
            if (PageActions.Find(document.Lines, target) is { } body)
                foreach (var problem in buttons.Contains(target)
                    ? PageActions.Check(PageOf(target)!, pages, PageOf)
                    : PageGuard.Check(PageOf(target)!, PageOf).Where(p => p.Leak))
                    if (problem.Level != Level.Info && analysis.Problems.All(p => p.Line != body.Start + problem.Line))
                        analysis.Problems.Add(problem with { Level = problem.Fatal ? problem.Level : Level.Warning, Line = body.Start + problem.Line, Text = $"{target} 里，{problem.Text}" });
        return analysis;
    }

    private sealed class Pass(IReadOnlyList<string> source, bool defaultNpc, IReadOnlySet<string> otherPages)
    {
        private readonly Analysis _result = new() { DefaultNpc = defaultNpc };
        private readonly List<(EnginePage Page, EngineAction Action)> _updates = [];

        private void Add(Level level, int line, string text) => _result.Problems.Add(new Problem(level, line, text));

        public Analysis Run()
        {
            var lines = source.ToList();
            var commands = new Dictionary<int, string>();
            var headers = new List<int>();
            bool inPage = false;
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].StartsWith(';')) continue;
                if (lines[i].StartsWith('[') && lines[i].TrimEnd().EndsWith(']')) inPage = lines[i].StartsWith("[@");
                if (lines[i].StartsWith("[@") && lines[i] != lines[i].TrimEnd() && lines[i].TrimEnd().EndsWith(']'))
                    Add(Level.Warning, i, $"{lines[i].TrimEnd()} 后面多了空格，引擎找不到这一页的结尾，会和上一页连在一起。把空格删掉");
                if (inPage && lines[i].StartsWith('#') && Engine.BadSection(lines[i]))
                {
                    _result.Problems.Add(PageActions.BadSection(lines[i], i));
                    lines[i] = "";
                    continue;
                }
                if (lines[i].StartsWith("#INSERT", StringComparison.OrdinalIgnoreCase) || lines[i].StartsWith("#INCLUDE", StringComparison.OrdinalIgnoreCase))
                {
                    Add(Level.Info, i, "这里引用了别的文件，工具只看当前文件，引用进来的内容没有核对");
                    lines[i] = "";
                    continue;
                }
                if (ScriptDocument.IsHeader(lines[i])) headers.Add(i);
                if (lines[i].IndexOf("UI", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    lines[i].Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToUpperInvariant() is { } first && Engine.UiCommands.ContainsKey(first))
                    commands.Add(i, first);
            }

            var wanted = headers.Where((start, n) => commands.Keys.Any(line => line > start && line < (n + 1 < headers.Count ? headers[n + 1] : lines.Count))).ToHashSet();
            foreach (var group in headers.GroupBy(i => lines[i], StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1 && g.Any(wanted.Contains)))
                Add(Level.Error, group.ElementAt(1), $"{group.Key} 写了两遍，引擎只看前面第 {group.First() + 1} 行那个");

            var own = headers.Select(i => lines[i]).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = MissingPages(commands, lines, own);

            List<EnginePage> pages;
            try { pages = Engine.Read(lines, defaultNpc, wanted.Contains, missing.Concat(["[@工具]"])); }
            catch (Exception error)
            {
                Add(Level.Error, -1, "引擎读不了这份脚本：" + error.Message);
                return Finish();
            }
            _result.Pages.AddRange(pages.Select(p => p.Key.Trim('[', ']')));

            var read = pages.SelectMany(p => p.Actions).Select(a => a.Line).ToHashSet();
            foreach (var (line, command) in commands.Where(c => !read.Contains(c.Key))) ExplainUnread(line, command);

            foreach (var page in pages.Where(p => p.Actions.Count > 0)) RunPage(page);
            RunUpdates();
            return Finish();
        }

        private Analysis Finish()
        {
            var sorted = _result.Problems.Distinct().OrderBy(p => p.Level).ThenBy(p => p.Line).ToList();
            _result.Problems.Clear();
            _result.Problems.AddRange(sorted);
            return _result;
        }

        /// <summary>按钮指向的页不在这个文件里：登记个名字让引擎接着读，同时告诉用户。</summary>
        private HashSet<string> MissingPages(Dictionary<int, string> commands, List<string> lines, HashSet<string> own)
        {
            var missing = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (line, command) in commands.Where(c => c.Value is "UIBUTTON" or "UIICON"))
            {
                var tokens = ScriptDocument.Tokens(lines[line]);
                if (tokens.Length != 9 || !tokens[8].StartsWith('@')) continue;
                string key = "[" + tokens[8].Trim() + "]";
                if (own.Contains(key)) continue;
                if (!missing.TryGetValue(key, out var users)) missing.Add(key, users = []);
                users.Add(line);
            }
            foreach (var (key, users) in missing.Where(m => !otherPages.Contains(m.Key)))
                Add(Level.Warning, users[0], $"点了执行 {key.Trim('[', ']')}，这个文件里没有这一页{(users.Count > 1 ? $"（共 {users.Count} 处）" : "")}。没有的话按钮不会出现；要是写在别的文件里，把两个文件都引用进 00Default 就行");
            return missing.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        private void ExplainUnread(int line, string command)
        {
            int count = ScriptDocument.Tokens(source[line]).Length;
            var (min, max) = Engine.UiCommands[command];
            if (count < min || count > max)
                Add(Level.Error, line, $"{command} 要写 {min} 段，这一行是 {count} 段。文字里有空格要用英文双引号包起来");
            else
                Add(Level.Warning, line, $"{command} 没有写在 #ACT 下面，引擎不会执行");
        }

        // ---------------- 一页一页跑 ----------------

        private void RunPage(EnginePage page)
        {
            Begin();
            var open = new Dictionary<string, UiWindow>();
            var accepted = new Dictionary<UiWindow, Dictionary<string, UiControl>>();
            var alternatives = new List<UiControl>();
            var variables = new List<EngineAction>();

            foreach (var action in page.Actions)
            {
                if (action.IsVariable)
                {
                    if (action.Else) continue;
                    Play(() => Engine.Run(action));
                    variables.Add(action);
                    continue;
                }

                string command = action.Command;
                string id = action.Tokens.Length > 1 ? ScriptDocument.Unquote(action.Tokens[1]) : "";
                if (UiSchema.IsWindow(command))
                {
                    var window = new UiWindow { Page = page, Action = action };
                    Literal(window);
                    window.Editable = SameTokens(action);
                    window.Refused = Try(action, () => ExplainWindow(window));
                    _result.Windows.Add(window);
                    open[id] = window;
                    accepted[window] = [];
                    continue;
                }

                open.TryGetValue(id, out var target);
                if (UiSchema.IsControl(command))
                {
                    if (target == null)
                    {
                        Add(Level.Warning, action.Line, $"往窗口 {id} 里加控件，可是这一页没有先建窗口 {id}。如果窗口建在别的页，这一行工具改不了，也没有核对");
                        continue;
                    }
                    var control = new UiControl { Window = target, Action = action, Editable = SameTokens(action) };
                    Literal(control);
                    target.Controls.Add(control);
                    if (target.Refused != null) continue;
                    if (accepted[target].TryGetValue(control.Id, out var twin) && (twin.Conditional || control.Conditional))
                    {
                        alternatives.Add(control);
                        continue;
                    }
                    control.Refused = target.Show != null
                        ? Refuse(action.Line, "这个控件写在 UISHOW 后面，不会显示")
                        : Try(action, () => ExplainControl(control, accepted[target]));
                    if (control.Refused == null) accepted[target].Add(control.Id, control);
                    continue;
                }

                switch (command)
                {
                    case "UIOPTIONS" or "UIPERSIST" when target != null:
                        if (command == "UIOPTIONS") target.Options = action; else target.Persist = action;
                        if (target.Refused == null) Try(action, () => ExplainStyle(target, action));
                        break;
                    case "UISHOW" when target?.Show != null:
                        if (!action.Conditional && !target.Show.Conditional) Add(Level.Warning, action.Line, $"窗口 {id} 前面第 {target.Show.Line + 1} 行已经 UISHOW 过，这一行不起作用");
                        break;
                    case "UISHOW" when target != null:
                        target.Show = action;
                        if (target.Refused == null) Try(action, () => "引擎没有打开这个窗口");
                        Receive(target, accepted[target]);
                        break;
                    case "UICLOSE":
                        Play(() => Engine.Run(action));
                        break;
                    default:
                        if (UiSchema.IsUpdate(command)) _updates.Add((page, action));
                        else Add(Level.Warning, action.Line, $"{command} 找不到窗口 {id}，这一页没有先建它");
                        break;
                }
            }

            foreach (var window in open.Values.Where(w => w.Show == null && w.Refused == null))
            {
                Add(Level.Warning, window.Line, $"窗口 {window.Id} 后面没有 UISHOW，玩家看不到");
                Play(() => Engine.Run("UISHOW", window.Tokens[1]));
                Receive(window, accepted[window]);
            }

            // 同一个控件号写在不同条件里，游戏里只会出现一个。单独开一个窗口试它。
            foreach (var control in alternatives)
            {
                Restart(variables, control.Window);
                control.Refused = Try(control.Action, () => ExplainControl(control, []));
                Engine.Run("UISHOW", control.Window.Tokens[1]);
                Receive(control.Window, new() { [control.Id] = control });
            }
        }

        private void Restart(IEnumerable<EngineAction> variables, UiWindow window)
        {
            Begin();
            foreach (var variable in variables) Play(() => Engine.Run(variable));
            Play(() => Engine.Run(window.Action));
        }

        // 引擎不收的时候要另开窗口打听原因，会冲掉正在跑的这一页。所以收下的每一条都记着，打听完再放一遍。
        private readonly List<Func<string>> _played = [];

        private void Begin()
        {
            _played.Clear();
            Engine.Begin(defaultNpc);
        }

        private string Play(Func<string> run)
        {
            string answer = run();
            if (answer.Length == 0) _played.Add(run);
            return answer;
        }

        private string Ask(Func<string> explain)
        {
            string why = explain();
            Engine.Begin(defaultNpc);
            foreach (var run in _played) run();
            Engine.TakePackets();
            return why;
        }

        private string? Try(EngineAction action, Func<string> explain)
        {
            string answer = Play(() => Engine.Run(action));
            if (answer.Length == 0) return null;
            if (answer.Contains("窗口数已满"))
                return Refuse(action.Line, $"一个玩家最多同时开 {ScriptUiHud.MaxWindowsPerKind} 个普通窗口、{ScriptUiHud.MaxWindowsPerKind} 个常驻窗口，这一页开的超了");
            // 物品名没有数据库就查不了，换成占位物品再试其他几段
            if (action.Command == "UIITEM" && !Engine.HasItems && Play(() => Engine.Run([.. action.Tokens[..7], Engine.PlaceholderItem])).Length == 0) return null;
            return Refuse(action.Line, Ask(explain));
        }

        private string Refuse(int line, string text)
        {
            Add(Level.Error, line, text);
            return text;
        }

        private bool SameTokens(EngineAction action) =>
            ScriptDocument.Tokens(source[action.Line]).AsSpan().SequenceEqual(action.Tokens);

        /// <summary>取引擎发给客户端的窗口，记下每个控件真正的位置和文字。</summary>
        private void Receive(UiWindow window, Dictionary<string, UiControl> controls)
        {
            foreach (var frame in Engine.TakePackets().OfType<S.ScriptUiFrame>().Where(f => f.Open))
            {
                (window.Width, window.Height, window.Anchor, window.X, window.Y, window.Title) =
                    (frame.Width, frame.Height, frame.Anchor, frame.X, frame.Y, frame.Title);
                foreach (var widget in frame.Widgets)
                {
                    if (!controls.TryGetValue(widget.Id.ToString(), out var control)) continue;
                    var bounds = new Rectangle(widget.X, widget.Y, widget.Width, widget.Height);
                    if (control.Movable && bounds != control.Bounds)
                        Add(Level.Error, control.Line, "工具读到的位置和引擎读到的不一样，先不要用工具改这一行，把脚本发给 Claude 看");
                    control.Bounds = bounds;
                    control.Shown = widget.Text;
                    if (widget.Text.Contains("<$"))
                        Add(Level.Info, control.Line, $"「{widget.Text}」里有变量在这一页没有先赋值。要是别处也没赋过值，玩家看到的就是这串字");
                }
                foreach (var item in controls.Values.Where(c => c.Command == "UIITEM" && c.Refused == null)) CheckItem(item);
            }
        }

        private void CheckItem(UiControl control)
        {
            string name = control.Param(7);
            if (Engine.HasItems) return; // 有物品库时引擎自己已经查过
            control.Shown = "|" + name;
        }

        /// <summary>不在同一页的换文字、换图、改进度：把每个同号的窗口打开试一遍，有一个能收就算对。</summary>
        private void RunUpdates()
        {
            foreach (var (page, action) in _updates)
            {
                string id = ScriptDocument.Unquote(action.Tokens[1]);
                var candidates = _result.Windows.Where(w => w.Id == id && w.Refused == null).ToList();
                if (candidates.Count == 0)
                {
                    Add(Level.Info, action.Line, $"{action.Command} 要改窗口 {id}，这个文件里没有这个窗口，没有核对");
                    continue;
                }
                bool ok = candidates.Any(window =>
                {
                    Restart(page.Actions.Where(a => a.IsVariable && !a.Else && a.Line < action.Line), window);
                    var used = new HashSet<string>();
                    foreach (var control in window.Controls.Where(c => c.Refused == null && used.Add(c.Id))) Engine.Run(control.Action);
                    Engine.Run("UISHOW", window.Tokens[1]);
                    return Engine.Run(action).Length == 0;
                });
                if (ok) continue;
                string control = ScriptDocument.Unquote(action.Tokens[2]);
                var target = candidates.SelectMany(w => w.Controls).FirstOrDefault(c => c.Id == control);
                Add(Level.Error, action.Line, target == null
                    ? $"{action.Command} 要改窗口 {id} 的 {control} 号控件，窗口里没有这个号"
                    : $"{action.Command} 改不了 {control} 号{UiSchema.Names[target.Command]}，检查命令和这种控件对不对得上、内容有没有超长");
            }
        }

        // ---------------- 找原因 ----------------

        private string ExplainWindow(UiWindow window)
        {
            if (window.Hud && !defaultNpc) return "常驻窗口只能写在 00Default 里，普通 NPC 的脚本不能用";
            return FindCulprit(window.Action, null) ?? "引擎不收这个窗口";
        }

        private string ExplainStyle(UiWindow window, EngineAction action)
        {
            if (window.Hud) return "常驻窗口不用写这一行，引擎不收";
            if (action.Command == "UIPERSIST" && !defaultNpc) return "「换地图不关」只能在 00Default 里用";
            return FindCulprit(action, window) ?? "引擎不收这一行";
        }

        private string ExplainControl(UiControl control, Dictionary<string, UiControl> before)
        {
            if (before.TryGetValue(control.Id, out var twin))
                return $"控件号 {control.Id} 重复了，前面第 {twin.Line + 1} 行已经用过，后面这个不会显示";
            if (before.Count >= S.ScriptUiFrame.MaxWidgets)
                return $"一个窗口最多放 {S.ScriptUiFrame.MaxWidgets} 个控件，这个放不下了";
            if (FindCulprit(control.Action, control.Window) is { } culprit) return culprit;
            if (control.Command is "UIINPUT" or "UICHECK")
                return $"输入框和勾选框加起来最多 {ScriptUiForm.MaxFields} 个，这个放不下了";
            return "引擎不收这个控件";
        }

        /// <summary>
        /// 先把每一段都换成保底值，再一段一段换回原来的。换回哪一段引擎就不收了，毛病就在那一段。
        /// 能收的范围也是问引擎问出来的。
        /// </summary>
        private string? FindCulprit(EngineAction action, UiWindow? window)
        {
            var schema = UiSchema.Commands[action.Command];
            var trial = LimitFinder.Safe(action.Tokens, window);
            if (!Accepts(trial)) return null;
            var reasons = new List<string>();
            for (int i = 0; i < schema.Length; i++)
            {
                string safe = trial[i + 1];
                trial[i + 1] = action.Tokens[i + 1];
                if (Accepts(trial)) continue;
                trial[i + 1] = safe;
                reasons.Add(Reason(schema[i], action.Tokens[i + 1], i + 1, trial));
            }
            return reasons.Count == 0 ? null : string.Join("；", reasons);

            bool Accepts(string[] tokens) => LimitFinder.Accepts(tokens, window, defaultNpc);

            string Reason(UiParam param, string raw, int index, string[] tokens)
            {
                string value = ScriptDocument.Unquote(raw);
                if (raw.Contains("<$") || raw.Contains('%'))
                    return $"「{param.Label}」写的是变量 {raw}，工具里算不出它的值，进游戏才知道行不行";
                switch (param.Kind)
                {
                    case ParamKind.Image: return $"图片「{value}」写法不对，要写成 图库/编号，比如 Title/5000";
                    case ParamKind.Page: return $"「{raw}」不能当页名。要用 @ 开头，后面只能是字母、数字、汉字和下划线，不能太长";
                    case ParamKind.Item: return Engine.HasItems ? $"物品库里没有「{value}」" : $"物品名「{value}」引擎不收";
                    case ParamKind.Anchor: return $"「靠哪边」不认识 {value}，能用 " + string.Join(" ", UiSchema.Anchors.Select(a => a.Code));
                    case ParamKind.Text or ParamKind.List:
                        return $"「{param.Label}」太长了，现在 {value.Length} 个字" + (LimitFinder.MaxText(tokens, index, window, defaultNpc) is { } max ? $"，最多 {max} 个" : "") +
                            (param.Kind == ParamKind.List ? "；列表条数也不能太多" : "");
                }
                if (LimitFinder.Range(tokens, index, window, defaultNpc) is not { } range) return $"「{param.Label}」写的 {raw} 引擎不收";
                string where = param.Kind is ParamKind.Width or ParamKind.X && window != null ? "，再大就出窗口右边了"
                    : param.Kind is ParamKind.Height or ParamKind.Y && window != null ? "，再大就出窗口下边了" : "";
                return $"「{param.Label}」是 {raw}，这里只能填 {range.Min} 到 {range.Max}" +
                    (int.TryParse(raw, out int number) && number > range.Max ? where : param.Kind == ParamKind.Y && window is { Hud: false } ? "，上面是标题栏" : "");
            }
        }

        // ---------------- 引擎没收时凑合显示 ----------------

        private static void Literal(UiWindow window)
        {
            window.Width = Number(window.Tokens, 2, 400);
            window.Height = Number(window.Tokens, 3, 300);
            window.Anchor = Enum.TryParse<ScriptUiAnchor>(window.Tokens[4], true, out var anchor) && Enum.IsDefined(anchor) ? anchor : ScriptUiAnchor.Center;
            window.X = Number(window.Tokens, 5, 0);
            window.Y = Number(window.Tokens, 6, 0);
            window.Title = window.Tokens.Length > 7 ? ScriptDocument.Unquote(window.Tokens[7]) : "";
        }

        private static void Literal(UiControl control)
        {
            control.Bounds = new Rectangle(Number(control.Tokens, 3, 10), Number(control.Tokens, 4, 40), Number(control.Tokens, 5, 40), Number(control.Tokens, 6, 20));
            control.Shown = control.Command switch
            {
                "UIPROGRESS" => control.Param(7) + "/" + control.Param(8),
                "UIINPUT" or "UICHECK" => control.Param(7) + "|" + control.Param(8),
                "UIITEM" => "|" + control.Param(7),
                _ => control.Param(7)
            };
        }

        private static int Number(string[] tokens, int index, int fallback) =>
            index < tokens.Length && int.TryParse(tokens[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? Math.Clamp(value, -8192, 8192) : fallback;
    }
}

/// <summary>向引擎打听某一段能填多大。每次都在一个新开的窗口里试。</summary>
public static class LimitFinder
{
    private static readonly EngineHost Engine = EngineHost.Instance;

    /// <summary>每一段都换成保底值。窗口号保持不变，常驻窗口的控件可以贴顶。</summary>
    public static string[] Safe(string[] tokens, UiWindow? window)
    {
        var schema = UiSchema.Commands[tokens[0]];
        var safe = new string[tokens.Length];
        safe[0] = tokens[0];
        for (int i = 0; i < schema.Length; i++)
            safe[i + 1] = schema[i].Kind switch
            {
                ParamKind.WindowId => window?.Tokens[1] ?? schema[i].Safe,
                ParamKind.Y => window?.Top.ToString() ?? schema[i].Safe,
                ParamKind.Item => Engine.PlaceholderItem,
                _ => schema[i].Safe
            };
        return safe;
    }

    public static bool Accepts(string[] tokens, UiWindow? window, bool defaultNpc)
    {
        Engine.Begin(defaultNpc);
        if (window != null)
        {
            string[] frame = [window.Hud ? "UIHUD" : "UIWINDOW", window.Tokens[1], window.Width.ToString(), window.Height.ToString(), "CENTER", "0", "0", .. window.Hud ? Array.Empty<string>() : ["\"\""]];
            if (Engine.Run(frame).Length > 0) return false;
        }
        return Engine.Run(tokens).Length == 0;
    }

    /// <summary>别的段都不动，这一段（整数）能填的最小和最大。</summary>
    public static (int Min, int Max)? Range(string[] tokens, int index, UiWindow? window, bool defaultNpc)
    {
        lock (Engine)
        {
            var trial = tokens.ToArray();
            string start = trial[index];
            if (!int.TryParse(start, out int known) || !Ok(known))
            {
                start = Safe(tokens, window)[index];
                if (!int.TryParse(start, out known) || !Ok(known)) return null;
            }
            return (Edge(known, -100_000), Edge(known, 1_000_000_000));

            bool Ok(int value)
            {
                trial[index] = value.ToString(CultureInfo.InvariantCulture);
                return Accepts(trial, window, defaultNpc);
            }

            int Edge(int good, int bad)
            {
                if (Ok(bad)) return bad;
                while (Math.Abs((long)bad - good) > 1)
                {
                    int middle = (int)(((long)good + bad) / 2);
                    if (Ok(middle)) good = middle; else bad = middle;
                }
                return good;
            }
        }
    }

    public static int? MaxText(string[] tokens, int index, UiWindow? window, bool defaultNpc)
    {
        lock (Engine)
        {
            var trial = tokens.ToArray();
            int good = 0, bad = 4096;
            if (!Ok(1)) return null;
            while (bad - good > 1)
            {
                int middle = (good + bad) / 2;
                if (Ok(middle)) good = middle; else bad = middle;
            }
            return good;

            bool Ok(int length)
            {
                trial[index] = "\"" + new string('字', length) + "\"";
                return Accepts(trial, window, defaultNpc);
            }
        }
    }
}
