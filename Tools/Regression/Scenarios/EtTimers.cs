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
        while (first.HasBuffered<S.NPCUpdate>(_ => true)) await first.Expect<S.NPCUpdate>(token);
        await first.Select(guide, "@StartQaTimers", token);
        var page = await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("QA-TIMER-STARTED"));
        Check.That(page.Page.Any(line => line.Contains("/@StopQaTimers", StringComparison.OrdinalIgnoreCase)),
            "启动页未显示停止选项");
        foreach (string expected in new[] { "QA-TIMER-QF", "QA-TIMER-LOCAL", "QA-TIMER-SECONDS" })
            await first.Expect<S.Chat>(token, chat => chat.Message.Contains(expected, StringComparison.Ordinal));
        Check.That(!first.HasBuffered<S.Chat>(chat => chat.Message.Contains("QA-TIMER-OLD-SETUP-ERROR", StringComparison.Ordinal)),
            "被同号定时器替换的旧回调仍然执行了");

        // 使用启动页已经展示的按钮，避免再次打开 NPC 刷新页面状态。
        await first.Ping(token);
        bool closed = first.HasBuffered<S.NPCResponse>(reply => reply.Page.Count == 0) ||
            first.HasBuffered<S.NPCUpdate>(_ => true);
        await first.Select(guide, "@StopQaTimers", token);
        await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("QA-TIMER-STOPPED"));
        Check.That(!closed, "无对话回调不应关闭当前页");
        await first.Expect<S.Chat>(token, chat => chat.Message.Contains("QA-TIMER-COUNTS-STABLE", StringComparison.Ordinal));
        await second.Ping(token);
        Check.That(!second.HasBuffered<S.Chat>(chat => chat.Message.Contains("QA-TIMER-", StringComparison.Ordinal)),
            "个人定时器回调发给了另一名角色");
        return "秒级与毫秒级定时器并行，局部和 QF 回调不打断原页，同号替换及原页停止后计数不再变化";
    }

    [Scenario(265, "补充定时页面与交互一致性")]
    public static async Task<string> TimedPages(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "定时页面"));
        await lab.Start(Lab.FirstPort, token, "et-timers");
        using var player = await Join(1, Lab.FirstPort, true, token);
        using var other = await Join(2, Lab.FirstPort, true, token);
        const string name = "验收个人定时器";

        async Task Page(string text) =>
            await player.Expect<S.NPCResponse>(token, packet => packet.Page.Contains(text));

        foreach (string label in new[] { "DelayCall", "DelayGoto", "Local", "Default" })
        {
            uint npc = await OpenGuide(player, token, name);
            while (player.HasBuffered<S.NPCUpdate>(_ => true)) await player.Expect<S.NPCUpdate>(token);
            await player.Select(npc, "@Start" + label, token);
            await Page("QA-ARMED-" + label);
            await Page("QA-SHOW-" + label);
            if (label == "Default")
            {
                var update = await player.Expect<S.NPCUpdate>(token);
                Check.That(update.NPCID != npc, "新对话的默认 NPC 编号未同步");
                npc = update.NPCID;
            }
            await player.Select(npc, "@Finish" + label, token);
            await Page("QA-DONE-" + label);
            await other.Ping(token);
        }

        uint source = await OpenGuide(player, token, name);
        await player.Select(source, "@OtherPage", token);
        await Page("QA-OTHER-ARMED");
        uint active = await OpenGuide(player, token);
        Check.That(source != active, "两个向导编号相同");
        static bool Tick(S.Chat chat) => chat.Message.Contains("QA-SILENT-TICK", StringComparison.Ordinal);
        // 排除新对话出现前已经入队的提示，只认切换后的下一次回调。
        while (player.HasBuffered<S.Chat>(Tick)) await player.Expect<S.Chat>(token, Tick);
        await player.Expect<S.Chat>(token, Tick);
        await player.Ping(token);
        Check.That(!player.HasBuffered<S.NPCResponse>(reply => reply.Page.Count == 0),
            "后台页给当前玩家发送了关闭对话的空页");
        await ScriptMessage(player, active, "@GiftSeed", "QA-GIFT-SEED", token);
        await other.Ping(token);
        Check.That(!other.HasBuffered<S.Chat>(Tick) &&
            !other.HasBuffered<S.NPCResponse>(p => p.Page.Any(line => line.StartsWith("QA-SHOW-"))),
            "另一名角色收到了定时页");
        return "切换 NPC 后原页仍可操作，本地和默认新页均可确认，两种延迟调用仍能切页";
    }
}
