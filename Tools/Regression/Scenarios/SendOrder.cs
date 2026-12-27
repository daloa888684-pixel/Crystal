using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(331, "后台发送不乱序、不漏发，被顶下线前收得到通知")]
    public static async Task<string> SendOrder(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "后台发送次序"));
        await lab.Start(Lab.FirstPort, token);
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);

        // 不等回应连着发，回来的必须一个不少、次序一样；另一个人在旁边走动，制造夹在中间的包。
        const int burst = 40, rounds = 3;
        for (int round = 0; round < rounds; round++)
        {
            for (int i = 1; i <= burst; i++)
            {
                await first.Send(new C.KeepAlive { Time = round * 1000 + i }, token);
                if (i % 10 == 0) await second.Walk((MirDirection)(i / 10 % 8), token);
            }
            for (int i = 1; i <= burst; i++)
            {
                long got = (await first.Expect<S.KeepAlive>(token)).Time;
                Check.That(got == round * 1000 + i, $"第 {round * 1000 + i} 个回应变成了 {got}，次序乱了或者漏了");
            }
            await Task.Delay(5200, token);
        }

        // 同一个账号再登录，老连接要先收到通知再断，不能什么都没说就断。
        using var again = await Join(1, Lab.FirstPort, false, token);
        bool told = false;
        try { await first.Expect<S.KeepAlive>(token, seconds: 6); }
        catch (EndOfStreamException error) { told = error.Message.Contains("主动断开"); }
        Check.That(told, "被顶下线的一方没有收到断开通知");
        await again.Ping(token);
        await second.Ping(token);
        return $"{burst * rounds} 个回应次序一致，被顶下线前收到通知，新连接正常";
    }
}
