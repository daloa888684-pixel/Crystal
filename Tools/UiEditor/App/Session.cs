// SPDX-License-Identifier: GPL-3.0-only
namespace UiEditor.App;

/// <summary>正在编辑的脚本：文档、引擎读出来的结果、当前窗口和选中的控件。</summary>
internal sealed class Session(Options options, ImageStore images)
{
    private int _window;
    private string _lastKey = "";
    private long _lastTime;
    private HashSet<string> _otherPages = [];

    public Options Options { get; } = options;
    public ImageStore Images { get; } = images;
    public ScriptDocument Document { get; private set; } = ScriptDocument.FromText(Workspace.Template(Workspace.TemplateNames[0]));
    public Analysis Analysis { get; private set; } = new();
    public bool? DefaultNpc { get; set; }
    public HashSet<int> Selection { get; } = [];

    /// <summary>左边列表里取消打勾的控件，只影响工具里的显示。</summary>
    public HashSet<string> Hidden { get; } = [];

    public event Action? Changed;
    public event Action<string>? Said;

    public UiWindow? Window => _window < Analysis.Windows.Count ? Analysis.Windows[_window] : null;
    public int WindowIndex => _window;
    public List<UiControl> Selected => Window?.Controls.Where(c => Selection.Contains(c.Line)).ToList() ?? [];
    public static string Key(UiControl control) => $"{control.Window.Line}/{control.Id}/{control.Conditional}";
    public bool IsVisible(UiControl control) => !Hidden.Contains(Key(control));

    public void Say(string text) => Said?.Invoke(text);

    public void Load(ScriptDocument document)
    {
        Document = document;
        DefaultNpc = null;
        _window = 0;
        _lastKey = "";
        Selection.Clear();
        Hidden.Clear();
        _otherPages = Workspace.OtherPages(document.Path);
        Refresh();
    }

    public void Refresh()
    {
        Analysis = Analyzer.Read(Document, DefaultNpc, _otherPages);
        _window = Math.Clamp(_window, 0, Math.Max(0, Analysis.Windows.Count - 1));
        Selection.RemoveWhere(line => Window?.Controls.All(c => c.Line != line) ?? true);
        AddPictureProblems();
        Changed?.Invoke();
    }

    private void AddPictureProblems()
    {
        using var pictures = new Pictures(Images);
        using var renderer = new FrameRenderer(pictures, ClientFont);
        foreach (var window in Analysis.Windows.Where(w => w.Refused == null && FrameRenderer.Place(w, Options.Screen).Scale < 1))
            Analysis.Problems.Add(new Problem(Level.Info, window.Line, $"窗口 {window.Width}×{window.Height} 比 {Options.Screen.Width}×{Options.Screen.Height} 的屏幕大，用这个分辨率的玩家看到的会整个缩小"));
        foreach (var control in Analysis.Windows.SelectMany(w => w.Controls))
        {
            if (control.Command is "UIIMAGE" or "UIICON" && Images.Missing(control.Shown) is { } missing) Analysis.Problems.Add(new Problem(Level.Warning, control.Line, missing));
            if (renderer.NeedsHeight(control) is { } height) Analysis.Problems.Add(new Problem(Level.Warning, control.Line, $"字放不下，会被切掉。高改成 {height} 左右，或者加宽"));
        }
    }

    public string ClientFont { get; set; } = "Arial";

    /// <summary>
    /// 做一次修改。同一个 key 在一秒内连着来（比如按住方向键、连点数字框）只记一步撤销。
    /// edit 返回改完以后要选中的行；返回 null 表示保持原来的选择。
    /// </summary>
    public void Edit(string key, Func<ScriptDocument, IEnumerable<int>?> edit)
    {
        long now = Environment.TickCount64;
        if (key.Length == 0 || key != _lastKey || now - _lastTime > 1000) Document.Checkpoint();
        (_lastKey, _lastTime) = (key, now);
        var selection = edit(Document)?.ToList();
        if (selection != null)
        {
            Selection.Clear();
            Selection.UnionWith(selection);
        }
        Refresh();
    }

    public void Undo(bool redo)
    {
        _lastKey = "";
        if (redo) Document.Redo(); else Document.Undo();
        Selection.Clear();
        Refresh();
    }

    public void SelectWindow(int index)
    {
        if (index < 0 || index == _window) return;
        _window = index;
        Selection.Clear();
        Refresh();
    }

    public void Select(IEnumerable<int> lines, bool toggle = false)
    {
        var wanted = lines.ToList();
        if (toggle) foreach (int line in wanted) { if (!Selection.Remove(line)) Selection.Add(line); }
        else { Selection.Clear(); Selection.UnionWith(wanted); }
        Changed?.Invoke();
    }

    /// <summary>跳到某一行：找到它属于哪个窗口、哪个控件。</summary>
    public void Reveal(int line)
    {
        for (int i = 0; i < Analysis.Windows.Count; i++)
        {
            var window = Analysis.Windows[i];
            var control = window.Controls.FirstOrDefault(c => c.Line == line);
            if (control == null && window.Line != line && window.Options?.Line != line && window.Show?.Line != line) continue;
            _window = i;
            if (control != null) Hidden.Remove(Key(control));
            Select(control == null ? [] : [control.Line]);
            return;
        }
        // 写错的是按钮点进去的那一页，就选中那个按钮
        int header = line;
        while (header >= 0 && !PageActions.IsHeader(Document.Lines[header])) header--;
        string page = header >= 0 ? Document.Lines[header].Trim()[1..^1] : "";
        for (int i = 0; page.Length > 0 && i < Analysis.Windows.Count; i++)
        {
            if (Analysis.Windows[i].Controls.FirstOrDefault(c => c.Command is "UIBUTTON" or "UIICON" && c.Param(8).Equals(page, StringComparison.OrdinalIgnoreCase)) is not { } button) continue;
            _window = i;
            Hidden.Remove(Key(button));
            Select([button.Line]);
            Say($"第 {line + 1} 行在 {page} 里，点右边的「写动作」就能改");
            return;
        }
        Say($"第 {line + 1} 行不是窗口或控件，要在记事本里改：{Document.Lines[line].Trim()}");
    }

    public IEnumerable<string> OtherPages => _otherPages;
    public void ReloadPages() => _otherPages = Workspace.OtherPages(Document.Path);
    public void Notify() => Changed?.Invoke();
}
