using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    internal IEnumerable<(int Slot, UserItem Item)> GomStorageItems()
    {
        if (Account?.Storage == null || !CanAccessStorage()) yield break;
        for (int slot = 0; slot < Account.Storage.Length; slot++)
            if (Account.IsValidStorageIndex(slot) && Account.Storage[slot] is UserItem item)
                yield return (slot, item);
    }

    internal UserItem GomFindItemById(ulong id) => Info.Inventory.Concat(Info.Equipment)
        .FirstOrDefault(item => item?.UniqueID == id) ?? GomStorageItems().FirstOrDefault(entry => entry.Item.UniqueID == id).Item;

    internal bool GomTakeItems(Func<UserItem, bool> filter, int count, bool fromStorage)
    {
        var source = fromStorage ? Account?.Storage : Info.Inventory;
        if (source == null || count <= 0) return false;
        IEnumerable<(int Slot, UserItem Item)> slots = fromStorage ? GomStorageItems() :
            source.Select((item, index) => (index, item));

        // 先核对总量再改背包。稳定排序，同档沿用原格序。
        var matches = slots.Where(entry => CanUseAsMaterial(entry.Item) && filter(entry.Item))
            .OrderBy(entry => IsEnhancedMaterial(entry.Item)).ToArray();
        if (matches.Sum(entry => (long)entry.Item.Count) < count) return false;

        foreach (var (slot, item) in matches)
        {
            ushort taken = (ushort)Math.Min(item.Count, count);
            if (taken == item.Count) source[slot] = null;
            else item.Count -= taken;

            if (!fromStorage) Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = taken });
            Report?.ItemChanged(item, taken, 1, fromStorage ? "TakeStorageItem" : "Take");
            count -= taken;
            if (count == 0) break;
        }

        if (fromStorage && Connection?.StorageSent == true)
        {
            Connection.StorageSent = false;
            SendStorage();
        }
        if (!fromStorage) RefreshBagWeight();
        return true;
    }

    internal static bool CanDeleteEtItem(UserItem item) => CanUseAsMaterial(item);

    internal static bool IsEnhancedMaterial(UserItem item) =>
        item.StrengthenLevel > 0 || item.GemCount > 0 || item.RefineAdded > 0 ||
        item.RefinedValue != RefinedValue.None || item.Awake?.GetAwakeLevel() > 0 ||
        item.Slots?.Length > item.Info.Slots || item.Slots?.Any(gem => gem != null) == true ||
        item.AddedStats?.Values.Values.Any(value => value != 0) == true ||
        ItemTooltipStore.Find(item)?.Lines.Any(line => line.Value != 0 && line.EffectiveStat() != null) == true;

    internal long MaterialCount(ItemInfo template, UserItem except = null, int minimumDura = 0) =>
        template == null ? 0 : Info.Inventory.Where(item => CanUseAsMaterial(item) && item != except &&
            item.Info.Index == template.Index && item.CurrentDura >= minimumDura).Sum(item => (long)item.Count);

    internal static bool CanUseAsMaterial(UserItem item) =>
        item?.Info != null && item.Count != 0 && item.RentalInformation == null &&
        item.SealedInfo == null && item.WeddingRing == -1;

    internal void DeleteEtUserItems(Func<UserItem, bool> matches, bool bag, bool equipped)
    {
        bool inventoryChanged = bag && RemoveSelected(Info.Inventory, _ => true);
        bool equipmentChanged = RemoveSelected(Info.Equipment, slot =>
            BagSlotTable.IsBagIndex(slot) ? bag : equipped && !RidingMount && !Info.Equipment[slot].Cursed);
        if (equipmentChanged)
        {
            RefreshStats();
            Enqueue(GetUpdateInfo());
            Broadcast(GetUpdateInfo());
        }
        else if (inventoryChanged)
        {
            RefreshBagWeight();
        }

        bool RemoveSelected(UserItem[] items, Func<int, bool> includesSlot)
        {
            bool changed = false;
            for (int slot = 0; slot < items.Length; slot++)
            {
                UserItem item = items[slot];
                if (!CanDeleteEtItem(item) || !includesSlot(slot) || !matches(item)) continue;
                items[slot] = null;
                ItemInstanceStore.RemoveLostDrop(item);
                Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
                Report?.ItemDeleted(item, item.Count, "ETDELUSERITEM");
                changed = true;
            }
            return changed;
        }
    }

    internal bool GomUnequip(int slot)
    {
        if (Dead || Info.Equipment[slot] is not UserItem item) return false;
        int destination = Array.FindIndex(Info.Inventory, cell => cell == null);
        if (destination < 0 || (long)item.Weight + CurrentBagWeight > Stats[Stat.BagWeight]) return false;
        RemoveItem(MirGridType.Inventory, item.UniqueID, destination);
        return Info.Equipment[slot] != item && Info.Inventory[destination] == item;
    }

    internal bool GomEquip(UserItem item, int? slot)
    {
        if (Dead || item?.Info == null || item.Info.IsConsumable) return false;
        if (!slot.HasValue)
        {
            for (int index = 0; index < Info.Equipment.Length; index++)
            {
                if (Info.Equipment[index] != null || BagSlotTable.IsBagIndex(index) || !CanEquipItem(item, index)) continue;
                slot = index;
                break;
            }
        }
        if (!slot.HasValue) return false;
        EquipItem(MirGridType.Inventory, item.UniqueID, slot.Value);
        return Info.Equipment[slot.Value] == item;
    }

    internal int GomEatItems(Func<UserItem, bool> matches, int count)
    {
        int used = 0;
        while (used < count)
        {
            UserItem potion = Info.Inventory.FirstOrDefault(item => item?.Info?.Type == ItemType.Potion && item.Count > 0 && matches(item));
            if (potion == null) break;
            int before = potion.Count;
            UseItem(potion.UniqueID);
            if (potion.Count == before && Info.Inventory.Contains(potion)) break;
            used++;
        }
        return used;
    }

    internal void GomRefreshEquipmentItem(UserItem item)
    {
        Enqueue(new S.RefreshItem { Item = item });
        RefreshStats();
    }
}
