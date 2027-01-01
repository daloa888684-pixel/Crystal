using System.Diagnostics;
using GomImportCheck;

namespace ArrivalCheck.App;

internal sealed class MainForm : Form
{
    private readonly TabControl _pages = new() { Dock = DockStyle.Fill };
    private readonly TextBox _source = new() { Dock = DockStyle.Fill, PlaceholderText = "把解压好的版本文件夹拖到这个窗口里" };
    private readonly ComboBox _kind = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    private readonly Button _pick = MakeButton("选择…"), _start = MakeButton("重新清点"), _open = MakeButton("看报告"), _folder = MakeButton("打开结果文件夹"), _copy = MakeButton("复制给卖家的话");
    private readonly Label _headline = new() { AutoSize = true, Padding = new Padding(0, 10, 0, 0) }, _detail = new() { AutoSize = true, Padding = new Padding(0, 4, 0, 8) };
    private readonly ListView _list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, ShowItemToolTips = true };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Height = 6, Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 0, Visible = false };
    private readonly TextBox _listing = new() { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, AcceptsReturn = true, MaxLength = 0 };
    private readonly Button _blank = MakeButton("出一张空白的"), _compare = MakeButton("对一下");
    private bool _busy;
    private string _report = "", _message = "";

    public MainForm(string? start)
    {
        Text = "雄哥引擎 " + Program.Title;
        Font = new Font("Microsoft YaHei UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(860, 600);
        MinimumSize = new Size(680, 460);
        StartPosition = FormStartPosition.CenterScreen;
        Padding = new Padding(6);
        _kind.Items.AddRange(["整套版本（服务端、补丁、配置器）", "只要界面（补丁和配置器）"]);
        _kind.SelectedIndex = 0;
        var check = new TabPage("1 到货清点") { Padding = new Padding(10), UseVisualStyleBackColor = true };
        var before = new TabPage("2 付钱前对照") { Padding = new Padding(10), UseVisualStyleBackColor = true };
        BuildCheck(check);
        BuildBefore(before);
        _pages.TabPages.AddRange([check, before]);
        Controls.Add(_pages);

        // 文本框自己会接住拖进来的东西，要一起接管
        foreach (Control target in new Control[] { this, _pages, check, before, _source, _listing, _list })
        {
            target.AllowDrop = true;
            target.DragEnter += (_, e) => e.Effect = !_busy && e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
            target.DragDrop += async (_, e) => { if (!_busy && e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths) await Take(paths[0]); };
        }
        Shown += async (_, _) =>
        {
            Show("把版本文件夹拖进来就开始", "先解压，再拖最外面那个文件夹，服务端、补丁、配置器都在里面最好。全程只读，里面的程序一个都不会运行。");
            if (start != null) await Take(start);
        };
        FormClosing += (_, e) => e.Cancel = _busy && MessageBox.Show(this, "还没清点完，要关掉吗？版本里的文件不受影响。", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes;
    }

    private static Button MakeButton(string text) => new() { Text = text, AutoSize = true, MinimumSize = new Size(96, 30), Margin = new Padding(6, 3, 0, 3) };
    private static Label MakeLabel(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 6, 3) };

    private static TableLayoutPanel Table(DockStyle dock)
    {
        var table = new TableLayoutPanel { Dock = dock, AutoSize = true, ColumnCount = 3 };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        return table;
    }

    private void BuildCheck(TabPage page)
    {
        var top = Table(DockStyle.Top);
        top.Controls.Add(MakeLabel("版本文件夹"), 0, 0);
        top.Controls.Add(_source, 1, 0);
        top.Controls.Add(_pick, 2, 0);
        top.Controls.Add(MakeLabel("我买的是"), 0, 1);
        top.Controls.Add(_kind, 1, 1);
        _headline.Font = new Font(Font.FontFamily, 14F, FontStyle.Bold);
        foreach (var (label, row) in new[] { (_headline, 2), (_detail, 3) }) { top.Controls.Add(label, 0, row); top.SetColumnSpan(label, 3); }
        top.SizeChanged += (_, _) => _headline.MaximumSize = _detail.MaximumSize = new Size(Math.Max(100, top.ClientSize.Width - 10), 0);

        foreach (var (title, width) in new[] { ("", 64), ("看什么", 150), ("结果", 600) }) _list.Columns.Add(title, LogicalToDeviceUnits(width));
        _list.Resize += (_, _) => _list.Columns[2].Width = Math.Max(160, _list.ClientSize.Width - _list.Columns[0].Width - _list.Columns[1].Width - 4);

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty };
        _open.Font = new Font(Font, FontStyle.Bold);
        buttons.Controls.AddRange([_open, _copy, _folder, _start]);
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 1 };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.Controls.Add(_progress);
        bottom.Controls.Add(buttons);
        page.Controls.Add(_list);
        page.Controls.Add(bottom);
        page.Controls.Add(top);

        _pick.Click += async (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = "选择版本文件夹" };
            if (Directory.Exists(_source.Text)) dialog.SelectedPath = _source.Text;
            if (dialog.ShowDialog(this) == DialogResult.OK) await CheckAsync(dialog.SelectedPath);
        };
        _source.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await CheckAsync(_source.Text); } };
        _start.Click += async (_, _) => await CheckAsync(_source.Text);
        _open.Click += (_, _) => Open(_report);
        _folder.Click += (_, _) => Open(Path.GetDirectoryName(_report) ?? "");
        _copy.Click += (_, _) => { try { Clipboard.SetText(_message); _copy.Text = "复制好了"; } catch (System.Runtime.InteropServices.ExternalException) { MessageBox.Show(this, "剪贴板被别的程序占着，再点一次。报告最下面也有这段话。", Text); } };
        _open.Enabled = _folder.Enabled = _copy.Enabled = false;
    }

    private void BuildBefore(TabPage page)
    {
        var hint = new Label { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 4, 0, 10), Text = "卖家给的文件清单贴在这里，一行一个。只有截图的，看着打几个名字也行。清单文件、没解开的 zip 可以直接拖进来。\n什么都没有，就点“出一张空白的”，对着截图自己打勾。" };
        page.SizeChanged += (_, _) => hint.MaximumSize = new Size(Math.Max(100, page.ClientSize.Width - 24), 0);
        _listing.Font = new Font("Consolas", 10F);
        _listing.PlaceholderText = @"Mir200\Envir\MapInfo.txt";
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty };
        _compare.Font = new Font(Font, FontStyle.Bold);
        buttons.Controls.AddRange([_compare, _blank]);
        page.Controls.Add(_listing);
        page.Controls.Add(buttons);
        page.Controls.Add(hint);
        _compare.Click += (_, _) => Sheet(() => Arrival.FromListing(_listing.Text, Only));
        _blank.Click += (_, _) => Sheet(() => null);
    }

    private bool Only => _kind.SelectedIndex == 1;

    private async Task Take(string path)
    {
        if (_pages.SelectedIndex == 1 && File.Exists(path)) Sheet(() => Program.Listing(path, Only));
        else { _pages.SelectedIndex = 0; await CheckAsync(path); }
    }

    /// <summary>对照单放在桌面上的“付钱前对照单”文件夹里，每次一个新文件。</summary>
    private void Sheet(Func<Arrival?> make)
    {
        try
        {
            var arrival = make();
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "付钱前对照单");
            Directory.CreateDirectory(folder);
            Open(PrepaySheet.Write(arrival, Path.Combine(folder, arrival == null ? "空白对照单.html" : $"对照单_{DateTime.Now:yyyyMMdd_HHmmss}.html")));
        }
        catch (Exception error) when (error is UserException or IOException or UnauthorizedAccessException) { MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
    }

    private async Task CheckAsync(string source)
    {
        source = source.Trim().Trim('"');
        if (_busy || source.Length == 0) return;
        _source.Text = source;
        bool only = Only;
        Busy(true);
        _list.Items.Clear();
        (_report, _message) = ("", "");
        Show("正在清点…", "");
        var progress = new Progress<string>(text => { if (_busy) _detail.Text = text; });
        try
        {
            var (arrival, report) = await Task.Run(() =>
            {
                var done = Arrival.FromFolder(source, only, ((IProgress<string>)progress).Report);
                ((IProgress<string>)progress).Report("写报告…");
                return (done, Report.Write(done, Report.DefaultOutput(source)));
            });
            (_report, _message) = (report, arrival.Message());
            ShowResult(arrival);
        }
        catch (UserException error) { Show("没有清点成", error.Message, Color.Firebrick); }
        catch (Exception error)
        {
            Show("程序出错了", "把弹出来的内容发给 Claude。", Color.Firebrick);
            MessageBox.Show(this, "把下面的内容发给 Claude（Ctrl+C 可以复制）：\n\n" + error, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { Busy(false); }
    }

    private void ShowResult(Arrival a)
    {
        var (title, text, good) = a.Conclusion();
        Show(title, a.Engine.Title + "　" + text, good ? Color.SeaGreen : Color.Firebrick);
        _list.BeginUpdate();
        foreach (var gap in a.Gaps.OrderByDescending(g => g.Must && g.Unseen).ThenByDescending(g => g.Must).ThenByDescending(g => g.Unseen)) Row(gap.Unseen ? "没查到" : gap.Must ? "必须补" : "最好补", gap.Unseen ? "先弄清" : "还缺", gap.What, gap.Must || gap.Unseen ? Color.Firebrick : Color.DarkGoldenrod);
        foreach (var line in a.Server.Lines) Row(line.Useless ? "用不了" : line.State switch { State.Good => "齐", State.Look => "看一眼", State.Bad => "缺", _ => "" }, line.What, line.Text, line.State == State.Bad ? Color.Firebrick : line.State == State.Look ? Color.DarkGoldenrod : Color.SeaGreen);
        if (a.Tenths >= 0) Row("", "脚本能搬", $"大约 {a.Tenths} 成", SystemColors.ControlText);
        foreach (var (format, _, how) in Patches.Formats)
            if (a.Patches.Of(format).ToList() is { Count: > 0 } some) Row("", "补丁 " + format, $"{some.Count:N0} 个，{Report.Bytes(some.Sum(p => Math.Max(0, p.File.Size)))}。{how}", SystemColors.ControlText);
        if (a.Launcher.Paks.Count > 0) Row("", "PAK 密码", $"{a.Launcher.Paks.Count} 个里有 {a.Launcher.Paks.Count(p => p.State == Secret.Has)} 个写着密码", SystemColors.ControlText);
        if (a.Launcher.Interface.Count > 0) Row("", "界面设置", $"{a.Launcher.Interface.Count} 个文件，{a.Launcher.Interface.Count(i => i.Positions != 0)} 个里面写着窗口位置", SystemColors.ControlText);
        _list.EndUpdate();

        void Row(string mark, string what, string result, Color colour) => _list.Items.Add(new ListViewItem([mark, what, a.Secrets.Cover(result)]) { ForeColor = colour, ToolTipText = a.Secrets.Cover(result) });
    }

    private void Show(string headline, string detail, Color? colour = null) => (_headline.Text, _headline.ForeColor, _detail.Text) = (headline, colour ?? SystemColors.ControlText, detail);

    private void Busy(bool busy)
    {
        _busy = busy;
        foreach (Control control in new Control[] { _source, _kind, _pick, _start, _compare, _blank }) control.Enabled = !busy;
        _open.Enabled = _folder.Enabled = !busy && _report.Length > 0;
        _copy.Enabled = !busy && _message.Length > 0;
        _copy.Text = "复制给卖家的话";
        _progress.MarqueeAnimationSpeed = busy ? 30 : 0;
        _progress.Visible = busy;
    }

    private void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { MessageBox.Show(this, "打不开：" + path + "\n" + error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}
