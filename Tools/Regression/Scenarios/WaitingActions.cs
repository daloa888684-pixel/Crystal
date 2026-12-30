using System.Reflection;
using Server.MirNetwork;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    private static void CheckWaitingSkills(MirConnection connection)
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var retry = typeof(MirConnection).GetMethod("RetryLater", hidden)!.CreateDelegate<Action<Packet>>(connection);
        var pending = (Queue<Packet>)typeof(MirConnection).GetField("_retryList", hidden)!.GetValue(connection)!;
        var sent = (IEnumerable<Packet>)typeof(MirConnection).GetField("_sendList", hidden)!.GetValue(connection)!;
        connection.Player = new() { Info = new() { CurrentLocation = new(17, 23) } };
        try
        {
            const int limit = 20;
            for (int round = 0; round < 75; round++)
            {
                pending.Clear();
                Packet[] held = Enumerable.Range(0, limit).Select(i => (Packet)((i % 4) switch
                {
                    0 => new C.Turn(),
                    1 => new C.Harvest(),
                    2 => new C.Attack { Spell = Spell.HalfMoon },
                    _ => new C.Magic { Spell = Spell.FireBall }
                })).ToArray();
                int oldest = round % limit;
                held[oldest] = (round / limit) switch
                {
                    0 => new C.Walk(),
                    1 => new C.Run(),
                    2 => new C.Attack(),
                    _ => new C.RangeAttack()
                };
                if (oldest + 1 < limit) held[oldest + 1] = new C.Walk();
                foreach (var action in held) retry(action);
                Check.That(pending.SequenceEqual(held), "空位够时，原动作没按顺序排好");
                if (round > 0)
                {
                    retry(new C.Attack());
                    Check.That(pending.SequenceEqual(held), "普通攻击挤走了原动作");
                }
                Packet skill = round % 2 == 0 ? new C.Magic { Spell = Spell.FireBall } : new C.Attack { Spell = Spell.Thrusting };
                retry(skill);
                if (round == 0)
                    Check.That(sent.OfType<S.UserLocation>().Any(p => p.Location == connection.Player.CurrentLocation),
                        "让出走动位置时没发回实际坐标");
                Check.That(pending.SequenceEqual(held.Where((_, i) => i != oldest).Append(skill)),
                    $"第 {round + 1} 轮，技能和原动作的先后顺序不对");
            }

            pending.Clear();
            for (int i = 0; i < limit; i++) retry(new C.Magic { Spell = Spell.FireBall });
            var skills = pending.ToArray();
            retry(new C.Attack { Spell = Spell.HalfMoon });
            Check.That(skills.Length == limit && pending.SequenceEqual(skills), "已排好的技能或等待上限有变");

        }
        finally { connection.Player = null; }
    }

    [Scenario(333, "提前发来的动作照样做完，等着的有上限")]
    public static async Task<string> WaitingActions(string root, string evidence, CancellationToken token)
    {
        WithRuntimeConnection(CheckWaitingSkills);
        await using var lab = new Lab(root, Path.Combine(evidence, "等着的动作"));
        await lab.Start(Lab.FirstPort, token);
        using var actor = await Join(1, Lab.FirstPort, true, token);
        using var watcher = await Join(2, Lab.FirstPort, true, token);
        await Place(actor, 20, 18, token);
        await Place(watcher, 23, 18, token);
        await watcher.Ping(token);

        // 网络抖一下，几个动作挤在一起到：一个都不能少
        const int few = 15;
        await Turns(few);
        int done = await Seen(8);
        Check.That(done == few, $"挤在一起的 {few} 个动作只做了 {done} 个");

        // 多得做不完：停手以后很快就停，不会一直补做；停下以后还能正常走
        await Rest(3);
        await Turns(40);
        await Rest(3);
        await Turns(40);
        await Rest(6);
        await Seen(0);
        int late = await Seen(3);
        Check.That(late == 0, $"停手 12 秒以后还在补做动作，又做了 {late} 个");
        await actor.Ping(token);
        await Place(actor, 21, 18, token);
        await watcher.Ping(token);
        return $"挤在一起的 {few} 个全部做完，发来 80 个时停手 12 秒内停下，之后走动正常，75 轮技能顺序、等待上限和位置回正通过";

        // 每两秒报一次平安，免得被当成掉线
        async Task Rest(int times)
        {
            for (int i = 0; i < times; i++)
            {
                await Task.Delay(2000, token);
                await actor.Ping(token);
                await watcher.Ping(token);
            }
        }
        async Task Turns(int count)
        {
            for (int i = 0; i < count; i++)
                await actor.Send(new C.Turn { Direction = (MirDirection)(i % 8) }, token);
        }
        // 旁边的人这几秒里看到转了几次身
        async Task<int> Seen(int seconds)
        {
            for (int i = 0; i < seconds; i++)
            {
                await Task.Delay(1000, token);
                await watcher.Ping(token);
            }
            int count = 0;
            for (; watcher.HasBuffered<S.ObjectTurn>(p => p.ObjectID == actor.ObjectId); count++)
                await watcher.Expect<S.ObjectTurn>(token, p => p.ObjectID == actor.ObjectId);
            return count;
        }
    }
}
