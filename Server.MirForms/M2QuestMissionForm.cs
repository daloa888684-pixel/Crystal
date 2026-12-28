using Server.MirEnvir;

namespace Server;

internal sealed class M2QuestMissionForm : Form
{
    public M2QuestMissionForm()
    {
        Text = "QMission 任务脚本";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(720, 460);
        MinimumSize = new Size(545, 330);
        AutoScaleMode = AutoScaleMode.Font;

        var enabled = new CheckBox { Name = "QuestMissionEnabled", AutoSize = true, Text = "启用任务脚本（默认值待调）" };
        var entries = new TextBox { Name = "QuestMissionPages", Dock = DockStyle.Fill };
        var script = new TextBox
        {
            Name = "QuestMissionScript", Dock = DockStyle.Fill, Multiline = true,
            WordWrap = false, ScrollBars = ScrollBars.Both, AcceptsReturn = true, MaxLength = 0
        };
        var status = new Label { Name = "QuestMissionStatus", AutoSize = true };
        var save = new Button { Name = "SaveQuestMission", AutoSize = true, Text = "保存" };
        var reload = new Button { Name = "ReloadQuestMission", AutoSize = true, Text = "重读" };
        var close = new Button { AutoSize = true, Text = "关闭", DialogResult = DialogResult.Cancel };
        var controls = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        controls.Controls.AddRange([save, reload, close]);

        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(12) };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(enabled, 0, 0);
        content.Controls.Add(new Label { AutoSize = true, Text = "公开任务页（逗号分隔，玩家输入 @任务脚本 页名）" }, 0, 1);
        content.Controls.Add(entries, 0, 2);
        content.Controls.Add(script, 0, 3);
        content.Controls.Add(controls, 0, 4);
        content.Controls.Add(status, 0, 5);
        Controls.Add(content);
        CancelButton = close;

        EditorFile original = null;
        try
        {
            original = new EditorFile(QuestMissionSettings.FileName);
            var settings = QuestMissionSettings.Read();
            enabled.Checked = settings.Enabled;
            entries.Text = settings.Pages;
            script.Text = settings.Script.ReplaceLineEndings();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
        {
            // 没读出来就不让存，不然存下去的是一张空的，原来写的全没了。
            status.Text = error.Message + " 请先改好文件再打开这个窗口。";
            save.Enabled = false;
        }
        save.Click += (_, _) =>
        {
            try
            {
                new QuestMissionSettings(enabled.Checked, entries.Text.Trim(), script.Text).Save(original);
                status.Text = "已保存 QMission-0.txt。点重读或重启服务端后生效。";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
            {
                status.Text = error.Message;
            }
        };
        var world = Envir.Main;
        reload.Enabled = world.NetworkListening;
        reload.Click += (_, _) =>
        {
            world.ReloadConfiguration(Envir.ConfigurationReload.QuestMission);
            status.Text = "已请求重读已保存的脚本，结果见 M2 日志。";
        };
    }
}
