using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(182, "脚本变量运算、文本和随机命令逐项回归")]
    public static async Task<string> ScriptValueCommands(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "脚本变量命令"));
        await lab.Start(Lab.FirstPort, token, "script-value-commands");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);

        foreach (Bot client in new[] { first, second })
        {
            await Select(client, "@Text");
            await Observe(client, "QA-SCRIPT-TEXT:", "传奇Abcd:6:bc:传奇A:bcd:3:传奇ZZcd:xY Z:XY Z:xy z:黑");
            await Observe(client, "QA-SCRIPT-SPLIT:", "4:青:白::黑:0");
            await Select(client, "@Math");
            await Observe(client, "QA-SCRIPT-MATH:", "16:13:-36:-4:37:49:-2:-3");
            await Observe(client, "QA-SCRIPT-MOD-", "TRUE");
            await Observe(client, "QA-SCRIPT-MOD-", "ZERO");
            await Observe(client, "QA-SCRIPT-MOD-", "FALSE");
            for (int i = 1; i <= 5; i++) // 除以 0 和超出范围：停在那一行，变量不改
            {
                await Select(client, "@Bad" + i);
                await client.Expect<S.Chat>(token, packet => packet.Message.Contains("这个数目算不出来", StringComparison.Ordinal));
                await client.Ping(token);
                Check.That(!client.HasBuffered<S.Chat>(packet => packet.Message == "QA-SCRIPT-BAD"), $"第 {i} 种算不出来的还往下走");
            }
            await Select(client, "@Hold");
            await Observe(client, "QA-SCRIPT-HOLD:", "-36:-4:37:49:-2:-3");
            await Select(client, "@Number");
            await Observe(client, "QA-SCRIPT-NUMBER:", "-12,345:-12万:-92233720368.5亿");

            for (int i = 0; i < 3; i++)
            {
                await Select(client, "@Random");
                const string prefix = "QA-SCRIPT-RANDOM:0:4:0:-3:固定:原值:";
                var reply = await client.Expect<S.Chat>(token,
                    packet => packet.Message.StartsWith("QA-SCRIPT-RANDOM:", StringComparison.Ordinal));
                Check.That(reply.Message.StartsWith(prefix, StringComparison.Ordinal) &&
                    reply.Message[prefix.Length..] is "7" or "8" or "9", "随机回读越界 " + reply.Message);
            }
        }
        return "两个账号逐条核对数值，除零和越界停下并保留原值，中文文本、空片段、最小有符号整数格式和重复抽样";

        async Task Select(Bot client, string page)
        {
            uint npc = await OpenGuide(client, token);
            await client.Select(npc, page, token);
        }

        async Task Observe(Bot client, string prefix, string value)
        {
            var reply = await client.Expect<S.Chat>(token, packet => packet.Message.StartsWith(prefix, StringComparison.Ordinal));
            Check.That(reply.Message == prefix + value, $"脚本命令结果 {reply.Message}，应为 {prefix + value}");
        }
    }
}
