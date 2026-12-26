using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private static bool TryEtItemElement(PlayerObject player, string text, out Stat stat)
    {
        string key = EtHumanValue(player, text);
        stat = key.Length <= 2 && (key == "0" || !key.StartsWith('0')) &&
            int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out int id)
            ? EtElementCatalog.Resolve(id) : Stat.Unknown;
        return stat != Stat.Unknown;
    }

    private static string EtElementSlot(PlayerObject player, string text)
    {
        string position = EtHumanValue(player, text);
        if (ItemBoxSystem.IsBoxSlot(position)) return position;
        int slot = GomSlot(player, position);
        return slot >= 0 && !BagSlotTable.IsBagIndex(slot)
            ? slot.ToString(CultureInfo.InvariantCulture) : null;
    }

    private static bool CheckEtItemElement(PlayerObject player, IList<string> parts)
    {
        string slot = EtElementSlot(player, parts[1]);
        if (slot == null || !TryEtItemElement(player, parts[2], out Stat stat) ||
            !TryScriptInt(player, parts[4], 0, int.MaxValue, out int threshold)) return false;
        UserItem item = ItemBoxSystem.GetItem(player, slot, out _);
        return item != null && GomCompare(parts[3], item.AddedStats[stat], threshold);
    }

    private static bool CheckEtItemElementSum(PlayerObject player, IList<string> parts)
    {
        string slot = EtElementSlot(player, parts[1]);
        if (slot == null || !TryScriptInt(player, parts[3], 0, 65000, out int threshold) ||
            (parts.Count == 5 && EtHumanValue(player, parts[4]) is not ("0" or "1"))) return false;
        UserItem item = ItemBoxSystem.GetItem(player, slot, out _);
        if (item == null) return false;

        long total = item.AddedStats.Values
            .Where(entry => entry.Key != Stat.Luck || entry.Value >= 0)
            .Sum(entry => (long)entry.Value);
        return GomCompare(parts[2], total, threshold);
    }

    private void ChangeEtItemElement(PlayerObject player, IList<string> parts)
    {
        string slot = EtElementSlot(player, parts[1]);
        if (slot == null || !TryEtItemElement(player, parts[2], out Stat stat) ||
            !TryScriptInt(player, parts[4], 0, EtElementCatalog.PermanentLimit(stat), out int amount)) return;
        UserItem item = ItemBoxSystem.GetItem(player, slot, out _);
        if (item == null) return;

        int previous = item.AddedStats[stat];
        long next = parts[3] switch
        {
            "+" => (long)previous + amount,
            "-" => (long)previous - amount,
            _ => amount
        };
        if (next <= 0)
            ItemBoxSystem.Clear(player, slot, stat, Key);
        else
            ItemBoxSystem.Change(player, slot, stat, "=", (int)Math.Min(int.MaxValue, next), Key);
    }
}
