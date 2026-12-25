using Server.MirEnvir;

namespace Server;

internal sealed class M2ChatBanListForm : Form
{
    private readonly DataGridView _grid = new()
    {
        Name = "ChatBanPreview", Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
        AllowUserToDeleteRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
    };
    private readonly CheckBox _confirm = new()
    {
        Name = "ConfirmChatBanClear", Text = "确认清除预检列出的禁言", AutoSize = true
    };
    private readonly Button _clear = new() { Name = "ClearChatBans", Text = "确认清除", AutoSize = true };
    private readonly Label _status = new() { Name = "ChatBanStatus", AutoSize = true };
    private IReadOnlyList<ChatBanStore.Entry> _preview = [];

    public M2ChatBanListForm()
    {
        Text = "清除禁言列表";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(670, 420);
        MinimumSize = new Size(490, 300);
        AutoScaleMode = AutoScaleMode.Font;

        _grid.Columns.Add("Character", "角色");
        _grid.Columns.Add("Id", "角色编号");
        _grid.Columns.Add("Expiry", "禁言到期（主机时间）");

        var refresh = new Button { Name = "PreviewChatBans", Text = "重新预检", AutoSize = true };
        var close = new Button { Text = "关闭", AutoSize = true, DialogResult = DialogResult.Cancel };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        actions.Controls.AddRange([refresh, _confirm, _clear, close]);

        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(12) };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(new Label { AutoSize = true, Text = "打开页面只预检（默认值待调）。确认后才清除预检中的禁言。" }, 0, 0);
        content.Controls.Add(_grid, 0, 1);
        content.Controls.Add(actions, 0, 2);
        content.Controls.Add(_status, 0, 3);
        Controls.Add(content);
        CancelButton = close;
        refresh.Click += (_, _) => RefreshPreview();
        _confirm.CheckedChanged += (_, _) => UpdateButtons();
        _clear.Click += (_, _) =>
        {
            if (!_confirm.Checked) return;
            try
            {
                int count = ChatBanStore.Clear(_preview);
                RefreshPreview();
                _status.Text = $"已解除 {count} 项禁言。当前预检还有 {_preview.Count} 项。";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                _confirm.Checked = false;
                _status.Text = error.Message;
            }
        };
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        _preview = ChatBanStore.Preview();
        _grid.Rows.Clear();
        foreach (var entry in _preview)
        {
            string name = Envir.Main.GetCharacterInfo(entry.CharacterId)?.Name ?? "(未知角色)";
            _grid.Rows.Add(name, entry.CharacterId, entry.UntilUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"));
        }

        _confirm.Checked = false;
        UpdateButtons();
        _status.Text = $"预检发现 {_preview.Count} 项有效禁言。";
    }

    private void UpdateButtons()
    {
        _confirm.Enabled = _preview.Count != 0;
        _clear.Enabled = _preview.Count != 0 && _confirm.Checked;
    }
}
