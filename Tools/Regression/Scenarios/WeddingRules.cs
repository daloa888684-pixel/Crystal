using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1308, "婚戒和离婚的核对")]
    public static async Task<string> WeddingRules(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "婚戒规则");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-WeddingRing");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 7 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        return $"{rows.Length} 项通过，核对做婚戒、换婚戒、归还、上线和离婚";
    }

    internal static void RulesWeddingRing(Envir world, string report) => WithRuntimeConnection(line => WeddingRingRules(world, report, line));

    private static void WeddingRingRules(Envir world, string report, MirConnection line)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        const BindingFlags inner = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        const int left = (int)EquipmentSlot.RingL;
        var here = new Map(new MapInfo { Index = 9, FileName = "验收甲" })
            { Width = 20, Height = 20, Cells = new Cell[20, 20], DoorIndex = new Door[20, 20] };
        for (int x = 0; x < 20; x++) for (int y = 0; y < 20; y++) here.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
        int number = 900;
        PlayerObject Person(string name)
        {
            var info = new CharacterInfo { Name = name, Index = ++number, Level = 40, AccountInfo = new AccountInfo { Gold = 1000000 }, Heroes = new HeroInfo[1], GuildIndex = -1 };
            world.CharacterList.Add(info);
            var player = new PlayerObject { Account = info.AccountInfo, Connection = line, Info = info, Stats = new Stats(), CurrentMap = here, CurrentLocation = new Point(10, 10) };
            info.Player = player;
            info.Mount = new MountInfo(player);
            player.Node = new LinkedListNode<MapObject>(player);
            player.Report = new Reporting(player);
            player.RefreshStats();
            world.Players.Add(player);
            return player;
        }
        var kind = new ItemInfo { Index = 9901, Name = "QaRing", Type = ItemType.Ring, Durability = 1000, StackSize = 1, RequiredClass = (RequiredClass)255, RequiredGender = (RequiredGender)255 };
        kind.Stats[Stat.Luck] = 0;
        ulong serial = 70000;
        UserItem Ring(string? owner = null, int strong = 0)
        {
            var item = new UserItem(kind) { UniqueID = ++serial, Count = 1, CurrentDura = 1000, MaxDura = 1000, WeddingRing = -1 };
            if (strong > 0) item.AddedStats[Stat.MaxDC] = strong;
            if (owner != null) item.RentalInformation = new RentalInformation { OwnerName = owner, ExpiryDate = world.Now.AddDays(1) };
            return item;
        }
        PlayerObject groom = Person("验收新郎"), bride = Person("验收新娘"), owner = Person("验收物主");
        void Marry(PlayerObject one, PlayerObject two) { one.Info.Married = two.Info.Index; two.Info.Married = one.Info.Index; }
        Marry(groom, bride);

        Run("租来的戒指不能做婚戒", () =>
        {
            groom.Info.Equipment[left] = Ring("验收物主");
            groom.MakeWeddingRing();
            Check.That(groom.Info.Equipment[left].WeddingRing == -1, "做上了");
            groom.Info.Equipment[left] = Ring();
            groom.MakeWeddingRing();
            Check.That(groom.Info.Equipment[left].WeddingRing == bride.Info.Index, "自己的戒指做不上");
        });
        void Visit()
        {
            var npc = (NPCObject)RuntimeHelpers.GetUninitializedObject(typeof(NPCObject));
            npc.Info = new NPCInfo { Location = groom.CurrentLocation };
            here.NPCs.Clear();
            here.NPCs.Add(npc);
            groom.NPCObjectID = npc.ObjectID;
            groom.NPCPage = new NPCPage(NPCScript.ReplaceWedRingKey);
        }
        Run("租来的戒指不能换上", () =>
        {
            Visit();
            uint gold = groom.Account.Gold;
            var rented = groom.Info.Inventory[10] = Ring("验收物主");
            groom.ReplaceWeddingRing(rented.UniqueID);
            Check.That(groom.Info.Inventory[10] == rented && rented.WeddingRing == -1 && groom.Account.Gold == gold, "换上了");
            groom.Info.Inventory[10] = null;
        });
        Run("换婚戒后属性跟着变", () =>
        {
            Visit();
            int before = groom.Stats[Stat.MaxDC];
            var better = groom.Info.Inventory[10] = Ring(strong: 9);
            groom.ReplaceWeddingRing(better.UniqueID);
            Check.That(groom.Info.Equipment[left] == better && better.WeddingRing == bride.Info.Index && groom.Info.Inventory[10].WeddingRing == -1, "没换成");
            Check.That(groom.Stats[Stat.MaxDC] == before + 9, $"属性 {before} 变 {groom.Stats[Stat.MaxDC]}");
        });
        Run("归还时没有婚戒记号", () =>
        {
            var rented = Ring("验收物主");
            rented.WeddingRing = groom.Info.Married;
            owner.Info.RentedItems.Add(new ItemRentalInformation { ItemId = rented.UniqueID, ItemName = "QaRing", RentingPlayerName = groom.Info.Name, ItemReturnDate = world.Now });
            Check.That(world.ReturnRentalItem(rented, "验收物主", groom.Info) && rented.WeddingRing == -1, "记号还在");
        });
        Run("不是现在的配偶不能离", () =>
        {
            Marry(groom, bride);
            bride.DivorceProposal = owner;
            bride.DivorceReply(true);
            Check.That(bride.Info.Married == groom.Info.Index && groom.Info.Married == bride.Info.Index && bride.DivorceProposal == null, "离掉了");
            bride.DivorceProposal = groom;
            bride.DivorceReply(true);
            Check.That(bride.Info.Married == 0 && groom.Info.Married == 0, "正常离婚离不掉");
        });
        Run("没结婚不能换婚戒", () =>
        {
            Visit();
            groom.Info.Married = 0;
            groom.Info.Equipment[left] = Ring();
            groom.Info.Equipment[left].WeddingRing = 5;
            var spare = groom.Info.Inventory[10] = Ring();
            groom.ReplaceWeddingRing(spare.UniqueID);
            Check.That(groom.Info.Inventory[10] == spare, "换上了");
        });
        Run("上线清掉多出来的记号", () =>
        {
            groom.Info.Married = 0;
            groom.Info.Equipment[left].WeddingRing = 5;
            typeof(PlayerObject).GetMethod("ClearStrayWeddingMark", inner)!.Invoke(groom, null);
            Check.That(groom.Info.Equipment[left].WeddingRing == -1, "记号还在");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
