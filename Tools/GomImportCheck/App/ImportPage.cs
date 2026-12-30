using System.Diagnostics;
using GomImportCheck.Import;

namespace GomImportCheck.App;

/// <summary>第二页：搬进引擎。先试搬看报告，再正式搬出一个测试服。</summary>
internal sealed class ImportPage : UserControl
{
    private static readonly string Remembered = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "雄哥引擎", "GOM版本导入_服务端位置.txt");
    private readonly TextBox _version = new() { Dock = DockStyle.Fill, PlaceholderText = "把 GOM 版本的服务端文件夹拖到这里" };
    private readonly TextBox _server = new() { Dock = DockStyle.Fill, PlaceholderText = "雄哥引擎服务端程序所在的文件夹（里面有 Server.MirDB），只读，不会改" };
    private readonly TextBox _output = new() { Dock = DockStyle.Fill };
    private readonly RadioButton _fresh = new() { Text = "开新区：地图、NPC、刷怪全部用这个版本的（推荐）", AutoSize = true, Checked = true };
    private readonly RadioButton _keep = new() { Text = "加进现有的世界：同名地图跳过", AutoSize = true };
    private readonly CheckBox _items = new() { Text = "物品", AutoSize = true }, _monsters = new() { Text = "怪物", AutoSize = true }, _magics = new() { Text = "技能", AutoSize = true };
    private readonly CheckBox _shanda = new() { Text = "用盛大编号", AutoSize = true };
    private readonly Label _headline = new() { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 10, 0, 0) };
    private readonly Label _detail = new() { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 4, 0, 8) };
    private readonly ListView _list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, ShowItemToolTips = true };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Height = 6, Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 0, Visible = false };
    private readonly Button _trial = Make("① 试搬"), _real = Make("② 正式搬"), _tables = Make("打开对照表"), _report = Make("看报告"), _folder = Make("打开测试服");
    private readonly List<Control> _inputs = [];
    private readonly ComboBox _starts = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly Label _startLabel = Caption("备用出生点");
    private string _suggested = "", _reportPath = "", _testServer = "";

    public bool Busy { get; private set; }
    public string Version { set { if (!Busy && value.Length > 0 && _version.Text != value) { _version.Text = value; Suggest(); } } }

    /// <summary>第一页选的“导出的图片”，搬的时候一起用。</summary>
    public string Pictures { get; set; } = "";

    private static Button Make(string text) => new() { Text = text, AutoSize = true, MinimumSize = new Size(96, 30), Margin = new Padding(6, 3, 0, 3) };

    public ImportPage()
    {
        Padding = new Padding(10);
        AllowDrop = true;
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        void Row(int row, string label, TextBox box, Action picked)
        {
            var pick = Make("选择…");
            pick.Click += (_, _) => { if (Pick(box.Text) is { } path) { box.Text = path; picked(); } };
            grid.Controls.Add(Caption(label), 0, row);
            grid.Controls.Add(box, 1, row);
            grid.Controls.Add(pick, 2, row);
            _inputs.AddRange([box, pick]);
        }
        Row(0, "GOM 版本", _version, Suggest);
        Row(1, "雄哥服务端", _server, () => { });
        Row(2, "结果放在", _output, () => { });
        FlowLayoutPanel Line(params Control[] controls)
        {
            var line = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
            line.Controls.AddRange(controls);
            _inputs.AddRange(controls);
            return line;
        }
        grid.Controls.Add(Caption("搬法"), 0, 3);
        grid.Controls.Add(Line(_fresh, _keep), 1, 3);
        grid.Controls.Add(Caption("同名的"), 0, 4);
        grid.Controls.Add(Line(Caption("默认跳过。改用版本的数值："), _items, _monsters, _magics), 1, 4);
        grid.Controls.Add(Caption("外观"), 0, 5);
        grid.Controls.Add(Line(_shanda, Caption("原编号加 20000，需要客户端有对应图库")), 1, 5);
        grid.Controls.Add(_startLabel, 0, 8);
        grid.Controls.Add(_starts, 1, 8);
        grid.SetColumnSpan(_starts, 2);
        ShowChoices(null);
        _version.TextChanged += (_, _) => ShowChoices(null);
        _server.TextChanged += (_, _) => ShowChoices(null);
        _keep.CheckedChanged += (_, _) => ShowChoices(null);
        _inputs.Add(_starts);
        _headline.Font = new Font("Microsoft YaHei UI", 14F, FontStyle.Bold);
        foreach (var (label, row) in new[] { (_headline, 6), (_detail, 7) }) { grid.Controls.Add(label, 0, row); grid.SetColumnSpan(label, 3); }
        grid.SizeChanged += (_, _) => _headline.MaximumSize = _detail.MaximumSize = new Size(Math.Max(100, grid.ClientSize.Width - 10), 0);

        foreach (var (title, width) in new[] { ("内容", 110), ("版本里", 70), ("新加", 70), ("改用版本的", 90), ("同名跳过", 80), ("搬不了", 70), ("搬完后", 70), ("说明", 240) }) _list.Columns.Add(title, LogicalToDeviceUnits(width));
        _list.Resize += (_, _) => _list.Columns[7].Width = Math.Max(120, _list.ClientSize.Width - Enumerable.Range(0, 7).Sum(i => _list.Columns[i].Width) - 4);

        _trial.Font = _real.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        _trial.Click += async (_, _) => await RunAsync(true);
        _real.Click += async (_, _) => await RunAsync(false);
        _tables.Click += (_, _) => Open(Path.Combine(_output.Text.Trim(), "对照表"));
        _report.Click += (_, _) => Open(_reportPath);
        _folder.Click += (_, _) => Open(_testServer);
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty };
        buttons.Controls.AddRange([_folder, _report, _tables, _real, _trial]);
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 1 };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.Controls.Add(_progress);
        bottom.Controls.Add(buttons);
        Controls.Add(_list);
        Controls.Add(bottom);
        Controls.Add(grid);

        try { if (File.Exists(Remembered)) _server.Text = File.ReadAllText(Remembered).Trim(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* 记不住位置不影响用 */ }
        Say("先点“试搬”，只出报告，什么都不写", "试搬没问题再点“正式搬”：会另外新建一个测试服，搬完自动试开一次。正式服和原来的版本都只读。");
        Enable();
    }

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 6, 3) };

    private void Suggest()
    {
        if (_version.Text.Trim().Length == 0 || _output.Text.Trim().Length > 0 && _output.Text != _suggested) return;
        try { _output.Text = _suggested = ImportReport.DefaultOutput(_version.Text); }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException) { }
    }

    private void Say(string headline, string detail, Color? colour = null) => (_headline.Text, _headline.ForeColor, _detail.Text) = (headline, colour ?? SystemColors.ControlText, detail);

    private string? Pick(string current)
    {
        using var dialog = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = "选择文件夹" };
        if (Directory.Exists(current)) dialog.SelectedPath = current;
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.SelectedPath : null;
    }

    private void ShowChoices(ImportChecks? checks)
    {
        _starts.Items.Clear();
        _startLabel.Visible = _starts.Visible = checks?.Choices.Count > 0;
        if (checks == null || checks.Choices.Count == 0) return;
        _starts.Items.AddRange(checks.Choices.Cast<object>().ToArray());
        _startLabel.Text = checks.MultipleStarts ? "新角色出生点" : "备用出生点";
        if (!checks.MultipleStarts) _starts.Items.Add("不采用建议，保留原来的设置");
        _starts.SelectedItem = checks.Applied ?? checks.Choices[0];
    }

    private ImportOptions ReadOptions(bool trial) => new()
    {
        Version = _version.Text, Server = _server.Text, Output = _output.Text, Trial = trial, KeepWorld = _keep.Checked,
        Pictures = Pictures, UseShandaNumbers = _shanda.Checked, SelectedStart = _starts.SelectedItem as StartChoice,
        UseGom = [.. new[] { _items, _monsters, _magics }.Where(c => c.Checked).Select(c => c.Text)],
    };

    private async Task RunAsync(bool trial)
    {
        if (Busy) return;
        Suggest();
        var options = ReadOptions(trial);
        if (_version.Text.Trim().Length == 0 || _output.Text.Trim().Length == 0) { Say("还没选 GOM 版本", "把版本的服务端文件夹拖进来，或者点“选择”。", Color.Firebrick); return; }
        Busy = true;
        (_reportPath, _testServer) = ("", "");
        _list.Items.Clear();
        Enable();
        Say(trial ? "正在试搬…" : "正在搬…", "");
        IProgress<string> progress = new Progress<string>(text => { if (Busy) _detail.Text = text; });
        try
        {
            var result = await Task.Run(() =>
            {
                var moved = Importer.Run(options, progress.Report);
                if (moved.TestServer.Length > 0) moved.Start = TrialStart.Run(moved.TestServer, (Environment.ProcessPath!, []), progress.Report);
                ImportReport.Write(moved);
                return moved;
            });
            (_reportPath, _testServer) = (result.Report, result.TestServer);
            ShowChoices(result.Checks);
            var (title, text, good) = ImportReport.Conclusion(result);
            Say(title, text, good ? Color.SeaGreen : Color.Firebrick);
            foreach (var t in result.Tallies) _list.Items.Add(new ListViewItem([t.Kind, $"{t.InVersion:N0}", $"{t.Added:N0}", $"{t.Replaced:N0}", $"{t.Skipped:N0}", $"{t.Failed:N0}", $"{t.After:N0}", t.Note]) { ToolTipText = t.Note });
            try { Directory.CreateDirectory(Path.GetDirectoryName(Remembered)!); File.WriteAllText(Remembered, result.Options.Server); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        catch (UserException error) { Say("没有搬成", error.Message, Color.Firebrick); }
        catch (Exception error)
        {
            Say("程序出错了", "把弹出来的内容发给 Claude。正式服没有动。", Color.Firebrick);
            MessageBox.Show(this, "把下面的内容发给 Claude（Ctrl+C 可以复制）：\n\n" + error, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { Busy = false; Enable(); }
    }

    private void Enable()
    {
        foreach (var control in _inputs) control.Enabled = !Busy;
        _trial.Enabled = _real.Enabled = !Busy;
        _report.Enabled = _tables.Enabled = !Busy && _reportPath.Length > 0;
        _folder.Enabled = !Busy && _testServer.Length > 0;
        _progress.MarqueeAnimationSpeed = Busy ? 30 : 0;
        _progress.Visible = Busy;
    }

    private void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { MessageBox.Show(this, "打不开：" + path + "\n" + error.Message, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}
