using System.Globalization;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private void RunEtSockets(PlayerObject player, string command, IList<string> parts)
    {
        if (command == "ETGETSTONECOUNT")
        {
            string filter = EtHumanValue(player, parts[1]).Trim();
            long total = player.Info.Equipment.Select((item, slot) => BagSlotTable.IsBagIndex(slot)
                ? 0L : EtSocketCount(item, filter)).Sum();
            SetEtQueryNumber(player, parts[2], total);
            return;
        }

        string position = EtHumanValue(player, parts[command == "DRILLHOLE" ? 3 : 1]);
        bool inBox = ItemBoxSystem.TryGetBoxSlot(position, out int box);
        int slot = inBox ? -1 : GomSlot(player, position);
        var target = inBox ? ItemBoxSystem.GetBoxItem(player, box) :
            slot >= 0 && !BagSlotTable.IsBagIndex(slot) ? player.Info.Equipment[slot] : null;

        if (command == "ETGETITEMSTONECOUNT")
        {
            SetEtQueryNumber(player, parts[3], EtSocketCount(target, EtHumanValue(player, parts[2]).Trim()));
            return;
        }
        if (!CanModifyEtSocketTarget(player, target)) return;

        if (command == "CLEARSTONEUPGRADE")
        {
            target.AddedStats.Clear();
            target.GemCount = 0;
            player.Enqueue(new S.RefreshItem { Item = target });
            if (slot >= 0) player.RefreshStats();
            return;
        }

        string state = EtHumanValue(player, parts[8]);
        if (state is not ("0" or "1") ||
            !int.TryParse(EtHumanValue(player, parts[6]), NumberStyles.None, CultureInfo.InvariantCulture, out int hole) ||
            hole is < 0 or > 4) return;

        int count = target.Slots.Length;
        if (state == "1" && hole == count && target.Info.RandomStats?.SlotMaxStat > count)
            target.SetSlotSize(count + 1);
        else if (state == "0" && count > 0 && hole == count - 1 && target.Slots[hole] == null)
            target.SetSlotSize(count - 1);
        else return;

        player.Enqueue(new S.ItemSlotSizeChanged { UniqueID = target.UniqueID, SlotSize = target.Slots.Length });
    }

    private static bool CanModifyEtSocketTarget(PlayerObject player, UserItem item) =>
        item?.Info != null && (byte)item.Info.Type >= 1 && (byte)item.Info.Type <= (byte)ItemType.Torch &&
        !item.Info.IsFishingRod && item.Info.Unique == SpecialItemMode.None &&
        !item.Info.Bind.HasFlag(BindMode.DontUpgrade) &&
        item.RentalInformation?.BindingFlags.HasFlag(BindMode.DontUpgrade) != true &&
        (item.SoulBoundId == -1 || item.SoulBoundId == player.Info.Index) &&
        !ItemInstanceStore.BoundElsewhere(item, player);

    private static long EtSocketCount(UserItem item, string filter)
    {
        if (item?.Info == null || item.Info.IsFishingRod || item.Info.Type == ItemType.Mount || filter.Length == 0)
            return 0;

        bool anyName = filter == "*" || filter.Equals("all", StringComparison.OrdinalIgnoreCase);
        var template = anyName ? null : FindGomItemInfo(filter);
        return item.Slots.Where(gem => gem?.Info?.Type == ItemType.Socket && (anyName || gem.Info.Index == template?.Index))
            .Sum(gem => (long)gem.Count);
    }
}
