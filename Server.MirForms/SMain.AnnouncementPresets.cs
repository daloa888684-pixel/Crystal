using System.Text.Json;

namespace Server
{
    public partial class SMain
    {
        private readonly ComboBox _announcementPresets = new()
        {
            Name = "AnnouncementPresets", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill
        };

        private Control CreateAnnouncementPresetRow()
        {
            var table = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1 };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.Controls.Add(new Label { Text = "在线消息预设", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            table.Controls.Add(_announcementPresets, 1, 0);
            var save = new Button { Name = "SaveAnnouncementPreset", Text = "保存为预设", AutoSize = true };
            var remove = new Button { Text = "删除所选", AutoSize = true, Enabled = false };
            string path = Path.Combine(Settings.ConfigPath, "AnnouncementPresets.json");
            // 太长或超出 32 条的不进下拉框，存的时候照样留在文件里。
            string[] hidden = [];
            if (File.Exists(path))
            {
                try
                {
                    var values = JsonSerializer.Deserialize<string[]>(File.ReadAllText(path)) ?? [];
                    _announcementPresets.Items.AddRange(values.Where(value => !string.IsNullOrWhiteSpace(value) && value.Length <= 240)
                        .Distinct(StringComparer.Ordinal).Take(32).ToArray());
                    hidden = values.Where(value => value != null && !_announcementPresets.Items.Contains(value)).ToArray();
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
                {
                    MessageQueue.Enqueue("读取公告预设失败：" + error.Message);
                    save.Enabled = false;
                }
            }
            _announcementPresets.SelectedIndexChanged += (_, _) =>
            {
                remove.Enabled = _announcementPresets.SelectedItem is string;
                if (_announcementPresets.SelectedItem is string text) GlobalMessageTextBox.Text = text;
            };
            save.Click += (_, _) =>
            {
                string value = GlobalMessageTextBox.Text.Trim();
                if (value.Length is < 1 or > 240 || _announcementPresets.Items.Count >= 32 && !_announcementPresets.Items.Contains(value))
                {
                    MessageBox.Show(this, "每条预设须为 1 至 240 字，最多保存 32 条。", "公告预设");
                    return;
                }
                if (!_announcementPresets.Items.Contains(value) &&
                    ChangeAnnouncementPresets(path, [.. _announcementPresets.Items.Cast<string>(), value, .. hidden]))
                    _announcementPresets.Items.Add(value);
                if (_announcementPresets.Items.Contains(value)) _announcementPresets.SelectedItem = value;
            };
            remove.Click += (_, _) =>
            {
                if (_announcementPresets.SelectedItem is not string text || MessageBox.Show(this, "删除当前选中的公告预设？",
                    "公告预设", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                if (ChangeAnnouncementPresets(path, _announcementPresets.Items.Cast<string>().Where(value => value != text).Concat(hidden).ToArray()))
                    _announcementPresets.Items.Remove(text);
            };
            table.Controls.Add(save, 2, 0);
            table.Controls.Add(remove, 3, 0);
            return table;
        }

        private bool ChangeAnnouncementPresets(string path, string[] values)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonSerializer.Serialize(values));
                File.Move(temporary, path, overwrite: true);
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, error.Message, "公告预设保存失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            finally
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
