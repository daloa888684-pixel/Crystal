using System.Drawing;
using System.Globalization;
using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class ScriptTriggers
{
    private const string LinkedItemId = "ETLINKEDITEMID";

    internal static bool IsEtPickupPage(string name) =>
        name.Equals("PickUpItemEx", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("AutoPickUpItem", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("PickUpItem", StringComparison.OrdinalIgnoreCase) &&
        int.TryParse(name.AsSpan(10), NumberStyles.None, CultureInfo.InvariantCulture, out _);

    private static void AddEtPickupArgs(Dictionary<string, string> args, UserItem item, Point location)
    {
        args["PICKUPITEMNAME"] = item.Info.FriendlyName;
        args["PICKUPITEMX"] = location.X.ToString(CultureInfo.InvariantCulture);
        args["PICKUPITEMY"] = location.Y.ToString(CultureInfo.InvariantCulture);
        AddEtItemArgs(args, item);
    }

    private static void AddEtItemArgs(Dictionary<string, string> args, UserItem item)
    {
        args["ITEMEVENTLINK"] = "1";
        args["G_CURRTEMNAME"] = item.Info.FriendlyName;
        args["CURRTEMINDEX"] = item.Info.Index.ToString(CultureInfo.InvariantCulture);
        args["CURRTEMSTDMODE"] = EtWearStdMode(item.Info).ToString(CultureInfo.InvariantCulture);
        args["CURRTEMSHAPE"] = item.Info.Shape.ToString(CultureInfo.InvariantCulture);
        args["CURRTEMLOOKS"] = item.Info.Image.ToString(CultureInfo.InvariantCulture);
        args["CURRTEMDURAMAX"] = item.MaxDura.ToString(CultureInfo.InvariantCulture);
    }

    internal static void OnEtItemGiven(PlayerObject player, UserItem item)
    {
        LinkGiven(player, item); //LINKGIVEITEM（claude/gom-cmd3-triggers）
        const string page = "[@ETGIVE]";
        if (item.Info.StackSize != 1 || !HasPage(page) || TryGetArg(player, "ETGIVING", out _)) return;

        var args = ItemArgs(item, -1);
        args["ETGIVING"] = "1";
        AddEtItemArgs(args, item);
        Enqueue(player, [page], args);
    }

    internal static void LinkItemEvent(PlayerObject player)
    {
        if (!player.NPCData.TryGetValue(ArgKey, out object state) ||
            state is not Dictionary<string, string> args || !args.ContainsKey("ITEMEVENTLINK")) return;
        args[LinkedItemId] = string.Empty;
        if (args.TryGetValue("CURITEMMAKEINDEX", out string value) &&
            ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) &&
            id > 0 && player.GomFindItemById(id) != null)
            args[LinkedItemId] = value;
    }

    internal static bool HasLinkedItemContext(PlayerObject player) => HasLink(player) || TryGetArg(player, LinkedItemId, out _);

    internal static UserItem GetLinkedItem(PlayerObject player) =>
        HasLink(player) ? LinkedByScript(player, out _) :
        TryGetArg(player, LinkedItemId, out string value) &&
        ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) && id > 0
            ? player.GomFindItemById(id) : null;
}
