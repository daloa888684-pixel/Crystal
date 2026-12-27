using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1402, "观战结束后重新登录")]
    public static async Task<string> ObserverLinks(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "观战登录"));
        await lab.Start(port, token, "observer-links");
        using var first = await Join(1, port, true, token);
        using var second = await Join(2, port, true, token);
        using (await Join(3, port, true, token)) { }
        await Allow(first);
        await Allow(second);

        // 被看的人小退，看的人回登录界面，同一条连接还能登自己的号
        await Watch(second, "QaRole001");
        await Leave(first, second);
        await second.Enter("QaAccount002", Lab.Password, "QaRole002", false, token);
        await second.Ping(token);

        // 换过来看，被看的人照常玩
        int index = (await first.Expect<S.LogOutSuccess>(token)).Characters.Single().Index;
        await first.Send(new C.StartGame { CharacterIndex = index }, token);
        await first.Expect<S.UserInformation>(token, info => info.Name == "QaRole001");
        await Watch(first, "QaRole002");
        await second.Walk(MirDirection.Right, token);
        await second.Expect<S.UserLocation>(token);
        await second.Ping(token);
        await first.Ping(token);
        Check.That(!second.HasBuffered<S.ReturnToLogin>(_ => true), "被看的人退回了登录界面");

        // 回到登录界面后换一个号，原来的号在别处上线，两边都在
        await Leave(second, first);
        await first.Enter("QaAccount003", Lab.Password, "QaRole003", false, token);
        using var back = await Join(1, port, false, token);
        await back.Ping(token);
        await Task.Delay(500, token);
        await first.Ping(token);
        return "看的人退回登录界面后，同一条连接能登自己的号，也能换号；原来的号另外上线时互不影响；换过来看也正常";

        async Task Allow(Bot bot)
        {
            await bot.Chat("@ALLOWOBSERVE", token);
            await bot.Expect<S.AllowObserve>(token, reply => reply.Allow);
        }
        async Task Watch(Bot bot, string name)
        {
            await bot.Send(new C.Observe { Name = name }, token);
            await bot.Expect<S.UserInformation>(token, info => info.Name == name);
            await bot.Ping(token);
        }
        async Task Leave(Bot played, Bot watching)
        {
            await played.Send(new C.LogOut(), token);
            await watching.Expect<S.ReturnToLogin>(token);
        }
    }
}
