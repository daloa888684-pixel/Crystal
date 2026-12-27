// SPDX-License-Identifier: GPL-3.0-only
namespace StatTool.App;

/// <summary>几个到处用的小控件写法。尺寸都按 96 DPI 写，窗口会自动放大。</summary>
internal static class Ui
{
    public static readonly Color Orange = Color.FromArgb(170, 90, 0);

    public static Label Label(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 3, 3) };
    public static Label Note(string text = "") => new() { Text = text, AutoSize = true, Margin = new Padding(3, 6, 3, 6), ForeColor = SystemColors.GrayText };
    public static Button Button(string text, EventHandler click, bool main = false)
    {
        var button = new Button { Text = text, AutoSize = true, MinimumSize = new Size(88, 30), Margin = new Padding(3, 3, 6, 3) };
        if (main) button.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        button.Click += click;
        return button;
    }
    public static TextBox Box(int width, string hint = "") => new() { Width = width, PlaceholderText = hint, Anchor = AnchorStyles.Left };
    public static NumericUpDown Number(decimal value, decimal low, decimal high, int width = 80, int places = 0) =>
        new() { Minimum = low, Maximum = high, Value = value, Width = width, DecimalPlaces = places, Anchor = AnchorStyles.Left, ThousandsSeparator = high > 10000 };
    public static ComboBox Pick(int width, params object[] choices)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, Anchor = AnchorStyles.Left };
        box.Items.AddRange(choices);
        if (choices.Length > 0) box.SelectedIndex = 0;
        return box;
    }
    public static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, WrapContents = true, Margin = Padding.Empty };
        row.Controls.AddRange(controls);
        return row;
    }
    /// <summary>从上往下排，fill 占满剩下的地方。</summary>
    public static TableLayoutPanel Stack(Control fill, params Control[] rows)
    {
        var stack = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(4) };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var row in rows)
        {
            stack.RowStyles.Add(row == fill ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(row, 0, stack.RowStyles.Count - 1); // 写明第几行，有的行会先藏起来
        }
        fill.Dock = DockStyle.Fill;
        return stack;
    }
    /// <summary>文字太长时在窗口里换行。</summary>
    public static void WrapIn(this Label label, Control parent) => parent.SizeChanged += (_, _) => label.MaximumSize = new Size(Math.Max(120, parent.ClientSize.Width - 16), 0);
}

/// <summary>一张表。几千行也不卡；点标题排序；Ctrl+C 复制选中的行。</summary>
internal sealed class Grid<T> : ListView where T : class
{
    private readonly (string Title, int Width, Func<T, string> Text, Func<T, IComparable>? Key)[] _columns;
    private List<T> _rows = [];
    private int _sorted = -1;
    private bool _down;
    private T? _wanted;
    public Func<T, Color?>? Colour { get; set; }
    public event Action<T>? Chosen;

    public Grid(params (string, int, Func<T, string>, Func<T, IComparable>?)[] columns)
    {
        _columns = columns;
        View = View.Details;
        VirtualMode = FullRowSelect = ShowItemToolTips = true;
        HideSelection = false;
        DoubleBuffered = true;
        foreach (var (title, _, _, _) in columns) Columns.Add(title);
        RetrieveVirtualItem += (_, e) =>
        {
            var row = _rows[e.ItemIndex];
            e.Item = new ListViewItem(_columns.Select(c => c.Text(row)).ToArray());
            e.Item.ToolTipText = string.Join("\n", _columns.Select((c, i) => c.Title + "：" + e.Item.SubItems[i].Text));
            if (Colour?.Invoke(row) is { } colour) e.Item.ForeColor = colour;
        };
        ColumnClick += (_, e) => { _down = _sorted == e.Column && !_down; _sorted = e.Column; SortRows(); };
        ItemActivate += (_, _) => { if (Picked.FirstOrDefault() is { } row) Chosen?.Invoke(row); };
        KeyDown += (_, e) =>
        {
            if (e is not { Control: true, KeyCode: Keys.C } || Picked.Count == 0) return;
            Clipboard.SetText(string.Join("\r\n", Picked.Select(row => string.Join("\t", _columns.Select(c => c.Text(row))))));
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        for (int i = 0; i < _columns.Length; i++) Columns[i].Width = LogicalToDeviceUnits(_columns[i].Width);
        // 这一页还没打开过时选的行，等控件真的建好再选一次
        if (_wanted is { } row) BeginInvoke(() => Pick(row));
    }

    public IReadOnlyList<T> Rows => _rows;
    public List<T> Picked => SelectedIndices.Cast<int>().Where(i => i < _rows.Count).Select(i => _rows[i]).ToList();

    public void Show(IEnumerable<T> rows)
    {
        SelectedIndices.Clear();
        _rows = rows.ToList();
        _sorted = -1;
        VirtualListSize = _rows.Count;
        if (_rows.Count > 0) EnsureVisible(0);
        Invalidate();
    }

    public void Pick(T row)
    {
        int at = _rows.IndexOf(row);
        _wanted = IsHandleCreated ? null : row;
        if (at < 0 || !IsHandleCreated) return;
        SelectedIndices.Clear();
        SelectedIndices.Add(at);
        EnsureVisible(at);
    }

    private void SortRows()
    {
        var column = _columns[_sorted];
        SelectedIndices.Clear();
        _rows = (column.Key != null
            ? _down ? _rows.OrderByDescending(column.Key) : _rows.OrderBy(column.Key)
            : _down ? _rows.OrderByDescending(column.Text, StringComparer.CurrentCulture) : _rows.OrderBy(column.Text, StringComparer.CurrentCulture)).ToList();
        Invalidate();
    }
}
