// SPDX-License-Identifier: GPL-3.0-only
using PatchConverter;

namespace UiEditor.App;

internal sealed class BuiltInForm : Form
{
    private readonly Pictures _pictures;
    private readonly ImageStore _images;
    private readonly Dictionary<string, Size?> _sizes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<string, string?> _pick;
    private readonly Size[] _screens;
    private readonly BuiltInCanvas _canvas;
    private BuiltInDocument _document;
    private BuiltInPictures? _skin;
    private PanelReference? _reference;
    private string? _folder;
    private string _key = "窗口";
    private bool _sync;

    private readonly ComboBox _windows = Choice(116), _states = Choice(112), _zoom = Choice(82),
        _frame = Choice(76), _screen = Choice(112);
    private readonly CheckBox _second = Toggle("第二页"), _paged = Toggle("自带分两页"),
        _screenView = Toggle("看全屏"), _lines = Toggle("边框", true), _locks = Toggle("锁条");
    private readonly Button _undo = Command("撤销"), _redo = Command("重做");
    private readonly ListBox _layers = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly NumericUpDown _x = Number(), _y = Number(), _width = Number(1), _height = Number(1);
    private readonly NumericUpDown _columns = Number(1, 100), _stepX = Number(1), _stepY = Number(1);
    private readonly TextBox _image = new() { Width = 245 };
    private readonly Button _gallery = Command("图库选图"), _apply = Command("应用修改"), _restore = Command("恢复默认");
    private readonly Button _arrange = Command("从横竖坐标排整组"), _take = Command("取清单位置");
    private readonly Label _title = Note(), _reason = Note(), _fromList = Note(), _numbers = Note(), _cells = Note();
    private readonly Label _message = new() { Dock = DockStyle.Bottom, Height = 30, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    private readonly ListView _files = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false,
        HideSelection = false, ShowItemToolTips = true
    };
    private readonly PictureBox _preview = new() { Dock = DockStyle.Right, Width = 190,
        SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(41, 47, 56) };
    private readonly Label _summary = new() { Dock = DockStyle.Top, Height = 26, TextAlign = ContentAlignment.MiddleLeft };
    private readonly FlowLayoutPanel _gridOptions = Column();
    private readonly FlowLayoutPanel _inspector = Column();

    private Size ScreenSize => _screens[Math.Max(0, _screen.SelectedIndex)];
    private BuiltInPart Selected => _document.Part(_key);

    public BuiltInForm(ImageStore images, Pictures pictures, Func<string, string?> pick, Size[] screens, Size current)
    {
        _screens = screens;
        _pictures = pictures;
        _images = images;
        _pick = pick;
        _document = new(BuiltInPanel.All[0], imageSize: PictureSize);
        _canvas = new(pictures) { Dock = DockStyle.Fill };
        Font = MainForm.UiFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1350, 832);
        MinimumSize = new Size(960, 620);
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;
        AllowDrop = true;
        _windows.Items.AddRange(BuiltInPanel.All.Cast<object>().ToArray());
        _windows.SelectedIndex = 0;
        _zoom.Items.AddRange(["适合", "50%", "75%", "100%", "150%", "200%", "300%", "400%"]);
        _zoom.SelectedIndex = 0;
        _frame.Items.AddRange(["普通", "悬停", "按下", "禁用"]);
        _frame.SelectedIndex = 0;
        _screen.Items.AddRange(screens.Select(s => (object)$"{s.Width}×{s.Height}").ToArray());
        _screen.SelectedIndex = Math.Max(0, Array.IndexOf(screens, current));
        Build();
        Wire();
        LoadPanel(_document, null);
        ShowFiles();
        Say("先选窗口和状态。把编号 PNG 文件夹拖进来，或点「核对 PNG」。只改右边的项目就能保存。");
    }

    private static ComboBox Choice(int width) => new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = width };
    private static CheckBox Toggle(string text, bool on = false) => new() { Text = text, AutoSize = true, Checked = on, Margin = new(5, 7, 4, 2) };
    private static NumericUpDown Number(int min = -LayoutFile.MaximumCoordinate, int max = LayoutFile.MaximumCoordinate) =>
        new() { Minimum = min, Maximum = max, Width = 76 };
    private static Label Note() => new() { AutoSize = true, MaximumSize = new(246, 0), Margin = new(5, 4, 3, 5) };
    private static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new(5, 7, 2, 2) };
    private static Button Command(string text) => new() { Text = text, AutoSize = true, MinimumSize = new(52, 27), Margin = new(2, 2, 2, 2) };
    private static FlowLayoutPanel Column() => new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true };
    private static FlowLayoutPanel Row(params Control[] children)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        row.Controls.AddRange(children);
        return row;
    }

    private void Build()
    {
        Button ActionButton(string text, Action action)
        {
            var button = Command(text);
            button.Click += (_, _) => Run(action);
            return button;
        }

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new(4), BackColor = SystemColors.Window };
        bar.Controls.AddRange([_windows, _states, ActionButton("打开布局", OpenLayout), ActionButton("保存", () => Save(false)),
            ActionButton("另存到", () => Save(true)), _undo, _redo,
            ActionButton("核对 PNG", ChooseSkin), ActionButton("读窗口清单", ReadReference),
            ActionButton("选客户端图库", () => PickPicture(false)), _second, _locks, _paged]);
        var view = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new(4, 1, 4, 4) };
        view.Controls.AddRange([Caption("缩放"), _zoom, Caption("按钮状态"), _frame, Caption("分辨率"), _screen, _screenView, _lines,
            Caption("方向键微调，按住 Shift 移 10 像素")]);

        _gridOptions.Controls.AddRange([_cells, Row(Caption("每行"), _columns),
            Row(Caption("横距"), _stepX, Caption("竖距"), _stepY), _arrange]);
        _inspector.Dock = DockStyle.Fill;
        _inspector.AutoSize = false;
        _inspector.AutoScroll = true;
        _inspector.Padding = new(7);
        _inspector.Controls.AddRange([_title, _reason,
            Row(Caption("横"), _x, Caption("竖"), _y), Row(Caption("宽"), _width, Caption("高"), _height),
            Caption("图库,普通,悬停,按下,禁用"), _image, _numbers,
            Row(_apply, _gallery, _restore), _fromList, _take, _gridOptions]);
        var middle = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill, Padding = new(5, 0, 5, 0) };
        middle.ColumnStyles.Add(new(SizeType.Absolute, 185));
        middle.ColumnStyles.Add(new(SizeType.Percent, 100));
        middle.ColumnStyles.Add(new(SizeType.Absolute, 286));
        middle.Controls.Add(_layers, 0, 0);
        middle.Controls.Add(_canvas, 1, 0);
        middle.Controls.Add(_inspector, 2, 0);

        _files.Columns.Add("编号图", 105);
        _files.Columns.Add("所属界面", 94);
        _files.Columns.Add("画布", 110);
        _files.Columns.Add("原图", 150);
        _files.Columns.Add("核对结果", 600);
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 176, Padding = new(7, 0, 7, 0) };
        bottom.Controls.AddRange([_files, _preview, _summary]);
        Controls.AddRange([middle, bottom, _message, view, bar]);
        _apply.BackColor = Color.FromArgb(208, 241, 236);
        _cells.Text = "排整组格子（从上面的横、竖开始）";
    }

    private void Wire()
    {
        _windows.SelectedIndexChanged += (_, _) =>
        {
            if (_sync || _windows.SelectedItem is not BuiltInPanel panel) return;
            Run(() =>
            {
                var next = new BuiltInDocument(panel, _folder, PictureSize);
                if (MayLeave()) LoadPanel(next, _folder);
            });
            _sync = true;
            _windows.SelectedItem = _document.Panel;
            _sync = false;
        };
        _states.SelectedIndexChanged += (_, _) =>
        {
            if (_sync || _states.SelectedItem is not string state) return;
            if (!CommitPending())
            {
                _sync = true;
                _states.SelectedItem = _document.State;
                _sync = false;
                return;
            }
            _document.Select(state);
            _key = "窗口";
            Sync();
        };
        _layers.SelectedIndexChanged += (_, _) =>
        {
            if (!_sync && _layers.SelectedItem is BuiltInPart part && !PickPart(part.Key))
            {
                _sync = true;
                _layers.SelectedItem = Selected;
                _sync = false;
            }
        };
        _layers.Format += (_, e) =>
        {
            if (e.ListItem is BuiltInPart p)
                e.Value = (_document.HasOverride(p.Key) ? "● " : "   ") + p.Caption +
                    (p.Lock != null ? "  [锁]" : p.PictureLock != null ? "  [图锁]" : "");
        };
        _layers.FormattingEnabled = true;
        _canvas.Pick += PickPart;
        _canvas.MovePart += (key, point) => Change(() => _document.Edit(key, point));
        _canvas.PreviewPosition += SetPosition;
        _canvas.Resize += (_, _) => { if (!_sync && IsHandleCreated) BindCanvas(); };
        _undo.Click += (_, _) => Change(_document.Undo);
        _redo.Click += (_, _) => Change(_document.Redo);
        _restore.Click += (_, _) => Change(() => _document.Reset(_key));
        _apply.Click += (_, _) => Apply();
        _gallery.Click += (_, _) => Run(() => PickPicture(true));
        _second.CheckedChanged += (_, _) =>
        {
            if (_sync) return;
            if (!CommitPending())
            {
                _sync = true;
                _second.Checked = _document.SecondPage;
                _sync = false;
                return;
            }
            _document.Select(_document.State, _second.Checked);
            Sync();
        };
        _paged.CheckedChanged += (_, _) =>
        {
            if (_sync) return;
            if (CommitPending()) Change(() => _document.SetPages(_paged.Checked));
            else
            {
                _sync = true;
                _paged.Checked = _document.PatchPaged;
                _sync = false;
            }
        };
        _arrange.Click += (_, _) => Change(() => _document.ArrangeCells(new((int)_x.Value, (int)_y.Value),
            (int)_columns.Value, new((int)_stepX.Value, (int)_stepY.Value)));
        _take.Click += (_, _) =>
        {
            if (_reference?.Find(_document.Panel.Key, _key) is { } entry) Change(() => _document.Edit(_key, entry.Bounds.Location));
        };
        foreach (var choice in new[] { _zoom, _screen, _frame }) choice.SelectedIndexChanged += (_, _) => BindCanvas();
        foreach (var check in new[] { _screenView, _lines, _locks }) check.CheckedChanged += (_, _) => BindCanvas();
        _files.DoubleClick += (_, _) => Run(() =>
        {
            if (_files.SelectedItems.Count != 1 || _files.SelectedItems[0].Tag is not PanelPicture entry) return;
            if (entry.Group != _document.Panel.Group || entry.Library == "单页")
                throw new UserException("请选本组界面能使用的原图库图片。单页底图由背包排列决定。");
            CommitFields();
            AssignPicture(entry.Library, entry.Index);
        });
        _files.SelectedIndexChanged += (_, _) =>
        {
            if (_files.SelectedItems.Count == 1 && _files.SelectedItems[0].Tag is PanelPicture p) _preview.Image = _canvas.Preview(p);
        };
        DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) Run(() => Drop(files[0]));
        };
        FormClosing += (_, e) => e.Cancel = !MayLeave();
    }

    private Size? PictureSize(string reference)
    {
        if (_sizes.TryGetValue(reference, out var size)) return size;
        return _sizes[reference] = _images.Get(reference) is { } image ? BuiltInPictures.VisibleSize(image) : null;
    }

    private void LoadPanel(BuiltInDocument document, string? folder)
    {
        _document = document;
        _folder = folder;
        _key = "窗口";
        _sync = true;
        _windows.SelectedItem = document.Panel;
        _states.Items.Clear();
        _states.Items.AddRange(document.Panel.States.Cast<object>().ToArray());
        _states.SelectedItem = document.State;
        _sync = false;
        Sync();
    }

    private void Sync()
    {
        _sync = true;
        try
        {
            Text = $"自带窗口   {(_document.IsDirty ? "● " : "")}{_document.Panel.FileName}   {_folder ?? "未选布局目录"}";
            _undo.Enabled = _document.CanUndo;
            _redo.Enabled = _document.CanRedo;
            _second.Visible = _document.Paged;
            _second.Checked = _document.SecondPage;
            _locks.Visible = _document.SecondPage;
            _paged.Visible = _document.Panel.Key == BagLayouts.File && _document.State == BagLayouts.PatchState;
            _paged.Checked = _document.PatchPaged;
            _layers.BeginUpdate();
            int first = _layers.TopIndex;
            _layers.Items.Clear();
            foreach (var part in _document.Parts.Where(p => p.Visible)) _layers.Items.Add(part);
            _layers.EndUpdate();
            if (first > 0 && first < _layers.Items.Count) _layers.TopIndex = first;
            if (!_document.Parts.Any(p => p.Visible && p.Key == _key)) _key = "窗口";
        }
        finally { _sync = false; }
        SelectPart(_key);
    }

    private void SetPosition(Point p)
    {
        _x.Value = Math.Clamp(p.X, _x.Minimum, _x.Maximum);
        _y.Value = Math.Clamp(p.Y, _y.Minimum, _y.Maximum);
    }

    private bool CommitPending()
    {
        try { CommitFields(); return true; }
        catch (UserException e) { Say(e.Message, true); return false; }
    }

    private bool PickPart(string key)
    {
        if (!Pending) SelectPart(key);
        else
        {
            if (!CommitPending()) return false;
            _key = key;
            Sync();
        }
        return true;
    }

    private void SelectPart(string key)
    {
        _key = key;
        var p = Selected;
        _sync = true;
        _layers.SelectedItem = p;
        _sync = false;
        _title.Text = $"{p.Caption}   {p.Key}\n父级  {(p.IsWindow ? "屏幕" : p.Parent)}";
        _reason.Text = p.Lock ?? p.PictureLock ?? (p.IsWindow ? "窗口停靠由游戏决定，可改底图和大小。" :
            p.IsCell ? "格子位置可调。物品、锁定条件和动画由游戏决定。" :
            p.HasPicture ? "编号图只作预览。换图请填原图库和图号。" : "文字内容由游戏填写。");
        _reason.ForeColor = p.Lock != null || p.PictureLock != null ? Color.SaddleBrown : Color.DarkSlateGray;
        SetPosition(p.Bounds.Location);
        _width.Value = Math.Clamp(p.Bounds.Width, _width.Minimum, _width.Maximum);
        _height.Value = Math.Clamp(p.Bounds.Height, _height.Minimum, _height.Maximum);
        _x.Enabled = _y.Enabled = p.Movable;
        _width.Enabled = _height.Enabled = _apply.Enabled = p.Lock == null;
        _image.Enabled = _gallery.Enabled = p.CanChangeImage;
        _image.Text = p.ImageValue;
        _restore.Enabled = p.Lock == null && _document.HasOverride(key);
        _numbers.Text = p.HasPicture ? "编号图  " + string.Join(" / ", p.Images.Select(n =>
            BuiltInPictures.Find(_document.Panel.Group, p.Library, n)?.Number.ToString() ?? "无")) : "";
        var entry = _reference?.Find(_document.Panel.Key, key);
        _take.Visible = p.Movable && entry?.Parent == "窗口";
        _fromList.Text = entry == null ? _reference == null ? "" : "外部清单未列此控件" :
            $"清单  {entry.Type}，父级 {entry.Parent}\n横 {entry.Bounds.X}  竖 {entry.Bounds.Y}  {entry.Bounds.Width}×{entry.Bounds.Height}" +
            (entry.Bounds != _document.Default(key).Bounds ? "\n与内置值不同，按当前客户端显示。" : "") +
            (entry.Dynamic.Length == 0 ? "" : $"\n清单标注随代码变化  {entry.Dynamic}");
        _gridOptions.Visible = p.IsCell;
        if (p.IsCell)
        {
            _columns.Value = _document.State == BagLayouts.State(BagLayoutKind.Wide) ? 16 :
                _document.State == BagLayouts.State(BagLayoutKind.Square) ? 10 : 8;
            _stepX.Value = BagShape.StepX;
            _stepY.Value = BagShape.StepY;
        }
        BindCanvas();
    }

    private void BindCanvas()
    {
        _canvas.Frame = Math.Max(0, _frame.SelectedIndex);
        _canvas.Outlines = _lines.Checked;
        _canvas.ShowLocks = _document.SecondPage && _locks.Checked;
        _canvas.Bind(_document, _key, ScreenSize, int.TryParse(_zoom.Text.TrimEnd('%'), out int value) ? value : 0, _screenView.Checked);
    }

    private void Apply() => Change(CommitFields);

    private bool Pending
    {
        get
        {
            var p = Selected;
            return p.Lock == null && (p.Movable && (p.Bounds.X != _x.Value || p.Bounds.Y != _y.Value) ||
                p.Bounds.Width != _width.Value || p.Bounds.Height != _height.Value || p.CanChangeImage && p.ImageValue != _image.Text);
        }
    }

    private void CommitFields()
    {
        if (!Pending) return;
        var p = Selected;
        _document.Edit(_key, p.Movable ? new Point((int)_x.Value, (int)_y.Value) : null,
            new Size((int)_width.Value, (int)_height.Value), p.CanChangeImage ? _image.Text : null);
    }

    private void Change(Action action)
    {
        Run(() =>
        {
            action();
            Sync();
            Say("已更新预览。按 Ctrl+S 保存当前窗口的所有状态，Ctrl+Z 撤销。");
        });
    }

    private void Run(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is UserException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Say(e.Message, true);
        }
    }

    private void Say(string message, bool error = false)
    {
        _message.ForeColor = error ? Color.Firebrick : Color.DarkSlateGray;
        _message.Text = "  " + message;
    }

    private void PickPicture(bool apply)
    {
        CommitFields();
        var part = Selected;
        _preview.Image = null;
        string? picked = _pick(part.HasPicture && part.Library != "单页" ? $"{part.Library}/{part.PictureIndex(_canvas.Frame)}" : "");
        _sizes.Clear();
        _document.Refresh();
        if (apply && picked != null && ImageStore.TryParse(picked, out var library, out int number))
            AssignPicture(library, number);
        else Sync();
    }

    private void AssignPicture(string library, int number)
    {
        var part = Selected;
        if (!part.CanChangeImage) throw new UserException(part.Lock ?? part.PictureLock ?? "这个控件不用图");
        int frame = part.Button ? _canvas.Frame : 0;
        var images = part.Images.ToList();
        while (images.Count <= frame) images.Add(images[0]);
        images[frame] = number;
        Change(() => _document.Edit(_key, image: library + "," + string.Join(",", images)));
    }

    private bool MayLeave() => !_document.IsDirty && !Pending || MessageBox.Show(this,
        "当前窗口有未保存的修改。要放弃这些修改吗？", "自带窗口", MessageBoxButtons.YesNo,
        MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private void OpenLayout()
    {
        using var dialog = new OpenFileDialog { Title = "选布局目录里的窗口文件", Filter = "布局文件|*.txt", RestoreDirectory = true };
        if (dialog.ShowDialog(this) == DialogResult.OK) OpenFile(dialog.FileName);
    }

    private void OpenFile(string path)
    {
        var panel = BuiltInPanel.All.FirstOrDefault(p => p.FileName.Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase))
            ?? throw new UserException("请选已经接入的布局文件，例如 MainDialog.txt 或 InventoryDialog.txt");
        string folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var next = new BuiltInDocument(panel, folder, PictureSize);
        if (!MayLeave()) return;
        LoadPanel(next, folder);
        Say($"已打开 {path}，切换窗口时会在同一目录查找布局文件。");
    }

    private void Save(bool choose)
    {
        CommitFields();
        string? folder = choose || _folder == null ? MainForm.PickFolder(this, _folder ?? "") : _folder;
        if (folder == null) return;
        string file = _document.Save(folder, ScreenSize);
        _folder = folder;
        Sync();
        Say($"已保存 {file}。请用客户端或补丁的「布局」目录，重开窗口或切一次状态。");
    }

    private void ChooseSkin()
    {
        if (MainForm.PickFolder(this, _skin?.Folder ?? "") is { } folder) Drop(folder);
    }

    private void ReadReference()
    {
        using var dialog = new OpenFileDialog { Title = "选窗口数据.json（只读）", Filter = "窗口清单|*.json", RestoreDirectory = true };
        if (dialog.ShowDialog(this) == DialogResult.OK) Drop(dialog.FileName);
    }

    private void Drop(string path)
    {
        if (Directory.Exists(path) || Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase))
        {
            string folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path)!;
            var next = new BuiltInPictures(folder);
            _preview.Image = null;
            _skin = next;
            _canvas.SetSkin(next);
            ShowFiles();
            Say($"已核对 {folder}。缺图、坏图和尺寸不对的图用原图库预览，文件不会被修改。");
            string list = Path.Combine(folder, "窗口数据.json");
            if (File.Exists(list)) Drop(list);
        }
        else if (Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
        {
            var list = PanelReference.Read(path);
            CommitFields();
            _reference = list;
            Sync();
            Say("已读窗口清单。点控件可以核对父级、坐标、大小和代码标记。");
        }
        else OpenFile(path);
    }

    private void ShowFiles()
    {
        _files.BeginUpdate();
        _files.Items.Clear();
        var problems = _skin?.Problems;
        int missing = problems?.Values.Count(v => v == "缺图") ?? 0;
        int total = BuiltInPictures.All.Count;
        _summary.Text = problems == null ? $"编号图对照表   {total} 张    拖入文件夹核对 PNG，单击预览，双击同组图片换图" :
            $"已核对 {total} 张    可用 {total - problems.Count}    缺图 {missing}    尺寸不对或损坏 {problems.Count - missing}    问题排在前面";
        foreach (var entry in BuiltInPictures.All.OrderBy(p => problems?.GetValueOrDefault(p.Number) switch
            { null => 2, "缺图" => 1, _ => 0 }))
        {
            string group = entry.Group switch
            {
                PictureGroup.Bottom => "底栏", PictureGroup.Bag => "背包", PictureGroup.Chat => "聊天", _ => "小地图"
            };
            var problem = problems?.GetValueOrDefault(entry.Number);
            string result = problem ?? (_skin == null ? "未核对" : "可用");
            var item = new ListViewItem(new[] { entry.FileName, group, $"{entry.Size.Width}×{entry.Size.Height}", entry.Reference, result })
            {
                Tag = entry, ToolTipText = entry.Description + "   " + result,
                ForeColor = problem switch { null => SystemColors.WindowText, "缺图" => Color.SaddleBrown, _ => Color.Firebrick }
            };
            _files.Items.Add(item);
        }
        _files.EndUpdate();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.S: Run(() => Save(false)); return true;
            case Keys.Control | Keys.Z: Change(_document.Undo); return true;
            case Keys.Control | Keys.Y: Change(_document.Redo); return true;
            case Keys.Enter when _inspector.ContainsFocus && ActiveControl is not Button: Apply(); return true;
            default: return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
