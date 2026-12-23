using Server.MirEnvir;

namespace Server;

internal sealed partial class M2GroupedSettingsForm
{
    private void AddStrengtheningPages()
    {
        const string config = "Strengthen.ini";
        const string section = "Strengthen";
        IniPage("基本参数", config, "保存后提交给服务端重读。生效值可在「逐级条件」刷新查看。",
            ("启用与显示",
            [
                Flag("开启装备强化", section, "Enabled", true),
                Flag("允许使用 @强化", section, "PlayerCommand", true),
                Flag("在装备名称显示强化等级", section, "ShowLevelInName", true),
                Number("最高强化级别", section, "MaxLevel", 15, 0, StrengthenTable.HardMaxLevel)
            ]),
            ("保护材料与公告",
            [
                TextValue("保护道具", section, "ProtectItem"),
                Number("每次保护用量", section, "ProtectCount", 1, 1, ushort.MaxValue),
                Number("公告起始级（0 关闭）", section, "AnnounceFrom", 7, 0, byte.MaxValue)
            ]));

        var page = Page("逐级条件", "展示服务端当前使用的成功率、材料、费用和失败规则。");
        var table = new DataGridView
        {
            Name = "StrengtheningActiveRules", Dock = DockStyle.Fill, ReadOnly = true, RowHeadersVisible = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, MultiSelect = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, BackgroundColor = SystemColors.Window
        };
        foreach (var (name, size) in new[] { ("等级", 10), ("成功率", 12), ("金币", 12), ("元宝", 12),
            ("材料", 23), ("数量", 10), ("失败处理", 15), ("公告", 9) })
        {
            var column = table.Columns[table.Columns.Add(name, name)];
            column.FillWeight = size;
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
        }

        var summary = new Label { Name = "StrengtheningActiveSummary", AutoSize = true, Anchor = AnchorStyles.Left };
        void RefreshTable()
        {
            var active = StrengthenTable.Current;
            summary.Text = $"{(active.Enabled ? "已启用" : "已关闭")}　最高 +{active.MaxLevel}";
            table.SuspendLayout();
            try
            {
                table.Rows.Clear();
                for (int level = 1; level < active.Levels.Length; level++)
                {
                    var rule = active.Levels[level];
                    string failure = rule.Fail switch
                    {
                        StrengthenFail.Drop => $"掉 {rule.FailDrop} 级",
                        StrengthenFail.Reset => "归零",
                        StrengthenFail.Break => "装备消失",
                        _ => "保留等级"
                    };
                    table.Rows.Add($"+{level}", $"{rule.Rate}%", rule.Gold.ToString("N0"),
                        rule.Credit.ToString("N0"), rule.ItemName.Length == 0 ? "无" : rule.ItemName,
                        rule.ItemCount, failure, rule.Announce ? "是" : "否");
                }
            }
            finally
            {
                table.ResumeLayout();
            }
        }

        var refresh = new Button { Text = "刷新运行规则", AutoSize = true };
        refresh.Click += (_, _) => RefreshTable();
        var options = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        options.Controls.Add(refresh);
        options.Controls.Add(Open("打开完整配置", () => new M2FeatureFileForm(config)));
        options.Controls.Add(summary);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10), ColumnCount = 1, RowCount = 2 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(options, 0, 0);
        layout.Controls.Add(table, 0, 1);
        page.Controls.Add(layout);
        page.Enter += (_, _) => RefreshTable();
    }
}
