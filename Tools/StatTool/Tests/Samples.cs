// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using Server.MirDatabase;
using Server.MirEnvir;

namespace StatTool.Tests;

/// <summary>自己编的一个小服务端：物品、怪物、地图、经验表全是造的，和任何版本都没有关系。故意埋了几处毛病给体检去找。</summary>
public static class Samples
{
    public static void Create(string folder)
    {
        Directory.CreateDirectory(folder);
        Environment.CurrentDirectory = folder;
        var world = Envir.Main;
        world.ItemInfoList.Clear();
        world.MonsterInfoList.Clear();
        world.MapInfoList.Clear();
        ItemInfo Item(string name, ItemType type, byte level, uint price, params (Stat, int)[] stats)
        {
            var item = new ItemInfo { Index = ++world.ItemIndex, Name = name, Type = type, RequiredAmount = level, RequiredClass = RequiredClass.None, RequiredGender = RequiredGender.None, Grade = ItemGrade.Common, Price = price, Durability = 5000, Weight = 1 };
            foreach (var (stat, value) in stats) item.Stats[stat] = value;
            world.ItemInfoList.Add(item);
            return item;
        }
        (Stat, int)[] Blade(int low, int high) => [(Stat.MinDC, low), (Stat.MaxDC, high), (Stat.MinMC, low), (Stat.MaxMC, high), (Stat.MinSC, low), (Stat.MaxSC, high)];
        Item("练习木剑", ItemType.Weapon, 1, 100, Blade(2, 5)).StartItem = true;
        Item("青石剑", ItemType.Weapon, 10, 1000, Blade(5, 10));
        Item("寒铁剑", ItemType.Weapon, 20, 3000, Blade(8, 16));
        Item("贱卖剑", ItemType.Weapon, 25, 500, Blade(9, 18)); // 比低级的还便宜
        Item("神威剑", ItemType.Weapon, 30, 9000, Blade(40, 90)); // 跳档
        Item("粗布衣", ItemType.Armour, 1, 50, (Stat.MinAC, 1), (Stat.MaxAC, 2));
        Item("皮甲", ItemType.Armour, 15, 2000, (Stat.MinAC, 3), (Stat.MaxAC, 6), (Stat.HP, 20));
        Item("写反的甲", ItemType.Armour, 18, 2500, (Stat.MinAC, 9), (Stat.MaxAC, 3));
        Item("藏起来的戒指", ItemType.Ring, 5, 100, Blade(1, 2)); // 哪里都拿不到
        var potion = Item("小红药", ItemType.Potion, 1, 10, (Stat.HP, 30));
        potion.StackSize = 20;
        potion.ToolTip = "第一行\r\n第二行 <带符号> & \"引号\"";
        var charm = Item("护身符", ItemType.Amulet, 1, 10);
        charm.StackSize = 100;
        charm.ToolTip = "头\r\n中\n尾 "; // 换行写法混着用，尾巴还有空格
        for (int i = 1; i <= 40; i++) Item($"杂物{i}", ItemType.CraftingMaterial, 0, (uint)i);

        MonsterInfo Monster(string name, ushort level, uint experience, int health, int attack, int armour = 0, bool boss = false)
        {
            var monster = new MonsterInfo { Index = ++world.MonsterIndex, Name = name, Level = level, Experience = experience, IsBoss = boss, AttackSpeed = 2000 };
            monster.Stats[Stat.HP] = health;
            monster.Stats[Stat.MinDC] = monster.Stats[Stat.MaxDC] = attack;
            monster.Stats[Stat.MinAC] = monster.Stats[Stat.MaxAC] = monster.Stats[Stat.MinMAC] = monster.Stats[Stat.MaxMAC] = armour;
            monster.Stats[Stat.Accuracy] = attack < 1000 ? 15 : 0; // 一刀客很少打得中，可是打中一下就死，也要挑出来
            world.MonsterInfoList.Add(monster);
            return monster;
        }
        var all = new List<MonsterInfo>();
        for (ushort level = 1; level <= 30; level++) all.Add(Monster($"野怪{level}", level, (uint)(10 * level), 10 + 6 * level, 1 + level / 3));
        all.Add(Monster("铁疙瘩", 15, 200, 100, 3, 500)); // 打不动
        all.Add(Monster("送财童子", 15, 9000, 60, 1)); // 白送
        all.Add(Monster("一刀客", 20, 200, 120, 3000)); // 太凶
        all.Add(Monster("大首领", 30, 5000, 90000, 40, 0, true));
        Monster("没地方刷的怪", 10, 999999, 1, 0);
        all[4].DropPath = "山里\\带路径的怪"; // 数据库里爆率路径都是反斜杠
        Item("山里的盾", ItemType.Shield, 1, 100, (Stat.MaxAC, 1));

        var map = new MapInfo { Index = 1, FileName = "m01", Title = "青草坡" };
        foreach (var monster in all) map.Respawns.Add(new RespawnInfo { MonsterIndex = monster.Index, Count = 50, Delay = 1 });
        world.MapInfoList.Add(map);
        world.MapIndex = 1;
        world.NPCInfoList.Add(new NPCInfo { Index = 1, FileName = "杂货店", Name = "杂货店老板", MapIndex = 1, Rate = 100 });
        world.NPCInfoList.Add(new NPCInfo { Index = 2, FileName = "亏本店", Name = "亏本店老板", MapIndex = 1, Rate = 30 }); // 买来就卖能赚
        world.NPCInfoList.Add(new NPCInfo { Index = 3, FileName = "GM/神装店", Name = "神装店", MapIndex = 1, Rate = 100 });
        world.NPCIndex = 3;
        world.SaveDB();
        // 正式的服务端存过一次以后就是这个样子，后面才好比一个字节都不差
        world.MagicInfoList.Clear();
        world.LoadDB();
        world.SaveDB();
        Directory.Delete("Back Up", true);

        Write("Configs/Setup.ini", "[Game]\r\nDropRate=1\r\nExpRate=1\r\n");
        var exp = new StringBuilder("; 我的经验表，别弄丢这行注释\r\n[Exp]\r\n");
        for (int i = 1; i <= 40; i++) exp.Append($"Level{i}={(i == 20 ? 40000000 : 100 * i * i)}\r\n"); // 20 级卡一下
        Write("Configs/ExpList.ini", exp + "\r\n[别的]\r\nLevel3=7\r\n");
        Write("Configs/NewStats.ini", "[物品属性]\r\n藏起来的戒指=切割:7\r\n");
        Write("Envir/NPCs/杂货店.txt", "[@MAIN]\r\n#SAY\r\n你好\r\n\r\n[Trade]\r\n练习木剑\r\n青石剑\r\n寒铁剑\r\n贱卖剑\r\n神威剑\r\n粗布衣\r\n皮甲\r\n写反的甲\r\n小红药 20\r\n护身符\r\n");
        Write("Envir/NPCs/GM/神装店.txt", "[Trade]\r\n藏起来的戒指\r\n");
        Write("Envir/Drops/山里/带路径的怪.txt", "1/2 山里的盾\r\n");
        Write("Envir/Drops/野怪1.txt", "1/10 小红药\r\n");
    }

    private static void Write(string name, string text)
    {
        string path = Path.Combine(name.Split('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }
}
