/// <summary>各状态的名字也用于布局文件和编辑器。显示、权限、物品归属、滚动位置仍由客户端处理。</summary>
public static class CommunityLayouts
{
    public static IReadOnlyList<string> States(string window) => window switch
    {
        "GroupDialog" or "GuestTradeDialog" or "RecycleDialog" or "GameShopViewer" or
        "MailListDialog" or "MailComposeLetterDialog" or "MailReadLetterDialog" or "MailReadParcelDialog" => ["常规"],
        "GuildDialog" => ["公告状态", "成员状态", "仓库状态", "职位状态", "公告增益", "成员增益", "仓库增益", "职位增益"],
        "TradeDialog" => ["未锁定", "已锁定"],
        "AutoPlayDialog" => ["普通保护", "普通挂机", "普通战法道", "侧栏保护", "侧栏挂机", "侧栏战法道"],
        "GameShopDialog" => ["全部", "热门", "优惠", "新品"],
        "GameShopCell" => ["普通", "可预览"],
        "RankingDialog" => ["全部", "战士", "法师", "道士"],
        "MailComposeParcelDialog" => ["未贴邮票", "已贴邮票"],
        "EtQuickDialog" => ["摆摊"],
        _ => []
    };

    // 一组控件只有部分位置有内容。末页留空时仍认可这些槽号，翻页重建后再套用。
    public static int PageSlots(string window, string group) => (window, group) switch
    {
        ("GameShopDialog", "Grid") => 8,
        ("MailListDialog", "Rows") => 10,
        ("MailReadParcelDialog", "Cells") => 5,
        _ => 0
    };

    public static bool EmptySlot(string window, string target)
    {
        int bracket = target.IndexOf('[');
        return bracket > 0 && target.EndsWith(']') &&
            int.TryParse(target.AsSpan(bracket + 1, target.Length - bracket - 2), out int index) &&
            index >= 0 && index < PageSlots(window, target[..bracket]);
    }

    internal static string LockedReason(string window, string control)
    {
        if (control.EndsWith("PositionBar", StringComparison.Ordinal) || control == "ScrollBar" ||
            window == "RankingDialog" && control is "PrevButton" or "NextButton")
            return "滚动滑块随列表变化";
        if (control is "Sin" or "Arch" or "SinButton" or "ArchButton")
            return "这个职业按钮不接入布局";
        if (window == "GuildDialog" && control is "StatusExpBar" or "StatusExpLabel")
            return "行会经验条和数值由程序绘制";
        if (window == "GameShopViewer" && control is "WeaponImage" or "WeaponImage2" or "PreviewImage" or "MountImage")
            return "预览外观跟随物品和方向";
        if (window == "GameShopDialog" && control == "Viewer")
            return "预览面板单独使用 GameShopViewer 布局";
        if (window == "GameShopCell" && control == "窗口")
            return "商品格的外框和点击区域由商城统一安排";
        if (window == "MailComposeParcelDialog" && control == "ItemCover")
            return "邮票遮罩跟随附件格";
        int split = control.IndexOf('[');
        if (split < 0) return null;
        string group = control[..split];
        bool grid = (window, group) is ("TradeDialog", "Grid") or ("GuestTradeDialog", "GuestGrid")
            or ("RankingDialog", "Rows") || PageSlots(window, group) != 0;
        if (grid) return null;
        bool slot = (window, group) is ("GroupDialog", "GroupMembers") or ("EtQuickDialog", "Commands")
            or ("RecycleDialog", "GradeBoxes" or "TypeBoxes") or ("GameShopDialog", "Filters")
            or ("AutoPlayDialog", "TabButtons" or "Pages" or "Protect" or "Hunt" or "Skills");
        if (!slot) return "这组控件随内容、权限或翻页变化";
        if (control.EndsWith("[*]", StringComparison.Ordinal)) return "请按槽号逐个调整";
        if (window == "AutoPlayDialog" && control is "TabButtons[3]" or "Pages[3]")
            return "这个职业页不接入布局";
        return null;
    }

    internal static bool CodeImage(string window, string control) => window switch
    {
        "GroupDialog" => control is "SwitchButton" or "AddButton",
        "GuildDialog" => control is "NoticeButton" or "MembersButton" or "StorageButton" or "RankButton" or
            "BuffButton" or "StatusButton" or "NoticeEditButton" or "MembersShowOfflineStatus",
        "TradeDialog" => control == "ConfirmButton",
        "RecycleDialog" => control.EndsWith("Box", StringComparison.Ordinal) || control.Contains('['),
        "AutoPlayDialog" => control != "CloseButton",
        "GameShopDialog" => control is "ALL" or "War" or "Wiz" or "Tao" or "allItems" or "topItems" or
            "Deals" or "New" or "PaymentTypeGold" or "PaymentTypeCredit" || control.StartsWith("Grid[", StringComparison.Ordinal),
        "RankingDialog" => control == "OnlineOnlyButton",
        "MailComposeParcelDialog" => control == "StampButton",
        "MailReadParcelDialog" => control.StartsWith("Cells[", StringComparison.Ordinal),
        _ => false
    };
}
