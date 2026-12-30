using Server.MirEnvir;

namespace Server.MirObjects;

public partial class PlayerObject
{
    private short lastItemWeaponShape = -1;
    private short lastItemArmourShape;

    internal short VisibleEquipmentShape(EquipmentSlot slot, short original)
    {
        UserItem item = Info.Equipment[(int)slot];
        if (item?.Info == null || original < 0 || item.CurrentDura == 0 && item.Info.Durability > 0) return original;
        short shape = ItemInstanceStore.Read(item).ShapeOverride;
        if (shape <= 0) return original;

        if (ScriptFashionShown && FashionItem(slot == EquipmentSlot.Weapon ? ItemType.FashionWeapon : ItemType.FashionArmour) != null)
            return original;
        var fashion = ScriptFashionShown ? GetActiveLook(1) : null;
        short? fashionShape = slot == EquipmentSlot.Weapon ? fashion?.Weapon : fashion?.Armour;
        return fashionShape is >= 0 ? original : shape;
    }

    internal bool RefreshEtAppearanceCache()
    {
        short weapon = VisibleEquipmentShape(EquipmentSlot.Weapon, Looks_Weapon);
        short armour = VisibleEquipmentShape(EquipmentSlot.Armour, Looks_Armour);
        bool changed = weapon != lastItemWeaponShape || armour != lastItemArmourShape;
        lastItemWeaponShape = weapon;
        lastItemArmourShape = armour;
        return changed;
    }

    internal void RefreshEtItemAppearance()
    {
        if (RefreshEtAppearanceCache()) Broadcast(GetUpdateInfo());
    }
}
