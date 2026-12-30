// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;

namespace ScriptCheckup.App;

internal sealed class MainForm : Form
{
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly SpawnPage _spawns = new() { Dock = DockStyle.Fill };
    private readonly TextBox _source = new() { Dock = DockStyle.Fill, PlaceholderText = "把服务端文件夹拖到这个窗口里" };
    private readonly Button _pick = MakeButton("选择…"), _start = MakeButton("重新检查");
    private readonly Label _headline = new() { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 10, 0, 0) };
    private readonly Label _detail = new() { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 4, 0, 6) };
    private readonly Dictionary<Severity, CheckBox> _filters = Enum.GetValues<Severity>().ToDictionary(s => s, s => new CheckBox { Text = s.ToString(), AutoSize = true, Checked = s != Severity.提醒, Margin = new Padding(0, 4, 16, 4) });
    private readonly TextBox _find = new() { Width = 220, PlaceholderText = "只看文件名或问题里有这些字的" };
    private readonly ListView _list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, ShowItemToolTips = true };
    private readonly TextBox _about = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Height = 6, Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 0 };
    private readonly Button _openFile = MakeButton("打开这个文件"), _repair = MakeButton("改格式毛病…"), _openReport = MakeButton("看网页报告"), _export = MakeButton("导出网页报告…");
    private ScanResult? _result;
    private List<Finding> _shown = [];
    private bool _busy;
    private int _sort;

    public MainForm(string? start)
    {
        Text = "雄哥引擎 " + Program.Title;
        Font = new Font("Microsoft YaHei UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1000, 680);
        MinimumSize = new Size(760, 520);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        BuildLayout();
        DragEnter += (_, e) => e.Effect = !_busy && !_spawns.Running && e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += async (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } paths) return;
            if (_tabs.SelectedIndex == 1) await _spawns.ScanAsync(paths[0]);
            else await ScanAsync(paths[0]);
        };
        _tabs.Selecting += (_, e) => e.Cancel = _busy || _spawns.Running;
        _tabs.SelectedIndexChanged += (_, _) => { if (_tabs.SelectedIndex == 1) _spawns.SuggestFolder(_source.Text); };
        FormClosing += (_, e) =>
        {
            if (!_spawns.Running) return;
            e.Cancel = true;
            _spawns.CancelAndClose();
        };
        Shown += async (_, _) =>
        {
            Show("把服务端文件夹拖进来就开始", "就是里面有 Envir 的那个文件夹。只看不改，正在开着的服务端也能查。");
            if (start != null) await ScanAsync(start);
        };
    }

    private static Label MakeLabel(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 6, 3) };
    private static Button MakeButton(string text) => new() { Text = text, AutoSize = true, MinimumSize = new Size(96, 30), Margin = new Padding(6, 3, 0, 3) };

    private void BuildLayout()
    {
        var top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4 };
        foreach (var style in new[] { new ColumnStyle(SizeType.AutoSize), new ColumnStyle(SizeType.Percent, 100), new ColumnStyle(SizeType.AutoSize), new ColumnStyle(SizeType.AutoSize) }) top.ColumnStyles.Add(style);
        top.Controls.Add(MakeLabel("服务端文件夹"), 0, 0);
        top.Controls.Add(_source, 1, 0);
        top.Controls.Add(_pick, 2, 0);
        top.Controls.Add(_start, 3, 0);
        _source.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _headline.Font = new Font(Font.FontFamily, 14F, FontStyle.Bold);
        var filters = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
        filters.Controls.Add(MakeLabel("只看"));
        foreach (var (severity, box) in _filters)
        {
            box.ForeColor = Colour(severity);
            box.CheckedChanged += (_, _) => Fill();
            filters.Controls.Add(box);
        }
        filters.Controls.Add(_find);
        int row = 1;
        foreach (Control control in new Control[] { _headline, _detail, filters }) { top.Controls.Add(control, 0, row++); top.SetColumnSpan(control, 4); }
        // 文字长了自动换行，不会伸到窗口外面
        top.SizeChanged += (_, _) => _headline.MaximumSize = _detail.MaximumSize = new Size(Math.Max(100, top.ClientSize.Width - 10), 0);

        foreach (var (title, width) in new[] { ("程度", 52), ("文件", 250), ("行", 52), ("问题", 230), ("那一行写的", 380) }) _list.Columns.Add(title, LogicalToDeviceUnits(width));
        _list.Resize += (_, _) => _list.Columns[4].Width = Math.Max(160, _list.ClientSize.Width - _list.Columns.Cast<ColumnHeader>().Take(4).Sum(c => c.Width) - 4);
        _list.SelectedIndexChanged += (_, _) => About();
        _list.DoubleClick += (_, _) => OpenFile();
        _list.ColumnClick += (_, e) => { _sort = e.Column; Fill(); };
        _find.TextChanged += (_, _) => Fill();

        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 1 };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, LogicalToDeviceUnits(118)));
        bottom.Controls.Add(_about);
        bottom.Controls.Add(_progress);
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty };
        buttons.Controls.AddRange([_openReport, _export, _repair, _openFile]);
        bottom.Controls.Add(buttons);
        _openReport.Font = new Font(Font, FontStyle.Bold);

        _pick.Click += async (_, _) => { if (PickFolder(_source.Text) is { } path) await ScanAsync(path); };
        _start.Click += async (_, _) => await ScanAsync(_source.Text);
        _source.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await ScanAsync(_source.Text); } };
        _openFile.Click += (_, _) => OpenFile();
        _openReport.Click += (_, _) => ShowReport();
        _export.Click += (_, _) => Export();
        _repair.Click += async (_, _) => await RepairAsync();

        var scripts = new TabPage("脚本体检") { Padding = new Padding(10) };
        scripts.Controls.AddRange([_list, bottom, top]);
        var spawns = new TabPage("刷怪体检") { Padding = new Padding(10) };
        spawns.Controls.Add(_spawns);
        _tabs.TabPages.AddRange([scripts, spawns]);
        Controls.Add(_tabs);
        Busy(false);
    }

    private static Color Colour(Severity severity) => severity switch
    {
        Severity.严重 => Color.Firebrick, Severity.重要 => Color.FromArgb(180, 83, 9), Severity.一般 => Color.FromArgb(31, 95, 168), _ => Color.DimGray,
    };

    private void Show(string headline, string detail, Color? colour = null)
    {
        _headline.Text = headline;
        _headline.ForeColor = colour ?? SystemColors.ControlText;
        _detail.Text = detail;
    }

    private string? PickFolder(string current)
    {
        using var dialog = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = "选择服务端文件夹" };
        if (Directory.Exists(current)) dialog.SelectedPath = current;
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.SelectedPath : null;
    }

    private async Task ScanAsync(string source)
    {
        source = source.Trim().Trim('"');
        if (_busy || source.Length == 0) return;
        _source.Text = source;
        _result = null;
        Fill();
        Busy(true);
        Show("正在检查…", "");
        var progress = new Progress<string>(text => { if (_busy) _detail.Text = text; });
        try
        {
            _result = await Task.Run(() => Scanner.Scan(source, ((IProgress<string>)progress).Report));
            var (title, text) = Report.Conclusion(_result);
            var worst = _result.Findings.Count == 0 ? Severity.提醒 : _result.Findings.Min(f => f.Severity);
            Show(title, text + $"　　看了 {_result.Files:N0} 个文件、{_result.Lines:N0} 行，{_result.Took.TotalSeconds:0.0} 秒" + string.Concat(_result.Notes.Select(n => "\n" + n)), worst == Severity.提醒 ? Color.SeaGreen : Colour(worst));
            foreach (var (severity, box) in _filters) box.Text = $"{severity} {_result.Count(severity)}";
        }
        catch (UserException error) { Show("没有检查成", error.Message, Color.Firebrick); }
        catch (Exception error)
        {
            Show("程序出错了", "把弹出来的内容发给 Claude。", Color.Firebrick);
            MessageBox.Show(this, "把下面的内容发给 Claude（Ctrl+C 可以复制）：\n\n" + error, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { Busy(false); }
        Fill();
    }

    private void Fill()
    {
        string find = _find.Text.Trim();
        var rows = (_result?.Findings ?? []).Where(f => _filters[f.Severity].Checked && (find.Length == 0 || $"{f.File} {f.Title} {f.Text} {f.What}".Contains(find, StringComparison.OrdinalIgnoreCase)));
        _shown = (_sort switch
        {
            1 or 2 => rows.OrderBy(f => f.File, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Line),
            3 => rows.OrderBy(f => f.Title).ThenBy(f => f.File).ThenBy(f => f.Line),
            4 => rows.OrderBy(f => f.Text, StringComparer.OrdinalIgnoreCase),
            _ => rows,
        }).ToList();
        _list.BeginUpdate();
        _list.Items.Clear();
        _list.Items.AddRange(_shown.Select(f =>
        {
            var item = new ListViewItem([f.Severity.ToString(), Short(f.File), f.Line > 0 ? f.Line.ToString() : "", f.Title, f.Text.Replace("\t", "→")]) { UseItemStyleForSubItems = false, ToolTipText = f.File };
            item.SubItems[0].ForeColor = Colour(f.Severity);
            return item;
        }).ToArray());
        _list.EndUpdate();
        if (_list.Items.Count > 0) _list.Items[0].Selected = true;
        About();
    }

    private static string Short(string file) => file.StartsWith("Envir\\") ? file[6..] : file;

    private Finding? Selected => _list.SelectedIndices.Count > 0 ? _shown[_list.SelectedIndices[0]] : null;

    private void About()
    {
        if (Selected is { } f)
            _about.Text = $"{f.File}{(f.Line > 0 ? $"　第 {f.Line} 行" : "")}{(f.Page.Length > 0 ? "　" + f.Page : "")}\r\n{(f.Text.Length > 0 ? f.Text + "\r\n" : "")}\r\n会怎样：{f.What}\r\n怎么改：{f.Fix}";
        else
            _about.Text = _result == null ? "" : _shown.Count == 0 && _result.Findings.Count > 0 ? "上面勾选的这几类里没有东西，勾上别的再看。"
                : "没查出问题，不等于一定没有问题。工具查不到的：\r\n" + string.Join("\r\n", Limits.All.Select(l => $"・{l.What}：{l.Why}"));
        _openFile.Enabled = Selected != null && !_busy;
    }

    private void Busy(bool busy)
    {
        _busy = busy;
        foreach (Control control in new Control[] { _source, _pick, _start }) control.Enabled = !busy;
        _openReport.Enabled = _export.Enabled = !busy && _result != null;
        _repair.Enabled = !busy && _result?.Findings.Any(Fixer.Can) == true;
        _progress.MarqueeAnimationSpeed = busy ? 30 : 0;
        _progress.Visible = busy;
        About();
    }

    /// <summary>装了 Notepad++ 就直接跳到那一行，没装就用系统默认的打开。</summary>
    private void OpenFile()
    {
        if (_result == null || Selected is not { } f) return;
        string path = Path.Combine(_result.Envir, Short(f.File));
        string? editor = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }
            .Select(p => Path.Combine(Environment.GetFolderPath(p), "Notepad++", "notepad++.exe")).FirstOrDefault(File.Exists);
        if (editor == null) { Start(path); return; }
        var start = new ProcessStartInfo(editor);
        start.ArgumentList.Add("-n" + Math.Max(1, f.Line));
        start.ArgumentList.Add(path);
        try { Process.Start(start); }
        catch (System.ComponentModel.Win32Exception) { Start(path); }
    }

    private void ShowReport()
    {
        if (_result == null) return;
        try { Start(Report.Write(_result, Path.Combine(Path.GetTempPath(), "雄哥引擎脚本体检报告.html"))); }
        catch (UserException error) { MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void Export()
    {
        if (_result == null) return;
        string suggested = Report.DefaultOutput(_result.Server);
        using var dialog = new SaveFileDialog { Filter = "网页报告|*.html", FileName = Path.GetFileName(suggested), InitialDirectory = Path.GetDirectoryName(suggested), Title = "网页报告存到哪里" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { Start(Report.Write(_result, dialog.FileName)); }
        catch (UserException error) { MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private async Task RepairAsync()
    {
        if (_result == null) return;
        try
        {
            var changes = Fixer.Preview(_result);
            if (changes.Count == 0) { MessageBox.Show(this, "文件已经和检查的时候不一样了，点「重新检查」再看。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            using var ask = new RepairDialog(changes);
            if (ask.ShowDialog(this) != DialogResult.OK) return;
            string backup = Fixer.Apply(_result);
            MessageBox.Show(this, $"改好了 {changes.Count(c => !c.Example)} 处。原来的文件备份在：\n{backup}\n\n到 M2 里重新加载脚本才会生效。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            await ScanAsync(_source.Text);
        }
        catch (UserException error) { MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void Start(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { MessageBox.Show(this, "打不开：" + path + "\n" + error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}