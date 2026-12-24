namespace Server;

internal sealed partial class M2GroupedSettingsForm
{
    private GroupBox[] ClientDisplayReferences() =>
    [
        UnavailableGroup("内置按钮显示", "打开界面帮助", "打开私聊信息", "打开活动日记", "打开任务日记",
            "打开浏览器", "打开个人店铺", "打开好友", "NPC 对话帮助"),
        UnavailableGroup("内置界面选项", "显示英雄相关按钮", "显示自动喊话按钮", "显示挑战按钮", "显示界面荣誉",
            "显示骑马按钮", "浏览器地址", "聊天背景随聊天框宽度"),
        UnavailableGroup("公屏过滤入口", "公聊过滤按钮", "喊话过滤按钮", "私聊过滤按钮", "行会喊话过滤按钮"),
        UnavailableGroup("NPC 坐标微调", "对话文字 X", "对话文字 Y", "物品框文字 X", "物品框文字 Y")
    ];

    private GroupBox[] AutoPlayReferences() =>
    [
        UnavailableGroup("内挂界面", "允许呼出内挂界面", "禁止修改客户端内挂", "默认内挂样式", "仿及时雨内挂"),
        UnavailableGroup("动作时间（毫秒）", "移动动作", "攻击动作", "魔法动作"),
        UnavailableGroup("额外显示与操作", "Tab 获取角色名称", "顶部绿字样式", "仿盛大免 Shift")
    ];

    private GroupBox[] EquipmentDisplayReferences() =>
    [
        UnavailableGroup("悬浮框外观", "快速设置", "显示样式", "显示边框", "背景颜色", "背景透明度",
            "显示分隔线", "悬浮框样式"),
        UnavailableGroup("悬浮框内容", "显示附加属性", "位置跟随鼠标", "进度条显示在分隔线上",
            "显示攻击魔法道术条件", "拿起道具时显示序列号")
    ];

    private GroupBox[] PickupDisplayReferences()
    {
        var groups = new List<GroupBox>
        {
            UnavailableGroup("保护与伤害显示", "怪物受击数字显血", "人物受击数字显血",
                "关闭自动卷轴保护", "关闭小退保护"),
            UnavailableGroup("包裹与提示", "包裹右键模式", "元宝信息显示", "元宝信息 X", "元宝信息 Y",
                "经验信息显示在聊天框", "小地图自动寻路开关", "音量控制开关")
        };
        foreach (string target in new[] { "人物", "英雄" })
        {
            foreach (string message in new[] { "获得物品", "获得经验", "升级" })
                groups.Add(UnavailableGroup(target + " · " + message,
                    "文字颜色", "背景颜色", "X 坐标", "Y 坐标", "X 从右侧起算"));
        }
        groups.Add(UnavailableGroup("旧连击界面", "隐藏时装", "隐藏称号", "隐藏出战", "使用旧连击界面"));
        groups.Add(UnavailableGroup("属性框显示选项", "暴击几率", "攻击伤害", "物理减伤", "魔法减伤",
            "忽视防御", "所有伤害反弹", "人物体力", "人物魔力", "怒气恢复", "合击攻击", "目标爆率"));
        return groups.ToArray();
    }
}

