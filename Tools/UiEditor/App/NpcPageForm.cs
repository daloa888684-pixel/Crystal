// SPDX-License-Identifier: GPL-3.0-only
namespace UiEditor.App;

/// <summary>拖着摆 NPC 对话框（#SAY 里的排版标签）。改的就是主窗口里打开的那份脚本，撤销、保存共用。</summary>
internal sealed class NpcPageForm : Form
{
    private sealed class Surface : Panel
    {
        public Surface() { DoubleBuffered = true; SetStyle(ControlStyles.Selectable | ControlStyles.ResizeRedraw, true); TabStop = true; }
        protected override bool IsInputKey(Keys key) => (key & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(key);
    }

    private const int Margin0 = 24;
    private readonly Session _session;
    private readonly NpcPageRenderer _renderer;
    private readonly Pictures _pictures;
    private readonly Func<string, string?> _pickPicture, _pickItem;
    private readonly ComboBox _pages = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly Surface _canvas = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.FromArgb(38, 40, 44) };
    private readonly ListBox _layers = new() { Dock = DockStyle.Fill, IntegralHeight = false }, _problems = new() { Dock = DockStyle.Bottom, Height = 90, IntegralHeight = false };
    private readonly TableLayoutPanel _table = new() { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true, Padding = new Padding(6) };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 60 };
    private readonly Dictionary<string, int> _scroll = new(StringComparer.OrdinalIgnoreCase);
    private List<NpcSay> _says = [];
    private List<NpcElement> _elements = [];
    private string _selected = "", _shape = "?";
    private Point _start;
    private Rectangle _origin;
    private bool _dragging, _resizing, _moved, _filling;

    public NpcPageForm(Session session, Pictures pictures, Func<string, string?> pickPicture, Func<string, string?> pickItem)
    {
        (_session, _pictures, _pickPicture, _pickItem) = (session, pictures, pickPicture, pickItem);
        _renderer = new NpcPageRenderer(session.Images, pictures, session.ClientFont) { ItemImage = EngineHost.Instance.FindItemImage };
        Text = "摆 NPC 对话框";
        Font = MainForm.UiFont;
        ClientSize = new Size(1180, 760);
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;

        var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
        tools.Controls.Add(new Label { Text = "哪一页", AutoSize = true, Margin = new Padding(4, 8, 4, 0) });
        tools.Controls.Add(_pages);
        tools.Controls.Add(MakeButton("新加一页", NewPage));
        tools.Controls.Add(MakeButton("撤销", () => _session.Undo(false)));
        tools.Controls.Add(MakeButton("重做", () => _session.Undo(true)));
        tools.Controls.Add(MakeButton("删掉选中的", DeleteSelected));

        var left = new TableLayoutPanel { Dock = DockStyle.Left, Width = 200, RowCount = 2, ColumnCount = 1 };
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var palette = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, MaximumSize = new Size(196, 0) };
        foreach (var (name, tag) in NpcPage.Palette) palette.Controls.Add(MakeButton(name, () => Add(tag), 88));
        left.Controls.Add(palette);
        left.Controls.Add(_layers);

        var right = new Panel { Dock = DockStyle.Right, Width = 300 };
        right.Controls.Add(_table);
        Controls.Add(_canvas);
        Controls.Add(right);
        Controls.Add(left);
        Controls.Add(_problems);
        Controls.Add(tools);

        _pages.SelectedIndexChanged += (_, _) => { if (!_filling) { _selected = ""; _scroll.Clear(); Rebuild(); } };
        _layers.SelectedIndexChanged += (_, _) => { if (!_filling && _layers.SelectedIndex >= 0) Select(_elements[_layers.SelectedIndex].Key); };
        _canvas.Paint += Paint0;
        _canvas.MouseDown += Down;
        _canvas.MouseMove += Move0;
        _canvas.MouseUp += Up;
        _canvas.MouseWheel += Wheel;
        _canvas.KeyDown += Keys0;
        _timer.Tick += (_, _) => { if (_elements.Any(e => e.Tag.Frames() > 1)) _canvas.Invalidate(); };
        _timer.Start();
        _session.Changed += Rebuild;
        FormClosed += (_, _) => { _session.Changed -= Rebuild; _timer.Dispose(); _renderer.Dispose(); };
        Rebuild();
    }

    private NpcSay? Say => _pages.SelectedIndex >= 0 && _pages.SelectedIndex < _says.Count ? _says[_pages.SelectedIndex] : null;
    private NpcElement? Selected => _elements.FirstOrDefault(e => e.Key == _selected);

    private static Button MakeButton(string text, Action click, int width = 0)
    {
        var button = new Button { Text = text, AutoSize = width == 0, Margin = new Padding(3) };
        if (width > 0) button.Size = new Size(width, 28);
        button.Click += (_, _) => MainForm.Guard(button.FindForm()!, click);
        return button;
    }

    // ---------------- 刷新 ----------------

    private void Rebuild()
    {
        _filling = true;
        string page = Say?.ToString() ?? "";
        _says = NpcPage.Says(_session.Document.Lines);
        _pages.Items.Clear();
        _pages.Items.AddRange(_says.Select(s => (object)s.ToString()).ToArray());
        if (_says.Count > 0) _pages.SelectedIndex = Math.Max(0, _says.FindIndex(s => s.ToString() == page));
        _elements = Say is { } say ? NpcPage.Elements(_session.Document.Lines, say) : [];
        if (Selected == null) _selected = "";
        _layers.Items.Clear();
        _layers.Items.AddRange(_elements.Select(e => (object)NpcPage.NameOf(e).Trim()).ToArray());
        _layers.SelectedIndex = _elements.FindIndex(e => e.Key == _selected);
        _problems.Items.Clear();
        if (Say is { } now) _problems.Items.AddRange(NpcPage.Problems(_session.Document.Lines, now, _renderer.Exists).Select(p => (object)p).ToArray());
        else _problems.Items.Add("这份脚本里还没有 #SAY，点「新加一页」");
        _filling = false;
        BuildProperties();
        var size = NpcPage.WindowSize(_elements, _renderer.SizeOf);
        _canvas.AutoScrollMinSize = new Size(size.Width + Margin0 * 2, size.Height + Margin0 * 2);
        _canvas.Invalidate();
    }

    private void Select(string key) { _selected = key; Rebuild(); }

    private void Edit(string key, NpcElement element, params (string, string)[] changes)
    {
        string wanted = NpcPage.With(element.Raw, changes);
        if (wanted != element.Raw) _session.Edit(key, d => { NpcPage.Replace(d, element, wanted); return null; });
    }

    private void Add(string tag)
    {
        if (Say is not { } say) { NewPage(); return; }
        // 选着滚动区时，新的东西直接放进去
        if (Selected is { IsList: true } list && !tag.Contains("list=") && !tag.StartsWith("<Panel")) tag = NpcPage.With(tag, ("in", list.Tag.ListName()!), ("x", "4"), ("y", (_renderer.Content(list, _elements) + 6).ToString()));
        int line = 0;
        _selected = "";
        _session.Edit("", d => { line = NpcPage.Add(d, say, tag); return null; });
        Select($"{line}/0");
    }

    private void NewPage()
    {
        string name = "";
        _session.Edit("", d => { name = Workspace.AddPage(d, "对话", ["#SAY", NpcPage.Palette[0].Tag, "<Button|x=440|y=350|width=90|text=关闭|link=@exit>"]); FixAct(d, name); return null; });
        _pages.SelectedIndex = _says.FindIndex(s => s.Page.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>公用的加页会先写一行 #ACT，对话页用不着。</summary>
    private static void FixAct(ScriptDocument document, string page)
    {
        int at = document.Lines.FindIndex(l => l.Trim().Equals($"[{page}]", StringComparison.OrdinalIgnoreCase));
        if (at >= 0 && at + 2 < document.Lines.Count && document.Lines[at + 1].Trim() == "#ACT" && document.Lines[at + 2].Trim() == "#SAY") document.Lines.RemoveAt(at + 1);
    }

    private void DeleteSelected()
    {
        if (Selected is { } element) _session.Edit("", d => { NpcPage.Replace(d, element, ""); return null; });
    }

    // ---------------- 画布 ----------------

    private Point Origin => new(Margin0 + _canvas.AutoScrollPosition.X, Margin0 + _canvas.AutoScrollPosition.Y);

    private Rectangle Shown(NpcElement element)
    {
        var box = _renderer.Bounds(element, _elements);
        if (NpcPage.ListOf(element, _elements) is { } list) box.Y -= _scroll.GetValueOrDefault(list.Tag.ListName()!);
        box.Offset(Origin);
        return box;
    }

    private void Paint0(object? sender, PaintEventArgs e)
    {
        if (Say is not { } say) return;
        using (var picture = _renderer.Render(_session.Document.Lines, say, Environment.TickCount64, _scroll)) e.Graphics.DrawImageUnscaled(picture, Origin);
        using var thin = new Pen(Color.FromArgb(120, Color.LightSkyBlue)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
        foreach (var hidden in _elements.Where(x => x.Type == "LAYOUT")) e.Graphics.DrawRectangle(thin, Shown(hidden));
        if (Selected is not { } element) return;
        var box = Shown(element);
        e.Graphics.DrawRectangle(Pens.DeepSkyBlue, box.X - 1, box.Y - 1, box.Width + 1, box.Height + 1);
        if (CanResize(element)) e.Graphics.FillRectangle(Brushes.White, box.Right - 4, box.Bottom - 4, 8, 8);
    }

    private static bool CanResize(NpcElement element) => element.Type is "PANEL" or "BUTTON" or "LAYOUT" || element.Tag.Get("grid") != null;

    private NpcElement? Hit(Point at) => _elements.LastOrDefault(e => !e.IsWindow && !e.IsList && Shown(e).Contains(at) && (NpcPage.ListOf(e, _elements) is not { } list || Shown(list).Contains(at))) ??
        _elements.LastOrDefault(e => e.IsList && Shown(e).Contains(at)) ?? _elements.LastOrDefault(e => e.IsWindow && Shown(e).Contains(at));

    private void Down(object? sender, MouseEventArgs e)
    {
        _canvas.Focus();
        if (e.Button != MouseButtons.Left) return;
        if (Selected is { } now && CanResize(now) && new Rectangle(Shown(now).Right - 6, Shown(now).Bottom - 6, 12, 12).Contains(e.Location)) _resizing = true;
        else
        {
            var hit = Hit(e.Location);
            Select(hit?.Key ?? "");
            _dragging = hit is { IsWindow: false };
        }
        _start = e.Location;
        _moved = false;
        if (Selected is { } element) _origin = new Rectangle(NpcPage.Place(element), _renderer.Bounds(element, _elements).Size);
    }

    private void Move0(object? sender, MouseEventArgs e)
    {
        if (Selected is not { } element || !_dragging && !_resizing) return;
        int dx = e.X - _start.X, dy = e.Y - _start.Y;
        if (!_moved && Math.Abs(dx) < 3 && Math.Abs(dy) < 3) return;
        if (!_moved) { _session.Document.Checkpoint(); _moved = true; }
        // 一次拖动只记一步撤销
        if (_resizing) Edit("拖" + _start, element, ("width", Math.Max(8, _origin.Width + dx).ToString()), ("height", Math.Max(8, _origin.Height + dy).ToString()));
        else Edit("拖" + _start, element, ("x", Math.Max(0, _origin.X + dx).ToString()), ("y", Math.Max(0, _origin.Y + dy).ToString()));
    }

    private void Up(object? sender, MouseEventArgs e) => _dragging = _resizing = false;

    private void Wheel(object? sender, MouseEventArgs e)
    {
        if (_elements.LastOrDefault(x => x.IsList && Shown(x).Contains(e.Location)) is not { } list) return;
        int most = Math.Max(0, _renderer.Content(list, _elements) - Shown(list).Height);
        _scroll[list.Tag.ListName()!] = Math.Clamp(_scroll.GetValueOrDefault(list.Tag.ListName()!) - Math.Sign(e.Delta) * 40, 0, most);
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
        _canvas.Invalidate();
    }

    private void Keys0(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Delete) { DeleteSelected(); return; }
        if (Selected is not { IsWindow: false } element) return;
        int step = e.Shift ? 10 : 1;
        var (dx, dy) = e.KeyCode switch { Keys.Left => (-step, 0), Keys.Right => (step, 0), Keys.Up => (0, -step), Keys.Down => (0, step), _ => (0, 0) };
        if (dx == 0 && dy == 0) return;
        var at = NpcPage.Place(element);
        Edit("键" + element.Key, element, ("x", Math.Max(0, at.X + dx).ToString()), ("y", Math.Max(0, at.Y + dy).ToString()));
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keys)
    {
        if (keys is (Keys.Control | Keys.Z) or (Keys.Control | Keys.Y) && ActiveControl is not TextBox) { _session.Undo(keys == (Keys.Control | Keys.Y)); return true; }
        return base.ProcessCmdKey(ref message, keys);
    }

    // ---------------- 属性 ----------------

    private void BuildProperties()
    {
        var element = Selected;
        string shape = element == null ? "" : element.Key + element.Type + string.Join(',', NpcPage.Properties(element).Select(p => p.Key));
        if (shape == _shape)
        {
            // 正在打字的那一格不动，别的跟着变
            foreach (Control control in _table.Controls)
                if (control.Tag is NpcProperty property && !control.Focused)
                    if (control is CheckBox box) box.Checked = element!.Tag.GetBool(property.Key);
                    else if (control.Text != (element!.Tag.Get(property.Key) ?? "")) control.Text = element.Tag.Get(property.Key) ?? "";
            return;
        }
        _shape = shape;
        _table.SuspendLayout();
        var old = _table.Controls.Cast<Control>().ToArray();
        _table.Controls.Clear();
        _table.RowCount = 0;
        if (IsHandleCreated) BeginInvoke(() => { foreach (var control in old) control.Dispose(); });
        if (element == null) _table.Controls.Add(new Label { Text = "点窗口里的东西就能改。\n选着滚动区再加东西，会放进滚动区。", AutoSize = true }, 0, 0);
        else foreach (var property in NpcPage.Properties(element)) Row(property, element);
        _table.ResumeLayout();
    }

    private void Row(NpcProperty property, NpcElement element)
    {
        void Commit(string value) { if (Selected is { } now) Edit("", now, (property.Key, value)); }
        string value = element.Tag.Get(property.Key) ?? "";
        Control editor;
        if (property.Kind == NpcField.Flag)
        {
            var box = new CheckBox { Checked = element.Tag.GetBool(property.Key), AutoSize = true };
            box.Click += (_, _) => Commit(box.Checked ? "1" : "");
            editor = box;
        }
        else if (property.Kind == NpcField.Page)
        {
            var box = new ComboBox { Dock = DockStyle.Fill };
            box.Items.AddRange(_session.Analysis.Pages.Where(p => p.StartsWith('@')).Append("@exit").Distinct(StringComparer.OrdinalIgnoreCase).Select(p => (object)p).ToArray());
            box.Text = value;
            box.SelectionChangeCommitted += (_, _) => Commit((string)box.SelectedItem!);
            box.Leave += (_, _) => Commit(box.Text.Trim());
            editor = box;
        }
        else
        {
            var box = new TextBox { Dock = DockStyle.Fill, Text = value, PlaceholderText = property.Hint };
            box.Leave += (_, _) => { if (Selected is { } now && box.Text != (now.Tag.Get(property.Key) ?? "")) Commit(box.Text); };
            box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Commit(box.Text); } };
            editor = box;
        }
        editor.Tag = property;
        int row = _table.RowCount++;
        _table.Controls.Add(new Label { Text = property.Label, AutoSize = true, Margin = new Padding(0, 6, 6, 3) }, 0, row);
        _table.Controls.Add(editor, 1, row);
        if (property.Kind is not (NpcField.Image or NpcField.Item)) return;
        row = _table.RowCount++;
        _table.Controls.Add(MakeButton(property.Kind == NpcField.Image ? "去图库挑…" : "从物品库挑…", () =>
        {
            if ((property.Kind == NpcField.Image ? _pickPicture : _pickItem)(Selected?.Tag.Get(property.Key) ?? "") is { } picked) Commit(picked);
        }), 1, row);
    }
}
