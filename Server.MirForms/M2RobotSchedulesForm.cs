using Server.MirEnvir;

namespace Server;

internal sealed class M2RobotSchedulesForm : Form
{
    public M2RobotSchedulesForm()
    {
        Text = "Robot 机器人脚本";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(730, 510);
        MinimumSize = new Size(560, 360);
        AutoScaleMode = AutoScaleMode.Font;

        var enable = new CheckBox { Name = "RobotSchedulesEnabled", AutoSize = true, Text = "启用 Robot 定时任务（默认值待调）" };
        var script = new TextBox
        {
            Name = "RobotScheduleScript", Dock = DockStyle.Fill, Multiline = true,
            WordWrap = false, ScrollBars = ScrollBars.Both, AcceptsReturn = true, MaxLength = 0
        };
        var save = new Button { Name = "SaveRobotSchedules", AutoSize = true, Text = "保存" };
        var reload = new Button { Name = "ReloadRobotSchedules", AutoSize = true, Text = "重读" };
        var close = new Button { AutoSize = true, Text = "关闭", DialogResult = DialogResult.Cancel };
        var status = new Label { Name = "RobotScheduleStatus", AutoSize = true };
        var controls = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        controls.Controls.AddRange([save, reload, close]);

        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(12) };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(enable, 0, 0);
        content.Controls.Add(new Label
        {
            AutoSize = true,
            Text = "#AutoRun NPC SEC/MIN/HOUR/DAY/RUNONWEEK 时间 @页名，任务与页面写在同一文件。"
        }, 0, 1);
        content.Controls.Add(script, 0, 2);
        content.Controls.Add(controls, 0, 3);
        content.Controls.Add(status, 0, 4);
        Controls.Add(content);
        CancelButton = close;

        EditorFile original = null;
        try
        {
            original = new EditorFile(RobotScheduleSettings.FileName);
            var saved = RobotScheduleSettings.Read();
            enable.Checked = saved.Enabled;
            script.Text = saved.Script.ReplaceLineEndings();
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
                new RobotScheduleSettings(enable.Checked, script.Text).Save(original);
                status.Text = "已保存 RobotManage.txt，点重读或重启服务端后生效。";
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
            world.ReloadConfiguration(Envir.ConfigurationReload.RobotSchedules);
            status.Text = "已请求重读，以 M2 日志为准。";
        };
    }
}
