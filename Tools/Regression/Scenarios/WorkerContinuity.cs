using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Shared;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(259, "加强调度异常处理")]
    public static async Task<string> WorkerContinuity(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string path = Path.Combine(evidence, "调度检查");
        await using var lab = new Lab(root, path);
        await lab.Start(port, token, "worker-fresh");
        using (var first = await Join(1, port, true, token))
        using (var second = await Join(2, port, true, token))
        {
            await first.Ping(token);
            await second.Ping(token);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var first = await Join(1, port, false, token))
        using (var second = await Join(2, port, false, token))
        {
            await first.Ping(token);
            await second.Ping(token);
            Check.That(first.ObjectId != second.ObjectId && first.MapTitle == Fixture.Title &&
                second.MapTitle == Fixture.Title, "重启后人物进入状态不符");
        }
        await lab.Stop();
        string[] lines = File.ReadAllLines(Path.Combine(path, "检查.txt"));
        Check.That(lines.Length == 6 && lines.All(line => line.StartsWith("通过 ")), "未通过调度核对，详见本机检查记录");
        return "新旧配置、保存重启、线程退出、单对象隔离与双角色再次进图均通过";
    }

    internal static void CheckWorkerStart(Envir world, string report, bool first)
    {
        var results = new List<string>();
        if (first)
        {
            RecordContinuity(results, "新配置", () => Check.That(!Settings.Multithreaded, "缺省状态不符"));
            File.WriteAllLines(Path.Combine(report, "检查.txt"), results);
            return;
        }

        RecordContinuity(results, "原配置", () =>
            Check.That(Settings.Multithreaded && Settings.ThreadLimit == 2, "原配置未正确恢复"));
        const BindingFlags local = BindingFlags.Instance | BindingFlags.NonPublic;
        var invoke = typeof(Envir).GetMethod("ThreadLoop", local)!;
        RecordContinuity(results, "退出", () =>
        {
            var idle = new MobThread { Id = 1, Stop = false };
            invoke.Invoke(world, [idle]);
            Check.That(idle.Stop, "线程结束未复位");
        });
        RecordContinuity(results, "调度一", () => CheckWorkerRound(world, invoke, false));
        RecordContinuity(results, "调度二", () => CheckWorkerRound(world, invoke, true));
        File.AppendAllLines(Path.Combine(report, "检查.txt"), results);
    }

    private sealed class WorkerSample(bool fail, bool late) : MonsterObject(
        new MonsterInfo { Name = "QaWorker", Level = 1, AI = 3, Image = Monster.Hen })
    {
        public int Calls;
        public override void Process()
        {
            Calls++;
            if (fail && !late) throw new InvalidOperationException("QaWorkerProcess");
        }

        public override void SetOperateTime()
        {
            if (fail && late && Calls != 0) throw new InvalidOperationException("QaWorkerFinish");
            OperateTime = long.MaxValue;
        }
    }

    // 在未监听的隔离服中用真实调度线程检查交接。退出后恢复现场，再走正常开服和双端登录。
    private static void CheckWorkerRound(Envir world, MethodInfo invoke, bool late)
    {
        var map = new Map(new MapInfo { Index = 93, FileName = "qa-schedule" })
        {
            Thread = 1, Width = 6, Height = 6, Cells = new Cell[6, 6], DoorIndex = new Door[6, 6]
        };
        for (int x = 0; x < 6; x++)
        for (int y = 0; y < 6; y++) map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
        int initial = world.MonsterCount;
        var broken = new WorkerSample(true, late);
        var healthy = new WorkerSample(false, late);
        var original = world.MobThreads;
        var runner = new MobThread { Id = 1, Stop = false };
        world.MobThreads = [new MobThread { Id = 0 }, runner];
        var running = typeof(Envir).GetProperty(nameof(Envir.Running))!;
        Exception? unexpected = null;
        var thread = new Thread(() =>
        {
            try { invoke.Invoke(world, [runner]); }
            catch (Exception error) { unexpected = error.GetBaseException(); }
        }) { IsBackground = true };
        try
        {
            Check.That(!world.Running && broken.Spawn(map, new Point(2, 2)) && healthy.Spawn(map, new Point(3, 2)),
                "调度样本未就绪");
            broken.OperateTime = healthy.OperateTime = -1;
            running.SetValue(world, true);
            runner.EndTime = world.Stopwatch.ElapsedMilliseconds + 100;
            thread.Start();
            Check.That(SpinWait.SpinUntil(() => runner.Stop || !thread.IsAlive, TimeSpan.FromSeconds(4)),
                "工作阶段未结束");
            Check.That(runner.Stop && thread.IsAlive && broken.Calls == 1 && healthy.Calls == 1,
                $"正常任务未完成，已处理 {broken.Calls}/{healthy.Calls}，空闲 {runner.Stop}");
            typeof(Envir).GetMethod("CollectWorkerResults", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.Invoke(world, null);
            Check.That(broken.Node == null && broken.NodeThreaded == null && !broken.Dead && healthy.Node != null &&
                runner.ObjectsList.Count == 1 && world.MonsterCount == initial + 1 && map.MonsterCount == 1,
                "从调度表撤下后活动状态不符");

            // 停止后台线程，再按主循环流程派发一次，剩余对象必须由主线程接手。
            running.SetValue(world, false);
            thread.Interrupt();
            Check.That(thread.Join(4000) && runner.Stop, "后台退出未复位");
            healthy.OperateTime = -1;
            running.SetValue(world, true);
            typeof(Envir).GetMethod("RunMonsterRound", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(world, null);
            Check.That(healthy.Calls == 2 && runner.Stop, "已退出线程的后续调度未接管");
        }
        finally
        {
            running.SetValue(world, false);
            if (thread.IsAlive) thread.Interrupt();
            if ((thread.ThreadState & ThreadState.Unstarted) == 0)
                Check.That(thread.Join(4000), "检查线程未退出");
            foreach (var sample in new[] { broken, healthy })
            {
                if (sample.Node == null) continue;
                map.RemoveObject(sample);
                sample.Despawn();
                map.MonsterCount--; world.MonsterCount--;
            }
            world.MobThreads = original;
        }
        Check.That(unexpected == null && runner.Stop && world.MonsterCount == initial && map.MonsterCount == 0,
            "退出后未恢复空闲状态或计数不符");
    }
}
