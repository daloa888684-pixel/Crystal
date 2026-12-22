using System.Globalization;
using Server.MirNetwork;

namespace Server;

public partial class SMain
{
    private readonly TabPage connectionPage = new("连接列表");
    private readonly Label connectionSummary = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ListView connectionList = new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        HideSelection = false,
        MultiSelect = false
    };
    private string[] lastConnectionRows = Array.Empty<string>();
    private long nextConnectionRefresh;

    private TabPage CreateConnectionPage()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        connectionSummary.Padding = new Padding(8, 0, 0, 0);
        connectionSummary.BackColor = Color.FromArgb(231, 239, 249);
        connectionSummary.ForeColor = Color.FromArgb(33, 55, 81);
        layout.Controls.Add(connectionSummary, 0, 0);
        layout.Controls.Add(connectionList, 0, 1);
        connectionPage.Controls.Add(layout);

        connectionList.Columns.Add("编号", 62);
        connectionList.Columns.Add("会话状态", 119);
        connectionList.Columns.Add("客户端地址", 168);
        connectionList.Columns.Add("账号", 157);
        connectionList.Columns.Add("角色", 154);
        connectionList.Columns.Add("地图", 195);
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
        connectionSummary.Text = $"游戏  {endpoints.Game}     状态服务  {endpoints.Status}     当前连接  {clients.Length}";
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
            connection.Player?.CurrentMap?.Info.GameTitle ?? ""
        }).ToArray();
        string[] flattened = rows.SelectMany(row => row).ToArray();
        if (flattened.SequenceEqual(lastConnectionRows)) return;
        lastConnectionRows = flattened;

        connectionList.BeginUpdate();
        try
        {
            connectionList.Items.Clear();
            connectionList.Items.AddRange(rows.Select(row => new ListViewItem(row)).ToArray());
        }
        finally { connectionList.EndUpdate(); }
    }
}
