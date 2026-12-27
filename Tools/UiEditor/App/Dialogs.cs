// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing.Drawing2D;

namespace UiEditor.App;

/// <summary>图库：左边选图库，右边一格一张图，双击选中。</summary>
internal sealed class PictureDialog : Form
{
    private const int Cell = 96;
    private readonly Session _session;
    private readonly Pictures _pictures;
    private readonly ListBox _libraries = new() { Dock = DockStyle.Left, Width = 150, IntegralHeight = false };
    private readonly ScrollableControl _board;
    private readonly Label _status = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly NumericUpDown _jump = new() { Maximum = 100000, Width = 90 };
    private readonly Button _ok = new() { Text = "用这张", AutoSize = true, Enabled = false };
    private List<int> _numbers = [];
    private int _picked = -1;

    public string Picked => $"{_libraries.SelectedItem}/{_picked}";

    private sealed class Board : ScrollableControl
    {
        public Board() { DoubleBuffered = true; AutoScroll = true; SetStyle(ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); }
    }

    public PictureDialog(Session session, Pictures pictures, string current, bool canPick)
    {
        _session = session;
        _pictures = pictures;
        Text = "图库";
        Font = MainForm.UiFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(900, 600);
        MinimumSize = new Size(640, 420);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        _board = new Board { Dock = DockStyle.Fill, BackColor = Color.FromArgb(48, 50, 55) };
        _board.Paint += PaintBoard;
        _board.Resize += (_, _) => Measure();
        _board.MouseDown += (_, e) => { _board.Focus(); Pick(At(e.Location)); };
        _board.MouseDoubleClick += (_, e) => { if (canPick && At(e.Location) >= 0) DialogResult = DialogResult.OK; };

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
        AddButton(top, "选客户端 Data 文件夹…", () => MainForm.Guard(this, () =>
        {
            if (MainForm.PickFolder(this, _session.Options.DataFolder) is not { } folder) return;
            _session.Images.UseData(folder);
            _session.Options.DataFolder = _session.Images.DataFolder;
            MainForm.ReadClientFont(_session);
            Reload();
        }));
        AddButton(top, "选图片文件夹（图库名\\编号.png）…", () => MainForm.Guard(this, () =>
        {
            if (MainForm.PickFolder(this, _session.Options.PictureFolder) is not { } folder) return;
            _session.Images.UsePictures(folder);
            _session.Options.PictureFolder = folder;
            Reload();
        }));
        top.Controls.Add(new Label { Text = "跳到编号", AutoSize = true, Margin = new Padding(16, 9, 3, 3) });
        top.Controls.Add(_jump);
        _jump.ValueChanged += (_, _) => JumpTo((int)_jump.Value);

        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 42, ColumnCount = 3, Padding = new Padding(6) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var close = new Button { Text = canPick ? "取消" : "关闭", AutoSize = true, DialogResult = DialogResult.Cancel };
        _ok.Click += (_, _) => DialogResult = DialogResult.OK;
        _ok.Visible = canPick;
        bottom.Controls.Add(_status, 0, 0);
        bottom.Controls.Add(_ok, 1, 0);
        bottom.Controls.Add(close, 2, 0);
        CancelButton = close;

        Controls.Add(_board);
        Controls.Add(_libraries);
        Controls.Add(bottom);
        Controls.Add(top);
        _libraries.SelectedIndexChanged += (_, _) => LoadLibrary();
        ImageStore.TryParse(current, out string library, out int number);
        Shown += (_, _) => { Reload(library); JumpTo(number); };
    }

    private static void AddButton(Control parent, string text, Action click)
    {
        var button = new Button { Text = text, AutoSize = true };
        button.Click += (_, _) => click();
        parent.Controls.Add(button);
    }

    private void Reload(string? library = null)
    {
        library ??= _libraries.SelectedItem as string;
        _pictures.Clear();
        _libraries.Items.Clear();
        _libraries.Items.AddRange(_session.Images.Libraries().Select(l => (object)l).ToArray());
        if (_libraries.Items.Count == 0) { _status.Text = "还没有图。先选客户端的 Data 文件夹，或者选一个图片文件夹。"; return; }
        int index = Enumerable.Range(0, _libraries.Items.Count).FirstOrDefault(i => ((string)_libraries.Items[i]!).Equals(library, StringComparison.OrdinalIgnoreCase), -1);
        _libraries.SelectedIndex = index >= 0 ? index : 0;
    }

    private void LoadLibrary()
    {
        if (_libraries.SelectedItem is not string library) return;
        UseWaitCursor = true;
        _numbers = _session.Images.Numbers(library);
        UseWaitCursor = false;
        _picked = -1;
        _ok.Enabled = false;
        _status.Text = $"{library}：{_numbers.Count} 张图";
        _board.AutoScrollPosition = Point.Empty;
        Measure();
    }

    private int Columns => Math.Max(1, (_board.ClientSize.Width - 4) / Cell);

    private void Measure()
    {
        _board.AutoScrollMinSize = new Size(0, (_numbers.Count + Columns - 1) / Columns * Cell + 8);
        _board.Invalidate();
    }

    private int At(Point client)
    {
        int column = client.X / Cell, index = (client.Y - _board.AutoScrollPosition.Y) / Cell * Columns + column;
        return column < Columns && index >= 0 && index < _numbers.Count ? index : -1;
    }

    private void Pick(int index)
    {
        if (index < 0) return;
        _picked = _numbers[index];
        _ok.Enabled = true;
        var image = _pictures.Get(Picked);
        _status.Text = $"{Picked}　{image?.Width}×{image?.Height}";
        _board.Invalidate();
    }

    private void JumpTo(int number)
    {
        int index = _numbers.BinarySearch(number);
        if (index < 0) index = Math.Min(~index, _numbers.Count - 1);
        if (index < 0) return;
        _board.AutoScrollPosition = new Point(0, Math.Max(0, index / Columns * Cell - Cell));
        Pick(index);
    }

    private void PaintBoard(object? sender, PaintEventArgs e)
    {
        int offset = _board.AutoScrollPosition.Y, first = Math.Max(0, -offset / Cell * Columns), last = Math.Min(_numbers.Count, first + (_board.ClientSize.Height / Cell + 2) * Columns);
        for (int i = first; i < last; i++)
        {
            var cell = new Rectangle(i % Columns * Cell + 4, i / Columns * Cell + offset + 4, Cell - 6, Cell - 6);
            using (var back = new SolidBrush(_numbers[i] == _picked ? Color.SteelBlue : Color.FromArgb(62, 65, 71))) e.Graphics.FillRectangle(back, cell);
            if (_pictures.Get($"{_libraries.SelectedItem}/{_numbers[i]}") is { } bitmap)
            {
                double scale = Math.Min(1, Math.Min((cell.Width - 6.0) / bitmap.Width, (cell.Height - 22.0) / bitmap.Height));
                int width = Math.Max(1, (int)(bitmap.Width * scale)), height = Math.Max(1, (int)(bitmap.Height * scale));
                e.Graphics.InterpolationMode = scale < 1 ? InterpolationMode.HighQualityBilinear : InterpolationMode.NearestNeighbor;
                e.Graphics.DrawImage(bitmap, cell.X + (cell.Width - width) / 2, cell.Y + (cell.Height - 16 - height) / 2, width, height);
            }
            TextRenderer.DrawText(e.Graphics, _numbers[i].ToString(), Font, new Rectangle(cell.X, cell.Bottom - 17, cell.Width, 16), Color.Gainsboro, TextFormatFlags.HorizontalCenter);
        }
    }
}

/// <summary>带搜索框的列表，挑物品用。</summary>
internal sealed class ListDialog : Form
{
    private readonly ListBox _list = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    public int Picked { get; private set; } = -1;

    public ListDialog(string title, IReadOnlyList<string> rows)
    {
        Text = title;
        Font = MainForm.UiFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(380, 480);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        var search = new TextBox { Dock = DockStyle.Top, PlaceholderText = "打几个字来找" };
        var ok = new Button { Text = "选这个", Dock = DockStyle.Bottom, Height = 32, DialogResult = DialogResult.OK };
        var shown = new List<int>();
        void Fill()
        {
            shown = Enumerable.Range(0, rows.Count).Where(i => rows[i].Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            _list.BeginUpdate();
            _list.Items.Clear();
            _list.Items.AddRange(shown.Select(i => (object)rows[i]).ToArray());
            _list.EndUpdate();
            if (_list.Items.Count > 0) _list.SelectedIndex = 0;
        }
        search.TextChanged += (_, _) => Fill();
        _list.SelectedIndexChanged += (_, _) => Picked = _list.SelectedIndex >= 0 ? shown[_list.SelectedIndex] : -1;
        _list.DoubleClick += (_, _) => DialogResult = DialogResult.OK;
        Controls.Add(_list);
        Controls.Add(search);
        Controls.Add(ok);
        AcceptButton = ok;
        Fill();
    }
}

/// <summary>放新图时问放进哪个图库、用几号。</summary>
internal sealed class NewPictureDialog : Form
{
    private readonly TextBox _library = new() { Dock = DockStyle.Fill, Text = "Title" };
    private readonly NumericUpDown _number = new() { Dock = DockStyle.Fill, Maximum = 100000 };
    public string Library => _library.Text.Trim();
    public int Number => (int)_number.Value;

    public NewPictureDialog(string file, Func<string, int> suggest, bool checkedLibrary)
    {
        Text = "放一张新图";
        Font = MainForm.UiFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(420, 190);
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Row(string label, Control control) { table.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(3, 7, 3, 3) }); table.Controls.Add(control); }
        Row("图片", new Label { Text = Path.GetFileName(file), AutoSize = true, Margin = new Padding(3, 7, 3, 3) });
        Row("放进图库", _library);
        Row("编号", _number);
        var note = new Label { AutoSize = true, MaximumSize = new Size(390, 0), ForeColor = SystemColors.GrayText, Text = checkedLibrary ? "编号接在图库已有的图后面。" : "没有选客户端 Data，不知道哪些编号有人用。最好先在「图库」里选好。" };
        table.Controls.Add(note);
        table.SetColumnSpan(note, 2);
        var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right };
        var ok = new Button { Text = "放进去", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.AddRange([ok, cancel]);
        table.Controls.Add(buttons);
        table.SetColumnSpan(buttons, 2);
        Controls.Add(table);
        AcceptButton = ok;
        CancelButton = cancel;
        _number.Value = suggest(Library);
        _library.Leave += (_, _) => _number.Value = suggest(Library);
    }
}

/// <summary>写按钮点了以后做什么。边写边让引擎一行一行看。</summary>
internal sealed class ActionDialog : Form
{
    private readonly TextBox _text = new() { Dock = DockStyle.Fill, Multiline = true, AcceptsReturn = true, AcceptsTab = false, WordWrap = false, ScrollBars = ScrollBars.Both, HideSelection = false };
    private readonly ListBox _problems = new() { HorizontalScrollbar = true, Dock = DockStyle.Bottom, Height = 96, IntegralHeight = false };
    private readonly System.Windows.Forms.Timer _wait = new() { Interval = 300 };
    private readonly List<string> _pages;
    private readonly Func<string, IReadOnlyList<string>?> _pageOf;
    private List<Problem> _found = [];

    public string[] Lines => _text.Lines;

    public ActionDialog(string page, IEnumerable<string> lines, IEnumerable<string> pages, Func<string, IReadOnlyList<string>?> pageOf, string window, Func<string?> pickItem)
    {
        _pageOf = pageOf;
        _pages = pages.ToList();
        Text = $"{page}　点了以后做什么";
        Font = MainForm.UiFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(640, 520);
        MinimumSize = new Size(480, 360);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = false;
        _text.Font = new Font("Microsoft YaHei UI", 10F);
        _text.Lines = lines.ToArray();
        _text.SelectionStart = _text.TextLength;

        void Insert(Snippet item)
        {
            // 没选物品库也能插，名字自己填。条件和动作里是同一件物品，只问一次
            string? thing = $"{item.Line}{item.Check}".Contains("{物品}") ? pickItem() is { } picked ? ScriptDocument.QuoteIfNeeded(picked) : "物品名" : null;
            string? Fill(string? line) => line?.Replace("{窗口}", window).Replace("{物品}", thing);
            MainForm.Guard(this, () =>
            {
                int row = _text.GetLineFromCharIndex(_text.SelectionStart);
                (var lines, row) = PageGuard.Insert(_text.Lines, row, item with { Line = Fill(item.Line), Check = Fill(item.Check) }, page);
                // 整段换掉，Ctrl+Z 还能退回去
                _text.SelectAll();
                _text.SelectedText = string.Join(Environment.NewLine, lines);
                _text.SelectionStart = _text.GetFirstCharIndexFromLine(row) + lines[row].Length;
                _text.ScrollToCaret();
                _text.Focus();
            });
        }

        var bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Font = MainForm.UiFont };
        bar.Items.Add(new ToolStripLabel("插入一行"));
        foreach (var group in PageActions.Snippets.GroupBy(s => s.Group))
        {
            var menu = new ToolStripDropDownButton(group.Key);
            foreach (var item in group)
                menu.DropDownItems.Add($"{item.Name}　{item.Shown.Replace("{物品}", "物品名").Replace("{窗口}", window).Replace("{记号}", "领过_这一页")}", null, (_, _) => Insert(item));
            bar.Items.Add(menu);
        }
        var example = new ToolStripButton("例子：花金币买东西") { ToolTipText = "先查金币和背包，够了才扣钱，扣完再给东西" };
        example.Click += (_, _) =>
        {
            foreach (string name in PageActions.BuyExample) Insert(PageActions.Snippets.First(s => s.Name == name));
        };
        bar.Items.Add(new ToolStripSeparator());
        bar.Items.Add(example);

        var note = new Label { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6), ForeColor = SystemColors.GrayText, Text = "一行一个动作。#IF 下面写条件，#ACT 下面写够条件时做的，#ELSEACT 下面写不够时做的。" };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(4) };
        var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel };
        var ok = new Button { Text = "写好了", AutoSize = true, DialogResult = DialogResult.OK };
        buttons.Controls.AddRange([cancel, ok]);
        CancelButton = cancel;
        Controls.Add(_text);
        Controls.Add(bar);
        Controls.Add(_problems);
        Controls.Add(note);
        Controls.Add(buttons);

        _text.TextChanged += (_, _) => { _wait.Stop(); _wait.Start(); };
        _wait.Tick += (_, _) => { _wait.Stop(); Check(); };
        _problems.SelectedIndexChanged += (_, _) =>
        {
            if (_problems.SelectedIndex < 0 || _problems.SelectedIndex >= _found.Count) return;
            int line = _found[_problems.SelectedIndex].Line;
            _text.Select(_text.GetFirstCharIndexFromLine(line), _text.Lines[line].Length);
            _text.ScrollToCaret();
        };
        _problems.DoubleClick += (_, _) => _text.Focus();
        Shown += (_, _) => { Check(); _text.Focus(); };
        FormClosing += (_, e) =>
        {
            if (DialogResult != DialogResult.OK) return;
            // 后来自己在下面又写了一段的，把停下补上
            var tidy = PageGuard.Tidy(_text.Lines);
            if (!tidy.SequenceEqual(_text.Lines)) _text.Lines = tidy.ToArray();
            Check();
            if (_found.FirstOrDefault(p => p.Leak || p.Fatal) is { } bad &&
                MessageBox.Show(this, $"{bad}\n\n照样用吗？", Program.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) e.Cancel = true;
        };
        FormClosed += (_, _) => _wait.Dispose();
    }

    private void Check()
    {
        _found = PageActions.Check(_text.Lines, _pages, _pageOf);
        _problems.Items.Clear();
        _problems.Items.AddRange(_found.Select(p => (object)((p.Level == Level.Error ? "不行　" : p.Level == Level.Warning ? "提醒　" : "说明　") + p)).ToArray());
        if (_found.All(p => p.Level == Level.Info)) _problems.Items.AddRange(["引擎每一行都认，没查出会白送的地方。下面几种查不到，要自己看：", .. PageGuard.Blind.Select(b => "　· " + b)]);
        _problems.ForeColor = _found.Any(p => p.Level == Level.Error) ? Color.Firebrick : _found.Any(p => p.Level == Level.Warning) ? Color.DarkGoldenrod : Color.SeaGreen;
    }
}
