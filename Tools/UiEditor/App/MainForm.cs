// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using PatchConverter;

namespace UiEditor.App;

internal sealed class MainForm : Form
{
    public static readonly Font UiFont = new("Microsoft YaHei UI", 9F);
    private static readonly Size[] Screens = [new(1024, 768), new(1280, 800), new(1366, 768), new(1920, 1080)];
    private static readonly int[] Zooms = [50, 75, 100, 150, 200, 300, 400];

    private readonly Options _options = Options.Load();
    private readonly ImageStore _images = new();
    private readonly Pictures _pictures;
    private readonly Session _session;
    private readonly CanvasView _canvas;
    private readonly PropertyPane _properties;
    private readonly ListBox _windows = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly ListView _layers = new() { Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.None, HideSelection = false };
    private readonly ListView _problems = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.None, MultiSelect = false };
    private readonly ToolStrip _tools = new() { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(4, 2, 4, 2) };
    private readonly ToolStripButton _undo = new("撤销"), _redo = new("重做"), _snap = new("吸附") { CheckOnClick = true }, _grid = new("网格") { CheckOnClick = true };
    private readonly ToolStripComboBox _zoom = new() { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 70 };
    private readonly ToolStripComboBox _screen = new() { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 105 };
    private readonly ToolStripComboBox _owner = new() { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 130 };
    private readonly ToolStripStatusLabel _message = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft }, _place = new(), _count = new();
    private bool _syncing;

    public MainForm(string? start)
    {
        _pictures = new Pictures(_images);
        _session = new Session(_options, _images);
        _canvas = new CanvasView(_session, _pictures) { Dock = DockStyle.Fill };
        _properties = new PropertyPane(_session) { Dock = DockStyle.Fill, PickPicture = current => PickPicture(current, true), PickItem = PickItem };

        Text = Program.Title;
        Font = UiFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1360, 820);
        MinimumSize = new Size(980, 600);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        _tools.Font = UiFont;
        BuildTools();
        BuildLayout();

        _session.Changed += Sync;
        _session.Said += text => _message.Text = text;
        _canvas.Pointed += at => _place.Text = $"X {at.X}　Y {at.Y}";
        _canvas.ZoomAsked += step => _zoom.SelectedIndex = Math.Clamp(_zoom.SelectedIndex + step, 0, Zooms.Length - 1);
        _canvas.ControlDropped += AddControl;
        _canvas.FileDropped += (at, file) => Guard(this, () => DropFile(at, file));
        _canvas.ContextMenuStrip = BuildMenu();
        Shown += (_, _) => Guard(this, () => Start(start));
        FormClosing += (_, e) => { e.Cancel = !MayDiscard(); _options.Save(); };
    }

    private void Start(string? path)
    {
        UseWaitCursor = true;
        TryUse(_options.DataFolder, _images.UseData);
        TryUse(_options.PictureFolder, folder => _images.UsePictures(folder));
        ReadClientFont(_session);
        if (_options.Database.Length > 0 && File.Exists(_options.Database)) TryUse(Path.GetDirectoryName(_options.Database)!, _ => EngineHost.Instance.LoadItems(_options.Database));
        if (_options.Backdrop.Length > 0)
            try { _canvas.SetBackdrop(_options.Backdrop); }
            catch (Exception error) when (error is OutOfMemoryException or ArgumentException or IOException or UnauthorizedAccessException) { _options.Backdrop = ""; }
        _canvas.Reset();
        if (path != null) Open(path);
        else
        {
            _session.Load(ScriptDocument.FromText(Workspace.Template(Workspace.TemplateNames[0])));
            _session.Say("从左边把控件拖到窗口里。右边改内容。图要先在「图库」里选好客户端的 Data 文件夹。");
        }
        _canvas.Layout2();
        _canvas.ShowWindow();
        UseWaitCursor = false;
    }

    /// <summary>上次选的文件夹可能已经搬走了，打不开就当没选过。</summary>
    private static void TryUse(string folder, Action<string> use)
    {
        if (folder.Length == 0 || !Directory.Exists(folder)) return;
        try { use(folder); }
        catch (Exception error) when (error is UserException or IOException or UnauthorizedAccessException) { }
    }

    public static void Guard(IWin32Window owner, Action action)
    {
        try { action(); }
        catch (Exception error) when (error is UserException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(owner, error.Message, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    public static string? PickFolder(IWin32Window owner, string start)
    {
        using var dialog = new FolderBrowserDialog { SelectedPath = start, UseDescriptionForTitle = true, Description = "选文件夹" };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.SelectedPath : null;
    }

    /// <summary>客户端用什么字体写在 Mir2Config.ini 里，照它的来，字的宽窄才对得上。</summary>
    public static void ReadClientFont(Session session)
    {
        session.ClientFont = "Arial";
        string config = Path.Combine(Path.GetDirectoryName(session.Images.DataFolder) ?? "", "Mir2Config.ini");
        if (session.Images.DataFolder.Length == 0 || !File.Exists(config)) return;
        if (File.ReadLines(config).FirstOrDefault(l => l.StartsWith("FontName=", StringComparison.OrdinalIgnoreCase)) is { } line && line.Length > 9) session.ClientFont = line[9..].Trim();
    }

    // ---------------- 布局 ----------------

    private void BuildTools()
    {
        var create = new ToolStripDropDownButton("新建");
        foreach (string name in Workspace.TemplateNames)
            create.DropDownItems.Add(name[2..], null, (_, _) => { if (MayDiscard()) { _session.Load(ScriptDocument.FromText(Workspace.Template(name))); _canvas.ShowWindow(); if (_session.Window == null) OpenNpcPages(); } });
        var align = new ToolStripDropDownButton("对齐");
        foreach (var (text, mode) in new[] { ("左边对齐", 'l'), ("右边对齐", 'r'), ("上边对齐", 't'), ("下边对齐", 'b'), ("左右居中", 'x'), ("上下居中", 'y'), ("-", ' '), ("横着等距排开", 'h'), ("竖着等距排开", 'v'), ("-", ' '), ("改成一样宽", 'w'), ("改成一样高", 'e') })
            align.DropDownItems.Add(text == "-" ? new ToolStripSeparator() : new ToolStripMenuItem(text, null, (_, _) => Align(mode)));

        _tools.Items.AddRange(
        [
            create, Tool("自带窗口", "摆底栏、背包、聊天和小地图，核对编号 PNG", OpenBuiltIn), Tool("打开", "打开 NPC 脚本（Ctrl+O）", () => { if (MayDiscard()) AskOpen(); }), Tool("保存", "Ctrl+S", () => Save(false)), Tool("另存为", "", () => Save(true)),
            new ToolStripSeparator(), _undo, _redo, new ToolStripSeparator(), align, _snap, _grid,
            new ToolStripSeparator(), new ToolStripLabel("缩放"), _zoom, new ToolStripLabel("游戏分辨率"), _screen, Tool("背景图", "选一张游戏截图垫在后面", PickBackdrop),
            new ToolStripSeparator(), Tool("图库", "看图、选客户端 Data 文件夹", () => PickPicture("", false)), Tool("放新图", "把自己的一张 PNG 放进来用。也可以直接拖到窗口里", AskPicture), Tool("物品库", "选服务端的 Server.MirDB，用来查物品名", () => PickDatabase()),
            new ToolStripSeparator(), Tool("NPC 对话框", "拖着摆 #SAY 里的对话框：文字、按钮、物品图标、动画、滚动列表", OpenNpcPages),
            new ToolStripSeparator(), new ToolStripLabel("脚本放在"), _owner,
            new ToolStripSeparator(), Tool("核对", "用引擎把整份脚本读一遍", Check), Tool("复制脚本", "复制整份脚本文字", CopyScript)
        ]);
        foreach (var box in new[] { _zoom, _screen, _owner }) box.Font = UiFont;
        _undo.ToolTipText = "Ctrl+Z";
        _redo.ToolTipText = "Ctrl+Y";
        _undo.Click += (_, _) => _session.Undo(false);
        _redo.Click += (_, _) => _session.Undo(true);
        _snap.Checked = _options.Snap;
        _grid.Checked = _options.Grid;
        _snap.ToolTipText = "拖的时候自动对齐别的控件，按住 Alt 临时关掉";
        _grid.ToolTipText = "显示网格，拖的时候按 5 一格走";
        _snap.CheckedChanged += (_, _) => _options.Snap = _snap.Checked;
        _grid.CheckedChanged += (_, _) => { _options.Grid = _grid.Checked; _canvas.Invalidate(); };
        _zoom.Items.AddRange(Zooms.Select(z => (object)$"{z}%").ToArray());
        _zoom.SelectedIndex = 2;
        _zoom.SelectedIndexChanged += (_, _) => { _canvas.Zoom = Zooms[_zoom.SelectedIndex] / 100F; _canvas.ShowWindow(); };
        _screen.Items.AddRange(Screens.Select(s => (object)$"{s.Width}×{s.Height}").ToArray());
        _screen.SelectedIndex = Math.Max(0, Array.IndexOf(Screens, _options.Screen));
        _options.Screen = Screens[_screen.SelectedIndex];
        _screen.SelectedIndexChanged += (_, _) => { _options.Screen = Screens[_screen.SelectedIndex]; _canvas.Layout2(); _session.Refresh(); _canvas.ShowWindow(); };
        _owner.Items.AddRange(["普通 NPC 脚本", "00Default 里"]);
        _owner.ToolTipText = "常驻窗口只能放在 00Default 里";
        _owner.SelectedIndexChanged += (_, _) => { if (!_syncing) { _session.DefaultNpc = _owner.SelectedIndex == 1; _session.Refresh(); } };
    }

    private void OpenBuiltIn()
    {
        using var form = new BuiltInForm(_images, _pictures, current => PickPicture(current, true), Screens, _options.Screen);
        form.ShowDialog(this);
    }

    private void OpenNpcPages()
    {
        using var form = new NpcPageForm(_session, _pictures, current => PickPicture(current, true), PickItem);
        form.ShowDialog(this);
    }

    private static ToolStripButton Tool(string text, string tip, Action click)
    {
        var button = new ToolStripButton(text) { ToolTipText = tip.Length > 0 ? tip : text };
        button.Click += (_, _) => Guard(button.GetCurrentParent()!.FindForm()!, click);
        return button;
    }

    private void BuildLayout()
    {
        var palette = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
        foreach (var (command, name) in UiSchema.Names)
        {
            var button = new Button { Text = name, Width = 74, Height = 30, Margin = new Padding(2) };
            Point pressed = default;
            button.MouseDown += (_, e) => pressed = e.Location;
            button.MouseMove += (_, e) =>
            {
                if (e.Button == MouseButtons.Left && (Math.Abs(e.X - pressed.X) > 5 || Math.Abs(e.Y - pressed.Y) > 5)) button.DoDragDrop(command, DragDropEffects.Copy);
            };
            button.Click += (_, _) => AddControl(null, command);
            palette.Controls.Add(button);
        }

        _windows.SelectedIndexChanged += (_, _) => { if (!_syncing) { _session.SelectWindow(_windows.SelectedIndex); _canvas.ShowWindow(); } };
        var windowButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        foreach (var (text, click) in new (string, Action)[] { ("加窗口", () => AddWindow(false)), ("加常驻", () => AddWindow(true)), ("删窗口", DeleteWindow) })
        {
            var button = new Button { Text = text, AutoSize = true, Margin = new Padding(2) };
            button.Click += (_, _) => click();
            windowButtons.Controls.Add(button);
        }

        _layers.Columns.Add("控件", 240);
        _layers.ItemChecked += (_, e) =>
        {
            if (_syncing || e.Item.Tag is not UiControl control) return;
            if (e.Item.Checked) _session.Hidden.Remove(Session.Key(control)); else _session.Hidden.Add(Session.Key(control));
            _canvas.Redraw();
        };
        _layers.SelectedIndexChanged += (_, _) =>
        {
            if (_syncing || !_layers.Focused) return;
            _session.Select(_layers.SelectedItems.Cast<ListViewItem>().Select(i => ((UiControl)i.Tag!).Line).ToList());
        };

        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var windowPanel = new Panel { Dock = DockStyle.Fill };
        windowPanel.Controls.Add(_windows);
        windowPanel.Controls.Add(windowButtons);
        left.Controls.Add(Heading("放控件（拖到窗口里）"));
        left.Controls.Add(palette);
        left.Controls.Add(Heading("窗口"));
        left.Controls.Add(windowPanel);
        left.Controls.Add(Heading("控件（上面的盖住下面的）"));
        left.Controls.Add(_layers);

        _problems.Columns.Add("", 1200);
        _problems.DoubleClick += (_, _) => { if (_problems.SelectedItems is [ListViewItem { Tag: Problem { Line: >= 0 } problem }]) { _session.Reveal(problem.Line); _canvas.ShowWindow(); } };

        var outer = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
        var inner = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel2 };
        var middle = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, FixedPanel = FixedPanel.Panel2 };
        middle.Panel1.Controls.Add(_canvas);
        middle.Panel2.Controls.Add(_problems);
        inner.Panel1.Controls.Add(middle);
        inner.Panel2.Controls.Add(_properties);
        outer.Panel1.Controls.Add(left);
        outer.Panel2.Controls.Add(inner);
        var status = new StatusStrip { Font = UiFont };
        status.Items.AddRange([_message, _count, _place]);
        Controls.Add(outer);
        Controls.Add(_tools);
        Controls.Add(status);
        Load += (_, _) =>
        {
            float dpi = DeviceDpi / 96F;
            outer.SplitterDistance = (int)(256 * dpi);
            inner.SplitterDistance = inner.Width - (int)(290 * dpi);
            middle.SplitterDistance = middle.Height - (int)(110 * dpi);
        };
    }

    private static Label Heading(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(6, 8, 3, 3), ForeColor = SystemColors.GrayText };

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip { Font = UiFont };
        menu.Items.Add("复制（Ctrl+C）", null, (_, _) => Copy());
        menu.Items.Add("粘贴（Ctrl+V）", null, (_, _) => Paste());
        menu.Items.Add("再来一个（Ctrl+D）", null, (_, _) => Duplicate());
        menu.Items.Add("删除（Delete）", null, (_, _) => DeleteSelected());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("放到最前面", null, (_, _) => Reorder(1, true));
        menu.Items.Add("往前一层", null, (_, _) => Reorder(1, false));
        menu.Items.Add("往后一层", null, (_, _) => Reorder(-1, false));
        menu.Items.Add("放到最后面", null, (_, _) => Reorder(-1, true));
        return menu;
    }

    // ---------------- 显示 ----------------

    private void Sync()
    {
        _syncing = true;
        string name = _session.Document.Path is { } path ? Path.GetFileName(path) : "没存过的脚本";
        Text = $"{name}{(_session.Document.IsDirty ? " *" : "")} - {Program.Title}";
        _undo.Enabled = _session.Document.CanUndo;
        _redo.Enabled = _session.Document.CanRedo;
        _owner.SelectedIndex = _session.Analysis.DefaultNpc ? 1 : 0;

        _windows.BeginUpdate();
        _windows.Items.Clear();
        _windows.Items.AddRange(_session.Analysis.Windows.Select(w => (object)w.Name).ToArray());
        if (_session.Window != null) _windows.SelectedIndex = _session.WindowIndex;
        _windows.EndUpdate();

        SyncLayers();
        _problems.BeginUpdate();
        _problems.Items.Clear();
        foreach (var problem in _session.Analysis.Problems.OrderBy(p => p.Level))
            _problems.Items.Add(new ListViewItem((problem.Level == Level.Error ? "不行　" : problem.Level == Level.Warning ? "提醒　" : "说明　") + problem)
            {
                Tag = problem, ForeColor = problem.Level == Level.Error ? Color.Firebrick : problem.Level == Level.Warning ? Color.DarkGoldenrod : SystemColors.GrayText
            });
        if (_problems.Items.Count == 0) _problems.Items.Add(new ListViewItem("窗口引擎都收下了，没查出问题。会不会白送，只查了按钮和文字链接点到的页，点「核对」看哪些查不到") { ForeColor = Color.SeaGreen });
        _problems.EndUpdate();
        _count.Text = _session.Window is { } window ? $"控件 {window.Controls.Count} / {ServerPackets.ScriptUiFrame.MaxWidgets}　" : "";
        _syncing = false;
        _canvas.Redraw();
    }

    private void SyncLayers()
    {
        _layers.BeginUpdate();
        var controls = _session.Window?.Controls.AsEnumerable().Reverse().ToList() ?? [];
        if (_layers.Items.Count != controls.Count)
        {
            _layers.Items.Clear();
            _layers.Items.AddRange(controls.Select(_ => new ListViewItem()).ToArray());
        }
        for (int i = 0; i < controls.Count; i++)
        {
            var (item, control) = (_layers.Items[i], controls[i]);
            string text = $"{control.Id}　{UiSchema.Names[control.Command]}　{Brief(control)}{(control.Conditional ? "（有条件）" : "")}";
            if (item.Text != text) item.Text = text;
            item.Tag = control;
            item.Checked = _session.IsVisible(control);
            item.Selected = _session.Selection.Contains(control.Line);
            item.ForeColor = control.Refused != null ? Color.Firebrick : SystemColors.WindowText;
            if (item.Selected && !_layers.Focused) item.EnsureVisible();
        }
        _layers.EndUpdate();
    }

    private static string Brief(UiControl control)
    {
        string text = control.Command is "UIINPUT" or "UICHECK" ? control.Param(8) : control.Command == "UIPROGRESS" ? control.Shown : control.Param(7);
        return text.Length > 14 ? text[..14] + "…" : text;
    }

    // ---------------- 文件 ----------------

    private bool MayDiscard()
    {
        ActiveControl = null; // 让正在打字的框先存进去，不然看着像没改过
        if (!_session.Document.IsDirty || (_session.Document.Path == null && !_session.Document.CanUndo)) return true;
        return MessageBox.Show(this, "改过的地方还没有保存，不要了吗？", Program.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    private void AskOpen()
    {
        using var dialog = new OpenFileDialog { RestoreDirectory = true, Filter = "NPC 脚本 (*.txt)|*.txt|所有文件|*.*", Title = "打开 NPC 脚本" };
        if (dialog.ShowDialog(this) == DialogResult.OK) Open(dialog.FileName);
    }

    private void Open(string path)
    {
        var document = ScriptDocument.Open(path);
        _session.Load(document);
        _canvas.ShowWindow();
        _session.Say(_session.Analysis.Windows.Count == 0 ? "这个文件里没有脚本界面。可以点「加窗口」在里面加一个。"
            : document.BrokenLines.Count > 0 ? $"{ScriptDocument.Rows(document.BrokenLines)}是乱码，两种编码都读不出来。先用记事本改好再打开，现在不能保存。"
            : document.MixedLines.Count > 0 ? $"{ScriptDocument.Rows(document.MixedLines)}是老编码，别的行不是。工具已经分开读，请看一眼这几行的字对不对。"
            : document.WasGbk ? "这个文件是老编码，引擎读出来是乱码。保存时会转成 UTF-8。"
            : $"打开了，{_session.Analysis.Windows.Count} 个窗口。原来的脚本内容不会动，只改你拖过的那几行。");
    }

    private bool Sure(string text) => MessageBox.Show(this, text, Program.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private void Save(bool ask)
    {
        ActiveControl = null; // 让正在打字的框先存进去
        var problems = _session.Analysis.Problems;
        if (problems.FirstOrDefault(p => p.Fatal) is { } fatal && !Sure($"{fatal}\n\n照样保存吗？")) return;
        if (problems.FirstOrDefault(p => p.Leak) is { } leak && !Sure($"收钱给东西的先后可能有漏洞：\n\n{leak}\n\n照样保存吗？")) return;
        if (_session.Document.MixedLines is { Count: > 0 } mixed && !Sure($"{ScriptDocument.Rows(mixed)}原来是老编码，会改成和别的行一样的编码。这几行的字现在看着对吗？\n\n{string.Join("\n", mixed.Take(5).Select(r => _session.Document.Lines.ElementAtOrDefault(r)))}")) return;
        int errors = problems.Count(p => p.Level == Level.Error && !p.Fatal);
        if (errors > 0 && MessageBox.Show(this, $"还有 {errors} 处引擎不收（下面红字），进游戏会缺东西。照样保存吗？", Program.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        string? path = _session.Document.Path;
        if (ask || path == null)
        {
            using var dialog = new SaveFileDialog { RestoreDirectory = true, Filter = "NPC 脚本 (*.txt)|*.txt", FileName = path == null ? "我的界面.txt" : Path.GetFileName(path), InitialDirectory = path == null ? "" : Path.GetDirectoryName(path) };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            path = dialog.FileName;
        }
        else if (_session.Document.ChangedOnDisk && MessageBox.Show(this, "这个文件在你打开以后被别的程序改过。保存会盖掉那些改动（原文件会先备份），继续吗？", Program.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

        _session.Document.Save(path, Options.Backups);
        _session.ReloadPages();
        _session.Refresh();
        _session.Say("存好了。放在服务端 Envir\\NPCs 里的话，游戏里管理员输入 @RELOADNPCS 就生效。");
    }

    private void CopyScript()
    {
        Clipboard.SetText(_session.Document.Text);
        _session.Say("整份脚本已经复制，可以粘贴到记事本里");
    }

    private void Check()
    {
        _session.Refresh();
        var analysis = _session.Analysis;
        var text = new StringBuilder();
        int controls = analysis.Windows.Sum(w => w.Controls.Count), refused = analysis.Windows.Sum(w => w.Controls.Count(c => c.Refused != null));
        text.AppendLine($"引擎读了一遍：{analysis.Windows.Count} 个窗口，{controls} 个控件，收下 {controls - refused} 个。");
        foreach (var problem in analysis.Problems.Where(p => p.Level != Level.Info).Take(15)) text.AppendLine((problem.Level == Level.Error ? "不行：" : "提醒：") + problem);
        if (!EngineHost.Instance.HasItems && analysis.Windows.SelectMany(w => w.Controls).Any(c => c.Command == "UIITEM")) text.AppendLine("物品名没有查。点「物品库」选服务端的 Server.MirDB 就能查。");
        if (!analysis.Problems.Any(p => p.Level != Level.Info)) text.AppendLine("没查出问题。");
        text.AppendLine().AppendLine("会不会白送，只查了按钮和文字链接点到的页。这几种查不到，要自己看：");
        foreach (string blind in PageGuard.Blind) text.AppendLine("· " + blind);
        MessageBox.Show(this, text.ToString(), "核对", MessageBoxButtons.OK, analysis.HasErrors ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
    }

    // ---------------- 图和物品 ----------------

    private string? PickPicture(string current, bool canPick)
    {
        using var dialog = new PictureDialog(_session, _pictures, current, canPick);
        var result = dialog.ShowDialog(this);
        _canvas.Reset();
        _session.Refresh();
        return result == DialogResult.OK ? dialog.Picked : null;
    }

    private bool PickDatabase()
    {
        using var dialog = new OpenFileDialog { RestoreDirectory = true, Filter = "服务端数据库 (*.MirDB)|*.MirDB", Title = "选服务端文件夹里的 Server.MirDB（只读，不会改它）", FileName = _options.Database };
        if (dialog.ShowDialog(this) != DialogResult.OK) return false;
        int count = EngineHost.Instance.LoadItems(dialog.FileName);
        _options.Database = dialog.FileName;
        _session.Refresh();
        _session.Say($"物品库读好了，{count} 种物品");
        return true;
    }

    private string? PickItem(string current)
    {
        string? picked = null;
        Guard(this, () =>
        {
            if (!EngineHost.Instance.HasItems && !PickDatabase()) return;
            var items = EngineHost.Instance.Items();
            using var dialog = new ListDialog("挑物品", items.Select(i => i.Shown == i.Name ? i.Name : $"{i.Shown}　{i.Name}").ToList());
            if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Picked >= 0) picked = items[dialog.Picked].Name;
        });
        return picked;
    }

    private void PickBackdrop()
    {
        if (_options.Backdrop.Length > 0 && MessageBox.Show(this, "现在垫着一张背景图。点「是」换一张，点「否」去掉它。", Program.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.No)
        {
            _canvas.SetBackdrop(_options.Backdrop = "");
            return;
        }
        using var dialog = new OpenFileDialog { RestoreDirectory = true, Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp", Title = "选一张游戏截图" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { _canvas.SetBackdrop(dialog.FileName); }
        catch (Exception error) when (error is OutOfMemoryException or ArgumentException) { throw new UserException("这张图打不开，换一张 PNG 或 JPG"); }
        _options.Backdrop = dialog.FileName;
    }

    private void AskPicture()
    {
        using var dialog = new OpenFileDialog { RestoreDirectory = true, Filter = "图片|*.png;*.bmp", Title = "选一张 PNG" };
        if (dialog.ShowDialog(this) == DialogResult.OK) DropFile(new Point(0, 30), dialog.FileName);
    }

    private void DropFile(Point at, string file)
    {
        if (Path.GetExtension(file).Equals(".txt", StringComparison.OrdinalIgnoreCase)) { if (MayDiscard()) Open(file); return; }
        if (Path.GetExtension(file).ToLowerInvariant() is not (".png" or ".bmp")) throw new UserException("这里可以拖 PNG 图片，或者 .txt 脚本");
        if (_session.Window is not { Editable: true } window) throw new UserException("先加一个窗口，再把图拖进来");
        using var dialog = new NewPictureDialog(file, library => Math.Max(_images.NextNumber(library), 6000), _images.DataFolder.Length > 0);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (!ImageStore.ClientNames.ContainsKey(dialog.Library)) throw new UserException($"客户端没有叫 {dialog.Library} 的图库。常用的是 Title、Prguse、Prguse2、UI_32bit");
        string folder = _options.PictureFolder.Length > 0 && Directory.Exists(_options.PictureFolder) ? _options.PictureFolder
            : Path.Combine(Path.GetDirectoryName(_session.Document.Path) ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "界面新图");
        string reference = _images.AddPicture(file, folder, dialog.Library, dialog.Number);
        _options.PictureFolder = folder;
        _canvas.Reset();
        var image = _images.Get(reference)!;
        _session.Edit("", d => [Workspace.AddControl(d, window, "UIIMAGE", at, "", new Size(image.Width, image.Height), reference)]);
        _session.Say($"图放进了 {folder}，编号 {reference}。进游戏前要用「补丁转换工具」把这个文件夹合并进客户端图库。");
    }

    // ---------------- 编辑 ----------------

    private void AddControl(Point at, string command) => AddControl((Point?)at, command);

    private void AddControl(Point? at, string command)
    {
        if (_session.Window is not { Editable: true } window) { _session.Say("先加一个窗口"); return; }
        var place = at ?? new Point(window.Width / 2 - 50, window.Top + (window.Height - window.Top) / 2 - 15);
        string? image = null;
        Size? size = null;
        if (command is "UIIMAGE" or "UIICON")
        {
            if (!_images.HasAny) _session.Say("还没有选图库，先放了个占位图。点上面的「图库」选客户端 Data 文件夹。");
            else
            {
                image = PickPicture("", true);
                if (image == null) return;
                if (_images.Get(image) is { } picture) size = new Size(picture.Width, picture.Height);
                window = _session.Window!;
            }
        }
        _session.Edit("", d =>
        {
            string page = "";
            if (command is "UIBUTTON" or "UIICON") page = Workspace.AddPage(d, (_session.Analysis.DefaultNpc ? "窗口" + window.Id : "") + "按钮" + (window.Controls.Count + 1), "; 在这里写点了以后做什么", "LOCALMESSAGE \"点到了\" System");
            return [Workspace.AddControl(d, window, command, place, page, size, image)];
        });
        _canvas.Focus();
    }

    private void AddWindow(bool hud)
    {
        var used = _session.Analysis.Windows.Select(w => w.Id).ToHashSet();
        // 常驻和普通窗口共用一套号。NPC 窗口大多从 1 号起，常驻也用小号的话，点开 NPC 图标就没了
        int id = Enumerable.Range(hud ? 60001 : 1, 5000).First(n => !used.Contains(n.ToString()));
        _session.Edit("", d =>
        {
            Workspace.AddPage(d, hud ? "我的图标" : "我的窗口", hud
                ? [$"UIHUD {id} 160 60 TR -160 10", $"UISHOW {id}"]
                : [$"UIWINDOW {id} 420 300 CENTER 0 0 \"新窗口\"", $"UIOPTIONS {id} 0 1 1", $"UISHOW {id}"]);
            return [];
        });
        int index = _session.Analysis.Windows.FindIndex(w => w.Id == id.ToString());
        _session.SelectWindow(index);
        _canvas.ShowWindow();
        _session.Say($"加在脚本最后那一页 {_session.Window?.Page.Key}。要从别的地方打开它，写一行 CALLEX {_session.Window?.Page.Key.Trim('[', ']')}。");
    }

    private void DeleteWindow()
    {
        if (_session.Window is not { } window) return;
        if (MessageBox.Show(this, $"删掉「{window.Name}」和里面的 {window.Controls.Count} 个控件？按钮后面的那些页会留着。", Program.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var lines = window.Controls.Select(c => c.Line).Append(window.Line).Concat(new[] { window.Options, window.Persist, window.Show }.OfType<EngineAction>().Select(a => a.Line)).ToList();
        _session.Edit("", d => { Workspace.Delete(d, lines); return []; });
    }

    private void DeleteSelected()
    {
        var lines = _session.Selection.ToList();
        if (lines.Count == 0) return;
        _session.Edit("", d => { Workspace.Delete(d, lines); return []; });
        _session.Say($"删了 {lines.Count} 个，按 Ctrl+Z 找回来");
    }

    private void Copy()
    {
        var lines = _session.Selected.Select(c => string.Join(' ', c.Tokens)).ToList();
        if (lines.Count == 0) return;
        Clipboard.SetText(string.Join("\r\n", lines));
        _session.Say($"复制了 {lines.Count} 个控件，换个窗口也能粘贴");
    }

    private void Paste()
    {
        if (_session.Window is not { Editable: true } window || !Clipboard.ContainsText()) return;
        var controls = Clipboard.GetText().Split('\n').Select(l => ScriptDocument.Tokens(l.Trim()))
            .Where(t => t.Length > 0 && UiSchema.IsControl(t[0].ToUpperInvariant()) && t.Length == UiSchema.Commands[t[0]].Length + 1).ToList();
        if (controls.Count == 0) { _session.Say("剪贴板里没有控件"); return; }
        _session.Edit("", d => Workspace.Duplicate(d, window, controls, new Point(10, 10)));
    }

    private void Duplicate()
    {
        if (_session.Window is not { Editable: true } window || _session.Selected.Count == 0) return;
        var controls = _session.Selected.Select(c => c.Tokens).ToList();
        _session.Edit("", d => Workspace.Duplicate(d, window, controls, new Point(10, 10)));
    }

    private void Reorder(int direction, bool toEnd)
    {
        if (_session.Selected is not [var control]) { _session.Say("选中一个控件再换前后"); return; }
        int moved = -1;
        _session.Edit("", d => (moved = Workspace.Reorder(d, control, direction, toEnd)) >= 0 ? [moved] : null);
        if (moved < 0) _session.Say(control.Conditional ? "这个控件带条件，只能和同一个条件里的换前后" : "已经到头了");
    }

    private void Nudge(int dx, int dy, bool resize)
    {
        var controls = _session.Selected.Where(c => c.Movable).ToList();
        if (controls.Count == 0) return;
        _session.Edit(resize ? "拉大小" : "挪动", d =>
        {
            foreach (var control in controls)
            {
                var box = control.Bounds;
                if (resize) box = box with { Width = Math.Clamp(box.Width + dx, 1, control.Window.Width - box.X), Height = Math.Clamp(box.Height + dy, 1, control.Window.Height - box.Y) };
                else box.Offset(dx, dy);
                Workspace.SetBounds(d, control, box);
            }
            return null;
        });
    }

    private void Align(char mode)
    {
        if (_session.Window is not { } window) return;
        var controls = _session.Selected.Where(c => c.Movable).ToList();
        bool spread = mode is 'h' or 'v', same = mode is 'w' or 'e';
        if (controls.Count == 0 || ((spread && controls.Count < 3) || (same && controls.Count < 2)))
        {
            _session.Say(spread ? "先框选三个以上的控件" : same ? "先框选两个以上的控件，会照第一个的大小改" : "先选中控件。选一个是对齐窗口，选几个是互相对齐");
            return;
        }
        // 只选一个时对着窗口居中、靠边；选几个时互相对齐
        var area = controls.Count == 1 ? new Rectangle(0, window.Top, window.Width, window.Height - window.Top) : controls.Select(c => c.Bounds).Aggregate(Rectangle.Union);
        var boxes = controls.ToDictionary(c => c, c => c.Bounds);
        if (spread)
        {
            var ordered = controls.OrderBy(c => mode == 'h' ? c.Bounds.X : c.Bounds.Y).ToList();
            double total = ordered.Sum(c => mode == 'h' ? c.Bounds.Width : c.Bounds.Height), gap = ((mode == 'h' ? area.Width : area.Height) - total) / (ordered.Count - 1);
            double at = mode == 'h' ? area.X : area.Y;
            foreach (var control in ordered)
            {
                var box = control.Bounds;
                if (mode == 'h') box.X = (int)Math.Round(at); else box.Y = (int)Math.Round(at);
                at += (mode == 'h' ? box.Width : box.Height) + gap;
                boxes[control] = box;
            }
        }
        else foreach (var control in controls)
        {
            var box = control.Bounds;
            switch (mode)
            {
                case 'l': box.X = area.Left; break;
                case 'r': box.X = area.Right - box.Width; break;
                case 't': box.Y = area.Top; break;
                case 'b': box.Y = area.Bottom - box.Height; break;
                case 'x': box.X = area.Left + (area.Width - box.Width) / 2; break;
                case 'y': box.Y = area.Top + (area.Height - box.Height) / 2; break;
                case 'w': box.Width = Math.Min(controls[0].Bounds.Width, window.Width - box.X); break;
                case 'e': box.Height = Math.Min(controls[0].Bounds.Height, window.Height - box.Y); break;
            }
            boxes[control] = box;
        }
        _session.Edit("", d => { foreach (var (control, box) in boxes) Workspace.SetBounds(d, control, box); return null; });
    }

    // ---------------- 键盘 ----------------

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.S: Guard(this, () => Save(false)); return true;
            case Keys.Control | Keys.O: Guard(this, () => { if (MayDiscard()) AskOpen(); }); return true;
        }
        // 在输入框里打字时，方向键、删除、复制都归输入框
        if (!_canvas.Focused && !_layers.Focused) return base.ProcessCmdKey(ref msg, keyData);
        switch (keyData)
        {
            case Keys.Control | Keys.Z: _session.Undo(false); return true;
            case Keys.Control | Keys.Y or Keys.Control | Keys.Shift | Keys.Z: _session.Undo(true); return true;
            case Keys.Control | Keys.C: Copy(); return true;
            case Keys.Control | Keys.X: Copy(); DeleteSelected(); return true;
            case Keys.Control | Keys.V: Paste(); return true;
            case Keys.Control | Keys.D: Duplicate(); return true;
            case Keys.Control | Keys.A: _session.Select(_session.Window?.Controls.Where(_session.IsVisible).Select(c => c.Line).ToList() ?? []); return true;
            case Keys.Delete: DeleteSelected(); return true;
            case Keys.Escape: _session.Select([]); return true;
        }
        if (!_canvas.Focused) return base.ProcessCmdKey(ref msg, keyData);
        int step = keyData.HasFlag(Keys.Shift) ? 10 : 1;
        bool resize = keyData.HasFlag(Keys.Control);
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Left: Nudge(-step, 0, resize); return true;
            case Keys.Right: Nudge(step, 0, resize); return true;
            case Keys.Up: Nudge(0, -step, resize); return true;
            case Keys.Down: Nudge(0, step, resize); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pictures.Dispose();
            _images.Dispose();
        }
        base.Dispose(disposing);
    }
}
