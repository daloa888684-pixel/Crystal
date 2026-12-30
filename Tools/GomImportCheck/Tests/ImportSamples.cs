using System.Buffers.Binary;
using System.Drawing;
using System.Text;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace GomImportCheck.Tests;

/// <summary>搬入用的样例：一个小版本和一个小服务端，都是自己写的，不含任何别人版本里的内容。</summary>
internal static class ImportSamples
{
    /// <summary>服务端早期的无压缩地图格式：52 字节的头，每格 12 字节，全是能走的空地。</summary>
    public static byte[] Map(short width, short height, byte mark = 0)
    {
        var data = new byte[52 + width * height * 12];
        BinaryPrimitives.WriteInt16LittleEndian(data, width);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(2), height);
        data[40] = mark;
        return data;
    }

    private static readonly (string, int, int)[] ItemFields =
    [
        ("Idx", 4, 4), ("Name", 1, 20), ("StdMode", 4, 4), ("Shape", 4, 4), ("Weight", 4, 4), ("AniCount", 4, 4), ("Source", 4, 4), ("Reserved", 4, 4), ("Looks", 4, 4), ("DuraMax", 4, 4),
        ("AC", 4, 4), ("AC2", 4, 4), ("MAC", 4, 4), ("MAC2", 4, 4), ("DC", 4, 4), ("DC2", 4, 4), ("MC", 4, 4), ("MC2", 4, 4), ("SC", 4, 4), ("SC2", 4, 4), ("Need", 4, 4), ("NeedLevel", 4, 4), ("Price", 4, 4), ("Stock", 4, 4), ("OverLap", 4, 4),
    ];

    /// <summary>GOM 版本：两张地图，有店、有怪、有爆率。</summary>
    public static string Version(string root, IEnumerable<(string Name, int Mode)>? extraGear = null)
    {
        string envir = Path.Combine(root, "Mir200", "Envir"), map = Path.Combine(root, "Mir200", "Map"), db = Path.Combine(root, "Mud2", "DB");
        foreach (string folder in new[] { envir, map, db }) Directory.CreateDirectory(folder);
        void Put(string name, string text)
        {
            string path = Path.Combine(envir, name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), Samples.Gbk);
        }
        Put("MapInfo.txt", """
            [0 样例省 0] NORECONNECT(N0)
            [3 样例土城 0]
            [N0 样例擂台 0] NOFIGHT
            [K01|3 样例密道 0] DARK
            [X9 没文件的图 0]
            3 60,60 -> 0 10,10
            0 11,11 -> 3 30,30
            """);
        Put("MiniMap.txt", "0 101\n3 103\n");
        Put("StartPoint.txt", "3 30 30 0 5 0 0 0\n");
        Put("MonGen.txt", "3 45 30 样例鸡 1 3 1\n3 70 70 样例教主 3 1 60\n0 20 20 鹿 5 2 1\n3 80 80 老怪 1 1 60\n");
        Put("GuardList.txt", "样例卫士 3 25,25:4\n");
        Put("Merchant.txt", "样例店 3 32 30 样例掌柜 0 12 0\n空店 n0 5 5 擂台管事 0 977 0\n");
        Put("Market_Def/样例店-3.txt", "%100\n+0\n+5\n[@main]\n看看要什么。\\\n<买东西/@buy>\\\n<打造/@makedrug>\\\n<办事/@办事>\\\n[@办事]\n#IF\n#ACT\n#CALL [\\公用菜单.txt] @办事菜单\n[@帮忙]\n帮你办好了。\n[@makedrug]\n要打什么？\n[@buy]\n随便看。\n[goods]\n样例药 100 1\n木剑 100 1\n样例捆药 100 1\n样例铁 100 1\n样例矿渣 100 1\n样例匕首 1 1\n");
        Put("Market_Def/空店-N0.txt", "[@main]\n没开张。\n");
        Put("QuestDiary/公用菜单.txt", "[@办事菜单]\n{\n#IF\n#SAY\n要办什么。\\\n<帮我一下/@帮忙>\\\n}\n");
        Put("MonItems/样例鸡.txt", "1/1 样例药\n1/1 金币 50\n");
        Put("MonItems/老怪.txt", "1/1 木剑\n");
        Put("MapQuest_def/QManage.txt", "[@Login]\n#IF\n#ACT\nSENDMSG 6 欢迎来到样例区\n");
        Put("Market_Def/QFunction-0.txt", "[@MagMonFunc58]\n#IF\n#ACT\nSENDMSG 6 流星\n[@MagSelfFunc99]\n#IF\n#ACT\nSENDMSG 6 绝学\n[@DropItem1]\n#IF\n#ACT\nSENDMSG 6 扔了神剑\n[@PickUpItem0]\n#IF\n#ACT\nSENDMSG 6 捡了\n[@PickUpItem4]\n#IF\n#ACT\nSENDMSG 6 捡到药\n[@DropItem500]\n#IF\n#ACT\nSENDMSG 6 没这件\n");
        Put("ShopItemList.txt", ";类别 商品 图标 价格 起 止 描述\n0 样例药 200 5|0 380 1 回血|很好喝\n9 样例神剑 30 5000 0 0 好剑\n4 元宝100 278 100|0 380 1 换元宝\n1 没有的东西 1 10 0 0 x\n2 木剑 30 50|3 0 0 怪价格\n坏行\n");
        Put("MonDropLimitList.txt", "样例神剑 3\n木剑\t0\n没有的东西 5\n样例药 多少\n样例神剑 9\n");
        Put("UnbindList.txt", ";编号 名字 数量 类型\n9 样例药 6 1\n77 没人用 3\n坏行\n");
        Put("MakeItem.txt", "[样例匕首]\n样例铁 2\n样例矿渣 3\n[样例神剑]\n样例铁 9\n[没有的东西]\n样例铁 1\n");
        Put("SuitItemList.txt", ";随便写的格式\n2 样例套 木剑|布衣(男) 10 20 0 0\n1 空套 没这件 5\n3 双戒套 样例麻痹戒|样例麻痹戒|丢了的链 1\n");
        Put("MonSayMsg.txt", ";状态 机率 颜色 名称 文字\n3 1 0 样例教主 %d 来了 都跑\n1 30 0 样例教主 %s别打我\n2 1 3 样例鸡 咯\n0 1 0 样例鸡 赢了\n");
        void Beside(string name, string text)
        {
            string path = Path.Combine(root, "Mir200", name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text.Replace("\n", "\r\n"), Samples.Gbk);
        }
        Beside("!Setup.txt", "[Setup]\nHomeMap=3\nRedHomeMap=3\nRedHomeX=20\nRedHomeY=21\nPKFlagTime=30000\nDecPkPointTime=60000\nKillHumanAddPKPoint=60\nBuildGuild=5000\nGuildWarTime=3600000\nMakeDurg=10\nCanShoutMsgLevel=7\nStartCastlewarTime=22\nCastleWarTime=10800000\nDieDropUseItemRate=30\nRepairDoor=777\nGuildWarFee=不对\n[Exp]\nKillMonExpMultiple=60\nLevel1=5\n");
        Beside("Exps.ini", "[Exp]\nLevel1=11\nLevel2=22\nLevel3=坏的\nLevel4=5000000000\n");
        Beside("CASTLE/List.txt", "0\n");
        Beside("CASTLE/0/SabukW.txt", "[Setup]\nCastleName=样例城\nOwnGuild=别人的行会\n[Defense]\nCastleMapList=K01,没这图\nCastleMap=3\nCastleHomeX=80\nCastleHomeY=20\nCastleWarRangeX=15\nCastleWarRangeY=12\nCastlePlaceMap=n0\nCastleSecretMap=0\nMainDoorX=80\nMainDoorY=30\nMainDoorName=样例城门\nLeftWallX=75\nLeftWallY=25\nLeftWallName=样例城墙\nRightWallX=85\nRightWallY=25\nRightWallName=没这墙\nArcher_1_X=78\nArcher_1_Y=28\nArcher_1_Name=样例弓手\nArcher_2_X=0\nGuard_1_X=80\nGuard_1_Y=22\nGuard_1_Name=样例卫士\n");
        File.WriteAllBytes(Path.Combine(map, "3.map"), Map(100, 100));
        File.WriteAllBytes(Path.Combine(map, "0.map"), Map(60, 60, 1));
        File.WriteAllBytes(Path.Combine(map, "n0.map"), Map(30, 30));

        object[] Item(int index, string name, int mode, int shape, int looks, int dura = 1000, int weight = 1, int ani = 0, int source = 0, int reserved = 0, int[]? ac = null, int[]? dc = null, int need = 0, int level = 0, int price = 100, int overlap = 0)
        {
            ac ??= [0, 0, 0, 0];
            dc ??= [0, 0, 0, 0, 0, 0];
            return [index, name, mode, shape, weight, ani, source, reserved, looks, dura, ac[0], ac[1], ac[2], ac[3], dc[0], dc[1], dc[2], dc[3], dc[4], dc[5], need, level, price, 1, overlap];
        }
        File.WriteAllBytes(Path.Combine(db, "StdItems.DB"), Samples.Paradox(ItemFields,
        [
            Item(0, "木剑", 5, 1, 30, 4000, 8, source: 3, ac: [1, 2, 0, 12], dc: [2, 5, 0, 1, 0, 0], price: 50),
            Item(1, "样例神剑", 6, 1, 30, 70000, 300, source: -5, ac: [0, 0, 2, 3], dc: [10, 30, 0, 0, 0, 0], need: 1, level: 25, price: 100000),
            Item(2, "样例怪刀", 5, 77, 999, dc: [1, 2, 0, 0, 0, 0]),
            Item(3, "布衣(男)", 10, 0, 60, 5000, ac: [2, 3, 1, 1]),
            Item(4, "样例药", 0, 0, 200, 1, 1, ac: [30, 0, 40, 0], price: 20),
            Item(5, "样例神水", 0, 3, 201, 1, 1, ac: [0, 0, 0, 90], dc: [0, 6, 0, 0, 0, 0]),
            Item(6, "回城卷", 3, 3, 202),
            Item(7, "样例怪卷", 3, 66, 203),
            Item(8, "火球术", 4, 1, 300, 7),
            Item(9, "样例绝学", 4, 1, 300, 7),
            Item(10, "样例幸运链", 19, 0, 210, ac: [0, 1, 0, 2]),
            Item(11, "样例准确链", 20, 0, 210, ac: [0, 3, 0, 4]),
            Item(12, "样例麻痹戒", 22, 113, 211, ac: [0, 1, 0, 1], need: 10, level: 1 | 40 << 16),
            Item(13, "样例转生戒", 22, 0, 211, need: 4, level: 3),
            Item(14, "护身符", 25, 5, 220, 10000, price: 1000),
            Item(15, "样例勋章", 30, 0, 221, 30000, source: 1, ac: [1, 2, 3, 4]),
            Item(16, "样例令牌", 31, 0, 222, 1, ani: 3),
            Item(17, "样例矿渣", 42, 0, 223, 50, 10, price: 5, overlap: 1),
            Item(18, "样例怪物件", 47, 0, 224, reserved: 9, price: 5),
            Item(19, "样例高级衣", 11, 3, 61, level: 400),
            Item(20, "老装备", 15, 0, 230, ac: [9, 9, 0, 0]),
            Item(21, "老装备", 15, 0, 230),
            Item(22, "样例捆药", 31, 9, 202, price: 90),
            Item(23, "样例铁", 43, 0, 223, 3000, price: 5),
            Item(24, "样例匕首", 5, 1, 30, 4000),
            .. (extraGear ?? []).Select((gear, i) => Item(25 + i, gear.Name, gear.Mode, 0, 300 + i, 5000)),
        ]));
        File.WriteAllText(Path.Combine(db, "Monster.csv"), """
            Name,Race,RaceImg,Appr,Lvl,Undead,CoolEye,Exp,HP,MP,AC,MAC,DC,DCMAX,MC,SC,SPEED,HIT,WALK_SPD,WalkStep,WalkWait,ATTACK_SPD
            鹿,52,11,21,12,0,0,20,30,0,0,0,1,3,0,0,5,5,900,1,0,2000
            样例鸡,51,11,20,1,0,0,5,5,0,0,0,0,1,0,0,1,1,60000,1,0,60000
            样例教主,92,21,34,200,1,150,5000,90000,50,20,30,40,90,5,0,15,17,600,1,0,70000
            沃玛教主1,92,21,34,60,1,100,5000,3000,0,10,20,30,60,0,0,15,17,700,1,0,1500
            样例卫士,11,12,77,99,0,100,0,9999,0,50,50,100,200,0,0,20,20,0,0,0,900
            老怪,81,10,88,5,0,0,1,1,0,0,0,1,1,0,0,1,1,1000,1,0,1000
            样例城门,110,99,900,60,0,0,0,8000,0,10,10,0,0,0,0,1,1,0,0,0,0
            样例城墙,111,98,904,60,0,0,0,5000,0,10,10,0,0,0,0,1,1,0,0,0,0
            样例弓手,112,45,72,60,0,0,0,900,0,10,10,20,40,0,0,10,10,0,0,0,1500
            """.Replace("\r\n", "\n").Replace("\n", "\r\n"), Samples.Gbk);
        File.WriteAllText(Path.Combine(db, "Magic.csv"), "MagID,MagName,EffectType,Effect,Spell,Power,MaxPower,DefSpell,DefPower,DefMaxPower,Job,NeedL1,L1Train,NeedL2,L2Train,NeedL3,L3Train,Delay\r\n1,火球术,1,1,8,8,10,1,2,2,1,8,60,11,110,16,210,60\r\n58,流星火雨,1,1,8,8,10,1,2,2,1,8,60,11,110,16,210,60\r\n99,样例绝学,1,1,8,8,10,1,2,2,1,8,60,11,110,16,210,60\r\n", Samples.Gbk);
        return root;
    }

    /// <summary>雄哥引擎服务端：数据库用引擎自己存，里面有几个名字对得上的英文物品和怪物。</summary>
    public static string Server(string root)
    {
        Directory.CreateDirectory(root);
        string old = Environment.CurrentDirectory;
        Environment.CurrentDirectory = root;
        try
        {
            void Put(string name, string text)
            {
                string path = name.Replace('/', Path.DirectorySeparatorChar);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                File.WriteAllText(path, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), Samples.Utf8);
            }
            var world = Envir.Main;
            foreach (var list in new System.Collections.IList[] { world.MapInfoList, world.ItemInfoList, world.MonsterInfoList, world.NPCInfoList, world.QuestInfoList, world.MagicInfoList, world.GameShopList, world.ConquestInfoList }) list.Clear();
            (world.MapIndex, world.ItemIndex, world.MonsterIndex, world.NPCIndex, world.RespawnIndex) = (7, 500, 300, 40, 90);
            ItemInfo Item(int index, string name, ItemType type, short shape, ushort image, Action<ItemInfo>? more = null)
            {
                var item = new ItemInfo { Index = index, Name = name, Type = type, Shape = shape, Image = image, Durability = 5000, Price = 10 };
                more?.Invoke(item);
                world.ItemInfoList.Add(item);
                return item;
            }
            Item(1, "WoodenSword", ItemType.Weapon, 4, 1040);
            Item(2, "BaseDress(M)", ItemType.Armour, 2, 1060, i => i.RequiredGender = RequiredGender.Male);
            Item(3, "TownTeleport", ItemType.Scroll, 1, 1200);
            Item(4, "Amulet", ItemType.Amulet, 0, 1300, i => i.StackSize = 500);
            Item(5, "Candle", ItemType.Torch, 0, 1400, i => i.Light = 2);
            Item(6, "SmallPotion", ItemType.Potion, 0, 1500, i => i.Stats[Stat.HP] = 20);
            Item(500, "老装备", ItemType.Helmet, 0, 1600, i => i.Stats[Stat.MaxAC] = 1);
            void Monster(int index, string name, byte ai, Monster image, ushort level)
            {
                var monster = new MonsterInfo { Index = index, Name = name, AI = ai, Image = image, Level = level };
                monster.Stats[Stat.HP] = 100;
                world.MonsterInfoList.Add(monster);
            }
            Monster(1, "Deer", 2, global::Monster.Deer, 5);
            Monster(2, "WoomaTaurus", 11, global::Monster.WoomaTaurus, 60);
            Monster(3, "RoyalGuard", 6, global::Monster.Guard, 99);
            Monster(300, "老怪", 0, global::Monster.Hen, 9);
            var map = new MapInfo { Index = 7, FileName = "0", Title = "Bichon", MiniMap = 55, BigMap = 56 };
            map.SafeZones.Add(new SafeZoneInfo { Info = map, Location = new Point(30, 30), Size = 5, StartPoint = true });
            map.Respawns.Add(new RespawnInfo { MonsterIndex = 1, Location = new Point(10, 10), Count = 2, Spread = 3, Delay = 1, RespawnIndex = 90 });
            map.Movements.Add(new MovementInfo { MapIndex = 7, Source = new Point(1, 1), Destination = new Point(2, 2) });
            world.MapInfoList.Add(map);
            world.NPCInfoList.Add(new NPCInfo { Index = 40, FileName = "Old", Name = "OldNpc", MapIndex = 7, Location = new Point(20, 20), Image = 12 });
            world.GameShopList.Add(new GameShopItem { GIndex = world.GameshopIndex = 3, ItemIndex = 1, Info = world.ItemInfoList[0], GoldPrice = 10, CanBuyGold = true, Class = "All", Category = "Weapon", Date = new DateTime(2026, 1, 1) });
            // 引擎读过一份数据库以后，不肯在别的文件夹里新建；造样例要当成刚打开的
            if (typeof(Envir).GetField("databaseState", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance) is { } state) state.SetValue(world, Enum.ToObject(state.FieldType, 0));
            world.SaveDB();
            foreach (var list in new System.Collections.IList[] { world.MapInfoList, world.ItemInfoList, world.MonsterInfoList, world.NPCInfoList, world.MagicInfoList }) list.Clear();

            Put("Configs/Setup.ini", "[General]\nCheckVersion=False\nEnforceDBChecks=False\nTestServer=True\nTestStartLevel=10\nTestStartGold=1000\nLanguage=Chinese\n[Network]\nIPAddress=127.0.0.1\nPort=7000\nMaxIP=65\n[Permission]\nAllowNewAccount=True\nAllowNewCharacter=True\nAllowStartGame=True\n");
            Put("Configs/PickupSystem.ini", "[General]\nEnabled=False\nAutoPickup=False\n");
            Put("Localization/Chinese/Items.txt", "WoodenSword\t木剑\nBaseDress(M)\t布衣(男)\nTownTeleport\t回城卷\nAmulet\t护身符\n");
            Put("Localization/Chinese/Monsters.txt", "Deer\t鹿\nWoomaTaurus\t沃玛教主\n");
            Put("Localization/Chinese/Magics.txt", "FireBall\t旧名烈焰\nGreatFireBall\t两招同名\nHealing\t两招同名\n");
            Put("Localization/Chinese/Maps.txt", "0\t比奇省\n3\t盟重省\nD001\t矿洞\n");
            Put("Envir/NPCs/00Default.txt", "[@_Login]\n#IF\nLEVEL > 100\n#ACT\nLOCALMESSAGE \"引擎原来的\" System\n");
            Put("Envir/NPCs/Old.txt", "[@Main]\n#SAY\n旧的\n");
            Put("Envir/Drops/老怪.txt", "1/1 Candle\n");
            Put("Configs/MonDropLimitList.txt", "; 原来的\nWoodenSword 5\n");
            foreach (string folder in new[] { "Quests", "Recipe", "Routes", "NameLists", "Values", "Goods" }) Directory.CreateDirectory(Path.Combine("Envir", folder));
            Directory.CreateDirectory("Maps");
            File.WriteAllBytes(Path.Combine("Maps", "0.map"), Map(60, 60));
            Put("Server.MirADB", "假的账号");
            Put("Server.MirExtra.json", "{}");
            Put("Guilds/1.mgd", "x");
            Put("Logs/a.log", "x");
            Put("雄哥引擎服务端.exe", "假的程序");
            if (Directory.Exists("Back Up")) Directory.Delete("Back Up", true);
        }
        finally { Environment.CurrentDirectory = old; }
        return root;
    }
}
