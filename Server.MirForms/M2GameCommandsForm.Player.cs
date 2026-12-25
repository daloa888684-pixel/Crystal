using Server.MirEnvir;

namespace Server;

internal sealed partial class M2GameCommandsForm
{
    private GroupBox BuildPlayerCommandSettings()
    {
        var command = new ComboBox { Name = "PlayerCommand", DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        var alias = new TextBox { Name = "PlayerCommandAlias", MaxLength = 32, Width = 145 };
        var level = new NumericUpDown { Name = "PlayerCommandLevel", Maximum = ushort.MaxValue, Width = 76 };
        var save = new Button { Text = "保存并生效", AutoSize = true };
        var status = new Label { AutoSize = true, MaximumSize = new Size(550, 0) };
        IReadOnlyList<PlayerCommandSetting> rows = Array.Empty<PlayerCommandSetting>();

        bool TryRead(string select = null)
        {
            try
            {
                rows = Envir.Main.GetPlayerCommandSettings();
                command.Items.Clear();
                command.Items.AddRange(rows.Select(item => (object)item.Name).ToArray());
                command.SelectedIndex = select == null ? 0 : command.Items.IndexOf(select);
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
            {
                save.Enabled = false;
                status.Text = $"读取命令失败。{error.Message}";
                return false;
            }
        }

        command.SelectedIndexChanged += (_, _) =>
        {
            int index = command.SelectedIndex;
            save.Enabled = index >= 0;
            if (index < 0) return;
            var row = rows[index];
            alias.Text = row.Alias;
            level.Value = row.MinimumRoleLevel;
        };
        save.Click += (_, _) =>
        {
            if (command.SelectedItem is not string name) return;
            try
            {
                Envir.Main.UpdatePlayerCommand(name, alias.Text.Trim().TrimStart('@'), (ushort)level.Value);
                if (TryRead(name)) status.Text = $"已保存 @{name}。";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
            {
                status.Text = $"设置未保存。{error.Message}";
            }
        };
        TryRead();

        var current = new FlowLayoutPanel { AutoSize = true };
        current.Controls.AddRange([command, save]);
        return M2OptionLayout.Group("内置玩家命令设置（默认值待调）",
            ("原命令", current), ("追加别名（空为停用）", alias), ("最低人物等级（0 沿用）", level), (null, status));
    }
}
