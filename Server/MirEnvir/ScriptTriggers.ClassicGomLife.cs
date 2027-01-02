using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir;

/// <summary>
/// 老 GOM 的改名、挂机、摆摊触发（claude/gom-cmd5-life），写在 00Default.txt：
///   [@QueryHumNameOK] [@NameLengthFail] [@HumNameFilter] [@HumNameExists] [@ChangeHumNameFail]
///   [@ChangeHumNameOK]          改名之前那一刻跑：&lt;$USERNAME&gt; 还是旧名字，&lt;$USERNEWNAME&gt; 是新名字，CHANGEHUMNAMEFILE 只能写在这里
///   [@StartAutoPlayGame]        玩家开始挂机，里面没跑到 STARTAUTOPLAYGAME 就停；[@StopAutoPlayGame] 停下以后
///   [@StartMyShop] 开摊之前（FORBIDMYSHOP），[@ConfirmShopItemUp] 上架之前，[@ConfirmShopItemDown] 下架之前，[@BeginBuyUserItem] 买之前（STOPOP）
///   [@BuyUserShopItem] 买家买好了，[@GetUserShopItemMoney] 卖家收到钱
/// </summary>
public static partial class ScriptTriggers
{
    internal const string NewNameMark = "USERNEWNAME";
    private const string AutoPlayMark = "CLASSICAUTOPLAY", StallMark = "CLASSICSTALL";
    private const string RenameProgressPage = "[@ChangeingHumName]";

    internal static void NameEvent(PlayerObject player, string name, string newName)
    {
        string page = $"[@{name}]";
        if (HasPage(page)) Enqueue(player, [page], new Dictionary<string, string> { [NewNameMark] = newName });
    }

    /// <summary>[@ChangeHumNameOK] 当场跑完，跑完才真的改。</summary>
    internal static void BeforeRename(PlayerObject player, string newName)
    {
        ShowRenameProgress(player, newName);
        if (HasPage("[@ChangeHumNameOK]")) RunIntercept(player, ["[@ChangeHumNameOK]"], new Dictionary<string, string> { [NewNameMark] = newName, ["CLASSICRENAME"] = "1" });
    }

    private static void ShowRenameProgress(PlayerObject player, string newName)
    {
        if (!HasPage(RenameProgressPage) || Envir?.DefaultNPC is not { } script) return;
        var pages = script.NPCPages.Where(page => page.Key.Equals(RenameProgressPage, StringComparison.OrdinalIgnoreCase))
            .Take(2).ToArray();
        if (pages is not [var page] || page.SegmentList.Any(segment => segment.CheckList.Count != 0 ||
            segment.ActList.Count != 0 || segment.ElseActList.Count != 0 ||
            segment.Buttons.Concat(segment.ElseButtons).Concat(segment.GotoButtons)
                .Any(link => !IsRenameProgressCloseLink(link)))) return;
        NPCScript.RunTransientDialog(player, () =>
            RunIntercept(player, [RenameProgressPage], new Dictionary<string, string> { [NewNameMark] = newName }));
    }

    private static bool IsRenameProgressCloseLink(string link) =>
        link.Trim('[', ']').Equals("@EXIT", StringComparison.OrdinalIgnoreCase) ||
        link.Trim('[', ']').Equals("@CLOSE", StringComparison.OrdinalIgnoreCase);

    internal static bool AllowAutoPlay(PlayerObject player)
    {
        if (!HasPage("[@StartAutoPlayGame]")) return true;
        var args = new Dictionary<string, string> { [AutoPlayMark] = "0" };
        RunIntercept(player, ["[@StartAutoPlayGame]"], args);
        return args[AutoPlayMark] == "1";
    }

    /// <summary>STARTAUTOPLAYGAME、STOPAUTOPLAYGAME 写在 [@StartAutoPlayGame] 里：准不准挂。不在里面返回 false。</summary>
    internal static bool DecideAutoPlay(PlayerObject player, bool allow)
    {
        if (!TryGetInterceptArgs(player, out var args) || !args.ContainsKey(AutoPlayMark)) return false;
        args[AutoPlayMark] = allow ? "1" : "0";
        return true;
    }

    /// <summary>摆摊的一步开始之前。返回 false = 脚本不让。</summary>
    internal static bool BeforeStall(PlayerObject player, string name, UserItem item = null, uint price = 0, string seller = null, string buyer = null)
    {
        string page = $"[@{name}]";
        if (!HasPage(page)) return true;
        var args = StallArgs(item, price, seller ?? player.Name, buyer);
        args[StallMark] = name;
        return RunIntercept(player, [page], args);
    }

    internal static void AfterStall(PlayerObject player, string name, UserItem item, uint price, string seller, string buyer)
    {
        string page = $"[@{name}]";
        if (player?.Node != null && HasPage(page)) Enqueue(player, [page], StallArgs(item, price, seller, buyer));
    }

    /// <summary>FORBIDMYSHOP 这些：只在它自己的那一页里有用。</summary>
    internal static bool StopStall(PlayerObject player, string name)
    {
        if (!TryGetInterceptArgs(player, out var args) || !args.TryGetValue(StallMark, out string now) || now != name) return false;
        args[CancelMark] = "1";
        return true;
    }

    private static Dictionary<string, string> StallArgs(UserItem item, uint price, string seller, string buyer)
    {
        var args = item == null ? new Dictionary<string, string>() : ItemArgs(item, -1);
        (args["USERSHOPSELLER"], args["USERSHOPBUYER"], args["BUYITEPRICE"]) = (seller ?? string.Empty, buyer ?? string.Empty, $"{price}");
        return args;
    }
}
