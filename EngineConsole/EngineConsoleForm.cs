using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using Server;
using Server.MirEnvir;

namespace EngineConsole;

internal sealed partial class EngineConsoleForm : Form
{
    private static readonly Color Accent = Color.FromArgb(31, 105, 112);
    private static readonly Color Surface = Color.FromArgb(247, 249, 250);
    private static readonly Envir World = Envir.Main;

    private readonly string root;
    private readonly ConsoleData data;
    private readonly InIReader consoleSettings = new(@"Configs\Console.ini");
    private readonly ToolTip serviceTips = new() { ShowAlways = true };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 250 };
    private readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    private readonly ToolStripStatusLabel status = new();
    private readonly RichTextBox log = new()
    {
        Dock = DockStyle.Fill, BackColor = Color.FromArgb(24, 35, 39), ForeColor = Color.WhiteSmoke,
        BorderStyle = BorderStyle.None, ReadOnly = true, DetectUrls = false, WordWrap = false
    };
    private readonly Label endpoint = new() { AutoSize = true };
    private readonly Label scheduleStatus = new() { AutoSize = true };
    private readonly DateTimePicker scheduledTime = new()
    {
        Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd HH:mm:ss", Width = 205, ShowUpDown = true
    };
    private readonly CheckBox cleanOnStart = new() { Text = "启动前暂存过期日志", AutoSize = true };
    private readonly NumericUpDown retention = new() { Minimum = 1, Maximum = 365, Width = 72, Value = 30 };
    private readonly CheckBox basic = new() { Text = "基本配置（Setup.ini）", AutoSize = true, Checked = true };
    private readonly CheckBox features = new() { Text = "其他功能配置", AutoSize = true };
    private readonly CheckBox accounts = new() { Text = "账号与运行数据（整套）", AutoSize = true, Checked = true };
    private readonly CheckBox world = new() { Text = "底板数据库", AutoSize = true, Checked = true };
    private readonly CheckBox runtime = new() { Text = "常用运行数据", AutoSize = true };
    private readonly ListBox cleanFiles = new() { Name = "CleanupPreview", Dock = DockStyle.Fill, HorizontalScrollbar = true };
    private readonly List<CheckBox> cleanupCategories = [];
    private readonly ComboBox quarantineBatches = new()
    {
        Name = "CleanupBatches", Width = 400, DropDownStyle = ComboBoxStyle.DropDownList
    };
    private readonly Label backupResult = new() { AutoSize = true, MaximumSize = new Size(740, 0) };
    private readonly List<Button> offlineButtons = [];
    private Button start = null!;
    private Button stop = null!;
    private Button manage = null!;
    private readonly List<Button> setupButtons = new();
    private DateTime? scheduled;
    private bool busy;
    private bool readyReported;
    private IReadOnlyList<string> pendingStartupCleanup = [];

    public EngineConsoleForm(string root)
    {
        this.root = root;
        data = new ConsoleData(root);
        Text = "雄哥引擎控制台";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(900, 575);
        MinimumSize = new Size(750, 470);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Microsoft YaHei UI", 9);
        BackColor = Surface;
        cleanOnStart.Checked = consoleSettings.ReadBoolean("Cleanup", "BeforeStart", false, false);
        retention.Value = Math.Clamp(consoleSettings.ReadInt32("Cleanup", "RetainDays", 30, false), 1, 365);
        scheduledTime.Value = DateTime.Now.AddMinutes(2);
        cleanOnStart.CheckedChanged += (_, _) => SaveCleanupSettings();
        retention.ValueChanged += (_, _) => SaveCleanupSettings();

        Controls.Add(tabs);
        var bar = new StatusStrip();
        bar.Items.Add(status);
        Controls.Add(bar);
        BuildControl();
        BuildAccounts();
        BuildConfiguration();
        BuildBackup();
        BuildLegacyConversion();
        BuildCleanup();
        BuildAbout();
        SyncControls();
        Write($"服务端目录  {root}", Color.LightSkyBlue);
        timer.Tick += Tick;
        timer.Start();
        FormClosing += OnClosing;
        Shown += (_, _) =>
        {
            if (data.RestoreWarning is { } warning) Write(warning, Color.Red);
            ScheduleAutomaticStart();
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            serviceTips.Dispose();
        }
        base.Dispose(disposing);
    }

    private void BuildControl()
    {
        TabPage page = Page("服务端控制");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var components = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, RowCount = 5
        };
        for (int column = 0; column < components.ColumnCount; column++)
            components.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        for (int row = 0; row < components.RowCount; row++)
            components.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));

        components.Controls.Add(new Label
        {
            Text = "游戏主程序（M2Server）", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Accent
        }, 0, 0);
        string[] optionalServices =
        [
            "游戏数据库（DBServer）", "登录服务器（LoginSrv）", "日志服务器（LogServer）",
            "登录网关（LoginGate）", "角色网关一（SelGate）", "角色网关二（SelGate）",
            .. Enumerable.Range(1, 8).Select(index => $"游戏网关 {index}（RunGate）")
        ];
        for (int i = 0; i < optionalServices.Length; i++)
        {
            const string hint = "暂未实现";
            var host = new Panel
            {
                Dock = DockStyle.Fill, AccessibleName = optionalServices[i], AccessibleDescription = hint
            };
            host.Controls.Add(new Label
            {
                Text = optionalServices[i], Enabled = false, Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            });
            serviceTips.SetToolTip(host, hint);
            int cell = i + 1;
            components.Controls.Add(host, cell % components.ColumnCount, cell / components.ColumnCount);
        }
        var serviceGroup = new GroupBox
        {
            Text = "运行组件", Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(10, 6, 10, 8),
            Margin = new Padding(0, 0, 0, 8)
        };
        serviceGroup.Controls.Add(components);
        layout.Controls.Add(serviceGroup, 0, 0);
        log.Margin = new Padding(0);
        layout.Controls.Add(log, 0, 1);

        var options = Rows(DockStyle.Fill);
        options.AutoScroll = false;
        options.AutoSize = true;
        options.Controls.Add(Row(
            start = Button("启动服务端", async () => await StartServer()),
            stop = Button("停止并保存", async () => await StopServer()), endpoint));
        options.Controls.Add(Row(new Label { Text = "定时启动", AutoSize = true }, scheduledTime,
            Button("设置定时", () => Run(SetSchedule)),
            Button("取消定时", () =>
            {
                scheduled = null;
                pendingStartupCleanup = [];
                SyncControls();
                Write("定时启动已取消。", Color.LightSkyBlue);
            }), scheduleStatus));
        options.Controls.Add(Row(cleanOnStart));
        layout.Controls.Add(options, 0, 2);
        page.Controls.Add(layout);
    }

    private void BuildAccounts()
    {
        TabPage page = Page("账号管理");
        var content = Rows(DockStyle.Fill);
        content.Controls.Add(Heading("角色与账号"));
        content.Controls.Add(new Label { Text = "服务端启动后，可以查询和编辑账号、角色、封禁及管理员状态。", AutoSize = true });
        manage = Button("打开账号管理", () =>
        {
            using var form = new AccountInfoForm();
            form.ShowDialog(this);
        });
        content.Controls.Add(manage);
        page.Controls.Add(content);
    }

    private void BuildBackup()
    {
        TabPage page = Page("数据备份");
        var create = Button("立即备份", async () =>
        {
            await OfflineOperation(async () =>
            {
                await CreateBackup(ReadBackupSelection());
            });
        });
        var restore = Button("还原备份…", async () =>
        {
            await OfflineOperation(async () =>
            {
                using var dialog = new OpenFileDialog
                {
                    InitialDirectory = Directory.Exists(data.ArchiveDirectory) ? data.ArchiveDirectory : root,
                    Filter = "雄哥引擎备份 (*.zip)|*.zip", CheckFileExists = true
                };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var files = data.ReadArchivePaths(dialog.FileName);
                if (MessageBox.Show(this, $"停服还原 {files.Count} 个文件？还原前会保存当前对应文件。\n\n{string.Join("\n", files.Take(8))}",
                        "确认还原", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return;
                string? rollback = await Task.Run(() => data.RestoreArchive(dialog.FileName));
                Settings.Load();
                backupResult.Text = $"已按 SHA-256 校验并还原 {files.Count} 个文件。\n还原前备份  {rollback ?? "无已有文件"}";
                Write("文件已按 SHA-256 校验并还原。", Color.LightGreen);
            });
        });
        offlineButtons.AddRange([create, restore]);
        var content = DataBlocks(DockStyle.Top,
            DataGroup("备份范围", 3, basic, features, accounts, world),
            DataGroup("保存位置", 1, new TextBox { ReadOnly = true, Text = data.ArchiveDirectory, Dock = DockStyle.Fill }),
            BuildBackupSchedule(),
            Row(create, restore));
        var scroller = new Panel { AutoScroll = true, Dock = DockStyle.Fill };
        backupResult.Padding = new Padding(8);
        backupResult.Dock = DockStyle.Top;
        scroller.Controls.Add(backupResult);
        scroller.Controls.Add(content);
        page.Controls.Add(scroller);
    }

    private void BuildCleanup()
    {
        TabPage page = Page("数据清理");
        foreach (var (directory, caption) in ConsoleData.LogCategories)
        {
            cleanupCategories.Add(new CheckBox
            {
                Name = "Cleanup" + directory, Text = caption, Tag = directory, Checked = true, AutoSize = true
            });
        }
        var preview = Button("预览清理范围", () => Run(() => PreviewCleanup()));
        preview.Name = "PreviewCleanup";
        var commit = Button("暂存清理…", () => Run(() =>
        {
            var files = PreviewCleanup();
            if (ConfirmCleanup(files, "清理过期日志")) Quarantine(files);
        }));
        commit.Name = "QuarantineCleanup";
        var refresh = Button("刷新暂存批次", () => Run(RefreshQuarantineBatches));
        refresh.Name = "RefreshCleanupBatches";
        var restore = Button("还原所选批次…", () => Run(RestoreCleanupBatch));
        restore.Name = "RestoreCleanupBatch";
        offlineButtons.AddRange([preview, commit, refresh, restore]);
        var options = DataBlocks(DockStyle.Top,
            DataGroup("过期日志", 5, cleanupCategories.ToArray()),
            DataGroup("其他清理选项", 4,
                UnavailableData("账号数据"), UnavailableData("角色数据"), UnavailableData("个人商店"),
                UnavailableData("武器升级"), UnavailableData("商店缓存"), UnavailableData("行会数据"),
                UnavailableData("沙城数据"), UnavailableData("物品日志"), UnavailableData("全局变量"),
                UnavailableData("摆摊数据"), UnavailableData("清除人物时跳过确认")),
            Row(new Label { Text = "保留天数", AutoSize = true }, retention, preview, commit),
            Row(new Label { Text = "暂存批次", AutoSize = true }, quarantineBatches, refresh, restore));
        tabs.SelectedIndexChanged += (_, _) =>
        {
            if (tabs.SelectedTab == page && !World.Running)
                Run(RefreshQuarantineBatches);
        };
        page.Controls.Add(cleanFiles);
        page.Controls.Add(options);
    }

    private Control UnavailableData(string caption)
    {
        const string hint = "暂未实现";
        var host = new Panel { AccessibleName = caption, AccessibleDescription = hint, Dock = DockStyle.Fill };
        host.Controls.Add(new Label
        {
            Text = caption, Enabled = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft
        });
        serviceTips.SetToolTip(host, hint);
        return host;
    }

    private static TableLayoutPanel DataBlocks(DockStyle dock, params Control[] blocks)
    {
        var stack = new TableLayoutPanel { ColumnCount = 1, RowCount = blocks.Length, Dock = dock, AutoSize = true };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < blocks.Length; row++)
        {
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            blocks[row].Anchor = AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Left;
            stack.Controls.Add(blocks[row], 0, row);
        }
        return stack;
    }

    private static GroupBox DataGroup(string caption, int columns, params Control[] fields)
    {
        int rows = (fields.Length + columns - 1) / columns;
        var group = new GroupBox
        {
            Text = caption, Padding = new Padding(9, 4, 9, 5), Height = 26 + rows * 26
        };
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = columns, RowCount = rows };
        for (int column = 0; column < columns; column++)
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
        for (int row = 0; row < rows; row++)
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        for (int i = 0; i < fields.Length; i++)
            grid.Controls.Add(fields[i], i % columns, i / columns);
        group.Controls.Add(grid);
        return group;
    }

    private void BuildAbout()
    {
        TabPage page = Page("相关信息");
        string? executable = Environment.ProcessPath;
        string updated = executable is not null && File.Exists(executable)
            ? File.GetLastWriteTime(executable).ToString("yyyy-MM-dd HH:mm:ss")
            : "无法读取";
        page.Controls.Add(DataBlocks(DockStyle.Top,
            DataGroup("版本信息", 1,
                new Label { AutoSize = true, Text = "程序名称  雄哥引擎控制台" },
                new Label { AutoSize = true, Text = $"程序版本  {Application.ProductVersion}" },
                new Label { Name = "ConsoleFileUpdated", AutoSize = true, Text = "程序文件更新时间  " + updated }),
            DataGroup("本机部署", 1,
                new TextBox { ReadOnly = true, Text = root, Dock = DockStyle.Fill, AccessibleName = "服务端目录" },
                new Label { AutoSize = true, Text = "运行平台  Windows · .NET 8" })));
    }

    private void BuildLegacyConversion()
    {
        var page = Page("旧版转换");
        page.Controls.Add(DataBlocks(DockStyle.Top,
            DataGroup("HeroM2 数据来源", 2, UnavailableData("Envir 目录"), UnavailableData("数据库名称")),
            DataGroup("数据库转换", 2,
                UnavailableData("转换衣服和武器数据库"), UnavailableData("捆绑物品数据库转换")),
            DataGroup("地图与装备", 2,
                UnavailableData("MapEvent 地图触发文件转换"), UnavailableData("修复无法脱下的装备"),
                UnavailableData("物品名称颜色调整为白色"))));
    }

    private void SetSchedule()
    {
        EnsureOffline();
        if (scheduledTime.Value <= DateTime.Now) throw new InvalidOperationException("请选择晚于当前时间的启动时刻。");
        scheduled = null;
        pendingStartupCleanup = ConfirmStartupCleanup();
        scheduled = scheduledTime.Value;
        Write($"定时启动已设置  {scheduled:yyyy-MM-dd HH:mm:ss}", Color.LightSkyBlue);
        SyncControls();
    }

    private async Task StartServer()
    {
        if (busy) return;
        try
        {
            EnsureOffline();
            scheduled = null;
            pendingStartupCleanup = [];
            await StartServer(ConfirmStartupCleanup(), true);
        }
        catch (Exception error) { Report(error); }
    }

    private async Task StartServer(IReadOnlyList<string> cleanup, bool showMessage)
    {
        if (busy) return;
        busy = true;
        SyncControls();
        try
        {
            EnsureOffline();
            if (data.RestoreWarning is { } warning) throw new InvalidOperationException(warning);
            Settings.Load();
            Program.CheckLocalConfiguration();
            var address = IPAddress.Parse(Settings.IPAddress);
            if (IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(listener =>
                    listener.Address.Equals(address) && (listener.Port == Settings.Port || listener.Port == 3000)))
                throw new InvalidOperationException("回环端口已被占用，请先关闭对应的本机服务。");

            if (savedStartupBackup && data.SaveInterrupted)
                Write("上次存盘没存完，这次开服前不备份，由服务端先把存档收拾好。", Color.Khaki);
            else if (savedStartupBackup)
            {
                try { await CreateBackup(backupPlan.Scope); }
                catch (Exception error) { throw new InvalidOperationException("开服前备份失败：" + error.Message, error); }
            }
            if (cleanup.Count > 0)
            {
                var expired = data.ListOldLogs((int)retention.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
                Quarantine(cleanup.Where(expired.Contains).ToArray());
            }
            readyReported = false;
            World.Start();
            Write($"正在启动  {Settings.IPAddress}:{Settings.Port}", Color.LightSkyBlue);
        }
        catch (Exception error)
        {
            if (showMessage) Report(error);
            else Write(error.Message, Color.LightSalmon);
        }
        finally
        {
            busy = false;
            SyncControls();
        }
    }

    private async Task StopServer()
    {
        if (busy || !World.Running) return;
        busy = true;
        SyncControls();
        Write("正在停服并保存角色数据。", Color.Khaki);
        try
        {
            await Task.Run(World.Stop);
            string alert = World.SaveAlert;
            if (alert.Length == 0) Write("服务端已停止。", Color.LightGreen);
            else Write("服务端已停止，请检查存档报警。" + alert, Color.Red);
        }
        catch (Exception error)
        {
            Report(error);
        }
        finally
        {
            busy = false;
            SyncControls();
        }
    }

    private void Tick(object? sender, EventArgs args)
    {
        while (MessageQueue.Instance.MessageLog.TryDequeue(out var message))
        {
            bool failure = message.Contains("异常") || message.Contains("失败") ||
                message.Contains("exception", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("error", StringComparison.OrdinalIgnoreCase);
            Write(message.TrimEnd(), message.Contains("【存档报警】") ? Color.Red :
                failure ? Color.LightSalmon : Color.Gainsboro, timestamp: false);
        }
        while (MessageQueue.Instance.DebugLog.TryDequeue(out _)) { }
        while (MessageQueue.Instance.ChatLog.TryDequeue(out _)) { }

        if (World.NetworkListening && !readyReported)
        {
            Write($"服务端正在监听  {World.GetActiveEndpoints().Game}", Color.LightGreen);
            readyReported = true;
        }
        var now = DateTime.Now;
        RunScheduledBackup(now);
        if (!busy && scheduled is DateTime due && now >= due)
        {
            scheduled = null;
            var cleanup = pendingStartupCleanup;
            pendingStartupCleanup = [];
            _ = StartServer(cleanup, false);
        }
        SyncControls();
    }

    private void SyncControls()
    {
        bool running = World.Running;
        start.Enabled = !busy && !running;
        stop.Enabled = !busy && running;
        manage.Enabled = !busy && World.NetworkListening;
        foreach (Button button in setupButtons) button.Enabled = !busy && (!running || World.NetworkListening);
        foreach (var button in offlineButtons) button.Enabled = !busy && !running;
        saveBackupSchedule.Enabled = !busy;
        endpoint.Text = World.NetworkListening
            ? $"游戏服务  {World.GetActiveEndpoints().Game}"
            : $"游戏服务配置  {Settings.IPAddress}:{Settings.Port}";
        status.Text = busy ? "处理中" : World.NetworkListening ? "服务端运行中" : running ? "正在启动" : "服务端已停止";
        scheduleStatus.Text = scheduled is DateTime due ? $"计划 {due:HH:mm:ss}" : "未安排";
    }

    private void EnsureOffline()
    {
        if (World.Running) throw new InvalidOperationException("请先停服。");
        foreach (var process in Process.GetProcessesByName("雄哥引擎服务端"))
        {
            using (process)
            {
                string? path;
                try { path = process.MainModule?.FileName; }
                catch (System.ComponentModel.Win32Exception) { continue; }
                catch (InvalidOperationException) { continue; }
                if (string.Equals(Path.GetDirectoryName(path), root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("同一目录中的 M2 窗口正在打开，请先退出它。");
            }
        }
    }

    private IReadOnlyList<string> PreviewCleanup()
    {
        EnsureOffline();
        var selected = cleanupCategories.Where(category => category.Checked)
            .Select(category => (string)category.Tag!).ToArray();
        var files = data.ListOldLogs((int)retention.Value, selected);
        cleanFiles.Items.Clear();
        cleanFiles.Items.AddRange(files.Cast<object>().ToArray());
        if (files.Count == 0) cleanFiles.Items.Add("没有符合条件的过期日志。");
        return files;
    }

    private IReadOnlyList<string> ConfirmStartupCleanup()
    {
        if (!cleanOnStart.Checked) return [];
        var files = data.ListOldLogs((int)retention.Value);
        return ConfirmCleanup(files, "启动前清理") ? files : [];
    }

    private bool ConfirmCleanup(IReadOnlyList<string> files, string title) => files.Count > 0 &&
        MessageBox.Show(this, $"将暂存 {files.Count} 个过期日志。\n\n{string.Join("\n", files.Take(5))}",
            title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private void Quarantine(IReadOnlyList<string> files)
    {
        if (files.Count == 0) return;
        string location = data.QuarantineLogs(files);
        cleanFiles.Items.Clear();
        cleanFiles.Items.Add($"已暂存 {files.Count} 个文件至 {location}");
        Write($"已暂存 {files.Count} 个过期日志  {location}", Color.Khaki);
        RefreshQuarantineBatches();
    }

    private void RefreshQuarantineBatches()
    {
        string? previous = quarantineBatches.SelectedItem as string;
        var batches = data.ListQuarantineBatches();
        quarantineBatches.BeginUpdate();
        try
        {
            quarantineBatches.Items.Clear();
            quarantineBatches.Items.AddRange(batches.Cast<object>().ToArray());
            if (batches.Count > 0)
                quarantineBatches.SelectedItem = previous != null && batches.Contains(previous) ? previous : batches[0];
        }
        finally { quarantineBatches.EndUpdate(); }
    }

    private void RestoreCleanupBatch()
    {
        EnsureOffline();
        if (quarantineBatches.SelectedItem is not string batch)
        {
            cleanFiles.Items.Clear();
            cleanFiles.Items.Add("先选择一个暂存批次。");
            return;
        }

        var files = data.ListQuarantinedLogs(batch);
        if (files.Count == 0 || MessageBox.Show(this,
            $"将还原 {files.Count} 个日志文件。现有同名日志会阻止还原。",
            "还原日志", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;

        int count = data.RestoreLogs(batch);
        cleanFiles.Items.Clear();
        cleanFiles.Items.Add($"已还原 {count} 个日志文件。");
        Write($"已从 {batch} 还原 {count} 个日志文件。", Color.LightGreen);
        RefreshQuarantineBatches();
    }

    private void SaveCleanupSettings()
    {
        Run(() =>
        {
            consoleSettings.Write("Cleanup", "BeforeStart", cleanOnStart.Checked);
            consoleSettings.Write("Cleanup", "RetainDays", (int)retention.Value);
            consoleSettings.Save();
        });
    }

    private async Task OfflineOperation(Func<Task> action, bool allowRunning = false)
    {
        if (busy) return;
        try
        {
            if (!allowRunning || !World.Running) EnsureOffline();
            busy = true;
            SyncControls();
            await action();
        }
        catch (Exception exception)
        {
            Report(exception);
        }
        finally
        {
            busy = false;
            SyncControls();
        }
    }

    private void Run(Action action, bool showMessage = true)
    {
        try { action(); }
        catch (Exception error)
        {
            if (showMessage) Report(error);
            else Write(error.Message, Color.LightSalmon);
        }
    }

    private void Report(Exception error)
    {
        Write(error.Message, Color.LightSalmon);
        MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void OnClosing(object? sender, FormClosingEventArgs args)
    {
        if (busy)
        {
            args.Cancel = true;
            return;
        }

        if (!World.Running) return;
        args.Cancel = true;
        if (MessageBox.Show(this, "关闭控制台前停止服务端并保存?", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
            StopAndClose();
    }

    private async void StopAndClose()
    {
        await StopServer();
        if (!World.Running && World.SaveAlert.Length == 0) Close();
    }

    private void Write(string text, Color color, bool timestamp = true)
    {
        if (log.TextLength > 180000)
        {
            string existing = log.Text;
            int boundary = existing.IndexOf('\n', 40000);
            log.Select(0, boundary < 0 ? 40000 : boundary + 1);
            log.SelectedText = "";
        }
        log.SelectionStart = log.TextLength;
        log.SelectionColor = color;
        log.AppendText((timestamp ? $"{DateTime.Now:HH:mm:ss}  " : "") + text + Environment.NewLine);
        log.ScrollToCaret();
    }

    private TabPage Page(string name)
    {
        var page = new TabPage(name) { BackColor = Surface, Padding = new Padding(14) };
        tabs.TabPages.Add(page);
        return page;
    }

    private static FlowLayoutPanel Rows(DockStyle dock) => new()
    {
        Dock = dock, FlowDirection = FlowDirection.TopDown, WrapContents = false,
        AutoScroll = dock == DockStyle.Fill, AutoSize = dock == DockStyle.Top, Padding = new Padding(0, 4, 0, 8)
    };

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 5) };
        row.Controls.AddRange(controls);
        return row;
    }

    private static Label Heading(string text) => new()
    {
        Text = text, AutoSize = true, ForeColor = Accent, Font = new Font("Microsoft YaHei UI", 14, FontStyle.Bold),
        Margin = new Padding(0, 4, 0, 14)
    };

    private static Button Button(string text, Action action)
    {
        var button = new Button { Text = text, AutoSize = true, Padding = new Padding(6, 2, 6, 2) };
        button.Click += (_, _) => action();
        return button;
    }
}
