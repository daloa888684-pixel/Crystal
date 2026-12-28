using Server.MirEnvir;

namespace Server;

internal sealed class M2ExtraSafeZonesForm : Form
{
    public M2ExtraSafeZonesForm()
    {
        Text = "地图安全区";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(680, 430);
        MinimumSize = new Size(510, 305);
        AutoScaleMode = AutoScaleMode.Font;

        var original = new EditorFile(ExtraMapSafeZones.FileName);
        var box = new TextBox
        {
            Name = "ExtraSafeZonesText", Dock = DockStyle.Fill, Multiline = true, WordWrap = false,
            ScrollBars = ScrollBars.Both, AcceptsReturn = true, MaxLength = 0,
            Text = ExtraMapSafeZones.ReadText().ReplaceLineEndings()
        };
        var status = new Label { Name = "ExtraSafeZonesStatus", AutoSize = true };
        var save = new Button { Name = "SaveExtraSafeZones", Text = "保存", AutoSize = true };
        var close = new Button { Text = "关闭", DialogResult = DialogResult.Cancel, AutoSize = true };
        var controls = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        controls.Controls.AddRange(new Control[] { save, close });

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
            AutoSize = true, Text = "附加安全区（默认值待调），每行填写 地图资源键 | X | Y | 半径。服务端重启后生效。"
        }, 0, 0);
        content.Controls.Add(box, 0, 1);
        content.Controls.Add(controls, 0, 2);
        content.Controls.Add(status, 0, 3);
        Controls.Add(content);
        CancelButton = close;

        save.Click += (_, _) =>
        {
            try
            {
                ExtraMapSafeZones.Save(box.Text, original);
                status.Text = "已保存 Envir/ExtraSafeZones.txt，服务端重启后生效。";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
            {
                status.Text = error.Message;
            }
        };
    }
}
