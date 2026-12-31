namespace Client.MirControls;

/// <summary>只注册窗口创建时已有的固定部件，后续脚本临时加入的图片不参与换图。</summary>
internal static class CommunityLayout
{
    internal static void Mark(MirControl control, InterfacePanel panel)
    {
        if (control is MirItemCell or MirAnimatedControl) return;
        if (control is MirImageControl image && image.SkinPanel == InterfacePanel.None)
            image.SkinPanel = panel;
        foreach (var child in control.Controls) Mark(child, panel);
    }

    internal static void Bind(MirControl window, InterfacePanel panel, Func<string> state = null)
    {
        Mark(window, panel);
        Reload(window, state == null ? "常规" : state());
        window.VisibleChanged += (_, _) =>
        {
            if (window.Visible) Reload(window, state == null ? "常规" : state());
        };
    }

    internal static void Reload(MirControl window, string state)
    {
        LayoutStore.Restore(window);
        if (state != null) LayoutStore.Apply(window, window.GetType().Name, state, 0);
    }

    // 交易包里先排上下两格，再换列。重排时只换坐标，不改物品对应的槽号。
    internal static int Order(MirControl window, int index) =>
        window is MirScenes.Dialogs.TradeDialog or MirScenes.Dialogs.GuestTradeDialog
            ? index / 2 + index % 2 * 5 : index;

    internal static bool CheckArea(string window, string name, MirControl control) =>
        control is MirButton or MirTextBox ||
        window == "RecycleDialog" && name is "SaveButton" or "RecycleButton" ||
        window == "EtQuickDialog" && name == "CloseButton" ||
        window == "TradeDialog" && name is "NameLabel" or "GoldLabel" ||
        window == "GuestTradeDialog" && name is "GuestNameLabel" or "GuestGoldLabel" ||
        window == "GuildDialog" && name.EndsWith("Page", StringComparison.Ordinal);

    // 一起操作的格子、按钮和金额必须互不遮挡。同一位置轮流显示的页签不参加此检查。
    internal static string CollisionGroup(string window, string target, string group) => window switch
    {
        "TradeDialog" or "GuestTradeDialog" => "交易",
        "GameShopDialog" when group == "Grid" || target is "PaymentTypeCredit" or "PaymentTypeGold"
            or "PreviousButton" or "NextButton" or "CloseButton" => "商品",
        "RecycleDialog" when target is "SaveButton" or "RecycleButton" or "CloseButton" => "回收",
        "MailReadParcelDialog" when group == "Cells" || target is "CollectButton" or "CancelButton" => "附件",
        "MailListDialog" when group == "Rows" || target is "PreviousButton" or "NextButton" => "信件",
        "EtQuickDialog" => "摆摊",
        "RankingDialog" when group == "Rows" => "排行",
        _ => null
    };
}
