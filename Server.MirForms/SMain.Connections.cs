using System.Globalization;
using Server.MirNetwork;
using GameEnvironment = Server.MirEnvir.Envir;

namespace Server;

public partial class SMain
{
    private readonly TabPage connectionPage = new("连接与会话");
    private readonly Label connectionSummary = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ListView connectionServices = CreateStatusList("ConnectionServices");
    private readonly ListView connectionList = CreateStatusList("ActiveSessions");
    private readonly Button connectionAccounts = new() { Text = "账号管理", AutoSize = true };
    private string[] lastConnectionRows = Array.Empty<string>();
    private string[] lastServiceRows = Array.Empty<string>();
    private long nextConnectionRefresh;

    private static ListView CreateStatusList(string name) => new()
    {
        Name = name,
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        HideSelection = false,
        MultiSelect = false
    };

    private TabPage CreateConnectionPage()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 176));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var serviceBox = new GroupBox { Text = "服务状态", Dock = DockStyle.Fill, Padding = new Padding(7) };
        connectionServices.Columns.Add("服务", 140);
        connectionServices.Columns.Add("状态", 130);
        connectionServices.Columns.Add("当前设置或数据", 465);
        serviceBox.Controls.Add(connectionServices);
        layout.Controls.Add(serviceBox, 0, 0);

        var actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, AutoSize = true };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        connectionSummary.AutoSize = true;
        connectionSummary.MinimumSize = new Size(0, 30);
        connectionSummary.Padding = new Padding(3, 0, 0, 0);
        var settings = new Button { Text = "网络与登录设置", AutoSize = true };
        settings.Click += (_, _) => serverToolStripMenuItem.PerformClick();
        connectionAccounts.Click += (_, _) => accountsToolStripMenuItem1.PerformClick();
        actions.Controls.Add(connectionSummary, 0, 0);
        actions.Controls.Add(settings, 1, 0);
        actions.Controls.Add(connectionAccounts, 2, 0);
        layout.Controls.Add(actions, 0, 1);

        connectionList.Columns.Add("编号", 62);
        connectionList.Columns.Add("会话状态", 105);
        connectionList.Columns.Add("客户端地址", 157);
        connectionList.Columns.Add("账号", 135);
        connectionList.Columns.Add("角色", 135);
        connectionList.Columns.Add("地图", 150);
        layout.Controls.Add(connectionList, 0, 2);
        connectionPage.Controls.Add(layout);
        connectionPage.Enter += (_, _) =>
        {
            nextConnectionRefresh = 0;
            UpdateConnectionPage();
        };
        return connectionPage;
    }

    private void UpdateConnectionPage()
    {
        if (MainTabs.SelectedTab != connectionPage || Environment.TickCount64 < nextConnectionRefresh) return;
        nextConnectionRefresh = Environment.TickCount64 + 1000;

        MirConnection[] clients;
        lock (Envir.Connections)
            clients = Envir.Connections.Where(connection => connection.Connected && !connection.Disconnecting).ToArray();
        var endpoints = Envir.GetActiveEndpoints();
        bool running = Envir.NetworkListening;
        connectionAccounts.Enabled = running;
        connectionSummary.Text = $"会话  {clients.Length}   等待登录  {clients.Count(c => c.Stage == GameStage.Login)}   游戏中  {clients.Count(c => c.Stage == GameStage.Game)}";

        string[][] services =
        [
            ["游戏连接", running ? "监听中" : "未监听", running ? endpoints.Game : $"配置地址 {Settings.IPAddress}:{Settings.Port}"],
            ["登录与选角", !running ? "服务未运行" : Settings.AllowLogin ? "允许登录" : "已关闭登录",
                $"注册 {Toggle(Settings.AllowNewAccount)} · 创建角色 {Toggle(Settings.AllowNewCharacter)} · 修改密码 {Toggle(Settings.AllowChangePassword)}"],
            ["状态查询", endpoints.Status == "未监听" ? "未监听" : "监听中", endpoints.Status],
            DatabaseRow("世界数据库", GameEnvironment.DatabasePath, running ? $"{Envir.MapInfoList.Count} 个地图配置" : ""),
            DatabaseRow("账号与角色库", GameEnvironment.AccountPath,
                running ? $"{Envir.AccountList.Count} 个账号 · {Envir.CharacterList.Count} 个角色" : ""),
        ];
        RefreshRows(connectionServices, services, ref lastServiceRows);

        string[][] rows = clients.Select((connection, index) => new[]
        {
            (index + 1).ToString(CultureInfo.InvariantCulture),
            connection.Stage switch
            {
                GameStage.Game => "游戏中",
                GameStage.Select => "角色选择",
                GameStage.Login => "等待登录",
                GameStage.Observer => "观战",
                _ => "正在握手"
            },
            connection.IPAddress,
            connection.Account?.AccountID ?? "",
            connection.Player?.Name ?? "",
            connection.Player?.CurrentMap?.Info?.GameTitle ?? ""
        }).ToArray();
        RefreshRows(connectionList, rows, ref lastConnectionRows);
    }

    private static string Toggle(bool enabled) => enabled ? "允许" : "关闭";

    private static string[] DatabaseRow(string label, string path, string counts)
    {
        string filename = Path.GetFileName(path);
        if (!File.Exists(path)) return [label, "文件尚未生成", filename];
        string saved = File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        string details = counts.Length == 0 ? "" : $" · {counts}";
        return [label, "文件存在", $"{filename} · 文件时间 {saved}{details}"];
    }

    private static void RefreshRows(ListView view, string[][] rows, ref string[] previous)
    {
        string[] flattened = rows.SelectMany(row => row).ToArray();
        if (flattened.SequenceEqual(previous)) return;
        previous = flattened;

        view.BeginUpdate();
        try
        {
            view.Items.Clear();
            view.Items.AddRange(rows.Select(row => new ListViewItem(row)).ToArray());
        }
        finally { view.EndUpdate(); }
    }
}
