using Server.MirEnvir;
using Server.MirNetwork;

namespace Server;

internal sealed class M2GatewayDiagnosticsForm : Form
{
    private readonly Envir world = Envir.Main;
    private readonly DataGridView traffic = new()
    {
        Name = "GatewayTrafficTable", Dock = DockStyle.Fill, ReadOnly = true, RowHeadersVisible = false,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, MultiSelect = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        BackgroundColor = SystemColors.Window
    };
    private readonly Label limit = new() { Name = "GatewayLimits", AutoSize = true };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };

    public M2GatewayDiagnosticsForm()
    {
        Text = "连接诊断";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(920, 420);
        MinimumSize = new Size(710, 330);
        MinimizeBox = false;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10), ColumnCount = 1, RowCount = 3 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label
        {
            Text = "流量统计为当前游戏会话累计值，队列按封包计数。", AutoSize = true, Margin = new Padding(3, 5, 3, 8)
        }, 0, 0);
        foreach (var (name, caption, width) in new (string Name, string Caption, int Width)[]
        {
            ("Service", "连接服务", 16), ("Endpoint", "实际监听", 23), ("Count", "会话", 9),
            ("PendingReceived", "待处理", 10), ("PendingSend", "待发送", 10),
            ("Received", "接收字节", 16), ("Sent", "发送字节", 16)
        })
        {
            int column = traffic.Columns.Add(name, caption);
            traffic.Columns[column].FillWeight = width;
            traffic.Columns[column].SortMode = DataGridViewColumnSortMode.NotSortable;
        }
        traffic.Rows.Add("游戏连接", "", "", "", "", "", "");
        traffic.Rows.Add("状态查询", "", "—", "—", "—", "—", "—");
        layout.Controls.Add(traffic, 0, 1);

        var settings = new Button { Text = "网络连接设置", Name = "GatewayNetworkSettings", AutoSize = true };
        settings.Click += (_, _) =>
        {
            using var form = new ConfigForm(ConfigForm.SetupPage.Network);
            form.ShowDialog(this);
            RefreshConnections();
        };
        var actions = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2 };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        limit.Anchor = AnchorStyles.Left;
        actions.Controls.Add(limit, 0, 0);
        actions.Controls.Add(settings, 1, 0);
        layout.Controls.Add(actions, 0, 2);
        Controls.Add(layout);

        Shown += (_, _) =>
        {
            RefreshConnections();
            timer.Start();
        };
        timer.Tick += (_, _) => RefreshConnections();
    }

    private void RefreshConnections()
    {
        MirConnection[] clients;
        lock (world.Connections)
            clients = world.Connections.Where(client => client.Connected && !client.Disconnecting).ToArray();
        var stats = clients.Select(client => client.GetNetworkTraffic()).ToArray();
        var endpoints = world.GetActiveEndpoints();

        DataGridViewCellCollection game = traffic.Rows[0].Cells;
        game[1].Value = endpoints.Game;
        game[2].Value = clients.Length;
        game[3].Value = stats.Sum(client => client.ReceiveQueue);
        game[4].Value = stats.Sum(client => client.SendQueue);
        game[5].Value = stats.Sum(client => client.ReceivedBytes).ToString("N0");
        game[6].Value = stats.Sum(client => client.SentBytes).ToString("N0");
        traffic.Rows[1].Cells[1].Value = endpoints.Status;
        limit.Text = $"每 IP 上限 {Settings.MaxIP} · 最大在线 {Settings.MaxUser} · 超时 {Settings.TimeOut} 毫秒";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}
