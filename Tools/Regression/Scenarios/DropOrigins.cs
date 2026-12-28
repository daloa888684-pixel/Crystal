using System.Reflection;
using System.Text.Json;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1414, "怪掉的药能叠放，物品记录只统计")]
    public static async Task<string> DropOrigins(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "掉落来源");
        await using (var sample = new Lab(root, report))
            await sample.Start(Lab.FirstPort, token, "storage-DropOrigins");
        string[] rows = await File.ReadAllLinesAsync(Path.Combine(report, "来源.txt"), token);
        Check.That(rows.Length == 5 && rows.All(row => row.StartsWith("通过 ", StringComparison.Ordinal)), string.Join("；", rows));
        await using (var boot = new Lab(root, Path.Combine(report, "开服")))
            await boot.Start(Lab.FirstPort, token, "storage-ItemRecordCounts");
        return "怪掉的药不记来源，旧存档里带来源的也能叠，客户端也不再收到这种来源；装备照常记来源，自定义来源分开放；开服后没主的记录只数不删";
    }

    internal static void RulesItemRecordCounts(Envir world, string report)
    {
        Server.Settings.Multithreaded = false;
        world.SaveAccounts();
        world.LoadAccounts();
        world.LoadGuilds();
        var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = "QaRecords" };
        world.AccountList.Add(account);
        var kept = new UserItem(world.ItemInfoList.First(info => info.Index == Fixture.Sword))
            { UniqueID = ++world.NextUserItemID, CurrentDura = 1000, MaxDura = 1000 };
        account.Storage[0] = kept;
        ulong unused = ++world.NextUserItemID;
        world.SaveAccounts();
        const string file = "Server.MirItemDetails.json";
        var original = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<ulong, object>
        {
            [kept.UniqueID] = new { Name = "留在仓库" }, [unused] = new { Name = "已用掉" }
        });
        File.WriteAllBytes(file, original);
        var messages = Server.MessageQueue.Instance.MessageLog;
        messages.Clear();
        world.Start();
        try
        {
            Check.That(SpinWait.SpinUntil(() => world.NetworkListening, TimeSpan.FromSeconds(25)), "开服超时");
            var lines = messages.Where(line => line.Contains("【物品记录】")).ToArray();
            Check.That(lines.Length == 1 && lines[0].Contains("共 2 条，其中 1 条") && lines[0].Contains("没有清理"),
                "开服应只报一次，共 2 条，其中 1 条没主。实际 " + string.Join("，", lines));
            Check.That(world.AccountList.Single().Storage[0].UniqueID == kept.UniqueID, "仓库物品有变化");
        }
        finally { world.Stop(); }
        Check.That(File.ReadAllBytes(file).SequenceEqual(original), "开服统计改动了物品记录");
    }

    internal static void RulesDropOrigins(Envir world, string report)
    {
        var rows = new List<string>();
        var potion = new ItemInfo { Index = 991, Name = "QaStack", Type = ItemType.Potion, StackSize = 20, Durability = 1 };
        var blade = new ItemInfo { Index = 992, Name = "QaOrigin", Type = ItemType.Weapon, StackSize = 1, Durability = 1000 };
        world.ItemInfoList.AddRange([potion, blade]);
        var map = new Map(world.MapInfoList[0]);
        var info = new MonsterInfo { Index = 990, Name = "QaDropper", AI = 0 };
        var monster = MonsterObject.GetMonster(info);
        monster.CurrentMap = map;
        var killer = MonsterObject.GetMonster(info);
        const BindingFlags any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var store = typeof(Envir).Assembly.GetType("Server.MirEnvir.ItemInstanceStore")!;
        object? Call(string method, params object?[] values) => store.GetMethod(method, any)!.Invoke(null, values);
        object? Source(UserItem item) => Call("Read", item) is { } details ? details.GetType().GetProperty("DropOrigin")!.GetValue(details) : null;
        string? Monster(UserItem item) => Source(item) is { } source ? (string?)source.GetType().GetProperty("Monster")!.GetValue(source) : null;
        bool Stack(UserItem first, UserItem second) => (bool)Call("CanStack", first, second)!;
        bool Shown(UserItem item) => (bool)Call("HasPresentation", item)!;
        string Sent(UserItem item) => ((ServerPackets.ItemInstanceDetails)Call("Packet", item, world, true)!).DropSource;
        (int Total, int Unused) Count(HashSet<ulong> ids) => ((int, int))Call("CountUnused", ids)!;
        UserItem Drop(ItemInfo kind)
        {
            var item = world.CreateFreshItem(kind);
            Call("RecordDrop", item, monster, killer);
            return item;
        }
        UserItem Marked(string label)
        {
            // 借一把装备的来源，放到药上，等于旧存档里带来源的药。
            object details = Call("Read", Drop(blade))!;
            object source = Source(Drop(blade))!;
            source.GetType().GetProperty("SourceLabel")!.SetValue(source, label);
            details.GetType().GetProperty("DropOrigin")!.SetValue(details, source);
            var item = world.CreateFreshItem(potion);
            Call("Set", item, details);
            return item;
        }

        RecordContinuity(rows, "新掉的药", () =>
        {
            var first = Drop(potion);
            Thread.Sleep(5);
            var second = Drop(potion);
            Check.That(Stack(first, second), "两瓶同样的药叠不起来");
            Check.That(Source(first) == null, "药还在逐件记来源");
        });
        RecordContinuity(rows, "旧存档的药", () =>
        {
            var old = Marked("");
            Check.That(Stack(old, Drop(potion)), "旧药和新药叠不起来");
            Check.That(Source(old) != null, "旧药的来源被清掉了");
            var gift = Marked("活动");
            Check.That(!Stack(gift, Drop(potion)), "自定义来源的药混在一起了");
        });
        RecordContinuity(rows, "客户端看到的", () =>
        {
            // 客户端按收到的来源决定叠不叠，要和服务端说法一致。
            var old = Marked("");
            Check.That(!Shown(old) && Sent(old) == "", "旧药的来源还发给客户端，客户端会另占一格");
            var gift = Marked("活动");
            Check.That(Shown(gift) && Sent(gift) == "活动", "自定义来源没发给客户端");
            var sword = Drop(blade);
            Check.That(Shown(sword) && Sent(sword).Contains(monster.Name), "装备的来源没发给客户端");
        });
        RecordContinuity(rows, "装备照常记", () => Check.That(Monster(Drop(blade)) == monster.Name, "装备没有来源"));
        RecordContinuity(rows, "只统计", () =>
        {
            var kept = Drop(blade);
            var (total, unused) = Count([kept.UniqueID]);
            Check.That(total >= 5 && unused == total - 1 && Count([]).Total == total, $"共 {total} 条，没主 {unused} 条");
            typeof(Envir).GetMethod("ReportItemRecords", any)!.Invoke(world, null);
            Check.That(Server.MessageQueue.Instance.MessageLog.Any(line => line.Contains("【物品记录】") && line.Contains("没有清理")) &&
                Count([]).Total == total, "开服日志没有报数，或者动了记录");
        });
        File.WriteAllLines(Path.Combine(report, "来源.txt"), rows);
    }
}
