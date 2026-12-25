using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class ScriptTriggers
{
    internal static readonly string[] EtStallPageNames =
        ["ShopStall", "CreateMyShopOK", "CreateMyShopFail", "QueryMyShopFail"];

    internal static bool OnEtStallEvent(PlayerObject player, string eventName, string title = null)
    {
        string page = $"[@{eventName}]";
        if (!HasPage(page)) return false;
        if (!TryGetArg(player, "ETSTALLEVENT", out _))
            Enqueue(player, [page], new Dictionary<string, string>
            {
                ["ETSTALLEVENT"] = eventName,
                ["ETUSERSHOPNAME"] = title ?? player.Extra.PersonalStallName ?? string.Empty,
            });
        return true;
    }
}
