// SPDX-License-Identifier: GPL-3.0-only
namespace ScriptCheckup.App;

/// <summary>改以前先列出来给他看。</summary>
internal sealed class RepairDialog : Form
{
    public RepairDialog(List<Change> changes)
    {
        Text = "改格式毛病";
        Font = new Font("Microsoft YaHei UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(820, 440);
        MinimumSize = new Size(560, 320);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        Padding = new Padding(12);

        var list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable };
        foreach (var (title, width) in new[] { ("文件", 260), ("行", 50), ("原来", 230), ("改成", 230) }) list.Columns.Add(title, LogicalToDeviceUnits(width));
        list.Items.AddRange(changes.Select(c => new ListViewItem([c.File, c.Line > 0 ? c.Line.ToString() : "", (c.Example ? "现在读成：" : "") + Seen(c.Before), (c.Example ? "转完是：" : "") + Seen(c.After)])).ToArray());

        var label = new Label { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 8), Text = $"会改下面这 {changes.Count(c => !c.Example)} 处，只动空格、#IF 的大小写和文件编码，命令和数字不碰。改以前会先备份到服务端文件夹里。" + (changes.Any(c => c.Example) ? "\n转编码的文件挑了几行中文，看一眼「转完是」后面的字对不对，不对就点「先不改」。" : "") };
        var yes = new Button { Text = "备份并改好", DialogResult = DialogResult.OK, AutoSize = true, MinimumSize = new Size(110, 30) };
        var no = new Button { Text = "先不改", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(96, 30) };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.AddRange([yes, no]);
        SizeChanged += (_, _) => label.MaximumSize = new Size(ClientSize.Width - 24, 0);
        Controls.Add(list);
        Controls.Add(label);
        Controls.Add(buttons);
        (AcceptButton, CancelButton) = (yes, no);
    }

    /// <summary>空格看不见，换成看得见的符号。</summary>
    private static string Seen(string text)
    {
        string body = text.TrimEnd(' ', '\t', '\u3000'), lead = body.TrimStart(' ', '\t', '\u3000');
        return new string('·', body.Length - lead.Length) + lead.Replace("\t", "→").Replace('\u3000', '□') + new string('·', text.Length - body.Length);
    }
}
