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
        int offset = Lab.LoopbackSlot * 2;
        string path = Path.Combine(evidence, "调度检查");
        await using var lab = new Lab(root, path);
        await lab.Start(port, token, "worker-fresh");
        using (var first = await Join(offset + 1, port, true, token))
        using (var second = await Join(offset + 2, port, true, token))
        {
            await first.Ping(token);
            await second.Ping(token);
        }
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "首轮隔离服退出异常");
        // 读取上一轮记录时仍应能重启。新进程必须单独发布完整的就绪凭据。
        using (File.OpenRead(Directory.EnumerateFiles(lab.NodeDirectory(port), "ready*.json").Single()))
            await lab.Start(port, token, "resume-node");
        using (var first = await Join(offset + 1, port, false, token))
        using (var second = await Join(offset + 2, port, false, token))
        {
            await first.Ping(token);
            await second.Ping(token);
            Check.That(first.ObjectId != second.ObjectId && first.MapTitle == Fixture.Title &&
                second.MapTitle == Fixture.Title, "重启后人物进入状态不符");
        }
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "重启后隔离服退出异常");
        string[] lines = File.ReadAllLines(Path.Combine(path, "检查.txt"));
        Check.That(lines.Length == 7 && lines.All(line => line.StartsWith("通过 ")), "未通过调度核对，详见本机检查记录");
        return "新旧配置、读回、连续计数与重试、独立日志、线程退出接管和双角色重登通过";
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
        long begin = DateTime.UtcNow.Ticks;
        RecordContinuity(results, "调度一", () => CheckWorkerRound(world, invoke, false));
        RecordContinuity(results, "调度二", () => CheckWorkerRound(world, invoke, true));
        long end = DateTime.UtcNow.Ticks;
        File.WriteAllText(Path.Combine(report, "调度时段.tsv"),
            $"{Environment.ProcessId}\t{Lab.Address(Lab.FirstPort)}\t{begin}\t{end}{Environment.NewLine}");
        RecordContinuity(results, "重新入场", () => CheckReentry(world));
        File.AppendAllLines(Path.Combine(report, "检查.txt"), results);
    }

    private sealed class WorkerSample(bool fail, bool late) : MonsterObject(
        new MonsterInfo { Name = "QaWorker", Level = 1, AI = 3, Image = Monster.Hen })
    {
        public int Calls;
        public override void Process()
        {
            Calls++;
            if (fail && !late && Calls != 3) throw new InvalidOperationException("QaWorkerProcess");
        }

        public override void SetOperateTime()
        {
            if (fail && late && Calls is not (0 or 3)) throw new InvalidOperationException("QaWorkerFinish");
            OperateTime = fail && Calls == 3 ? Envir.Time + 1000 : long.MaxValue;
        }
    }

    private static void CheckReentry(Envir world)
    {
        int count = world.MonsterCount;
        var saved = world.MobThreads;
        var runner = new MobThread();
        var map = new Map(new MapInfo { Index = 97, FileName = "qa-return" })
        {
            Thread = 0, Width = 5, Height = 5, Cells = new Cell[5, 5], DoorIndex = new Door[5, 5]
        };
        for (int x = 0; x < 5; x++)
        for (int y = 0; y < 5; y++) map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
        var mob = new WorkerSample(true, false);
        world.MobThreads = [runner];
        void Leave()
        {
            if (mob.Node == null) return;
            map.RemoveObject(mob);
            mob.Despawn();
            map.MonsterCount--;
            world.MonsterCount--;
        }
        try
        {
            Check.That(mob.Spawn(map, new Point(2, 2)), "入场失败");
            mob.OperateTime = -1;
            for (int n = 0; n < 6; ++n) runner.ProcessNext(world.Time + 1001 * n);
            Check.That(mob.Calls == 6 && mob.OperateTime == long.MaxValue && mob.Node != null, "未在主线程收集前暂停调度");
            Leave();
            Check.That(mob.Spawn(map, new Point(3, 2)), "重新入场失败");
            var current = mob.NodeThreaded;
            mob.OperateTime = -1;
            runner.ProcessNext(world.Time + 7007);
            typeof(MobThread).GetMethod("Collect", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(runner, [world]);
            Check.That(mob.Node != null && current != null && mob.NodeThreaded == current && mob.Calls == 7 &&
                mob.OperateTime != long.MaxValue && world.MonsterCount == count + 1 && map.MonsterCount == 1 &&
                !MessageQueue.Instance.MessageLog.Any(line => line.Contains("对象撤下｜") && line.Contains("qa-return")),
                "旧记录影响了重新入场的对象");
        }
        finally { Leave(); world.MobThreads = saved; }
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
        long originalTime = world.Time;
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
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var sync = typeof(Envir).GetField("_locker", hidden)!.GetValue(world)!;
            var collect = typeof(Envir).GetMethod("CollectWorkerResults", hidden)!;
            var clock = typeof(Envir).GetProperty(nameof(Envir.Time))!;
            var exited = typeof(MobThread).GetField("Exited", hidden)!;
            // ThreadLoop 每次唤醒至少处理一个节点。用已过期的时间片逐节点交接，
            // 在 Stop 发布后才读游标和计数，避免拿机器速度推断本轮是否完成。
            runner.EndTime = -1;
            void Round(bool first = false)
            {
                long deadline = Environment.TickCount64 + 4000;
                var start = runner._current ?? runner.ObjectsList.First;
                Check.That(start != null && runner.ObjectsList.Count == 2 &&
                    broken.NodeThreaded?.List == runner.ObjectsList && healthy.NodeThreaded?.List == runner.ObjectsList,
                    "调度样本不完整");
                var expected = start!;
                for (int step = 0; step < 2; step++)
                {
                    expected = expected.Next ?? runner.ObjectsList.First!;
                    long remaining = deadline - Environment.TickCount64;
                    if (remaining <= 0 || !Monitor.TryEnter(sync, (int)remaining))
                        throw new TimeoutException("调度交接等待超时");
                    try
                    {
                        if (first && step == 0)
                        {
                            // 有意让首次派发受阻。等待时长不参与成功判断。
                            thread.Start();
                            Thread.Sleep(Lab.LoopbackSlot == 0 ? 80 : 800);
                        }
                        else
                        {
                            runner.Stop = false;
                            Monitor.PulseAll(sync);
                        }
                    }
                    finally { Monitor.Exit(sync); }
                    long left = deadline - Environment.TickCount64;
                    Check.That(left > 0 && SpinWait.SpinUntil(() => runner.Stop || !thread.IsAlive, (int)left),
                        $"第 {step + 1} 个调度节点超时");
                    Check.That(Environment.TickCount64 <= deadline && runner.Stop && thread.IsAlive &&
                        !(bool)exited.GetValue(runner)! &&
                        runner._current == expected, $"第 {step + 1} 个调度节点未完成交接");
                }
                Check.That(runner._current == start && healthy.Calls == 1,
                    $"其他调度受影响，异常样本 {broken.Calls} 次，正常样本 {healthy.Calls} 次");
                collect.Invoke(world, null);
            }
            uint id = broken.ObjectID;
            for (int i = 1; i <= 6; i++)
            {
                if (i > 1) clock.SetValue(world, world.Time + 1001);
                Round(i == 1);
                Check.That(broken.Calls == i && healthy.Node != null, $"调度次数不符 {broken.Calls}/{i}");
                if (i == 6) break;
                Check.That(broken.Node != null && broken.NodeThreaded != null && runner.ObjectsList.Count == 2 &&
                    world.MonsterCount == initial + 2 && map.MonsterCount == 2, $"第 {i} 次后提前撤场");
                if (i == 3) continue;
                Check.That(broken.OperateTime == world.Time + 1000, "未延后重试");
                Round();
                Check.That(broken.Calls == i, "同一时间再次处理了失败对象");
            }
            Check.That(broken.Node == null && broken.NodeThreaded == null && !broken.Dead && healthy.Node != null &&
                runner.ObjectsList.Count == 1 && world.MonsterCount == initial + 1 && map.MonsterCount == 1,
                "从调度表撤下后活动状态不符");
            string cause = late ? "QaWorkerFinish" : "QaWorkerProcess";
            Check.That(MessageQueue.Instance.MessageLog.Count(line => line.Contains("对象撤下｜") &&
                line.Contains($"对象 {id}｜") && line.Contains("QaWorker") && line.Contains("qa-schedule") &&
                line.Contains("坐标 2,2") && line.Contains(cause) && line.Contains("连续三次")) == 1,
                "后台记录缺少出错对象、地点或撤下原因");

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
            typeof(Envir).GetProperty(nameof(Envir.Time))!.SetValue(world, originalTime);
        }
        Check.That(unexpected == null && runner.Stop && world.MonsterCount == initial && map.MonsterCount == 0,
            "退出后未恢复空闲状态或计数不符");
    }
}
