using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    private bool _etDeathEquipmentProtected;
    internal int EtDeathEquipmentProtection { get; set; }

    internal bool TryKeepEtDeathEquipment()
    {
        if (_etDeathEquipmentProtected) return true;
        if (EtDeathEquipmentProtection <= 0) return false;

        EtDeathEquipmentProtection--;
        _etDeathEquipmentProtected = true;
        return true;
    }

    internal string DropEtEquippedItem(int slot)
    {
        if (Dead || CurrentMap == null || CurrentMap.Info.NoThrowItem || CurrentMap.Info.NoDropPlayer)
            return string.Empty;

        if (slot == -1)
        {
            var candidates = Enumerable.Range(0, Info.Equipment.Length)
                .Where(index => CanDropEtEquipment(index, Info.Equipment[index])).ToArray();
            if (candidates.Length == 0) return string.Empty;

            slot = candidates[Envir.Random.Next(candidates.Length)];
        }
        if (slot < 0 || slot >= Info.Equipment.Length) return string.Empty;

        var item = Info.Equipment[slot];
        if (!CanDropEtEquipment(slot, item) || !DropItem(item, Settings.DropRange)) return string.Empty;

        Info.Equipment[slot] = null;
        if (item.Cursed) UnlockCurse = false;
        Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
        RefreshStats();
        Broadcast(GetUpdateInfo());
        Report.ItemChanged(item, item.Count, 1, "EtHumanDropUseItem");
        return item.FriendlyName;
    }

    private bool CanDropEtEquipment(int slot, UserItem item) =>
        item?.Info != null && !BagSlotTable.IsBagIndex(slot) && item.WeddingRing == -1 &&
        (!RidingMount || item.Info.Type == ItemType.Torch) && (!item.Cursed || UnlockCurse) &&
        item.SealedInfo == null && item.RentalInformation == null &&
        !item.Info.Bind.HasFlag(BindMode.DontDrop) && !item.Info.Bind.HasFlag(BindMode.DontDeathdrop) &&
        !ItemInstanceStore.IsBound(ItemInstanceStore.Read(item)) &&
        !ItemInstanceStore.HasMailRule(item, EtMailRule.KeepOnDeath) &&
        !ItemInstanceStore.Blocks(item, S.InstanceItemRestrictions.Drop);
}
