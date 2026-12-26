using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Shared;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    // 服务器启动前构造必现顺序。移除动作发生在两次调度之间，不能依赖线程恰巧撞上。
    internal static void CheckMonsterCursor(Envir world)
    {
        Check.That(Settings.Multithreaded, "需要真实多线程设置");
        var map = new Map(new MapInfo { Index = 99, FileName = "qa-worker" })
        {
            Width = 5, Height = 5, Cells = new Cell[5, 5], DoorIndex = new Door[5, 5], Thread = 0
        };
        for (int x = 0; x < map.Width; x++)
        for (int y = 0; y < map.Height; y++)
            map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
        var actor = new PlayerObject
        {
            Info = new CharacterInfo { Name = "QaCursor", Level = 55 }, Stats = new Stats(),
            CurrentMap = map, CurrentLocation = new Point(1, 1)
        };
        actor.Info.Player = actor;
        int initial = world.MonsterCount;
        var original = world.MobThreads;
        var worker = new MobThread();
        world.MobThreads = [worker];
        actor.Node = world.Objects.AddLast(actor);
        try
        {
            var model = world.GetMonsterInfo("QaWatcher");
            var point = new Point(2, 1);
            var slot = new MapRespawn(new RespawnInfo { MonsterIndex = model.Index, Count = 1, Location = point })
                { Map = map, WalkableCells = [point], Route = [] };
            var pet = MonsterObject.GetMonster(model);
            Check.That(pet.Spawn(slot) && slot.Count == 1, "起始刷新名额不符");
            var skill = new UserMagic(Spell.ElectricShock) { Level = 3 };
            for (int i = 0; i < 256 && pet.Master == null; i++)
                actor.Process(new DelayedAction(DelayedType.Magic, 0, skill, pet));
            Check.That(pet.Master == actor && slot.Count == 0 && map.MonsterCount == 1 &&
                world.MonsterCount == initial + 1, "收服应只释放刷新名额，存活数不能提前扣除");
            worker.ProcessNext(1000);
            var stale = worker._current;
            Check.That(stale != null && stale.Value == pet, "未记录唯一节点");
            var script = new NPCSegment(new NPCPage("[@Recall]"), [], [], [], [], []);
            script.ParseAct(script.ActList, "KILLCALLMOB QaWatcher 1 1");
            script.Check(actor);
            pet.Process();
            Check.That(stale.List == null && pet.Node == null && actor.Pets.Count == 0, "主线程撤回未脱链");
            worker.ProcessNext(11000);
            Check.That(worker._current == null && worker.ObjectsList.Count == 0, "空队列仍持有旧游标");

            var next = MonsterObject.GetMonster(model);
            Check.That(next.Spawn(slot) && slot.Count == 1, "原刷新点无法重新生成");
            worker._current = stale;
            next.Die();
            next.OperateTime = -1;
            next.DeadTime = 0;
            worker.ProcessNext(12000);
            Check.That(next.Node == null && worker._current == null && worker.ObjectsList.Count == 0 &&
                map.MonsterCount == 0 && slot.Count == 0 && world.MonsterCount == initial,
                "失效游标后未处理新节点，或末节点删除后继续调度自身");
            Console.WriteLine("QA-CURSOR 撤回、刷怪位复用、空队列恢复、单节点自移除通过");
        }
        finally
        {
            world.MobThreads = original;
            world.Objects.Remove(actor.Node);
        }
    }

    [Scenario(206, "怪物队列空转、清图及静默撤回存活计数")]
    public static async Task<string> MonsterWorker(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "怪物队列"));
        await lab.Start(Lab.FirstPort, token, "monster-worker");
        using var master = await Join(1, Lab.FirstPort, true, token);
        using var witness = await Join(2, Lab.FirstPort, true, token);
        await Place(master, 20, 18, token);
        await Place(witness, 23, 18, token);
        var clients = new[] { master, witness };
        var all = new HashSet<uint>();
        await Page("@One", "ONE");
        var first = await Seen(true);
        await Page("@Bad", "KEPT:1");
        await Page("@Check", "PRESENT");
        foreach (var client in clients) Check.That(client.Monsters.ContainsKey(first), "无效参数撤走了对象");
        await Page("@Clear", "CLEAR:0");
        await Removed(first);
        await Empty();
        await Page("@Check", "ABSENT");

        await Page("@Many", "MANY");
        uint[] batch = [await Seen(true), await Seen(true), await Seen(true)];
        await Page("@Remove", "LEFT:2");
        await Removed(batch[0]);
        await Page("@Clear", "CLEAR:0");
        await Removed(batch[1]);
        await Removed(batch[2]);
        await Empty();

        for (int n = 0; n < 2; n++)
        {
            await Page("@Wild", "WILD");
            var wild = await Seen(false);
            await Page("@Withdraw", "WITHDRAW");
            await Removed(wild);
            await Empty();
        }
        await Page("@One", "ONE");
        var last = await Seen(true);
        await Page("@Kill", "DIED");
        foreach (var client in clients)
        {
            await client.Expect<S.ObjectDied>(token, m => m.ObjectID == last);
            await client.Ping(token);
        }
        return "旧游标回收和原刷新点复用通过。双端 7 个对象编号一致，错误参数不撤回，按数和全部静默撤回不重复，清图后可再刷，普通死亡和心跳正常";

        async Task Page(string page, string expected)
        {
            await Task.Delay(420, token);
            await master.Select(await OpenGuide(master, token), page, token);
            var result = await master.Expect<S.Chat>(token, m => m.Message.StartsWith("QA-QUEUE-", StringComparison.Ordinal));
            Check.That(result.Message == "QA-QUEUE-" + expected, $"{page} 实际 {result.Message}，预期 {expected}");
        }

        async Task<uint> Seen(bool owned)
        {
            string name = owned ? $"QaWatcher({master.Name})" : "QaWatcher";
            var pair = await Task.WhenAll(clients.Select(c => c.Expect<S.ObjectMonster>(token, m =>
                m.Name == name && m.MasterObjectId == (owned ? master.ObjectId : 0) && !m.Dead)));
            Check.That(pair[0].ObjectID == pair[1].ObjectID && all.Add(pair[0].ObjectID), "两端对象编号不一致或复用");
            return pair[0].ObjectID;
        }

        async Task Removed(uint id)
        {
            foreach (var client in clients)
            {
                await client.Expect<S.ObjectRemove>(token, m => m.ObjectID == id);
                await client.Ping(token);
                Check.That(!client.HasBuffered<S.ObjectRemove>(m => m.ObjectID == id) &&
                    !client.HasBuffered<S.ObjectDied>(m => m.ObjectID == id) && !client.Monsters.ContainsKey(id),
                    $"对象 {id} 仍占用、重复移除或错误死亡");
            }
        }

        async Task Empty() => await lab.RequestConfiguration(Lab.FirstPort, "qa-worker-empty", "QA-WORKER-EMPTY", token);
    }
}
