namespace Server
{
    public partial class PlayerInfoForm
    {
        private readonly ListView _equippedItems = new() { Name = "EquippedItems" };
        private readonly ListView _bagItems = new() { Name = "BagItems" };
        private readonly ListView _storedItems = new() { Name = "StoredItems" };

        private void ArrangeCharacterDetails()
        {
            SuspendLayout();
            tabControl1.SelectedIndexChanged -= tabControl1_SelectedIndexChanged;
            Text = "在线角色详情";
            PlayerInfoTab.Text = "人物信息";
            ItemInfoTab.Text = "全部物品";
            MagicInfoTab.Text = "人物技能";
            QuestInfoTab.Text = "任务";
            PetInfoTab.Text = "宠物";

            components ??= new System.ComponentModel.Container();
            var tips = new ToolTip(components) { ShowAlways = true };
            var values = new TabPage("普通数据");
            M2OptionLayout.ArrangePage(values,
                [M2OptionLayout.Group("人物数据", ("编号", IndexTextBox), ("角色名", NameTextBox), ("等级", LevelTextBox),
                    ("当前经验进度", ExpTextBox), ("PK 点数", PKPointsTextBox), ("金币", GoldTextBox),
                    ("商城点券", GameGoldTextBox), (null, UpdateButton)),
                 M2OptionLayout.UnavailableGroup(tips, "扩展数值", "内功等级", "内功经验", "内功升级经验",
                    "泡点", "声望点", "灵符", "金刚石", "荣誉值")]);

            var attributes = new TabPage("属性点");
            M2OptionLayout.ArrangePage(attributes,
                [M2OptionLayout.Group("当前攻防", ("防御", ACBox), ("魔御", AMCBox), ("攻击", DCBox), ("魔法", MCBox), ("道术", SCBox)),
                 M2OptionLayout.Group("当前战斗属性", ("准确", ACCBox), ("敏捷", AGILBox), ("攻速", ATKSPDBox))],
                [M2OptionLayout.UnavailableGroup(tips, "属性点分配", "未分配属性点", "已使用属性点")]);

            var numericVariables = new TabPage("数字变量 U");
            M2OptionLayout.ArrangePage(numericVariables,
                [M2OptionLayout.UnavailableGroup(tips, "角色变量", "数字变量 U 后台编辑")]);
            var textVariables = new TabPage("文字变量 T");
            M2OptionLayout.ArrangePage(textVariables,
                [M2OptionLayout.UnavailableGroup(tips, "角色变量", "文字变量 T 后台编辑")]);

            var flags = new TabPage("任务标志") { Padding = new Padding(8) };
            var flagActions = ActionRow(ActiveFlagsCheckBox, FlagSearchBox, EnableSelectedFlag, DisableSelectedFlag, OpenFlagsButton);
            flagActions.Dock = DockStyle.Top;
            flagActions.WrapContents = true;
            PlayerFlagsListView.Dock = DockStyle.Fill;
            flags.Controls.Add(PlayerFlagsListView);
            flags.Controls.Add(flagActions);

            M2OptionLayout.ArrangePage(PlayerInfoTab,
                [M2OptionLayout.Group("当前会话", ("地图", CurrentMapLabel), ("坐标", CurrentXY),
                    ("登录 IP", CurrentIPLabel), ("在线时长", OnlineTimeLabel)),
                 M2OptionLayout.Group("账号与角色操作", (null, ActionRow(OpenAccountButton, SafeZoneButton, KickButton)),
                    (null, ActionRow(KillButton, KillPetsButton)), (null, AccountBanButton),
                    ("禁言到期（UTC）", ChatBanExpiryTextBox), (null, ChatBanButton))],
                [M2OptionLayout.Group("发送消息", ("消息内容", SendMessageTextBox), (null, SendMessageButton)),
                 M2OptionLayout.UnavailableGroup(tips, "离线挂机", "自动发言")]);

            tabControl1.TabPages.Clear();
            tabControl1.TabPages.AddRange([PlayerInfoTab, values, MagicInfoTab, ItemPage("身上装备", _equippedItems),
                ItemPage("背包物品", _bagItems), ItemPage("仓库物品", _storedItems), attributes, numericVariables,
                textVariables, ItemInfoTab, QuestInfoTab, flags, PetInfoTab, HeroInfoTab]);
            tabControl1.Multiline = true;
            tabControl1.SelectedTab = PlayerInfoTab;
            tabControl1.SelectedIndexChanged += tabControl1_SelectedIndexChanged;
            HeroInfoTab.AutoScroll = true;
            M2OptionLayout.ArrangeWindow(this, tabControl1, new Size(960, 600), new Size(705, 465));
            ResumeLayout(true);
        }

        private TabPage ItemPage(string name, ListView items)
        {
            items.Dock = DockStyle.Fill;
            items.View = View.Details;
            items.GridLines = true;
            items.FullRowSelect = true;
            items.Columns.AddRange(PlayerItemInfoListViewNF.Columns.Cast<ColumnHeader>()
                .Select(column => new ColumnHeader { Text = column.Text, Width = column.Width }).ToArray());
            var page = new TabPage(name) { Padding = new Padding(7) };
            page.Controls.Add(items);
            return page;
        }

        private static FlowLayoutPanel ActionRow(params Control[] controls)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            foreach (Control control in controls)
            {
                if (control is Button button) button.AutoSize = true;
                row.Controls.Add(control);
            }
            return row;
        }
    }
}
