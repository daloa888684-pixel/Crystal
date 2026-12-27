using System.Diagnostics;
using Server.MirEnvir;

namespace Server;

internal sealed class M2DatabaseStatusForm : Form
{
    private readonly Envir world = Envir.Main;
    private readonly Label versions = ValueLabel("DatabaseVersions");
    private readonly Label interval = ValueLabel("DatabaseInterval");
    private readonly Label counts = ValueLabel("DatabaseCounts");
    private readonly Label saveState = ValueLabel("DatabaseSaveState");
    private readonly DataGridView files = new()
    {
        Name = "DatabaseFiles", BackgroundColor = SystemColors.Window, Dock = DockStyle.Fill, ReadOnly = true, RowHeadersVisible = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
    };
    private readonly Button accountBackups = new() { Name = "DatabaseAccountBackups", Text = "查看账号备份", AutoSize = true };
    private readonly Button worldBackups = new() { Name = "DatabaseWorldBackups", Text = "查看世界库备份", AutoSize = true };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };

    public M2DatabaseStatusForm()
    {
        Text = "数据库与存档";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(930, 460);
        MinimumSize = new Size(740, 350);
        MinimizeBox = false;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 3 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Math.Max(150, 4 * Font.Height + 65)));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var summary = new GroupBox { Text = "本机存档", Dock = DockStyle.Fill, Padding = new Padding(8) };
        var values = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4 };
        values.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148));
        values.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        (string Label, Label Value)[] facts =
        [
            ("数据库版本", versions), ("自动存档周期", interval),
            ("已加载数据", counts), ("写入状态", saveState)
        ];
        for (int row = 0; row < facts.Length; row++)
        {
            values.RowStyles.Add(new RowStyle(SizeType.Percent, 25));
            values.Controls.Add(new Label { Text = facts[row].Label, Anchor = AnchorStyles.Left, AutoSize = true }, 0, row);
            facts[row].Value.Anchor = AnchorStyles.Left;
            values.Controls.Add(facts[row].Value, 1, row);
        }
        summary.Controls.Add(values);
        layout.Controls.Add(summary, 0, 0);

        (string Name, string Title, int Weight)[] schema =
        [
            ("Name", "数据文件", 15), ("State", "状态", 10), ("Length", "大小", 10),
            ("Written", "最后修改", 21), ("Path", "绝对路径", 44)
        ];
        foreach (var (name, title, weight) in schema)
        {
            int column = files.Columns.Add(name, title);
            files.Columns[column].FillWeight = weight;
            files.Columns[column].SortMode = DataGridViewColumnSortMode.NotSortable;
        }
        files.Rows.Add("世界库", null, null, null, Path.GetFullPath(Envir.DatabasePath));
        files.Rows.Add("账号与角色库", null, null, null, Path.GetFullPath(Envir.AccountPath));
        layout.Controls.Add(files, 0, 1);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var settings = new Button { Name = "DatabaseSaveSettings", Text = "存档设置", AutoSize = true };
        settings.Click += (_, _) =>
        {
            using var form = new ConfigForm(ConfigForm.SetupPage.Maintenance);
            form.ShowDialog(this);
            RefreshStatus();
        };
        accountBackups.Click += (_, _) => OpenFolder(Envir.AccountsBackUpPath);
        worldBackups.Click += (_, _) => OpenFolder(Envir.DatabaseBackUpPath);
        actions.Controls.AddRange([settings, accountBackups, worldBackups]);
        layout.Controls.Add(actions, 0, 2);

        Controls.Add(layout);
        timer.Tick += (_, _) => RefreshStatus();
        Shown += (_, _) =>
        {
            RefreshStatus();
            timer.Start();
        };
    }

    private static Label ValueLabel(string name) => new() { Name = name, AutoSize = true };

    private void RefreshStatus()
    {
        versions.Text = $"已读 {Envir.LoadVersion} / 引擎 {Envir.Version}";
        interval.Text = $"{Settings.SaveDelay} 分钟";
        counts.Text = world.NetworkListening
            ? $"{world.MapInfoList.Count} 张地图 · {world.AccountList.Count} 个账号 · {world.CharacterList.Count} 个角色"
            : "等待游戏服务就绪";
        string alarm = Envir.ConsoleSaveAlert;
        saveState.ForeColor = alarm.Length > 0 ? Color.Red : SystemColors.ControlText;
        saveState.Text = alarm.Length > 0 ? alarm : world.Saving ? "账号库正在写入" : "当前无账号库写入";
        RefreshFile(files.Rows[0], Envir.DatabasePath, false);
        RefreshFile(files.Rows[1], Envir.AccountPath, world.Saving);
        accountBackups.Enabled = Directory.Exists(Envir.AccountsBackUpPath);
        worldBackups.Enabled = Directory.Exists(Envir.DatabaseBackUpPath);
    }

    private static void RefreshFile(DataGridViewRow row, string path, bool writing)
    {
        var file = new FileInfo(path);
        string state = writing ? "写入中" : "暂无文件";
        string size = "—", written = "—";
        try
        {
            if (file.Exists)
            {
                size = $"{file.Length:N0} 字节";
                written = file.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss");
                if (!writing) state = "可用";
            }
        }
        catch (IOException) { state = "等待刷新"; }
        catch (UnauthorizedAccessException) { state = "无法读取"; }
        row.Cells[1].Value = state;
        row.Cells[2].Value = size;
        row.Cells[3].Value = written;
    }

    private void OpenFolder(string path)
    {
        try
        {
            string absolute = Path.GetFullPath(path);
            if (!Directory.Exists(absolute)) throw new DirectoryNotFoundException(absolute);
            using var process = Process.Start(new ProcessStartInfo(absolute) { UseShellExecute = true });
        }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, $"无法打开备份目录。{error.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}
