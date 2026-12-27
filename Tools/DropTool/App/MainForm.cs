// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;

namespace DropTool.App;

/// <summary>主窗口：上面选服务端和倍率，下面五页各管一件事。</summary>
internal sealed partial class MainForm : Form
{
    private readonly TextBox _folder = new() { Dock = DockStyle.Fill, PlaceholderText = "把服务端文件夹拖到窗口里（先用测试服）" };
    private readonly Label _status = new() { AutoSize = true, Margin = new Padding(3, 4, 3, 4) };
    private readonly NumericUpDown _global = Ui.Number(1, 0.01M, 10000, 70, 2), _player = Ui.Number(0, 0, 1000, 60), _burst = Ui.Number(100, 1, 1000000, 80), _map = Ui.Number(100, 0, 1000000, 80);
    private readonly CheckBox _rarity = new() { Text = "算上优质、稀有、精英怪", Checked = true, AutoSize = true, Margin = new Padding(8, 6, 3, 3) };
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private World? _world;
    private bool _busy, _toldTestServer;

    private Rates Rates => new() { Global = (float)_global.Value, Item = (int)_player.Value, Burst = (int)_burst.Value, Map = (int)_map.Value, Rarity = _rarity.Checked };

    public MainForm(string? start)
    {
        Text = Program.Title;
        Font = new Font("Microsoft YaHei UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1120, 720);
        MinimumSize = new Size(860, 560);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;

        var place = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4 };
        place.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        place.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        place.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        place.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        place.Controls.AddRange([Ui.Label("服务端"), _folder, Ui.Button("选择…", (_, _) => PickFolder()), Ui.Button("重新读取", async (_, _) => await LoadAsync(_folder.Text))]);
        _folder.Margin = new Padding(3, 6, 3, 3);
        _folder.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await LoadAsync(_folder.Text); } };

        var again = Ui.Button("按这个算", (_, _) => Recount());
        var rates = Ui.Row(Ui.Label("算几率按：全服"), _global, Ui.Label("倍　人物加成"), _player, Ui.Label("%　个人爆率"), _burst, Ui.Label("%　地图爆率"), _map, Ui.Label("%"), _rarity, again);

        foreach (var (title, page) in new[] { ("查", FindPage()), ("批量改", BatchPage()), ("模拟", SimulatePage()), ("检查", CheckPage()), ("退回", UndoPage()) })
        {
            var tab = new TabPage(title) { UseVisualStyleBackColor = true, Padding = new Padding(4) };
            page.Dock = DockStyle.Fill;
            tab.Controls.Add(page);
            _tabs.TabPages.Add(tab);
        }
        _status.WrapIn(this);
        Controls.Add(Ui.Stack(_tabs, place, rates, _status, _tabs));

        DragEnter += (_, e) => e.Effect = !_busy && e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += async (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths) await LoadAsync(Directory.Exists(paths[0]) ? paths[0] : Path.GetDirectoryName(paths[0]) ?? ""); };
        Shown += async (_, _) =>
        {
            Say("选好服务端文件夹（里面有 Envir 和 Server.MirDB 的那个）就开始。只看不改的时候什么都不会写。");
            _tabs.Enabled = false;
            if (start != null) await LoadAsync(start);
        };
        FormClosing += (_, _) => _stop?.Cancel();
    }

    private void Say(string text, bool bad = false)
    {
        _status.Text = text;
        _status.ForeColor = bad ? Color.Firebrick : SystemColors.ControlText;
    }

    private async void PickFolder()
    {
        using var dialog = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = "选服务端文件夹" };
        if (Directory.Exists(_folder.Text)) dialog.SelectedPath = _folder.Text;
        if (dialog.ShowDialog(this) == DialogResult.OK) await LoadAsync(dialog.SelectedPath);
    }

    private async Task LoadAsync(string folder)
    {
        if (_busy || folder.Trim().Length == 0) return;
        _busy = true;
        _stop?.Cancel();
        _tabs.Enabled = false;
        UseWaitCursor = true;
        try
        {
            var progress = new Progress<string>(text => { if (_busy) Say(text); });
            var world = await Task.Run(() => World.Load(folder, ((IProgress<string>)progress).Report));
            _busy = false;
            if (_world?.Server != world.Server) _toldTestServer = false;
            _world = world;
            _folder.Text = world.Server;
            _global.Value = Math.Clamp((decimal)Math.Round(world.DropRate, 2), _global.Minimum, _global.Maximum);
            _tabs.Enabled = true;
            Filled();
            AskUnfinished();
            if (World.Elsewhere(folder, world.Server) is { Length: > 0 } where) MessageBox.Show(this, where, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception error)
        {
            _busy = false;
            Say(_world == null ? "没有读成。" : "没有读成，下面还是上一个服务端的。", true);
            _tabs.Enabled = _world != null;
            Program.ShowError(this, error);
        }
        finally { _busy = false; UseWaitCursor = false; }
    }

    /// <summary>服务端读好了，把每一页填上。</summary>
    private void Filled()
    {
        var world = _world!;
        FillNames();
        FillBatch();
        FillSimulate();
        RunCheck();
        FillBackups();
        int must = _issues.Count(i => i.Level <= Level.必须改);
        Say($"物品 {world.Items.Count:N0} 件，怪物 {world.Monsters.Count:N0} 只，爆率文件 {world.Files.Count:N0} 个。"
            + (must > 0 ? _issues.Any(i => i.Level == Level.开不了服) ? "有的行会让服开不起来，先看「检查」最上面。" : $"有 {must} 处必须改，在「检查」里。" : "没有查到必须改的。") + (world.IsRunning() ? "　服务端正开着，改完要重读爆率才生效。" : ""), must > 0);
    }

    /// <summary>上次写到一半断了（断电、强行关掉），先问要不要退回去，免得再改一遍改重了。</summary>
    private void AskUnfinished()
    {
        if (Store.Unfinished(_world!) is not { } half) return;
        int done = half.Files.Count - Store.ChangedSince(_world!, half).Count;
        if (MessageBox.Show(this, $"上次没写完就断了：{half.Title}\n{half.Files.Count} 个文件里只改了 {done} 个。\n\n要不要先退回到改之前？\n点「是」退回，再重新改一次。点「否」就留着现在的样子，不要把同样的改动再做一遍，那 {done} 个会改重。",
            Program.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes) UndoNow(half);
        else { Store.Settle(half); Recount(); }
    }

    /// <summary>倍率变了或者文件改了，重算各页。</summary>
    private void Recount()
    {
        if (_world == null) return;
        ShowFound();
        RunCheck();
        FillBackups();
    }

    /// <summary>先给看对照表，点了才写。返回写了没有。</summary>
    private bool Offer(Func<Plan> make)
    {
        if (_world == null) return false;
        Plan plan;
        try { plan = make(); }
        catch (UserException error) { Program.ShowError(this, error); return false; }
        if (plan.Rows.Count == 0)
        {
            MessageBox.Show(this, plan.Skipped.Count == 0 ? "没有符合条件的，什么都不用改。" : "没有能改的：\n" + string.Join("\n", plan.Skipped.Take(12)), Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }
        bool running = _world.IsRunning();
        using (var preview = new PreviewDialog(plan, Font, running))
            if (preview.ShowDialog(this) != DialogResult.OK) return false;
        if (!_toldTestServer && MessageBox.Show(this, $"确定写进这个服务端？\n{_world.Server}\n\n正式服请先在测试服上试好。点「是」就写，这个服务端后面不再问。", Program.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
        _toldTestServer = true;
        try { Store.Save(plan); }
        catch (Exception error) when (error is UserException or IOException or UnauthorizedAccessException) { Program.ShowError(this, error is UserException ? error : new UserException("没写成：" + error.Message)); return false; }
        Recount();
        Say($"写好了 {plan.Rows.Count:N0} 行，改之前的已经备份。" + (running ? "服务端开着：在游戏里用 GM 号打 @RELOADDROPS，或者点 M2 的「工具 → 重载 → 爆率」才生效。" : "下次开服生效。"));
        return true;
    }

    private static void OpenFile(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or FileNotFoundException) { }
    }
}
