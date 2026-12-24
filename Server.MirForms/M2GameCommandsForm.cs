namespace Server
{
    internal sealed partial class M2GameCommandsForm : Form
    {
        private readonly TabControl _tabs = new();
        private readonly ToolTip _referenceTips = new() { ShowAlways = true };

        public M2GameCommandsForm()
        {
            Text = "游戏命令";
            Controls.Add(_tabs);
            Disposed += (_, _) => _referenceTips.Dispose();
            AddPage("玩家命令", new[]
            {
                ("@BOSS", "查询首领刷新时间或打开首领刷新界面"),
                ("@战力", "查看自己的战斗力"),
                ("@新属性", "查看角色的扩展属性"),
                ("@PK值", "查看自己的 PK 点数和状态"),
                ("@倍率", "查看当前角色的倍率"),
                ("@回收", "打开物品回收界面"),
                ("@一键回收", "按个人筛选条件执行一次回收"),
                ("@ALLOWTRADE", "切换角色是否接受交易"),
            }, M2OptionLayout.UnavailableGroup(_referenceTips, "内置玩家命令设置", "自定义命令名", "单条命令所需权限"));
            var configure = new Button { Text = "打开管理命令设置", Name = "OpenManagedCommandSettings", AutoSize = true };
            configure.Click += (_, _) => _tabs.SelectedTab = _tabs.TabPages["ManagedCommandPage"];
            AddPage("管理命令", new[]
            {
                ("@login", "从游戏聊天栏进入管理员验证"),
                ("@MAKE 物品 数量", "发放物品，可使用原内部名或已有中文对照"),
                ("@战力 角色名", "查询指定在线角色的战斗力"),
                ("@! 公告内容", "向全服发送公告"),
            }, M2OptionLayout.Group("管理命令配置", (null, configure)));
            var debug = new TabPage("调试命令");
            M2OptionLayout.ArrangePage(debug, [M2OptionLayout.UnavailableGroup(_referenceTips, "独立调试命令设置",
                "自定义命令名", "单条命令所需权限")]);
            _tabs.TabPages.Add(debug);
            AddPage("重载命令", new[]
            {
                ("@重载主界面按钮", "重读 MainButtons.ini 并更新客户端"),
                ("@重载装备栏", "重读 ExtraEquip.ini 并更新扩展装备栏"),
                ("@重载属性", "重读 NewStats.ini 并刷新属性"),
                ("@重载PK", "重读 PKRules.ini"),
                ("@重载倍率", "重读 GomAdminRates.ini"),
                ("@RELOADDROPS", "重新加载怪物爆率"),
                ("@RELOADNPCS", "重新加载 NPC 脚本"),
            });
            AddManagedPage();
            M2OptionLayout.ArrangeWindow(this, _tabs, new Size(880, 505), new Size(680, 400));
        }

        private void AddPage(string name, (string Command, string Description)[] commands, Control footer = null)
        {
            var tab = new TabPage(name);
            var list = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                RowHeadersVisible = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
            };
            list.Columns.Add("Command", "游戏命令");
            list.Columns.Add("Description", "用途");
            list.Columns[0].FillWeight = 40;
            list.Columns[1].FillWeight = 60;
            foreach (var (command, description) in commands) list.Rows.Add(command, description);
            if (footer == null)
            {
                tab.Controls.Add(list);
            }
            else
            {
                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Padding = new Padding(7) };
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                footer.Dock = DockStyle.Fill;
                layout.Controls.Add(list, 0, 0);
                layout.Controls.Add(footer, 0, 1);
                tab.Controls.Add(layout);
            }
            _tabs.TabPages.Add(tab);
        }
    }
}
