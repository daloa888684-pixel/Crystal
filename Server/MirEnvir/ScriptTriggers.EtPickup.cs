using System.Drawing;
using System.Globalization;
using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class ScriptTriggers
{
    private const string LinkedPickupId = "ETLINKEDPICKUPID";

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
        args["G_CURRTEMNAME"] = item.Info.FriendlyName;
        args["CURRTEMINDEX"] = item.Info.Index.ToString(CultureInfo.InvariantCulture);
        args["CURRTEMSTDMODE"] = EtWearStdMode(item.Info).ToString(CultureInfo.InvariantCulture);
        args["CURRTEMSHAPE"] = item.Info.Shape.ToString(CultureInfo.InvariantCulture);
        args["CURRTEMLOOKS"] = item.Info.Image.ToString(CultureInfo.InvariantCulture);
        args["CURRTEMDURAMAX"] = item.MaxDura.ToString(CultureInfo.InvariantCulture);
    }

    internal static void LinkPickedItem(PlayerObject player)
    {
        if (!player.NPCData.TryGetValue(ArgKey, out object state) ||
            state is not Dictionary<string, string> args || !args.ContainsKey("PICKUPITEMNAME")) return;
        if (args.TryGetValue("CURITEMMAKEINDEX", out string value) &&
            ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) &&
            id > 0 && player.GomFindItemById(id) != null)
            args[LinkedPickupId] = value;
    }

    internal static UserItem GetLinkedPickedItem(PlayerObject player) =>
        TryGetArg(player, LinkedPickupId, out string value) &&
        ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) && id > 0
            ? player.GomFindItemById(id) : null;
}
