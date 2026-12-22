using Server.MirEnvir;

namespace Server
{
    public partial class ConfigForm
    {
        private Button CreateLineNoticeButton()
        {
            var button = new Button { Name = "EditLineNotice", Text = "编辑并重载公告", AutoSize = true };
            button.Click += (_, _) => ShowLineNoticeEditor();
            return button;
        }

        private void ShowLineNoticeEditor()
        {
            using Form dialog = new()
            {
                Text = "定时公告",
                ClientSize = new Size(660, 420),
                MinimumSize = new Size(500, 280),
                StartPosition = FormStartPosition.CenterParent,
            };
            var text = new TextBox
            {
                Name = "LineNoticeText",
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                AcceptsReturn = true,
                WordWrap = false,
            };
            try
            {
                text.Text = SmallGameConfigs.ReadNoticeText().ReplaceLineEndings();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, error.Message, "读取公告失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            var save = new Button { Text = "保存并生效", AutoSize = true, Name = "SaveLineNotice" };
            var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, AutoSize = true };
            var status = new Label { AutoSize = true, Text = "每行填 间隔秒数|#RRGGBB|公告。以分号开头的行是注释。" };
            var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44 };
            footer.Controls.AddRange(new Control[] { save, cancel, status });
            dialog.CancelButton = cancel;
            dialog.Controls.Add(text);
            dialog.Controls.Add(footer);
            save.Click += (_, _) =>
            {
                if (SmallGameConfigs.TrySaveNotices(text.Text, out string result)) dialog.DialogResult = DialogResult.OK;
                else MessageBox.Show(dialog, result, "保存公告失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            dialog.ShowDialog(this);
        }
    }
}
