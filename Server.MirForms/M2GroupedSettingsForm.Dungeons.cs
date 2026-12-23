using Server.MirEnvir;

namespace Server;

internal sealed partial class M2GroupedSettingsForm
{
    private void AddDungeonPages()
    {
        const string config = "Dungeon.ini";
        const string section = "设置";
        IniPage("基本规则", config, "保存后提交重读，供后续进入副本使用。",
            ("进入与次数",
            [
                Flag("开启副本系统", section, "开启", true),
                Number("最大同时副本数", section, "最大副本数", 50, 1, int.MaxValue),
                Number("每日次数重置时刻（小时）", section, "每日重置时间", 0, 0, 23),
                Flag("下线后回到出口", section, "下线回出口", true)
            ]),
            ("结算与公告",
            [
                Flag("显示结算面板", section, "结算面板", true),
                TextValue("通关公告", section, "通关公告")
            ]),
            ("脚本变量",
            [
                TextValue("用时变量", section, "用时变量"),
                TextValue("评分变量", section, "评分变量"),
                TextValue("击杀变量", section, "击杀变量"),
                TextValue("结果变量", section, "结果变量")
            ]));

        var page = Page("副本定义", "按引擎加载规则预览文件中的副本。黄色行包含配置问题。");
        var table = new DataGridView
        {
            Name = "DungeonDefinitionTable", Dock = DockStyle.Fill, ReadOnly = true, RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, MultiSelect = false, BackgroundColor = SystemColors.Window,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect
        };
        foreach (var (name, width) in new[] { ("副本", 16), ("地图", 12), ("最低等级", 12), ("最高等级", 12),
            ("每日次数", 12), ("时限（秒）", 12), ("配置检查", 24) })
        {
            var column = table.Columns[table.Columns.Add(name, name)];
            column.FillWeight = width;
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
        }

        var summary = new Label { Name = "DungeonDefinitionSummary", AutoSize = true, Anchor = AnchorStyles.Left };
        void RefreshDefinitions()
        {
            try
            {
                var definitions = DungeonSystem.ReadConfiguredDungeons();
                table.Rows.Clear();
                foreach (var (name, info, issue) in definitions)
                {
                    int item = info == null
                        ? table.Rows.Add(name, "—", "—", "—", "—", "—", issue)
                        : table.Rows.Add(name, info.MapName, Limit(info.MinLevel), Limit(info.MaxLevel),
                            Limit(info.DailyLimit), Limit(info.TimeLimit), issue ?? "通过");
                    if (issue == null) continue;
                    var row = table.Rows[item];
                    row.DefaultCellStyle.BackColor = Color.LemonChiffon;
                    row.Cells[6].ToolTipText = issue;
                }
                summary.Text = $"共 {definitions.Count} 个配置";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                summary.Text = $"读取失败 · {ex.Message}";
            }
        }

        static string Limit(int value) => value == 0 ? "不限" : value.ToString();
        var refresh = new Button { Text = "刷新配置列表", AutoSize = true };
        refresh.Click += (_, _) => RefreshDefinitions();
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        actions.Controls.Add(refresh);
        actions.Controls.Add(Open("编辑完整配置", () => new M2FeatureFileForm(config)));
        actions.Controls.Add(summary);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10), ColumnCount = 1, RowCount = 2 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(actions, 0, 0);
        layout.Controls.Add(table, 0, 1);
        page.Controls.Add(layout);
        page.Enter += (_, _) => RefreshDefinitions();
    }
}
