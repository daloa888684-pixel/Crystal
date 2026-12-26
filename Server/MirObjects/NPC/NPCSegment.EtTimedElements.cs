using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private static bool TryEtElementExpiry(PlayerObject player, string value, out long expiry)
    {
        expiry = 0;
        if (!TryScriptInt(player, value, 1, 2_100_000_000, out int seconds)) return false;
        expiry = Envir.Time + (long)seconds * Settings.Second;
        return true;
    }

    private static void AddEtPlayerElement(PlayerObject player, IList<string> parts)
    {
        if (!TryEtItemElement(player, parts[1], out Stat stat) ||
            !TryScriptInt(player, parts[3], 1, EtElementCatalog.TimedLimit(stat), out int amount)) return;

        long expiry = long.MaxValue;
        if (parts.Count == 5 && !TryEtElementExpiry(player, parts[4], out expiry)) return;
        player.ChangeEtTimedElement(PlayerObject.OnlineElementSource, stat, parts[2], amount, expiry);
    }

    private static void ChangeEtLegacyPlayerElement(PlayerObject player, IList<string> parts)
    {
        if (!TryEtItemElement(player, parts[1], out Stat stat) ||
            stat is not (Stat.HPRatePercent or Stat.MPRatePercent) ||
            !TryScriptInt(player, parts[2], 0, 255, out int amount) ||
            !TryEtElementExpiry(player, parts[3], out long expiry) ||
            !TryScriptInt(player, parts[4], 0, int.MaxValue, out _)) return;

        player.ChangeEtTimedElement(PlayerObject.LegacyElementSource, stat, "=", amount, expiry);
    }

    private static void SetEtTimedItemElement(PlayerObject player, IList<string> parts)
    {
        string position = EtElementSlot(player, parts[1]);
        if (!int.TryParse(position, out int slot) || slot < 0 ||
            !TryEtItemElement(player, parts[2], out Stat stat) ||
            !TryScriptInt(player, parts[4], 0, EtElementCatalog.TimedLimit(stat), out int amount) ||
            !TryEtElementExpiry(player, parts[5], out long expiry)) return;

        player.ChangeEtTimedElement(slot, stat, parts[3], amount, expiry);
    }
}
