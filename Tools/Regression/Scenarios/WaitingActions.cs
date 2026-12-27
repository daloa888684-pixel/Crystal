using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(333, "提前发来的动作照样做完，等着的有上限")]
    public static async Task<string> WaitingActions(string root, string evidence, CancellationToken token)
    {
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
        return $"挤在一起的 {few} 个全部做完，发来 80 个时停手 12 秒内停下，之后走动正常";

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
