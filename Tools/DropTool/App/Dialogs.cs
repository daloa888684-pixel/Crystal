// SPDX-License-Identifier: GPL-3.0-only
namespace DropTool.App;

/// <summary>写进文件之前给用户看的对照表。点了“写进文件”才真的写。</summary>
internal sealed class PreviewDialog : Form
{
    public PreviewDialog(Plan plan, Font font, bool running)
    {
        Text = "先看一眼要改什么：" + plan.Title;
        Font = font;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1190, 600);
        MinimumSize = new Size(700, 400);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = false;

        var grid = new Grid<PlanRow>(
            ("东西", 130, r => r.What, null), ("改之前", 140, r => r.Old.Length > 0 ? r.Old.Replace("\t", "［Tab］") : "（新加的）", null), ("改之后", 140, r => r.New.Replace("\t", "［Tab］"), null),
            ("原来", 160, r => r.Before, null), ("改完", 160, r => r.After, null), ("哪些怪", 145, r => r.Who, null),
            ("说明", 170, r => r.Note, null), ("文件", 110, r => r.File + (r.Line >= 0 ? $" 第 {r.Line + 1} 行" : " 末尾"), null))
        { Colour = r => r.Sure ? Color.Firebrick : r.Note.Length > 0 ? Ui.Orange : null };
        int sure = plan.Rows.Count(r => r.Sure);
        var top = new Label { AutoSize = true, Margin = new Padding(3, 3, 3, 6), Text = $"一共改 {plan.Rows.Count:N0} 行，在 {plan.FileNames.Count():N0} 个文件里。写之前会自动备份，在「退回」那一页点一下就能变回来。" + (sure > 0 ? $"\n注意：标红的 {sure:N0} 行改完变成每只必掉，看清楚是不是你要的。" : "") };
        var folder = new Label { AutoSize = true, Margin = new Padding(3, 3, 3, 6), ForeColor = Color.Firebrick, Text = "要写进：" + plan.World.DropsFolder + "\n先在测试服上试，没问题再改正式服。" + (running ? "\n服务端正开着：写完要在游戏里用 GM 号打 @RELOADDROPS，或者点 M2 的「工具 → 重载 → 爆率」，才会生效。" : "") };
        top.WrapIn(this);
        folder.WrapIn(this);
        var skipped = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Height = 90, Dock = DockStyle.Fill, Visible = plan.Skipped.Count > 0, Text = $"有 {plan.Skipped.Count} 行没改：\r\n" + string.Join("\r\n", plan.Skipped.Take(500)) };
        var write = Ui.Button($"写进文件（{plan.Rows.Count:N0} 行）", (_, _) => DialogResult = DialogResult.OK, true);
        write.Enabled = plan.Rows.Count > 0;
        var cancel = Ui.Button("不改了", (_, _) => DialogResult = DialogResult.Cancel);
        var buttons = Ui.Row(cancel, write);
        buttons.FlowDirection = FlowDirection.RightToLeft;
        Controls.Add(Ui.Stack(grid, top, grid, skipped, folder, buttons));
        CancelButton = cancel;
        grid.Show(plan.Rows);
    }
}

/// <summary>改一条或加一行时填的小窗口。</summary>
internal sealed class EditDialog : Form
{
    private readonly ComboBox _kind;
    private readonly NumericUpDown _number = Ui.Number(2, 0.01M, int.MaxValue, 130, 2);
    private readonly ItemBox _item;
    private readonly CheckBox _quest = new() { Text = "接了任务的人才掉", AutoSize = true };
    private readonly Label _unit = Ui.Label("");
    private readonly FlowLayoutPanel _numberRow, _itemRow;

    public Edit Result => new((EditKind)_kind.SelectedItem!, (double)_number.Value, _item.Text.Trim(), _quest.Checked);

    public EditDialog(World world, Font font, string about, IEnumerable<EditKind> kinds)
    {
        Text = "怎么改";
        Font = font;
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _kind = Ui.Pick(150, kinds.Cast<object>().ToArray());
        _item = new ItemBox(world) { Width = 260 };
        _numberRow = Ui.Row(Ui.Label("数字"), _number, _unit);
        _itemRow = Ui.Row(Ui.Label("物品"), _item);
        var ok = Ui.Button("看看会怎么变", (_, _) => DialogResult = DialogResult.OK, true);
        var cancel = Ui.Button("取消", (_, _) => DialogResult = DialogResult.Cancel);
        var what = new Label { Text = about, AutoSize = true, MaximumSize = new Size(420, 0), Margin = new Padding(3, 3, 3, 8) };
        var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Padding = new Padding(10) };
        stack.Controls.AddRange([what, Ui.Row(Ui.Label("做什么"), _kind), _itemRow, _numberRow, _quest, Ui.Row(ok, cancel)]);
        foreach (Control row in stack.Controls) row.Dock = DockStyle.None;
        Controls.Add(stack);
        (AcceptButton, CancelButton) = (ok, cancel);
        _kind.SelectedIndexChanged += (_, _) => Arrange();
        Arrange();
    }

    private void Arrange() => Arrange((EditKind)_kind.SelectedItem!, _numberRow, _number, _unit, _itemRow, _quest);

    /// <summary>只留下这种改法用得上的格子。批量那一页也用。</summary>
    public static void Arrange(EditKind kind, Control numberRow, NumericUpDown number, Label unit, Control itemRow, Control quest)
    {
        bool times = kind is EditKind.更容易爆 or EditKind.更难爆;
        numberRow.Visible = times || kind is EditKind.几率改成 or EditKind.加一行;
        itemRow.Visible = kind is EditKind.换成别的物品 or EditKind.加一行;
        quest.Visible = kind == EditKind.加一行;
        number.DecimalPlaces = times ? 2 : 0;
        if (!times && number.Value < 10) number.Value = 100; else if (times && number.Value >= 100) number.Value = 2;
        unit.Text = times ? "倍" : "← 斜杠后面的数，100 就是 1/100";
    }
}

/// <summary>写物品名的格子，打几个字会列出来给你选。写“金币 5000”就是金币。</summary>
internal sealed class ItemBox : TextBox
{
    public ItemBox(World? world)
    {
        PlaceholderText = "物品名、「金币 5000」，限量写「物品|@页名」";
        Anchor = AnchorStyles.Left;
        Use(world);
    }

    public void Use(World? world)
    {
        if (world == null) return;
        var names = new AutoCompleteStringCollection();
        names.AddRange(world.Items.Select(Names.Item).Concat(world.Items.Select(i => i.Name)).Distinct().ToArray());
        (AutoCompleteCustomSource, AutoCompleteSource, AutoCompleteMode) = (names, AutoCompleteSource.CustomSource, AutoCompleteMode.Suggest);
    }
}
