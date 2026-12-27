using System.Collections.Concurrent;
using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1408, "物品操作回话、地图搜索和在线人数")]
    public static async Task<string> SmallReplies(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string path = Path.Combine(evidence, "操作回话");
        await using (var sample = new Lab(root, path))
            await sample.Start(port, token, "storage-SmallReplies");
        var rows = File.ReadAllLines(Path.Combine(path, "回话.txt"));
        var failed = rows.Where(row => row.StartsWith("失败 ")).ToArray();
        Check.That(rows.Length > 0 && failed.Length == 0, string.Join("；", failed));
        return "脱装备和取下配件不成时都有回话，两个字能搜地图，成为管理员后在线人数跟着减，没有数值的状态不发给客户端";
    }

    internal static void RulesSmallReplies(Envir world, string report)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var rows = new List<string>();
        if (world.BuffInfoList.Count == 0) world.BuffInfoList.AddRange(BuffInfo.Load().Append(new BuffInfo { Type = BuffType.CustomBuff }));
        void Run(string label, Action<PlayerObject, Func<Packet[]>> run) => RecordContinuity(rows, label, () => WithRuntimeConnection(connection =>
        {
            var map = new Map(new MapInfo { Index = 98, FileName = "qa-reply", Title = "盟重土城", BigMap = 1 })
                { Width = 9, Height = 9, Cells = new Cell[9, 9], DoorIndex = new Door[9, 9] };
            for (int x = 0; x < 9; x++)
            for (int y = 0; y < 9; y++)
                map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
            var actor = new PlayerObject
            {
                Info = new CharacterInfo { Index = 43, Name = "QaReply", Level = 20, Heroes = [], AccountInfo = new AccountInfo() },
                Stats = new Stats(), CurrentMap = map, CurrentLocation = new Point(4, 4), Connection = connection
            };
            actor.Info.Player = actor;
            actor.Info.Mount = new MountInfo(actor);
            actor.Account = actor.Info.AccountInfo;
            actor.Report = new Reporting(actor);
            world.MapList.Add(map);
            var queue = (ConcurrentQueue<Packet>)typeof(MirConnection).GetField("_sendList", hidden)!.GetValue(connection)!;
            queue.Clear();
            try { run(actor, () => queue.ToArray()); }
            finally { world.MapList.Remove(map); }
        }));

        Run("脱装备", (actor, sent) =>
        {
            var item = new UserItem(new ItemInfo { Index = 973, Name = "QaRing", Type = ItemType.Ring, StackSize = 1 }) { UniqueID = 5, Count = 1 };
            actor.Info.Equipment[(int)EquipmentSlot.RingL] = item;
            actor.RemoveItem(MirGridType.Inventory, 5, -1);
            actor.RemoveItem(MirGridType.Inventory, 5, actor.Info.Inventory.Length);
            var replies = sent().OfType<S.RemoveItem>().ToArray();
            Check.That(replies.Length == 2 && replies.All(reply => !reply.Success && reply.UniqueID == 5), $"回话 {replies.Length} 条");
            Check.That(actor.Info.Equipment[(int)EquipmentSlot.RingL] == item, "装备被动过");
        });
        Run("取下配件", (actor, sent) =>
        {
            actor.RemoveSlotItem(MirGridType.Mount, 6, -1, MirGridType.Inventory, 0);
            Check.That(sent().OfType<S.RemoveSlotItem>().Count(reply => !reply.Success) == 1, "没有回话");
        });
        Run("搜地图", (actor, sent) =>
        {
            actor.SearchMap("盟重");
            Check.That(sent().OfType<S.SearchMapResult>().Any(result => result.MapIndex == 98), "两个字搜不到");
            int before = sent().Length;
            actor.SearchMap("盟");
            Check.That(sent().Length == before, "一个字也去搜了");
        });
        Run("在线人数", (actor, _) =>
        {
            Settings.GMPassword = Guid.NewGuid().ToString("N");
            int slot = (int)actor.Class + 1, all = world.OnlineRankingCount[0], own = world.OnlineRankingCount[slot];
            typeof(PlayerObject).GetField("registeredRankSlot", hidden)!.SetValue(actor, slot);
            world.OnlineRankingCount[0]++;
            world.OnlineRankingCount[slot]++;
            actor.GMLogin = true;
            actor.Chat(Settings.GMPassword);
            Check.That(actor.IsGM && world.OnlineRankingCount[0] == all && world.OnlineRankingCount[slot] == own, "在线人数没有减");
            actor.UnregisterOnlineRankForTest();
            Check.That(world.OnlineRankingCount[0] == all, "下线时又减了一次");
        });
        Run("状态数值", (actor, sent) =>
        {
            foreach (var type in new[] { BuffType.Transform, BuffType.MentalState, BuffType.CustomBuff, BuffType.GameMaster })
                actor.AddBuff(type, actor, 5000, new Stats(), false);
            Check.That(actor.Buffs.Count == 0 && !sent().OfType<S.AddBuff>().Any(), "没有数值的状态加上了");
            actor.AddBuff(BuffType.Transform, actor, 5000, new Stats(), false, values: 3);
            Check.That(actor.Buffs.Count == 1 && sent().OfType<S.AddBuff>().Count() == 1, "带数值的状态没有加上");
        });
        File.WriteAllLines(Path.Combine(report, "回话.txt"), rows);
    }

    private static void UnregisterOnlineRankForTest(this PlayerObject actor) =>
        typeof(PlayerObject).GetMethod("UnregisterOnlineRank", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(actor, null);
}
