// SPDX-License-Identifier: GPL-3.0-only
namespace ScriptCheckup.App;

internal sealed class SpawnPage : UserControl
{
    private readonly TextBox _source = new() { Dock = DockStyle.Fill, PlaceholderText = "含 Server.MirDB 的服务端文件夹，可直接拖入" };
    private readonly TextBox _maps = new() { Dock = DockStyle.Fill, PlaceholderText = "默认用服务端下的 Maps，可另选地图目录" };
    private readonly Button _start = ButtonFor("开始体检"), _stop = ButtonFor("停止"), _export = ButtonFor("导出报告…");
    private readonly Label _status = new() { AutoSize = true, Dock = DockStyle.Fill, AutoEllipsis = false,
        Text = "只读世界库和地图。选中一行查看详细位置和建议。", Padding = new Padding(0, 6, 0, 6), UseMnemonic = false };
    private readonly ListView _list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false,
        HideSelection = false, ShowItemToolTips = true };
    private readonly TextBox _detail = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
        BackColor = SystemColors.Window, Dock = DockStyle.Bottom, Height = 110 };
    private readonly TableLayoutPanel _inputs = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
    private readonly NumericUpDown _minimum, _overlap, _space, _screen, _alerted, _visible, _gap, _beginner, _rows;
    private CancellationTokenSource? _cancel;
    private SpawnSummary? _result;
    private bool _closing;

    public bool Running => _cancel != null;
    public void SuggestFolder(string path) { if (string.IsNullOrWhiteSpace(_source.Text)) _source.Text = path; }
    public void CancelAndClose() { _closing = true; _cancel?.Cancel(); }

    private static Button ButtonFor(string text) => new() { AutoSize = true, Text = text, MinimumSize = new Size(80, 28) };
    private static Label LabelFor(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };

    public SpawnPage()
    {
        _inputs.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _inputs.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        void Folder(string title, TextBox field, int row)
        {
            var pick = ButtonFor("选择…");
            pick.Click += (_, _) =>
            {
                using var chooser = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = "选择" + title };
                if (Directory.Exists(field.Text)) chooser.SelectedPath = field.Text;
                if (chooser.ShowDialog(this) == DialogResult.OK) field.Text = chooser.SelectedPath;
            };
            field.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            field.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await ScanAsync(_source.Text); } };
            field.TextChanged += (_, _) => InvalidateResult();
            _inputs.Controls.Add(LabelFor(title), 0, row);
            _inputs.Controls.Add(field, 1, row);
            _inputs.Controls.Add(pick, 2, row);
        }
        Folder("服务端", _source, 0);
        Folder("地图目录", _maps, 1);

        var settings = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 6 };
        for (int i = 0; i < 3; i++)
        {
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        }
        int slot = 0;
        NumericUpDown Setting(string label, int value, int min, int max)
        {
            var number = new NumericUpDown { Minimum = min, Maximum = max, Value = value, Dock = DockStyle.Fill, Width = 76 };
            number.ValueChanged += (_, _) => InvalidateResult();
            int column = slot % 3 * 2, row = slot++ / 3;
            settings.Controls.Add(LabelFor(label), column, row);
            settings.Controls.Add(number, column + 1, row);
            return number;
        }
        var defaults = new SpawnLimits();
        _minimum = Setting("成堆只数", defaults.MinimumCount, 2, 100000);
        _overlap = Setting("重合百分比", defaults.OverlapPercent, 51, 100);
        _space = Setting("每只留格", defaults.CellsPerMonster, 1, 10000);
        _screen = Setting("一屏半径", defaults.ScreenRadius, 1, 100);
        _alerted = Setting("发现玩家只数", defaults.NoticeLimit, 1, 100000);
        _visible = Setting("一屏只数", defaults.ScreenLimit, 1, 100000);
        _gap = Setting("等级差", defaults.LevelGap, 1, 65535);
        _beginner = Setting("新手等级上限", defaults.BeginnerLevel, 1, 65535);
        _rows = Setting("列出前几条", defaults.MaxResults, 1, 50);
        _inputs.Controls.Add(settings, 0, 2);
        _inputs.SetColumnSpan(settings, 3);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        actions.Controls.AddRange([_start, _stop, _export]);
        var info = new Panel { Dock = DockStyle.Top, AutoSize = true };
        _status.Dock = DockStyle.Top;
        info.Controls.Add(_status);
        info.SizeChanged += (_, _) => _status.MaximumSize = new Size(Math.Max(120, info.ClientSize.Width - 6), 0);
        _start.Click += async (_, _) => await ScanAsync(_source.Text);
        _stop.Click += (_, _) => _cancel?.Cancel();
        _export.Click += (_, _) => Export();
        _export.Enabled = _stop.Enabled = false;
        foreach (var (title, width) in new[] { ("顺序", 56), ("地图和坐标", 255), ("类别", 100), ("只数", 72), ("问题", 440), ("建议", 370) })
            _list.Columns.Add(title, LogicalToDeviceUnits(width));
        _list.SelectedIndexChanged += (_, _) => Details();
        Controls.AddRange([_list, _detail, info, actions, _inputs]);
    }

    private void InvalidateResult()
    {
        if (_result == null) return;
        _result = null;
        _export.Enabled = false;
        _list.Items.Clear();
        _detail.Clear();
        _status.Text = "路径或设置有变化，请重新体检。";
    }

    private SpawnLimits Options() => new()
    {
        MinimumCount = (int)_minimum.Value, OverlapPercent = (int)_overlap.Value,
        CellsPerMonster = (int)_space.Value, ScreenRadius = (int)_screen.Value,
        NoticeLimit = (int)_alerted.Value, ScreenLimit = (int)_visible.Value,
        LevelGap = (int)_gap.Value, BeginnerLevel = (int)_beginner.Value, MaxResults = (int)_rows.Value
    };

    public async Task ScanAsync(string path)
    {
        if (Running) return;
        string source = path.Trim().Trim('"'), maps = _maps.Text.Trim().Trim('"');
        if (source.Length == 0) { _status.Text = "请先选择含有世界库的服务端文件夹。"; return; }
        _source.Text = source;
        InvalidateResult();
        var options = Options();
        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        _inputs.Enabled = _start.Enabled = false;
        _stop.Enabled = true;
        _status.Text = "开始读世界库…";
        IProgress<string> progress = new Progress<string>(text => { if (_cancel == cancel) _status.Text = text; });
        try
        {
            var result = await Task.Run(() => SpawnCheck.Scan(source, options, maps, progress.Report, cancel.Token));
            cancel.Token.ThrowIfCancellationRequested();
            _result = result;
            _status.Text = result.Caption + (result.Notes.Count > 0 ? "　有未核实的项目，见下方说明。" : "");
            int n = 0;
            foreach (var item in result.Issues)
                _list.Items.Add(new ListViewItem(new[] { (++n).ToString(), item.Where, item.Kind.ToString(), item.Count.ToString(),
                    item.Detail, item.Advice }) { Tag = item, ToolTipText = item.Detail + Environment.NewLine + item.Advice });
            if (_list.Items.Count != 0) _list.Items[0].Selected = true;
            Details();
            _export.Enabled = true;
        }
        catch (OperationCanceledException) { _status.Text = "已停止，未写入世界库。"; }
        catch (Exception ex) { _status.Text = "刷怪体检没有完成。" + ex.Message; }
        finally
        {
            _cancel = null;
            _inputs.Enabled = _start.Enabled = true;
            _stop.Enabled = false;
            if (_closing) FindForm()?.Close();
        }
    }

    private void Details()
    {
        if (_result == null) return;
        var lines = new List<string>();
        if (_list.SelectedItems.Count > 0 && _list.SelectedItems[0].Tag is SpawnIssue row)
            lines.AddRange([row.Where + "　" + row.Kind + "　" + row.Count + " 只", row.Detail, "建议　" + row.Advice]);
        lines.Add(_result.DestinationCaption);
        lines.AddRange(_result.Notes);
        _detail.Lines = lines.ToArray();
    }

    private void Export()
    {
        if (_result == null) return;
        using var dialog = new SaveFileDialog { Filter = "Markdown 报告|*.md", FileName = "刷怪体检_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".md",
            Title = "另存新报告，已有文件不会覆盖", OverwritePrompt = false };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { SpawnReport.Write(_result, dialog.FileName); _status.Text = "已导出到 " + dialog.FileName; }
        catch (Exception ex) { _status.Text = "导出失败，请用新文件名。" + ex.Message; }
    }
}