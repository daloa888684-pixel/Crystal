using WinControl = System.Windows.Forms.Control;

namespace Server.MirForms.Systems;

public partial class MonsterTunerForm
{
    private static void AddMonsterReferencePages(TabControl tabs, ToolTip hints)
    {
        string[] actions = ["站立", "行走", "被攻击", "攻击一", "攻击二", "攻击三", "开始死亡", "石化", "死亡后", "苏醒"];
        Page("人形怪设置",
            Group("基础设置", "道士技能设置"),
            Group("人形怪配置", "职业", "性别", "发型", "守护模式", "守护范围", "无限魔法",
                "允许挖物品", "死亡掉身上装备", "身上装备掉落几率", "死亡掉包裹装备", "包裹装备掉落几率",
                "挖物坚韧度", "挖物数量", "挖物几率", "收费类型", "费用"),
            Group("身上装备", "衣服", "武器", "项链", "勋章", "左戒指", "右手镯", "左手镯", "头盔",
                "腰带", "道符", "右戒指", "靴子", "宝石", "斗笠", "军鼓", "马牌", "盾牌"),
            Group("修炼魔法", "技能等级", "强化等级"));

        Page("自定义怪物", Group("配置发布", "已集成到登录器"));

        Page("服务端效果",
            Group("攻击配置", "选择攻击", "攻击目标", "攻击类型", "攻击威力计算"),
            Group("攻击范围", "近攻距离", "群体攻击范围"),
            Group("伤害附加", "绿毒几率", "绿毒时间", "绿毒每秒伤害", "红毒几率", "红毒时间",
                "推开几率", "推动距离", "推动高等级角色", "麻痹几率", "麻痹时间", "冰冻几率", "冰冻时间",
                "吸血几率", "吸血比例", "吸蓝几率", "吸蓝比例", "蜘蛛网几率", "蜘蛛网时间",
                "清零防御几率", "清零防御时长", "清零魔防几率", "清零魔防时长"),
            Group("启用条件", "触发血量比例", "触发几率", "目标数量"),
            Group("人物魔法", "防御魔法", "攻击魔法", "防御魔法强化", "攻击魔法强化", "触发血量",
                "使用间隔", "使用几率", "中毒类型", "仅使用人物魔法"),
            Group("特殊攻击", "瞬移攻击", "物理攻击无视防御"));

        Page("客户端效果", Group("怪物资源", "动作绘制顺序", "动作绘制模式", "怪物起始图片"));

        Page("怪物动作",
            Group("动作方向", actions.Select(action => action + "方向").ToArray()),
            Group("血条坐标", "血条 X", "血条 Y"));
        Page("动作特效", actions.Select(action => Group(action, "资源编号", "起始图片", "计算方向")).ToArray());

        Page("攻击魔法",
            Group("攻击选择", "选择要配置的攻击"),
            Group("飞行与爆炸效果", "飞行资源编号", "飞行起始图片", "飞行播放张数", "爆炸资源编号",
                "爆炸起始图片", "爆炸图片张数", "爆炸播放速度", "飞行绘制模式", "飞行计算方向",
                "飞行空白帧数", "飞行播放速度", "飞行魔法组"),
            Group("目标播放效果", "资源编号", "起始图片", "图片张数", "播放速度", "绘制顺序"),
            Group("直线效果", "图片张数", "起始图片", "资源编号"),
            Group("自身播放效果", "资源编号", "起始图片", "图片张数", "播放速度", "攻击时播放", "持续播放", "绘制顺序"));

        WinControl Group(string caption, params string[] labels) => M2OptionLayout.UnavailableGroup(hints, caption, labels);

        void Page(string name, params WinControl[] groups)
        {
            var page = new TabPage(name);
            M2OptionLayout.ArrangePage(page, groups.Chunk(2).ToArray());
            tabs.TabPages.Add(page);
        }
    }
}

