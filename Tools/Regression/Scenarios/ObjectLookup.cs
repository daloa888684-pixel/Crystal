using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1416, "按编号找对象不翻全服")]
    public static async Task<string> ObjectLookup(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "找对象");
        await using (var sample = new Lab(root, report))
            await sample.Start(Lab.FirstPort, token, "storage-ObjectLookup");
        string[] rows = await File.ReadAllLinesAsync(Path.Combine(report, "找对象.txt"), token);
        Check.That(rows.Length == 3 && rows.All(row => row.StartsWith("通过 ", StringComparison.Ordinal)), string.Join("；", rows));
        return "出现就找得到，消失、出错撤下以后找不到；全服六万个对象时，按编号找不用从头翻";
    }

    internal static void RulesObjectLookup(Envir world, string report)
    {
        var rows = new List<string>();
        Settings.Multithreaded = false; // 没有开主循环，也就没有怪物线程
        var map = new Map(world.MapInfoList[0]);
        Check.That(map.Load(), "测试地图没读进来");
        MonsterObject Place()
        {
            var monster = MonsterObject.GetMonster(new MonsterInfo { Index = 990, Name = "QaLookup", AI = 0, Stats = new Stats { [Stat.HP] = 10 } });
            Check.That(monster.Spawn(map, new Point(map.Width / 2, map.Height / 2)), "测试怪没放上去");
            return monster;
        }
        RecordContinuity(rows, "出现和消失", () =>
        {
            MonsterObject first = Place(), second = Place();
            Check.That(world.GetObject(first.ObjectID) == first && world.GetObject(second.ObjectID) == second && world.GetObject(uint.MaxValue) == null, "在场的找不到");
            first.Despawn();
            Check.That(world.GetObject(first.ObjectID) == null && world.GetObject(second.ObjectID) == second, "走了的还找得到");
            second.Despawn();
        });
        RecordContinuity(rows, "出错撤下", () =>
        {
            var broken = Place();
            typeof(Envir).GetMethod("Unlink", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(world, [broken]);
            Check.That(broken.Node == null && !world.Objects.Contains(broken) && world.GetObject(broken.ObjectID) == null, "撤下的还找得到");
        });
        RecordContinuity(rows, "人多怪多也不慢", () =>
        {
            var crowd = MonsterObject.GetMonster(new MonsterInfo { Index = 991, Name = "QaCrowd", AI = 0 });
            var padding = Enumerable.Range(0, 60_000).Select(_ => world.Objects.AddLast(crowd)).ToList();
            var clock = Stopwatch.StartNew();
            int seen = 0;
            for (int i = 0; i < 5; i++) seen += world.Objects.Count(actor => actor.ObjectID == uint.MaxValue);
            long fiveWalks = clock.ElapsedTicks;
            clock.Restart();
            for (int i = 0; i < 200; i++) if (world.GetObject(uint.MaxValue) != null) seen++;
            long lookups = clock.ElapsedTicks;
            padding.ForEach(world.Objects.Remove);
            Check.That(seen == 0 && lookups < fiveWalks, $"找 200 次用了 {lookups}，从头翻 5 遍用 {fiveWalks}");
        });
        File.WriteAllLines(Path.Combine(report, "找对象.txt"), rows);
    }
}
