using Client;

namespace Launcher;

// 仅由玩家主动打开。取消不写文件，在这里保存也不热切换已打开的库。
internal sealed class ResourceSettings : Form
{
    private readonly CheckBox _enabled = new() { Text = "共用盛大客户端图库", AutoSize = true, Location = new(16, 16) };
    private readonly TextBox _folder = new() { Location = new(16, 74), Width = 398 };
    private readonly Button _browse = new() { Text = "选择目录", Location = new(424, 72), Size = new(92, 28) };
    private readonly ComboBox _version = new() { Location = new(16, 137), Width = 500, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _status = new() { Location = new(16, 174), Size = new(500, 58), AutoEllipsis = true };
    private readonly string _game;
    private readonly Action<string> _report;

    internal ResourceSettings(string game, Action<string> report)
    {
        _game = game;
        _report = report;
        Text = "共用图库设置";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ClientSize = new(532, 282);
        var save = new Button { Text = "保存", Location = new(326, 238), Size = new(90, 30) };
        var cancel = new Button { Text = "取消", Location = new(426, 238), Size = new(90, 30), DialogResult = DialogResult.Cancel };
        Controls.AddRange([_enabled, new Label { Text = "盛大客户端目录（选择包含 Data 的文件夹）", AutoSize = true, Location = new(16, 49) },
            _folder, _browse, new Label { Text = "补丁版本", AutoSize = true, Location = new(16, 113) }, _version, _status, save, cancel]);
        AcceptButton = save;
        CancelButton = cancel;
        _enabled.CheckedChanged += (_, _) => UpdateControls();
        _browse.Click += (_, _) =>
        {
            using var picker = new FolderBrowserDialog
            {
                Description = "选择盛大客户端根目录", ShowNewFolderButton = false, UseDescriptionForTitle = true
            };
            if (picker.ShowDialog(this) == DialogResult.OK) _folder.Text = picker.SelectedPath;
        };
        _version.SelectedIndexChanged += (_, _) => UpdateControls();
        save.Click += (_, _) =>
        {
            try
            {
                VersionProfile.Save(game, new(_enabled.Checked, _folder.Text.Trim(), SelectedId));
                DialogResult = DialogResult.OK;
            }
            catch (Exception e) when (ConfigError(e)) { ShowError(e); }
        };
        _version.Items.Add("不选补丁");
        _version.SelectedIndex = 0;
        try
        {
            var choice = VersionProfile.ReadChoice(game);
            _folder.Text = choice.Original;
            _enabled.Checked = choice.Enabled;
            foreach (string id in VersionProfile.Versions(game)) _version.Items.Add(id);
            if (choice.Version.Length > 0)
            {
                int index = _version.Items.IndexOf(choice.Version);
                _version.SelectedIndex = index >= 0 ? index : _version.Items.Add(choice.Version);
            }
            UpdateControls();
        }
        catch (Exception e) when (ConfigError(e)) { ShowError(e); }
    }

    private string SelectedId => _version.SelectedIndex > 0 ? (string)_version.SelectedItem : "";

    private void UpdateControls()
    {
        _folder.Enabled = _browse.Enabled = _version.Enabled = _enabled.Checked;
        _status.ForeColor = SystemColors.ControlText;
        _status.Text = "关闭时只用引擎自带图库。保存后下次进入游戏生效。";
        if (!_enabled.Checked) return;
        _status.Text = "只读原版目录，补丁只从当前版本读取。保存后下次进入游戏生效。";
        if (SelectedId.Length == 0) return;
        try { _status.Text = VersionProfile.Description(_game, SelectedId); }
        catch (Exception e) when (ConfigError(e)) { ShowError(e); }
    }

    private static bool ConfigError(Exception e) =>
        e is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException;

    private void ShowError(Exception error)
    {
        _status.ForeColor = Color.Firebrick;
        _status.Text = error.Message;
        _report(error.Message);
    }
}