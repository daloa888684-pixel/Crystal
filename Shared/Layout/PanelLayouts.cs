/// <summary>客户端和窗口编辑器共用的状态名、运行时控件和动态图号。</summary>
public static class PanelLayouts
{
    public static IReadOnlyList<string> States(string window) => window switch
    {
        "LoginScene" or "LoginDialog" or "InputKeyDialog" or "NewAccountDialog" or
            "ChangePasswordDialog" or "NewCharacterDialog" => ["常规"],
        "SelectScene" => ["未选人", "已选人"],
        "MainDialog" => ["标准", "宽屏"],
        "ChatDialog" => ["四行", "七行", "十一行"],
        "ChatControlBar" => ["常规"],
        "ChatOptionDialog" => ["过滤", "背景"],
        "MiniMapDialog" => ["展开", "收起"],
        _ => []
    };

    public static string LockedReason(string window, string control)
    {
        if (window is "LoginScene" or "SelectScene" && control == "窗口")
            return "场景尺寸跟随屏幕";
        if (window == "NewCharacterDialog" && control is "AssassinButton" or "ArcherButton")
            return "这个职业按钮不接入布局";
        if (window == "SelectScene" && control == "Background")
            return "场景底图与按钮共用坐标，换图请用界面编号";
        if (window == "InputKeyDialog" && control.StartsWith("KeyButtons[", StringComparison.Ordinal) ||
            window == "SelectScene" && control.StartsWith("CharacterButtons[", StringComparison.Ordinal))
            return control.EndsWith("[*]", StringComparison.Ordinal) ? "请按槽号逐个调整" : null;
        if (control.StartsWith('_') || control.StartsWith("Hero", StringComparison.Ordinal) || control == "MentorButton")
            return "这个控件不接入布局";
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
        "InputKeyDialog" => control.StartsWith("KeyButtons[", StringComparison.Ordinal),
        "SelectScene" => control == "CharacterDisplay" || control.StartsWith("CharacterButtons[", StringComparison.Ordinal),
        "NewCharacterDialog" => control is "CharacterDisplay" or "MaleButton" or "FemaleButton"
            or "WarriorButton" or "WizardButton" or "TaoistButton",
        "ChatControlBar" => control is "NormalButton" or "ShoutButton" or "WhisperButton" or "GroupButton"
            or "GuildButton" or "LoverButton" or "MentorButton",
        "ChatOptionDialog" => control is not ("窗口" or "CloseButton"),
        "MiniMapDialog" => control == "LightSetting",
        _ => false
    };
}
