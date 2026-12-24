namespace Server;

public partial class BalanceConfigForm
{
    private void AddEquipmentReferencePages()
    {
        components ??= new System.ComponentModel.Container();
        var hint = new ToolTip(components) { ShowAlways = true };

        void ReferencePage(string name, params Control[] sections)
        {
            var page = new TabPage(name);
            M2OptionLayout.ArrangePage(page, sections.Chunk(2).ToArray());
            tabControl1.TabPages.Add(page);
        }

        GroupBox Missing(string caption, params string[] fields) =>
            M2OptionLayout.UnavailableGroup(hint, caption, fields);

        ReferencePage("特殊属性",
            Missing("经验翻倍", "专用道具经验倍率", "以数据库耐久作为持续时间"),
            Missing("攻击翻倍", "专用道具攻击倍率", "以数据库耐久作为持续时间"),
            Missing("召回与传送", "行会传送间隔", "允许传送角色重叠", "允许传送物品重叠", "传送使用间隔"),
            Missing("麻痹攻击", "全服麻痹几率", "全服麻痹时长"));

        var random = new Button { Text = "打开随机属性组", AutoSize = true };
        random.Click += (_, _) => tabControl1.SelectedTab = tabPage4;
        ReferencePage("极品机率对照",
            M2OptionLayout.Group("雄哥极品与随机属性", (null, random)),
            Missing("神秘套装专用表", "戒指规则表", "手镯规则表", "头盔规则表"),
            Missing("独立部位极品机率", "全服机率控制", "武器机率表", "衣服机率表", "项链机率表",
                "头盔机率表", "手镯机率表", "戒指机率表", "鞋子与腰带机率表", "马牌机率表", "盾牌机率表"));

        var stats = new Button { Text = "打开自定义属性", AutoSize = true };
        stats.Click += (_, _) =>
        {
            using var form = new M2GroupedSettingsForm(M2GroupedSettingsForm.Section.Client, "自定义属性");
            form.ShowDialog(this);
        };
        ReferencePage("新增属性",
            M2OptionLayout.Group("雄哥扩展属性", (null, stats)),
            Missing("各来源的独立机率", "怪物掉落", "命令制造", "脚本制造"),
            Missing("随机属性控制", "最高点数", "点数机率", "属性机率", "属性物品类别"),
            Missing("独立威力倍数", "暴击威力倍数", "反弹威力倍数"));
    }
}

