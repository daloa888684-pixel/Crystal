/// <summary>客户端和窗口编辑器共用的状态名、运行时控件和动态图号。</summary>
public static class PanelLayouts
{
    /// <summary>没有单独列出状态的窗口都用这一种。</summary>
    public const string PlainState = "常规";

    /// <summary>不是控件，是程序往里画内容的一块地方，只认位置和大小。</summary>
    public static bool IsArea(string window, string target) => (window, target) is
        ("MiniMapDialog", "地图区") or ("ChatDialog", "文字区") or ("NPCDialog", "正文区") or ("CharacterDialog", "内观区");

    public static IReadOnlyList<string> States(string window) => window switch
    {
        "LoginScene" or "LoginDialog" or "InputKeyDialog" or "NewAccountDialog" or
            "ChangePasswordDialog" or "NewCharacterDialog" => ["常规"],
        "SelectScene" => ["未选人", "已选人"],
        "MainDialog" => ["标准", "宽屏"],
        "ChatDialog" => ["四行", "七行", "十一行"],
        CombatNames.Window => [CombatNames.Section],
        "ChatControlBar" => ["常规"],
        "ChatOptionDialog" => ["过滤", "背景"],
        "MiniMapDialog" => ["展开", "收起"],
        "BeltDialog" => ["横", "竖"],
        "CharacterDialog" => ["装备", "属性", "状态", "技能"],
        "SkillBarDialog" => ["第一条", "第二条"],
        "AssignKeyPanel" or "CraftDialog" => ["常规"],
        "NPCDialog" => ["短页", "长页"],
        "BigButtonDialog" => ["多页"],
        "NPCGoodsDialog" => ["主店", "子店", "制作列表"],
        "NPCDropDialog" => ["出售", "修理", "特修", "分解"],
        "StorageDialog" => ["第一页", "第二页未开", "第二页"],
        "MirMessageBox" => ["确定", "确定取消", "是否", "是否取消", "取消"],
        "MirInputBox" => ["常规"],
        "MirAmountBox" => ["填数量", "只确认"],
        _ => CommunityLayouts.States(window)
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
        if (CommunityLayouts.States(window).Count > 0) return CommunityLayouts.LockedReason(window, control);
        int bracket = control.IndexOf('[');
        if (bracket >= 0)
        {
            // 只开放有固定槽位的组。单个装备格按部位定位，不把它们排成同一张网格。
            return (window, control[..bracket]) switch
            {
                ("CharacterDialog", "Grid") when control.EndsWith(']') && int.TryParse(control.AsSpan(bracket + 1, control.Length - bracket - 2), out int slot)
                    && slot is >= 0 and <= (int)EquipmentSlot.Stone => null,
                ("CharacterDialog", "Magics") or ("AssignKeyPanel", "FKeys") => null,
                ("StorageDialog" or "CraftDialog", "Grid") or ("BeltDialog", "Grid" or "Key") or ("SkillBarDialog" or "NPCGoodsDialog", "Cells") => null,
                _ => "这一组控件由程序排列"
            };
        }
        return (window, control) switch
        {
            ("MainDialog", "HealthOrb" or "HealthLabel" or "ManaLabel" or "TopLabel" or "BottomLabel"
                or "ExperienceBar" or "ExperienceLabel" or "WeightBar") => "血量、魔法、经验和负重条由程序绘制",
            ("MainDialog" or "MiniMapDialog", "AModeLabel" or "PModeLabel" or "SModeLabel") => "模式文字跟随小地图",
            ("ChatDialog", "PositionBar") => "滑块贴着滚动槽走，要挪就挪 CountBar",
            ("CharacterDialog", "ExtraButton" or "ExtraPanel" or "BagPanel") => "附加格子和入口按服务器设置排列",
            ("NPCDialog" or "NPCGoodsDialog", "PositionBar") => "滚动滑块跟随当前显示的行",
            ("NPCDialog", "BigButtonDialog") or ("BigButtonDialog", "窗口") => "大选项的范围取决于实际行数",
            ("NPCDropDialog", "ItemCell" or "OldCell") => "物品格和点击范围由程序控制",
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
        // 程序靠这张底图认展开还是收起，换图用图号对照里的 35000 和 35601
        "MiniMapDialog" => control is "LightSetting" or "窗口",
        "BeltDialog" => control.StartsWith("Grid[", StringComparison.Ordinal),
        "CharacterDialog" => control is "CharacterPage" or "ClassImage" or "CharacterButton" or "StatusButton"
            or "StateButton" or "SkillButton" || control.StartsWith("Grid[", StringComparison.Ordinal),
        "SkillBarDialog" => control.StartsWith("Cells[", StringComparison.Ordinal),
        "AssignKeyPanel" => control == "MagicImage" || control.StartsWith("FKeys[", StringComparison.Ordinal),
        "NPCDialog" => control == "QuestButton",
        "StorageDialog" or "CraftDialog" => control.StartsWith("Grid[", StringComparison.Ordinal),
        _ => CommunityLayouts.CodeImage(window, control)
    };
}
