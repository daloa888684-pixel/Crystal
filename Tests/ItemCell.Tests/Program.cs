using System.Reflection;
using System.Runtime.CompilerServices;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;

static class Program
{
    private static int count;
    private static void Check(bool ok, string title)
    {
        if (!ok) throw new InvalidOperationException(title);
        count++;
    }

    [STAThread]
    private static int Main()
    {
        Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        var scene = (GameScene)RuntimeHelpers.GetUninitializedObject(typeof(GameScene));
        GC.SuppressFinalize(scene);
        GameScene.Scene = scene;
        GameScene.User = new UserObject();
        var tick = typeof(GameScene).GetMethod("CheckHeldItem", BindingFlags.NonPublic | BindingFlags.Instance)!
            .CreateDelegate<Action>(scene);
        try
        {
            var failures = new List<string>();
            foreach (MirGridType grid in new[] { MirGridType.Mount, MirGridType.Fishing })
            {
                try { CheckAttachment(grid, tick); }
                catch (Exception ex) { failures.Add($"{grid}: {ex}"); }
                finally { GameScene.SelectedCell = null; tick(); }
            }
            foreach (string error in failures) Console.Error.WriteLine(error);
            if (failures.Count != 0) return 1;
            using var bag = new MirItemCell { GridType = MirGridType.Inventory, ItemSlot = 0 };
            GameScene.User.Inventory[0] = new UserItem(new ItemInfo()) { UniqueID = 71 };
            GameScene.SelectedCell = bag;
            tick();
            tick();
            Check(GameScene.SelectedCell == bag, "普通背包格继续选中");
            GameScene.User.Inventory[0] = new UserItem(new ItemInfo()) { UniqueID = 72 };
            tick();
            Check(GameScene.SelectedCell == null, "普通背包换物取消选中");
            Console.WriteLine($"配件和背包格通过 {count} 项");
            return 0;
        }
        finally
        {
            SpinWait.SpinUntil(() => Libraries.Loaded, 10000);
            GameScene.SelectedCell = null;
            GameScene.User = null;
            GameScene.Scene = null;
        }
    }

    private static void CheckAttachment(MirGridType grid, Action tick)
    {
        bool rod = grid == MirGridType.Fishing;
        int slot = (int)(rod ? EquipmentSlot.Weapon : EquipmentSlot.Mount);
        var equip = GameScene.User.Equipment;
        using var cell = new MirItemCell { GridType = grid, ItemSlot = 0 };
        var holder = new UserItem(new ItemInfo { Type = rod ? ItemType.Weapon : ItemType.Mount,
            Shape = (short)(rod ? 49 : 1) }) { UniqueID = 1 };
        var accessory = new UserItem(new ItemInfo()) { UniqueID = 2 };
        holder.Slots[0] = accessory;
        void Hold(bool start = true)
        {
            equip[slot] = holder;
            GameScene.SelectedCell = cell;
            if (start) tick();
        }

        Hold();
        tick();
        Check(GameScene.SelectedCell == cell && cell.Item == accessory, "正常拖动");
        equip[slot] = null;
        tick();
        Check(GameScene.SelectedCell == null && cell.Item == null, "取下装备后取消拖动");
        cell.Item = new UserItem(new ItemInfo()) { UniqueID = 3 };
        Check(holder.Slots[0] == accessory, "旧格子不能再写到装备上");

        Hold(false);
        equip[slot] = null;
        tick();
        Check(GameScene.SelectedCell == null, "首次检查时装备已经取下");
        Hold();
        holder.Slots[0] = new UserItem(new ItemInfo()) { UniqueID = 4 };
        tick();
        Check(GameScene.SelectedCell == null, "配件已替换");
        holder.Slots[0] = accessory;
        Hold();
        equip[slot] = new UserItem(new ItemInfo { Type = rod ? ItemType.Weapon : ItemType.Mount });
        tick();
        Check(GameScene.SelectedCell == null, "换装后不再拿原配件");
        if (rod)
        {
            equip[slot].Slots = [accessory];
            Check(cell.Item == null, "普通武器的插槽不属于钓鱼格");
        }
        Hold();
        equip[slot] = null;
        using (var destination = new MirItemCell { GridType = MirGridType.Inventory, ItemSlot = 1 })
        {
            var move = typeof(MirItemCell).GetMethod("MoveItem", BindingFlags.NonPublic | BindingFlags.Instance)!
                .CreateDelegate<Action>(destination);
            move();
            Check(GameScene.SelectedCell == null && destination.Item == null, "下一帧之前点击背包取消移动");
            tick();
        }
        Hold();
        try
        {
            GameScene.User.Equipment = [];
            tick();
            Check(GameScene.SelectedCell == null && cell.Item == null, "装备栏尚未准备好");
        }
        finally { GameScene.User.Equipment = equip; }
        if (rod)
        {
            holder.Info.Shape = 50;
            Hold();
            Check(GameScene.SelectedCell == cell && cell.Item == accessory, "第二种鱼竿仍可用");
            equip[slot] = new UserItem(new ItemInfo { Type = ItemType.Weapon, Shape = 5 }) { Slots = [accessory] };
            tick();
            Check(GameScene.SelectedCell == null, "换成普通武器取消原来的选中");
        }
        Hold();
        cell.ItemSlot = holder.Slots.Length;
        tick();
        Check(cell.Item == null && GameScene.SelectedCell == null, "越界格子");
        equip[slot] = null;
    }
}
