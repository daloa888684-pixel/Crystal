using Server.MirEnvir;

namespace Server;

internal sealed class M2MonsterSpeechForm : Form
{
    private readonly TextBox speech = new()
    {
        Name = "MonsterSpeechText", Dock = DockStyle.Fill, Multiline = true,
        WordWrap = false, ScrollBars = ScrollBars.Both, AcceptsReturn = true, MaxLength = 0
    };
    private readonly Label status = new() { AutoSize = true, Name = "MonsterSpeechStatus" };

    public M2MonsterSpeechForm()
    {
        Text = "怪物说话设置";
        ClientSize = new Size(720, 450);
        MinimumSize = new Size(530, 300);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Font;

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(12)
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(new Label
        {
            AutoSize = true,
            Text = "怪物数据库原名 | Spawn 出生 / Attack 攻击 / Death 死亡 | 对白（默认值待调）"
        }, 0, 0);
        content.Controls.Add(speech, 0, 1);

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        var save = new Button { Name = "SaveMonsterSpeech", Text = "保存并重载", AutoSize = true };
        var reload = new Button { Name = "ReloadMonsterSpeech", Text = "从磁盘重载", AutoSize = true };
        var close = new Button { Text = "关闭", DialogResult = DialogResult.Cancel, AutoSize = true };
        buttons.Controls.AddRange(new Control[] { save, reload, close });
        content.Controls.Add(buttons, 0, 2);
        content.Controls.Add(status, 0, 3);
        Controls.Add(content);
        CancelButton = close;

        speech.Text = SmallGameConfigs.ReadMonsterSpeech().ReplaceLineEndings();
        save.Click += (_, _) => UpdateSpeech(speech.Text);
        reload.Click += (_, _) =>
        {
            if (speech.Modified && MessageBox.Show(this, "用已保存的文件替换当前编辑内容？", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            UpdateSpeech(null);
        };
    }

    private void UpdateSpeech(string textToSave)
    {
        if (!SmallGameConfigs.TryUpdateMonsterSpeech(textToSave, out string result, out string appliedText))
        {
            status.Text = result;
            return;
        }

        if (textToSave == null)
            speech.Text = appliedText.ReplaceLineEndings();
        speech.Modified = false;
        status.Text = result;
    }
}
