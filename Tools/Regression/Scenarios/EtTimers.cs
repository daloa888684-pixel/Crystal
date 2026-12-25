using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(133, "ET 与传统个人定时器")]
    public static async Task<string> EtTimers(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET个人定时器"));
        await lab.Start(Lab.FirstPort, token, "et-timers");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        uint guide = await OpenGuide(first, token, "验收个人定时器");
        await first.Select(guide, "@StartQaTimers", token);
        await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("QA-TIMER-STARTED"));
        foreach (string expected in new[] { "QA-TIMER-QF", "QA-TIMER-LOCAL", "QA-TIMER-SECONDS" })
            await first.Expect<S.Chat>(token, chat => chat.Message.Contains(expected, StringComparison.Ordinal));
        Check.That(!first.HasBuffered<S.Chat>(chat => chat.Message.Contains("QA-TIMER-OLD-SETUP-ERROR", StringComparison.Ordinal)),
            "被同号定时器替换的旧回调仍然执行了");

        guide = await OpenGuide(first, token, "验收个人定时器");
        await first.Select(guide, "@StopQaTimers", token);
        await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("QA-TIMER-STOPPED"));
        await first.Expect<S.Chat>(token, chat => chat.Message.Contains("QA-TIMER-COUNTS-STABLE", StringComparison.Ordinal));
        await second.Ping(token);
        Check.That(!second.HasBuffered<S.Chat>(chat => chat.Message.Contains("QA-TIMER-", StringComparison.Ordinal)),
            "个人定时器回调发给了另一名角色");
        return "秒级与毫秒级定时器可同时运行，局部页和 QF 页收到实际回包，同号替换及停止后计数不再变化";
    }
}
