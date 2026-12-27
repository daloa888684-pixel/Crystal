using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private static UserItem EtUpgradeItem(PlayerObject player, string position, bool upgrading)
    {
        if (upgrading)
            return ScriptTriggers.HasLink(player) ? ScriptTriggers.GetLinkedItem(player) : ScriptTriggers.GetLinkedItem(player) ?? ItemBoxSystem.GetBoxItem(player);
        int slot = GomSlot(player, position);
        return slot >= 0 && !BagSlotTable.IsBagIndex(slot) ? player.Info.Equipment[slot] : null;
    }

    private bool CheckEtUpgradeCount(PlayerObject player, IList<string> p)
    {
        string mode = EtHumanValue(player, p[1]);
        if (mode is not ("0" or "1") || !TryScriptInt(player, p[4], 0, byte.MaxValue, out int count)) return false;
        var item = EtUpgradeItem(player, EtHumanValue(player, p[2]), upgrading: mode == "0");
        return item != null && GomCompare(EtHumanValue(player, p[3]), ItemInstanceStore.UpgradeCount(item), count);
    }

    private void RunEtUpgradeCount(PlayerObject player, string command, IList<string> p)
    {
        string position = EtHumanValue(player, p[1]).Trim();
        bool total = command == "ETGETUPGRADECOUNT" && position == "-1";
        if (total)
        {
            long count = player.Info.Equipment.Select((item, slot) =>
                BagSlotTable.IsBagIndex(slot) ? 0L : ItemInstanceStore.UpgradeCount(item)).Sum();
            SetEtQueryNumber(player, p[2], count);
            return;
        }

        var target = EtUpgradeItem(player, position, upgrading: position == "-1");
        if (command == "ETGETUPGRADECOUNT")
        {
            SetEtQueryNumber(player, p[2], ItemInstanceStore.UpgradeCount(target));
            return;
        }

        if (!CanChangeEtUpgradeCount(player, target) || !TryScriptInt(player, p[3], 0, byte.MaxValue, out int amount)) return;
        int current = ItemInstanceStore.UpgradeCount(target);
        int updated = EtHumanValue(player, p[2]) switch
        {
            "+" => current + amount,
            "-" => current - amount,
            "=" => amount,
            _ => int.MinValue
        };
        if (updated == int.MinValue) return;
        byte stars = (byte)Math.Clamp(updated, 0, byte.MaxValue);
        var details = ItemInstanceStore.Read(target);
        if (details.EtUpgradeCount == stars) return;
        ItemInstanceStore.Set(target, details with { EtUpgradeCount = stars });
        player.Connection?.SendItemInstanceDetails(target, force: true);
    }

    private static bool CanChangeEtUpgradeCount(PlayerObject player, UserItem item)
    {
        if (item?.Info == null || item.Info.IsFishingRod || item.Info.Bind.HasFlag(BindMode.DontUpgrade) ||
            item.RentalInformation != null || item.SealedInfo != null ||
            (item.SoulBoundId != -1 && item.SoulBoundId != player.Info.Index) ||
            ItemInstanceStore.BoundElsewhere(item, player)) return false;

        return (byte)item.Info.Type is >= 1 and <= (byte)ItemType.Torch ||
            item.Info.Type is ItemType.Mount or ItemType.Hat or ItemType.Veil or ItemType.Shield or
                ItemType.SoulOrb or ItemType.BloodStone or ItemType.Medal;
    }
}
