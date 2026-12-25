using System.Drawing;
using System.Globalization;
using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class ScriptTriggers
{
    internal const string EtTeleportMark = "ETTELEPORTCHECK";
    internal const string EtTeleportRingMark = "ETTELEPORTRING";
    internal const string EtTeleportBlocked = "ETTELEPORTBLOCKED";

    internal static bool BeforeEtTeleport(PlayerObject player, Map destination, Point location, string source, bool ring = false)
    {
        const string ringPage = "[@BeginTeleport]";
        const string anyPage = "[@ET传送控制]";
        bool runRing = ring && HasPage(ringPage);
        bool runGeneral = HasPage(anyPage);
        if (!runRing && !runGeneral) return true;
        if (TryGetArg(player, EtTeleportMark, out _)) return false;
        if (destination == null || !destination.ValidPoint(location)) return true;

        var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [EtTeleportMark] = "1",
            ["ETTELEPORTSOURCE"] = source,
            ["OLDMAP"] = player.CurrentMap?.Info?.FileName ?? "",
            ["NEWMAP"] = destination.Info.FileName,
            ["NEWX"] = location.X.ToString(CultureInfo.InvariantCulture),
            ["NEWY"] = location.Y.ToString(CultureInfo.InvariantCulture),
        };
        if (runRing)
        {
            args[EtTeleportRingMark] = "1";
            if (!RunIntercept(player, [ringPage], args)) return false;
            args.Remove(EtTeleportRingMark);
        }

        return !runGeneral || (RunIntercept(player, [anyPage], args) && !args.ContainsKey(EtTeleportBlocked));
    }
}
