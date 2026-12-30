using Client.MirObjects;
using Client.MirScenes;

static class FashionChecks
{
    public static void Run()
    {
        int count = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception(name);
            count++;
        }

        static UserItem Wear(ItemType type, short shape, ushort image, ushort durability = 100) =>
            new(new ItemInfo { Type = type, Shape = shape, Image = image, Durability = durability })
            { CurrentDura = durability, MaxDura = durability, UniqueID = image };

        var oldTable = ExtraEquipTable.Current;
        var oldUser = GameScene.User;
        var oldScene = GameScene.Scene;
        var oldInfos = GameScene.ItemInfoList;
        try
        {
            GameScene.Scene = null;
            GameScene.ItemInfoList = [];
            var actor = GameScene.User = new UserObject { Equipment = new UserItem[ExtraEquipTable.TotalSlots], Stats = new Stats() };
            var table = ExtraEquipTable.Current = new ExtraEquipTable { Enabled = true };
            table.Slots[2] = new ExtraEquipSlot { Enabled = true, Types = [ItemType.FashionArmour] };
            table.Slots[5] = new ExtraEquipSlot { Enabled = true, Types = [ItemType.FashionWeapon] };
            int cloth = table.FirstSlotFor(ItemType.FashionArmour), hand = table.FirstSlotFor(ItemType.FashionWeapon);
            var baseDress = actor.Equipment[(int)EquipmentSlot.Armour] = Wear(ItemType.Armour, 1, 101);
            var baseSword = actor.Equipment[(int)EquipmentSlot.Weapon] = Wear(ItemType.Weapon, 2, 102);
            var dress = actor.Equipment[cloth] = Wear(ItemType.FashionArmour, 3, 103);
            var sword = actor.Equipment[hand] = Wear(ItemType.FashionWeapon, 4, 104);
            dress.Info.Stats[Stat.HP] = 11;
            baseDress.Info.Effect = 2;
            void Recalculate(bool shown = true)
            {
                actor.Stats.Clear();
                actor.RefreshEquipmentStats(shown);
            }

            Recalculate();
            Check(actor.Armour == 3 && actor.Weapon == 4, $"本人时装模型应为 3 和 4，实际为 {actor.Armour} 和 {actor.Weapon}");
            Check(actor.Equipment[(int)EquipmentSlot.Armour] == baseDress && actor.Equipment[(int)EquipmentSlot.Weapon] == baseSword,
                "里层装备原件和位置不变");
            Check(actor.ArmourPreview?.Image == 103 && actor.WeaponPreview?.Image == 104, "面板取时装图号");
            Check(actor.Stats[Stat.HP] == 11, "穿上只算一次属性");
            Recalculate(false);
            Check(actor.Armour == 1 && actor.Weapon == 2 && actor.ArmourPreview == null && actor.WeaponPreview == null,
                "隐藏同时还原地图和面板");
            Check(actor.Stats[Stat.HP] == 11 && actor.Equipment[cloth] == dress && actor.Equipment[hand] == sword, "隐藏不卸装也不扣属性");
            dress.CurrentDura = 0;
            Recalculate();
            Check(actor.Armour == 1 && actor.Weapon == 4 && actor.ArmourPreview == null && actor.Stats[Stat.HP] == 0, "损坏只影响对应部位");
            dress.CurrentDura = 100;
            Recalculate();
            Check(actor.Armour == 3 && actor.ArmourPreview == dress.Info, "修复恢复时装");
            actor.Equipment[hand] = null;
            Recalculate();
            Check(actor.Weapon == 2 && actor.WeaponPreview == null, "卸下恢复原武器");
            actor.Equipment[(int)EquipmentSlot.Weapon] = null;
            actor.FashionWeapon = 7;
            Recalculate();
            Check(actor.Weapon == -1 && actor.WeaponPreview == null, "没有实物武器不套授权武器");
            actor.Equipment[hand] = sword;
            actor.FashionArmour = 6;
            actor.FashionWing = 8;
            GameScene.ItemInfoList.AddRange([Wear(ItemType.Armour, 6, 106).Info, Wear(ItemType.Weapon, 7, 107).Info]);
            Recalculate();
            Check(actor.Armour == 6 && actor.Weapon == 7 && actor.WingEffect == 8, "授权覆盖实物，空手可持时装武器");
            Check(actor.ArmourPreview?.Image == 106 && actor.WeaponPreview?.Image == 107, "授权模型有唯一装备图");
            GameScene.ItemInfoList.Add(Wear(ItemType.FashionWeapon, 7, 207).Info);
            Recalculate();
            Check(actor.WeaponPreview == null && actor.Weapon == 7, "面板不猜同模型不同图");
            Recalculate(false);
            Check(actor.Armour == 1 && actor.Weapon == -1 && actor.WingEffect == 2, "隐藏授权和实物时保留原衣特效");
            actor.FashionArmour = actor.FashionWeapon = -1;
            actor.FashionWing = 0;
            Recalculate();
            Check(actor.Weapon == 4 && actor.WeaponPreview == sword.Info, "只有时装武器时照常显示");
            table.Enabled = false;
            Recalculate();
            Check(actor.Armour == 1 && actor.Weapon == -1 && actor.Stats[Stat.HP] == 11, "关闭扩展位只还原外观");
            table.Enabled = true;
            table.Slots[2].Enabled = false;
            Recalculate();
            Check(actor.Armour == 1 && actor.Weapon == 4, "重载后分别核对格子开关");
            table.Slots[2].Enabled = true;
            actor.Equipment[cloth] = sword;
            actor.Equipment[hand] = dress;
            Recalculate();
            Check(actor.Armour == 1 && actor.Weapon == -1, "不使用错位时装");
            actor.Equipment[cloth] = Wear(ItemType.FashionArmour, -1, 105);
            actor.Equipment[hand] = Wear(ItemType.FashionWeapon, 9, 109, 0);
            Recalculate();
            Check(actor.Armour == 1 && actor.Weapon == 9, "无模型回退，无持久上限可用");
            actor.Equipment = new UserItem[ExtraEquipTable.BaseSlots];
            Recalculate();
            Check(actor.Armour == 0 && actor.Weapon == -1 && actor.ArmourPreview == null && actor.WeaponPreview == null,
                "旧装备数组无扩展位");
            Console.WriteLine($"本人时装和人物面板 {count} 项通过");
        }
        finally
        {
            ExtraEquipTable.Current = oldTable;
            GameScene.User = oldUser;
            GameScene.Scene = oldScene;
            GameScene.ItemInfoList = oldInfos;
        }
    }
}
