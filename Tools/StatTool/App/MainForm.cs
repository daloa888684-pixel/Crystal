// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Text;

namespace StatTool.App;

/// <summary>主窗口：上面选服务端，下面四页，改表格、体检、退回、升级估算。真正的活都交给另开的自己去做，见 Jobs。</summary>
internal sealed class MainForm : Form
{
    private readonly TextBox _folder = new() { Dock = DockStyle.Fill, Margin = new Padding(3, 6, 3, 3), PlaceholderText = "把服务端文件夹拖到窗口里（先用测试服）" };
    private readonly TextBox _file = new() { Dock = DockStyle.Fill, Margin = new Padding(3, 6, 3, 3), PlaceholderText = "把改好的表格拖到窗口里，或者点右边选" };
    private readonly Label _status = new() { AutoSize = true, Margin = new Padding(3, 6, 3, 6) };
    private readonly Label _problems = new() { AutoSize = true, Margin = new Padding(3, 2, 3, 2), ForeColor = Color.Firebrick, Visible = false };
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly Button _write;
    private readonly LevelingPage _leveling;
    private readonly Grid<Change> _changes;
    private readonly Grid<Backup> _backups;
    private readonly TextBox _report = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window };
    private readonly Button _openPage, _openTable;
    private string? _server, _seen, _reportFolder;
    private Process? _job;
    private bool _busy, _told;

    private static string Home => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "雄哥数值表");

    public MainForm(string? start)
    {
        Text = Program.Title;
        Font = new Font("Microsoft YaHei UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1080, 700);
        MinimumSize = new Size(820, 520);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;

        _changes = new Grid<Change>(("哪张表", 80, c => c.Table, null), ("编号", 80, c => c.Key, c => long.TryParse(c.Key, out long n) ? n.ToString("D12") : c.Key), ("是谁", 170, c => c.Who, null), ("哪一列", 150, c => c.Field, null),
            ("现在", 130, c => c.Old, null), ("改成", 130, c => c.New, null), ("提醒", 170, c => c.Note, null), ("表格第几行", 80, c => c.Row.ToString(), c => c.Row))
        { Colour = c => c.Danger ? Color.Firebrick : c.IsNew ? Color.SeaGreen : c.Note.Length > 0 ? Ui.Orange : null };
        _backups = new Grid<Backup>(("什么时候", 150, b => b.Time.ToString("yyyy-MM-dd HH:mm:ss"), b => b.Time), ("改了什么", 480, b => b.Title, null), ("备份在", 400, b => b.Folder, null)) { MultiSelect = false };
        _write = Ui.Button("③ 写进服务端", async (_, _) => await WriteAsync(), true);
        _write.Enabled = false;
        _openPage = Ui.Button("打开报告", (_, _) => Open(Path.Combine(_reportFolder!, Report.Page)), true);
        _openTable = Ui.Button("打开明细表格", (_, _) => Open(Path.Combine(_reportFolder!, Report.Details)));
        _openPage.Enabled = _openTable.Enabled = false;

        AddPage("改表格", Ui.Stack(_changes,
            Ui.Row(Ui.Button("① 导出表格…", async (_, _) => await ExportAsync(), true), Ui.Note("导出以后用 Excel 或 WPS 改，改完存盘、关掉，再回来点②。没改过的格子不会写。")),
            Wide(Ui.Label("改好的表格"), _file, Ui.Button("选择…", (_, _) => PickFile()), Ui.Button("② 看差别", async (_, _) => await CompareAsync(), true)),
            _problems, _changes, Ui.Row(_write, Ui.Note("写之前自动备份，服务端开着不写。写完引擎会重新读一遍核对。"))));

        var how = Ui.Note("让引擎里真的人和真的怪打一轮，算每一级穿什么、几刀一只怪、一小时多少经验、升一级多久，再挑出不对劲的地方，给建议值。只看不改，一般一分钟以内。");
        var checkup = Ui.Stack(_report, Ui.Row(Ui.Button("开始体检", async (_, _) => await CheckupAsync(), true), _openPage, _openTable, Ui.Button("以前的报告", (_, _) => { Directory.CreateDirectory(Home); Open(Home); })), how, _report);
        how.WrapIn(checkup);
        AddPage("数值体检", checkup);

        var note = Ui.Note("每次写之前的样子都在这里。已经替你选好最近一次还能退的；改了好几次就接着点，一次一次往回退。退回本身也会备份，退错了还能再退。");
        var undo = Ui.Stack(_backups, note, _backups, Ui.Row(Ui.Button("退回到这次改之前", async (_, _) => await UndoAsync(), true), Ui.Button("打开备份文件夹", (_, _) => { if (_backups.Picked.FirstOrDefault() is { } b) Open(b.Folder); })));
        note.WrapIn(undo);
        AddPage("退回", undo);
        _leveling = new LevelingPage(EstimateAsync);
        AddPage("升级要多久", _leveling);
        _folder.Name = "ServerFolder";
        _folder.TextChanged += (_, _) => _leveling.ClearView();

        _status.WrapIn(this);
        _problems.WrapIn(this);
        Controls.Add(Ui.Stack(_tabs, Wide(Ui.Label("服务端"), _folder, Ui.Button("选择…", (_, _) => PickFolder())), _status, _tabs));

        _folder.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Choose(_folder.Text); } };
        _folder.Leave += (_, _) => { if (_folder.Text.Trim().Length > 0 && _folder.Text != _server) Choose(_folder.Text, quiet: true); };
        _file.TextChanged += (_, _) => Forget();
        DragEnter += (_, e) => e.Effect = !_busy && e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } paths) return;
            if (paths[0].EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) { _file.Text = paths[0]; _tabs.SelectedIndex = 0; }
            else Choose(Directory.Exists(paths[0]) ? paths[0] : Path.GetDirectoryName(paths[0]) ?? "");
        };
        Shown += (_, _) =>
        {
            Say("先选服务端文件夹（里面有 Configs 和 Server.MirDB 的那个）。");
            if (start != null) Choose(start);
        };
        FormClosing += (_, e) =>
        {
            if (_job == null) return;
            // 正在写的时候不许关，别的事关了就停
            if (_tabs.Tag is true) { e.Cancel = true; Say("正在写，等一下再关。", true); return; }
            try { _job.Kill(); } catch (InvalidOperationException) { }
        };
    }

    private void AddPage(string title, Control page)
    {
        var tab = new TabPage(title) { UseVisualStyleBackColor = true, Padding = new Padding(4) };
        page.Dock = DockStyle.Fill;
        tab.Controls.Add(page);
        _tabs.TabPages.Add(tab);
    }

    /// <summary>一行：标签，占满的输入框，后面跟按钮。</summary>
    private static TableLayoutPanel Wide(Control label, Control box, params Control[] buttons)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 + buttons.Length };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var _ in buttons) row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.AddRange([label, box, .. buttons]);
        return row;
    }

    private void Say(string text, bool bad = false)
    {
        _status.Text = text;
        _status.ForeColor = bad ? Color.Firebrick : SystemColors.ControlText;
    }

    private static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or FileNotFoundException) { }
    }

    private void PickFolder()
    {
        using var dialog = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = "选服务端文件夹" };
        if (Directory.Exists(_folder.Text)) dialog.SelectedPath = _folder.Text;
        if (dialog.ShowDialog(this) == DialogResult.OK) Choose(dialog.SelectedPath);
    }

    private void PickFile()
    {
        using var dialog = new OpenFileDialog { Filter = "Excel 表格|*.xlsx", InitialDirectory = Directory.Exists(Home) ? Home : "" };
        if (dialog.ShowDialog(this) == DialogResult.OK) _file.Text = dialog.FileName;
    }

    private bool Choose(string folder, bool quiet = false)
    {
        if (_busy) return false;
        try
        {
            string server = ServerFolder.Find(folder);
            if (server != _server) { _told = false; Forget(); }
            _server = _folder.Text = server;
            FillBackups();
            Say(ServerFolder.IsRunning(server) ? "这个服务端正开着。能导出、能体检，要写得先把它关了。" : "可以开始了。正式服请先在测试服上试好。");
            if (!quiet && ServerFolder.Elsewhere(folder, server) is { Length: > 0 } where) MessageBox.Show(this, where, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            if (!quiet && Store.Unfinished(server) is { } half) BeginInvoke(async () => await AskUnfinishedAsync(half));
            return true;
        }
        catch (UserException error)
        {
            _server = null;
            Say(error.Message, true);
            if (!quiet) Program.ShowError(this, error.Message, false);
            return false;
        }
    }

    /// <summary>上次写到一半断了（断电、强行关掉），数据库和经验表一个新一个旧，先问要不要退回去。</summary>
    private async Task AskUnfinishedAsync(Backup half)
    {
        if (MessageBox.Show(this, $"上次没写完就断了：{half.Title}\n数据库和升级经验只写进去一样。\n\n要不要先退回到改之前？点「是」退回，再重新写一次。", Program.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) { Store.Settle(half); return; }
        if (await DoAsync("--退回", half.Folder, writing: true) is not { } reply) return;
        Forget();
        FillBackups();
        Say(reply.Message);
    }

    /// <summary>表格或者服务端换了，刚才看的差别不算数了。</summary>
    private void Forget()
    {
        _seen = null;
        _leveling.ClearView();
        _write.Enabled = false;
        _changes.Show([]);
        _problems.Visible = false;
    }

    /// <summary>另开一个自己去做一件事，边做边把进度写在上面。</summary>
    private async Task<Reply?> DoAsync(string job, string other, string? result = null, bool writing = false)
    {
        if (_busy) return null;
        if (_server == null && !Choose(_folder.Text)) return null;
        _busy = true;
        _tabs.Tag = writing;
        _tabs.Enabled = _folder.Enabled = false;
        UseWaitCursor = true;
        string answer = result ?? Path.Combine(Path.GetTempPath(), $"数值表工具_{Guid.NewGuid():N}.json");
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8, UseShellExecute = false, CreateNoWindow = true };
            bool leveling = job == Leveling.Command;
            if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                start.ArgumentList.Add(typeof(MainForm).Assembly.Location);
            string[] args = leveling ? [job, _server!] : [job, _server!, other, "--结果", answer];
            foreach (string arg in args) start.ArgumentList.Add(arg);
            using var process = _job = Process.Start(start)!;
            Reply reply;
            if (leveling)
            {
                string json = await process.StandardOutput.ReadToEndAsync();
                await process.WaitForExitAsync();
                reply = System.Text.Json.JsonSerializer.Deserialize<Reply>(json) ??
                    new Reply { Error = "没有读到升级数据，请重新选择数据库。" };
            }
            else
            {
                while (await process.StandardOutput.ReadLineAsync() is { } line)
                    if (line.Length is > 0 and < 200 && !line.StartsWith('　')) Say(line);
                await process.WaitForExitAsync();
                reply = Jobs.Read(answer);
            }
            if (reply.Error.Length > 0) { Say(reply.Crashed ? "程序出错了，没有做成。" : reply.Error.Split('\n')[0], true); Program.ShowError(this, reply.Error, reply.Crashed); return null; }
            Say(reply.Message);
            return reply;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or System.Text.Json.JsonException) { Program.ShowError(this, "另开进程没有成功：" + error.Message, false); return null; }
        finally
        {
            _job = null;
            if (result == null && job != Leveling.Command) try { File.Delete(answer); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            _busy = false;
            _tabs.Tag = null;
            _tabs.Enabled = _folder.Enabled = true;
            UseWaitCursor = false;
        }
    }

    private async Task ExportAsync()
    {
        if (_server == null && !Choose(_folder.Text)) return;
        Directory.CreateDirectory(Home);
        using var dialog = new SaveFileDialog { Filter = "Excel 表格|*.xlsx", InitialDirectory = Home, FileName = $"数值表_{Path.GetFileName(_server)}_{DateTime.Now:MMdd_HHmm}.xlsx" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (await DoAsync("--导出", dialog.FileName) == null) return;
        _file.Text = dialog.FileName;
        if (MessageBox.Show(this, "导出好了，现在打开它？", Program.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Open(dialog.FileName);
    }

    private async Task CompareAsync()
    {
        string file = _file.Text.Trim().Trim('"');
        if (!File.Exists(file)) { Say("先选改好的表格。", true); return; }
        Forget();
        string answer = Path.Combine(Path.GetTempPath(), $"数值表工具差别_{Environment.ProcessId}.json");
        try { File.Delete(answer); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        if (await DoAsync("--看差别", file, answer) is not { Difference: { } difference }) return;
        _changes.Show(difference.Changes);
        var lines = difference.Errors.Select(e => "填错：" + e).Concat(difference.Notes.Select(n => "提醒：" + n)).ToList();
        _problems.Text = string.Join("\n", lines.Take(8)) + (lines.Count > 8 ? $"\n还有 {lines.Count - 8} 条，改好这些再看一次。" : "");
        _problems.ForeColor = difference.Errors.Count > 0 ? Color.Firebrick : Ui.Orange;
        _problems.Visible = lines.Count > 0;
        _seen = answer;
        _write.Enabled = difference.Errors.Count == 0 && difference.Changes.Count > 0;
        int cells = difference.Changes.Count(c => !c.IsNew), rows = difference.Changes.Where(c => c.IsNew).Select(c => (c.Table, c.Key)).Distinct().Count();
        Say(difference.Errors.Count > 0 ? $"有 {difference.Errors.Count} 处填错，改好才能写。"
            : difference.Changes.Count == 0 ? "表格和数据库一样，没有要改的。" + (difference.Stamp.Length > 0 ? "改完要先在 Excel 里存盘。" : "")
            : $"要改 {cells} 格" + (rows > 0 ? $"，新加 {rows} 行" : "") + "。看清楚了再点「③ 写进服务端」。", difference.Errors.Count > 0);
    }

    private async Task WriteAsync()
    {
        if (_seen == null || _server == null) return;
        if (!_told && MessageBox.Show(this, $"确定写进这个服务端？\n{_server}\n\n正式服请先在测试服上试好。点「是」就写，这个服务端后面不再问。", Program.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _told = true;
        if (await DoAsync("--写入", _file.Text.Trim().Trim('"'), _seen, writing: true) is not { } reply) return;
        Forget();
        FillBackups();
        Say(reply.Message + "下次开服生效。不满意在「退回」里退。");
    }

    private async Task EstimateAsync(bool pick)
    {
        if (_busy) return;
        string source = _folder.Text.Trim().Trim('"');
        if (pick || source.Length == 0)
        {
            using var dialog = new OpenFileDialog
            {
                Title = "选择服务端数据库",
                Filter = "服务端数据库 (Server.MirDB)|Server.MirDB",
                InitialDirectory = _server ?? ""
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            source = dialog.FileName;
        }
        if (File.Exists(source))
        {
            if (!Path.GetFileName(source).Equals(EngineHost.Database, StringComparison.OrdinalIgnoreCase))
            {
                Say("请选择 Server.MirDB。", true);
                return;
            }
            source = Path.GetDirectoryName(Path.GetFullPath(source))!;
        }
        _leveling.ClearView();
        if (!Choose(source, quiet: true)) return;
        Say("正在读取刷怪、地图和每级经验…");
        if (await DoAsync(Leveling.Command, "") is { Levels: { } data }) _leveling.ShowData(data);
    }

    private async Task CheckupAsync()
    {
        if (_server == null && !Choose(_folder.Text)) return;
        string folder = Path.Combine(Home, $"体检_{Path.GetFileName(_server)}_{DateTime.Now:MMdd_HHmm}");
        _report.Text = "";
        if (await DoAsync("--体检", folder) is not { } reply) return;
        _reportFolder = folder;
        _openPage.Enabled = _openTable.Enabled = true;
        _report.Text = "先看这几句：\r\n\r\n" + string.Join("\r\n\r\n", reply.Lines) + "\r\n\r\n每一处怎么回事、建议改成多少，点上面的「打开报告」。报告放在 " + folder;
        Say("体检做完了，点「打开报告」。");
    }

    private void FillBackups()
    {
        if (_server == null) return;
        _backups.Show(Store.List(_server));
        // 替用户选好最近一次还没退的：不是「退回」本身，而且文件还是那次改完的样子
        if (_backups.Rows.Take(40).FirstOrDefault(b => !b.Title.StartsWith("退回") && Store.ChangedSince(_server, b).Count == 0) is { } next) _backups.Pick(next);
    }

    private async Task UndoAsync()
    {
        if (_backups.Picked.FirstOrDefault() is not { } backup) { Say(_backups.Rows.Count == 0 ? "还没有写过，没有可以退的。" : "先在表里点一行。"); return; }
        var changed = Store.ChangedSince(_server!, backup);
        string text = $"变回 {backup.Time:MM-dd HH:mm:ss} 改之前的样子？\n那次是：{backup.Title}" + (changed.Count > 0 ? "\n\n注意：那次以后数据库又改过，退回会把后来的改动也一起去掉。" : "")
            + (!backup.Title.StartsWith("退回") && backup.Title.Contains("加了") ? "\n\n注意：那次新加的东西会没掉。要是开过服、已经发到玩家手里，就别退：以后再加新的会用回同一个编号，玩家手里的会变成别的东西。" : "");
        if (MessageBox.Show(this, text, Program.Title, MessageBoxButtons.YesNo, changed.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Question) != DialogResult.Yes) return;
        if (await DoAsync("--退回", backup.Folder, writing: true) is not { } reply) return;
        Forget();
        FillBackups();
        Say(reply.Message);
    }
}
