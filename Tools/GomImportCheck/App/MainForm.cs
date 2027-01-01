using System.Diagnostics;

namespace GomImportCheck.App;

internal sealed class MainForm : Form
{
    private readonly TextBox _source = new() { Dock = DockStyle.Fill, PlaceholderText = "把 GOM 版本的服务端文件夹拖到这个窗口里" };
    private readonly TextBox _output = new() { Dock = DockStyle.Fill };
    private readonly TextBox _pictures = new() { Dock = DockStyle.Fill, PlaceholderText = "可以先空着。照报告里的单子导出 PNG 以后，再选这里" };
    private readonly Button _pickSource = MakeButton("选择…"), _pickOutput = MakeButton("选择…"), _pickPictures = MakeButton("选择…");
    private readonly Label _headline = new() { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 10, 0, 0) };
    private readonly Label _detail = new() { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 4, 0, 8) };
    private readonly ListView _list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, ShowItemToolTips = true };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Height = 6, Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 0 };
    private readonly Button _start = MakeButton("重新检查"), _openReport = MakeButton("看报告"), _openFolder = MakeButton("打开结果文件夹");
    private readonly Button _quickThis = MakeButton("一键转这个版本");
    private readonly TabControl _pages = new() { Dock = DockStyle.Fill };
    private readonly ImportPage _import = new() { Dock = DockStyle.Fill };
    private readonly QuickPage _quick = new() { Dock = DockStyle.Fill };
    private bool _busy;
    private string _report = "";
    private string _checkedVersion = "";

    public MainForm(string? start)
    {
        Text = "雄哥引擎 " + Program.Title;
        Font = new Font("Microsoft YaHei UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(860, 600);
        MinimumSize = new Size(700, 460);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        BuildLayout();

        // 第一页直接检查，另外两页拖入后只填路径，等用户点按钮。
        foreach (Control target in new Control[] { this, _import, _quick })
        {
            target.DragEnter += (_, e) => e.Effect = !_busy && !_import.Busy && !_quick.Busy && e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
            target.DragDrop += async (_, e) =>
            {
                if (e.Data?.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } paths) return;
                if (_busy || _import.Busy || _quick.Busy) return;
                if (_pages.SelectedIndex == 2) _quick.Version = paths[0];
                else if (_pages.SelectedIndex == 1) _import.Version = paths[0];
                else await ScanAsync(paths[0]);
            };
        }
        Shown += async (_, _) =>
        {
            Show("把版本文件夹拖进来就开始", "拖整个服务端文件夹最好（里面有 Mir200 和 Mud2），只拖 Mir200 或者 Envir 也行。原来的文件只读，不会改。");
            if (start != null) await ScanAsync(start);
        };
        _pages.Deselecting += (_, e) => { if (_quick.Busy) e.Cancel = true; };
        _pages.Selecting += (_, e) => { if (e.TabPageIndex == 2 && (_busy || _import.Busy)) e.Cancel = true; };
        FormClosing += (_, e) =>
        {
            if (_quick.Busy)
            {
                e.Cancel = true;
                _quick.WaitToClose();
                return;
            }
            e.Cancel = (_busy || _import.Busy) && MessageBox.Show(this, "还没做完，要关掉吗？正式服和原来的版本文件不受影响。", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes;
        };
    }

    private static Label MakeLabel(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 6, 3) };
    private static Button MakeButton(string text) => new() { Text = text, AutoSize = true, MinimumSize = new Size(96, 30), Margin = new Padding(6, 3, 0, 3) };

    private void BuildLayout()
    {
        var inputs = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        inputs.Controls.Add(MakeLabel("版本文件夹"), 0, 0);
        inputs.Controls.Add(_source, 1, 0);
        inputs.Controls.Add(_pickSource, 2, 0);
        inputs.Controls.Add(MakeLabel("结果放在"), 0, 1);
        inputs.Controls.Add(_output, 1, 1);
        inputs.Controls.Add(_pickOutput, 2, 1);
        inputs.Controls.Add(MakeLabel("导出的图片"), 0, 2);
        inputs.Controls.Add(_pictures, 1, 2);
        inputs.Controls.Add(_pickPictures, 2, 2);
        _headline.Font = new Font(Font.FontFamily, 14F, FontStyle.Bold);
        foreach (var (label, row) in new[] { (_headline, 3), (_detail, 4) })
        {
            inputs.Controls.Add(label, 0, row);
            inputs.SetColumnSpan(label, 3);
        }
        // 文字长了自动换行，不会伸到窗口外面
        inputs.SizeChanged += (_, _) => _headline.MaximumSize = _detail.MaximumSize = new Size(Math.Max(100, inputs.ClientSize.Width - 10), 0);

        _pickSource.Click += async (_, _) => { if (PickFolder(_source.Text) is { } path) await ScanAsync(path); };
        _pickOutput.Click += (_, _) => { if (PickFolder(Path.GetDirectoryName(_output.Text) ?? "") is { } path) _output.Text = Path.Combine(path, Path.GetFileName(Report.DefaultOutput(_source.Text.Length > 0 ? _source.Text : "版本"))); };
        _pictures.TextChanged += (_, _) => _import.Pictures = _pictures.Text.Trim().Trim('"');
        _pickPictures.Click += (_, _) => { if (PickFolder(_pictures.Text) is { } path) _pictures.Text = path; };
        _source.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await ScanAsync(_source.Text); } };
        _start.Click += async (_, _) => await ScanAsync(_source.Text);
        _openReport.Click += (_, _) => Open(_report);
        _openFolder.Click += (_, _) => Open(Path.GetDirectoryName(_report) ?? "");
        _quickThis.Click += (_, _) =>
        {
            _quick.Version = _checkedVersion;
            _pages.SelectedIndex = 2;
        };
        _openReport.Font = new Font(Font, FontStyle.Bold);
        _openReport.Enabled = _openFolder.Enabled = _quickThis.Enabled = false;

        foreach (var (title, width) in new[] { ("不支持的（影响大的在前面）", 220), ("次数", 60), ("文件", 60), ("原因", 460) }) _list.Columns.Add(title, LogicalToDeviceUnits(width));
        _list.Resize += (_, _) => _list.Columns[3].Width = Math.Max(120, _list.ClientSize.Width - _list.Columns[0].Width - _list.Columns[1].Width - _list.Columns[2].Width - 4);

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty };
        buttons.Controls.AddRange([_quickThis, _openReport, _openFolder, _start]);
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 1 };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.Controls.Add(_progress);
        bottom.Controls.Add(buttons);

        var check = new TabPage("1 检查") { Padding = new Padding(10), UseVisualStyleBackColor = true };
        check.Controls.Add(_list);
        check.Controls.Add(bottom);
        check.Controls.Add(inputs);
        var move = new TabPage("2 搬进引擎") { UseVisualStyleBackColor = true };
        move.Controls.Add(_import);
        var quick = new TabPage("3 一键转") { UseVisualStyleBackColor = true };
        quick.Controls.Add(_quick);
        _pages.TabPages.AddRange([check, move, quick]);
        Padding = new Padding(6);
        Controls.Add(_pages);
    }

    private void Show(string headline, string detail, Color? colour = null)
    {
        _headline.Text = headline;
        _headline.ForeColor = colour ?? SystemColors.ControlText;
        _detail.Text = detail;
    }

    private string? PickFolder(string current)
    {
        using var dialog = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = "选择文件夹" };
        if (Directory.Exists(current)) dialog.SelectedPath = current;
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.SelectedPath : null;
    }

    private string _suggested = "";

    private async Task ScanAsync(string source)
    {
        source = source.Trim().Trim('"');
        if (_busy || source.Length == 0) return;
        _source.Text = source;
        // 自己填过结果位置的不动；默认位置每次换一个新的，不盖掉上次的结果
        if (_output.Text.Trim().Length == 0 || _output.Text == _suggested || Directory.Exists(_output.Text)) _output.Text = _suggested = SafeDefault(source);
        string output = _output.Text.Trim().Trim('"'), pictures = _pictures.Text.Trim().Trim('"');

        _checkedVersion = "";
        Busy(true);
        _list.Items.Clear();
        _report = "";
        Show("正在检查…", "", null);
        var progress = new Progress<string>(text => { if (_busy) _detail.Text = text; });
        try
        {
            var (result, report) = await Task.Run(() =>
            {
                var scanned = Scanner.Scan(source, ((IProgress<string>)progress).Report, pictures);
                ((IProgress<string>)progress).Report("写报告…");
                return (scanned, Report.Write(scanned, output));
            });
            _report = report;
            _import.Version = source;
            _quick.Version = source;
            _checkedVersion = result.Checks.CanStart ? source : "";
            ShowResult(result);
        }
        catch (UserException error) { Show("没有检查成", error.Message, Color.Firebrick); }
        catch (Exception error)
        {
            Show("程序出错了", "把弹出来的内容发给 Claude。", Color.Firebrick);
            MessageBox.Show(this, "把下面的内容发给 Claude（Ctrl+C 可以复制）：\n\n" + error, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { Busy(false); }
    }

    private static string SafeDefault(string source)
    {
        try { return Report.DefaultOutput(source); }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException) { return ""; }
    }

    private void ShowResult(ScanResult r)
    {
        var (title, text) = Report.Conclusion(r);
        Color colour = !r.Checks.CanStart ? Color.Firebrick : r.Score >= 92 ? Color.SeaGreen : r.Score >= 80 ? Color.DarkGoldenrod : Color.Firebrick;
        Show(!r.Checks.CanStart || r.Findings.Count == 0 ? title : $"{r.Score}%　{title}", text + $"\n能直接跑 {r.Count(Outcome.Ok):N0}　已自动改好 {r.Count(Outcome.Auto):N0}　不支持 {r.Count(Outcome.No):N0}　加密文件 {r.Encrypted.Count}　找不到的东西 {r.Missing.Select(m => m.Name).Distinct().Count()}", colour);
        _list.BeginUpdate();
        foreach (var g in r.Groups.Where(g => g.Outcome == Outcome.No).Take(200))
            _list.Items.Add(new ListViewItem([g.Name + (g.Purpose.Length > 0 ? $"（{g.Purpose}）" : ""), g.Count.ToString("N0"), g.Files.ToString("N0"), g.Note]) { ToolTipText = g.Example });
        _list.EndUpdate();
    }

    private void Busy(bool busy)
    {
        _busy = busy;
        foreach (Control control in new Control[] { _source, _output, _pictures, _pickSource, _pickOutput, _pickPictures, _start }) control.Enabled = !busy;
        _openReport.Enabled = _openFolder.Enabled = !busy && _report.Length > 0;
        _quickThis.Enabled = !busy && _checkedVersion.Length > 0;
        _progress.MarqueeAnimationSpeed = busy ? 30 : 0;
        _progress.Visible = busy;
    }

    private void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { MessageBox.Show(this, "打不开：" + path + "\n" + error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}
