using Client.MirControls;

namespace Client.MirScenes;

public sealed partial class GameScene
{
    /// <summary>布局文件里加的按钮点了开关自带窗口，和按快捷键走同一个入口（claude/gom-ui-parity）。</summary>
    internal void OpenFromLayout(string name)
    {
        switch (name)
        {
            case "好友": Toggle(FriendDialog); return;
            case "邮件": Toggle(MailListDialog); return;
            case "大地图": BigMapDialog.Toggle(); return;
            case "小地图": MiniMapDialog.Toggle(); return;
            case "内挂": Toggle(AutoPlayDialog); return;
            case "回收": Toggle(RecycleDialog); return;
            case "菜单": Toggle(MenuDialog); return;
            case "整理": InventoryDialog.SortBag(); return;
        }
        (EtDialogId Id, MirControl Window)? target = name switch
        {
            "背包" => (EtDialogId.Inventory, InventoryDialog),
            "人物" => (EtDialogId.Equipment, CharacterDialog),
            "技能" => (EtDialogId.Skills, CharacterDialog),
            "状态" => (EtDialogId.Status, CharacterDialog),
            "属性" => (EtDialogId.Attributes, CharacterDialog),
            "时装" => (EtDialogId.Fashion, ExtraLookDialog),
            "称号" => (EtDialogId.Title, ExtraLookDialog),
            "商城" => (EtDialogId.Shop, GameShopDialog),
            "行会" => (EtDialogId.Guild, GuildDialog),
            "组队" => (EtDialogId.Group, GroupDialog),
            "关系" => (EtDialogId.Relationship, RelationshipDialog),
            "排行" => (EtDialogId.Ranking, RankingDialog),
            "任务" => (EtDialogId.Diary, QuestLogDialog),
            "帮助" => (EtDialogId.Help, HelpDialog),
            "设置" => (EtDialogId.Sound, OptionDialog),
            "小退" => (EtDialogId.Logout, null),
            "退出" => (EtDialogId.Quit, null),
            _ => null
        };
        if (target is not { } open) return;
        // 人物、时装几页共用一个窗口：开着但不是这一页时换页，不是关掉
        bool shown = open.Window is { Visible: true } &&
            (open.Window != CharacterDialog || CharacterDialog.IsEtPage(open.Id)) &&
            (open.Window != ExtraLookDialog || ExtraLookDialog.IsEtPage(open.Id));
        ApplyEtDialog(new EtDialogRequest(open.Id, shown ? EtDialogMode.Hide : EtDialogMode.Show, 0, 0));
    }

    private static void Toggle(MirControl window)
    {
        if (window.Visible) window.Hide();
        else window.Show();
    }
}
