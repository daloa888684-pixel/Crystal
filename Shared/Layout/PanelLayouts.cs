/// <summary>客户端和窗口编辑器共用的状态名、运行时控件和动态图号。</summary>
public static class PanelLayouts
{
    public static IReadOnlyList<string> States(string window) => window switch
    {
        "MainDialog" => ["标准", "宽屏"],
        "ChatDialog" => ["四行", "七行", "十一行"],
        "ChatControlBar" => ["常规"],
        "ChatOptionDialog" => ["过滤", "背景"],
        "MiniMapDialog" => ["展开", "收起"],
        _ => CommunityLayouts.States(window)
    };

    public static string LockedReason(string window, string control)
    {
        if (control.StartsWith('_') || control.StartsWith("Hero", StringComparison.Ordinal) || control == "MentorButton")
            return "这个控件不接入布局";
        if (CommunityLayouts.States(window).Count > 0) return CommunityLayouts.LockedReason(window, control);
        if (control.Contains('[')) return "消息行、物品链接和任务标记由程序生成";
        return (window, control) switch
        {
            ("MainDialog", "HealthOrb" or "HealthLabel" or "ManaLabel" or "TopLabel" or "BottomLabel"
                or "ExperienceBar" or "ExperienceLabel" or "WeightBar") => "血量、魔法、经验和负重条由程序绘制",
            ("MainDialog" or "MiniMapDialog", "AModeLabel" or "PModeLabel" or "SModeLabel") => "模式文字跟随小地图",
            ("ChatDialog", "CountBar" or "PositionBar") => "滚动槽和滑块随聊天高度和消息数量变化",
            ("MiniMapDialog", "窗口") => "地图边框、绘图和点击寻路共用固定范围",
            _ => null
        };
    }

    public static bool CodeImage(string window, string control) => window switch
    {
        "ChatControlBar" => control is "NormalButton" or "ShoutButton" or "WhisperButton" or "GroupButton"
            or "GuildButton" or "LoverButton" or "MentorButton",
        "ChatOptionDialog" => control is not ("窗口" or "CloseButton"),
        "MiniMapDialog" => control == "LightSetting",
        _ => CommunityLayouts.CodeImage(window, control)
    };
}
