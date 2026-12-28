using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1407, "绑定装备和附加属性重置")]
    public static async Task<string> BoundGear(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string path = Path.Combine(evidence, "绑定装备");
        await using (var sample = new Lab(root, path))
            await sample.Start(port, token, "storage-BoundGear");
        var rows = File.ReadAllLines(Path.Combine(path, "绑定.txt"));
        var failed = rows.Where(row => row.StartsWith("失败 ")).ToArray();
        Check.That(rows.Length > 0 && failed.Length == 0, string.Join("；", failed));
        return "白名死亡时绑定的装备和背包物品都留着，没绑定的照常掉；待试炼的武器不扣钱也不换物，正常重置后强化等级和来历不变";
    }

    internal static void RulesBoundGear(Envir world, string report)
    {
        const int size = 40;
        var rows = new List<string>();
        void Run(string label, Action run) => RecordContinuity(rows, label, () => WithRuntimeConnection(connection => { Actor(connection); run(); }));
        PlayerObject actor = null!;
        Map map = null!;
        ulong number = 0;
        var info = new ItemInfo { Index = 972, Name = "QaBound", Type = ItemType.Necklace, StackSize = 1, Durability = 5000, Grade = ItemGrade.Common };

        Run("绑定的留着", () =>
        {
            Fill(true);
            Die(80);
            Check.That(Held() == 20, $"绑定物品少了 {20 - Held()} 件");
        });
        Run("没绑定的照常掉", () =>
        {
            Fill(false);
            Die(80);
            Check.That(Held() < 20, "没绑定的一件也没掉");
        });
        void OpenReset()
        {
            actor.Account.Gold = 1_000_000;
            var npc = (NPCObject)RuntimeHelpers.GetUninitializedObject(typeof(NPCObject));
            typeof(MapObject).GetField(nameof(MapObject.ObjectID))!.SetValue(npc, 77u);
            npc.Info = new NPCInfo { Location = actor.CurrentLocation };
            map.NPCs.Add(npc);
            actor.NPCObjectID = 77;
            actor.NPCPage = new NPCPage(NPCScript.ResetKey);
        }
        void AwaitingTrial(RefinedValue kind, int chance)
        {
            OpenReset();
            var item = new UserItem(new ItemInfo { Index = 973, Name = "QaBlade", Type = ItemType.Weapon, StackSize = 1, Durability = 5000, Grade = ItemGrade.Common })
                { UniqueID = ++number, Count = 1, CurrentDura = 5000, MaxDura = 5000, RefineAdded = 1, RefinedValue = kind, RefineSuccessChance = chance };
            item.AddedStats[Stat.MaxDC] = 4;
            actor.Info.Inventory[0] = item;
            actor.ResetAddedItem(item.UniqueID);
            var sent = (IEnumerable<Packet>)typeof(Server.MirNetwork.MirConnection).GetField("_sendList", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(actor.Connection)!;
            Check.That(ReferenceEquals(actor.Info.Inventory[0], item) && item.RefineAdded == 1 && item.RefinedValue == kind &&
                item.RefineSuccessChance == chance && item.AddedStats[Stat.MaxDC] == 4, "原武器或精炼记录改变");
            Check.That(actor.Account.Gold == 1_000_000 && !sent.OfType<ServerPackets.LoseGold>().Any(), "扣了金币");
            Check.That(sent.OfType<ServerPackets.Chat>().Any(x => x.Message.Contains("试炼")), "没有提示先试炼");
        }
        Run("待试炼的武器保留原物和金币", () => AwaitingTrial(RefinedValue.DC, 85));
        Run("没有属性加成也要保留试炼", () => AwaitingTrial(RefinedValue.None, 0));
        Run("重置附加属性", () =>
        {
            var item = Item();
            item.StrengthenLevel = 10;
            item.GMMade = item.IsShopItem = true;
            item.AddedStats[Stat.MaxDC] = 4;
            actor.Info.Inventory[0] = item;
            OpenReset();
            actor.ResetAddedItem(item.UniqueID);
            var after = actor.Info.Inventory[0];
            Check.That(after != item && after.AddedStats[Stat.MaxDC] == 0 && actor.Account.Gold < 1_000_000, "附加属性没有重置");
            Check.That(after.StrengthenLevel == 10 && after.GMMade && after.IsShopItem, "强化等级或来历没有留下");
        });
        File.WriteAllLines(Path.Combine(report, "绑定.txt"), rows);

        UserItem Item() => new(info) { UniqueID = ++number, Count = 1, CurrentDura = 5000, MaxDura = 5000 };
        void Fill(bool bound)
        {
            for (int i = 0; i < 20; i++)
            {
                var item = Item();
                if (bound) Bind(item);
                if (i < 10) actor.Info.Equipment[i] = item;
                else actor.Info.Inventory[i] = item;
            }
        }
        void Bind(UserItem item)
        {
            const BindingFlags inside = BindingFlags.NonPublic | BindingFlags.Static;
            var store = typeof(Envir).Assembly.GetType("Server.MirEnvir.ItemInstanceStore")!;
            object details = store.GetMethod("Read", inside)!.Invoke(null, [item])!;
            details = details.GetType().GetMethod("<Clone>$")!.Invoke(details, null)!;
            details.GetType().GetProperty("BoundCharacter")!.SetValue(details, actor.Info.Index);
            store.GetMethod("Set", inside)!.Invoke(null, [item, details]);
        }
        void Die(int times)
        {
            var drop = typeof(HumanObject).GetMethod("DeathDrop", BindingFlags.NonPublic | BindingFlags.Instance, [typeof(MapObject)])!;
            for (int i = 0; i < times; i++) drop.Invoke(actor, [null]);
        }
        int Held() => actor.Info.Equipment.Concat(actor.Info.Inventory).Count(item => item != null);
        void Actor(Server.MirNetwork.MirConnection connection)
        {
            map = new Map(new MapInfo { Index = 97, FileName = "qa-bound" })
                { Width = size, Height = size, Cells = new Cell[size, size], DoorIndex = new Door[size, size] };
            for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
                map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
            actor = new PlayerObject
            {
                Info = new CharacterInfo { Index = 41, Name = "QaBound", Level = 20, Heroes = [], AccountInfo = new AccountInfo() },
                Stats = new Stats(), CurrentMap = map, CurrentLocation = new Point(20, 20), Connection = connection
            };
            actor.Info.Player = actor;
            actor.Info.Mount = new MountInfo(actor);
            actor.Account = actor.Info.AccountInfo;
            actor.Report = new Reporting(actor);
        }
    }
}
