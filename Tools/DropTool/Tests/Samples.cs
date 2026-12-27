// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace DropTool.Tests;

/// <summary>自己编的一个小服务端：物品、怪物、地图、爆率全是造的，和任何版本都没有关系。</summary>
public static class Samples
{
    public static readonly UTF8Encoding Utf8 = new(false);

    public static void Create(string folder)
    {
        Directory.CreateDirectory(folder);
        string back = Environment.CurrentDirectory;
        Environment.CurrentDirectory = folder;
        try
        {
            Data();
            Drops();
        }
        finally { Environment.CurrentDirectory = back; }
    }

    private static void Data()
    {
        var world = Envir.Main;
        world.ItemInfoList.Clear();
        world.MonsterInfoList.Clear();
        world.MapInfoList.Clear();
        int index = 0;
        void Item(string name, ItemType type, byte level, ItemGrade grade = ItemGrade.Common) =>
            world.ItemInfoList.Add(new ItemInfo { Index = ++index, Name = name, Type = type, RequiredAmount = level, Grade = grade, Durability = 5000, Stats = new Stats() });
        Item("练习木剑", ItemType.Weapon, 1);
        Item("青石剑", ItemType.Weapon, 20);
        Item("苍雷刀", ItemType.Weapon, 45, ItemGrade.Rare);
        Item("星河战甲", ItemType.Armour, 50, ItemGrade.Legendary);
        Item("铜戒指", ItemType.Ring, 10);
        Item("月光戒指", ItemType.Ring, 42, ItemGrade.Rare);
        Item("小红药", ItemType.Potion, 1);
        Item("小蓝药", ItemType.Potion, 1);
        Item("RedHerb", ItemType.Potion, 1);
        Item("回城石", ItemType.Scroll, 1);
        Item("破旧书页", ItemType.Quest, 1);
        Item("生肉块", ItemType.Meat, 1);
        Item("GroupBadge", ItemType.Scroll, 1);
        Item("Lucky Coin", ItemType.Scroll, 1);
        Item("同甲", ItemType.Scroll, 1);
        Item("同乙", ItemType.Scroll, 1);
        world.ItemIndex = index;

        index = 0;
        MonsterInfo Monster(string name, ushort level, bool boss = false, string path = "", byte ai = 0)
        {
            var info = new MonsterInfo { Index = ++index, Name = name, Level = level, IsBoss = boss, DropPath = path, AI = ai };
            info.Stats[Stat.HP] = 100;
            world.MonsterInfoList.Add(info);
            return info;
        }
        var chicken = Monster("草鸡", 1);
        var wolf = Monster("灰狼", 15);
        var wolf2 = Monster("灰狼2", 16, path: "灰狼");
        var guard = Monster("石像守卫", 40, path: "首领/石像守卫");
        var boss = Monster("雷泽巨兽", 60, true);
        Monster("试验怪", 30);
        Monster("召唤小鬼", 30);
        var empty = Monster("空手怪", 5);
        var deer = Monster("野鹿", 5, ai: 9);
        var broken = Monster("写错的怪", 20);
        Monster("组合怪", 35);
        world.MonsterIndex = index;

        MapInfo Map(string file, string title, params (MonsterInfo, ushort)[] spawns)
        {
            var map = new MapInfo { Index = world.MapInfoList.Count + 1, FileName = file, Title = title };
            foreach (var (monster, count) in spawns) map.Respawns.Add(new RespawnInfo { MonsterIndex = monster.Index, Count = count, Delay = 5 });
            world.MapInfoList.Add(map);
            return map;
        }
        Map("m01", "青草坡", (chicken, 30), (wolf, 20), (wolf, 5), (deer, 10), (empty, 3));
        Map("m02", "石像殿", (guard, 15), (wolf2, 8), (broken, 2));
        Map("m03", "雷泽", (boss, 1), (wolf, 6));
        world.MapIndex = world.MapInfoList.Count;
        world.SaveDB();
    }

    private static void Drops()
    {
        void Write(string name, string text, Encoding? encoding = null)
        {
            string path = Path.Combine(name.Split('/'));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, [.. (encoding ?? Utf8).GetPreamble(), .. (encoding ?? Utf8).GetBytes(text)]);
        }
        const string drops = "Envir/Drops/";
        Write("Configs/Setup.ini", "[Game]\r\nDropRate=1\r\n");
        Write("Configs/MonDropLimitList.txt", "青石剑 5\r\n没有这件 3\r\n");
        Write("Configs/MapParameters.json", "{ \"m02\": { \"DropPercent\": 250 } }");
        Write("Localization/Chinese/Items.txt", "RedHerb\t止血草\n同甲\t一样的名字\n同乙\t一样的名字\n");
        Write("Envir/NPCs/传送员.txt", "[@MAIN]\r\n#ACT\r\nMONGEN 召唤小鬼 3\r\nDROP 礼包/新手.txt\r\n");

        Write(drops + "草鸡.txt", ";草鸡\r\n1/1 生肉块\r\n1/3 小红药  ;常掉\r\n1/3   小蓝药\r\n1/200 练习木剑\r\n1/2 Gold 100\r\n");
        // 混着三种换行，末尾没有换行，用来核对没改的行一个字节都不变
        Write(drops + "灰狼.txt", ";灰狼和灰狼2共用\n1/10 小红药\r\n1/8 RedHerb\r1/300 青石剑\n\n1/5 破旧书页 Q\n#INSERT [公用/药水.txt]\n1/50 铜戒指");
        Write(drops + "公用/药水.txt", "1/20 小蓝药\r\n1/40 回城石\r\n", new UTF8Encoding(true));
        Write(drops + "首领/石像守卫.txt", "1/40 GROUP*\r\n{\r\n\t1/1 青石剑\r\n    1/2 铜戒指\r\n1/3 月光戒指\r\n}\r\n1/500 苍雷刀\r\n1/30 星河战甲\r\n1/1 Gold 2000\r\n");
        Write(drops + "雷泽巨兽.txt", "1/2 GROUP^\r\n{\r\n1/10 星河战甲\r\n1/5 苍雷刀\r\n1/2 GROUP\r\n{\r\n1/1 小红药\r\n1/1 小蓝药\r\n}\r\n1/1 回城石\r\n}\r\n1/20 月光戒指\r\n");
        Write(drops + "组合怪.txt", "1/2 GROUP*\r\n{\r\n1/2 GROUP\r\n{\r\n1/2 小红药\r\n1/3 小蓝药\r\n1/4 Gold 50\r\n}\r\n1/3 GROUP^\r\n{\r\n1/2 青石剑\r\n1/2 铜戒指\r\n}\r\n1/5 回城石\r\n1/7 Gold 30\r\n}\r\n1/3 小红药\r\n");
        Write(drops + "试验怪.txt", "1/10 月光戒指\r\n");
        Write(drops + "召唤小鬼.txt", "1/9 小红药\r\n");
        Write(drops + "野鹿.txt", "1/1 生肉块\r\n1/4 小红药\r\n1/1 Gold 500\r\n");
        Write(drops + "写错的怪.txt", "武器类\r\n1/10 倚天长剑\r\n1/10 止血草\r\n1/5 小红药;补血\r\n5/100 小蓝药\r\n1/0 回城石\r\n1/10\t小红药\r\n1/1 小红药 5\r\n#CHILD 1/30\r\n1/30 GroupBadge\r\n1/5 小蓝药\r\n");
        Write(drops + "老版本.txt", "1/10 小红药\r\n");
        Write(drops + "礼包/新手.txt", "1/1 小红药\r\n1/2 小蓝药\r\n");
        Write(drops + "00Strongbox.txt", "1/100 铜戒指\r\n1/10 小红药\r\n");
        Write(drops + "DragonItem.txt", "1/10 苍雷刀 3\r\n1/2 Gold 1000 1\r\n1/2 小红药\r\n");
    }
}
