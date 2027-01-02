using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(196, "ET NPC 输入框、角色隔离和旧版回调")]
    public static async Task<string> EtNpcInputPrompts(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET输入框"));
        await lab.Start(Lab.FirstPort, token, "et-npc-input-prompts");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        uint firstGuide = await OpenGuide(first, token);
        uint secondGuide = await OpenGuide(second, token);

        var firstPrompt = await OpenActionPrompt();
        await second.Select(secondGuide, "@@InputString1", token);
        var secondPrompt = await second.Expect<S.NPCRequestInput>(token);
        Check.That(firstPrompt.NPCID == firstGuide && secondPrompt.NPCID == secondGuide &&
            firstPrompt.PageName != secondPrompt.PageName, "输入框上下文没有按请求区分");

        await Answer(second, secondPrompt, "乙店铺");
        await Reply(second, "QA-ET-01:乙店铺");
        await Answer(first, firstPrompt, "甲<店>");
        await Reply(first, "QA-ET-22:甲＜店＞|甲＜店＞");

        firstGuide = await OpenGuide(first, token);
        var previous = await OpenActionPrompt();
        firstGuide = await OpenGuide(first, token);
        await first.Select(firstGuide, "@Another", token);
        await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("换到普通页。"));
        await Answer(first, previous, "已关闭的输入");
        await first.Ping(token);
        Check.That(!first.HasBuffered<S.Chat>(packet => packet.Message.Contains("已关闭的输入")),
            "旧输入框仍能进入已切换的页面");

        firstGuide = await OpenGuide(first, token);
        var limited = await OpenActionPrompt();
        await Answer(first, limited, new string('字', 129));
        await first.Ping(token);
        Check.That(!first.HasBuffered<S.Chat>(packet => packet.Message.StartsWith("QA-ET-22:", StringComparison.Ordinal)),
            "超出 128 字的文本进入回调");

        firstGuide = await OpenGuide(first, token);
        await first.Select(firstGuide, "@@InputString1", token);
        var blank = await first.Expect<S.NPCRequestInput>(token);
        Check.That(string.IsNullOrEmpty(blank.Prompt), "普通输入框应该保留客户端默认标题");
        await Answer(first, blank, "");
        await Reply(first, "QA-ET-01:");

        firstGuide = await OpenGuide(first, token);
        await first.Select(firstGuide, "@@InputString2(请输入展柜名称，名称可以使用中文字符和空格，确认以后返回当前 shop 列表)", token);
        var captioned = await first.Expect<S.NPCRequestInput>(token);
        Check.That(captioned.Prompt == "请输入展柜名称，名称可以使用中文字符和空格，确认以后返回当前 shop 列表" && captioned.PageName.StartsWith("[!ETINPUT:", StringComparison.Ordinal),
            "带括号的旧式入口应发出原大小写标题并绑定到单 @ 回调");
        await Answer(first, captioned, "甲铺");
        await Reply(first, "QA-ET-02:甲铺");
        await first.Ping(token);

        firstGuide = await OpenGuide(first, token);
        await first.Select(firstGuide, "@Missing", token);
        await Reply(first, "QA-NO-PROMPT");
        Check.That(!first.HasBuffered<S.NPCRequestInput>(_ => true), "缺失的回调仍弹出了输入框");

        firstGuide = await OpenGuide(first, token);
        await first.Select(firstGuide, "@@Manual", token);
        var legacy = await first.Expect<S.NPCRequestInput>(token);
        Check.That(legacy.PageName.Equals("[@@Manual]", StringComparison.OrdinalIgnoreCase), "旧版输入识别变化");
        await Answer(first, legacy, "旧版");
        await Reply(first, "QA-LEGACY:旧版");
        return "双账号验证直接弹框、INPUTSTRING 链接、角色输入隔离、空值与长度校验、过期页面拒绝和原版双 @ 回调。";

        async Task<S.NPCRequestInput> OpenActionPrompt()
        {
            await first.Select(firstGuide, "@Prompt", token);
            var request = await first.Expect<S.NPCRequestInput>(token);
            await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("输入说明。"));
            return request;
        }

        Task Answer(Bot bot, S.NPCRequestInput request, string value) =>
            bot.Send(new C.NPCConfirmInput { NPCID = request.NPCID, PageName = request.PageName, Value = value }, token);

        async Task Reply(Bot bot, string expected)
        {
            var result = await bot.Expect<S.Chat>(token,
                packet => packet.Message.StartsWith("QA-", StringComparison.Ordinal));
            Check.That(result.Message == expected, $"输入回包实际 {result.Message}，应为 {expected}");
        }
    }
}
