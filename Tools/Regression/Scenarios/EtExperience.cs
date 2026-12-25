using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(165, "ET 数值表达式、经验拦截与真实升级回调")]
    public static async Task<string> EtExperience(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET经验及算式"));
        await lab.Start(Lab.FirstPort, token, "et-experience");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        await Click(first, "@Formula", "QA-ET-FORMULA:226.80:30:3:-2:3.50:9:-4:0:0");
        await Click(second, "@Formula", "QA-ET-FORMULA:226.80:30:3:-2:3.50:9:-4:0:0");
        await Click(first, "@Legacy", "QA-OLD-FORMULA:3");
        await Click(first, "@Gain", "QA-ET-EXP-GAIN-REQUEST");
        await Notice(first, "QA-ET-EXP-BEFORE-7");
        await first.Expect<S.GainExperience>(token, packet => packet.Amount == 250);
        await first.Expect<S.LevelChanged>(token, packet => packet.Level == 2 && packet.Experience == 50);
        await Notice(first, "QA-ET-LEVEL-1-2-1");
        await Click(second, "@Block", "QA-ET-EXP-BLOCK-REQUEST");
        await Notice(second, "QA-ET-EXP-REJECT-7");
        await second.Ping(token);
        Check.That(!second.HasBuffered<S.GainExperience>(_ => true) &&
            !second.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("QA-ET-LEVEL-", StringComparison.Ordinal)),
            "被拒绝或属于另一角色的经验引发了升级回调");
        await Click(second, "@Personal", "QA-ET-OWN-VARS");
        first.Dispose();
        second.Dispose();
        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var reopenedFirst = await Join(1, Lab.FirstPort, false, token);
        using var reopenedSecond = await Join(2, Lab.FirstPort, false, token);
        await Click(reopenedFirst, "@ReadNamed", "QA-ET-NAMED:252:226.80");
        await Click(reopenedSecond, "@ReadNamed", "QA-ET-NAMED:90:81.00");
        return "两角色验证运算、异常回零、旧余数规则、经验实际改写及拒绝、升级数据、命名变量分别重启回读";

        async Task Click(Bot target, string page, string message)
        {
            uint guide = await OpenGuide(target, token);
            await target.Select(guide, page, token);
            string prefix = message.Split(':')[0];
            var response = await target.Expect<S.Chat>(token, chat => chat.Message.StartsWith(prefix, StringComparison.Ordinal));
            Check.That(response.Message == message, $"预期 {message}，实际 {response.Message}");
        }

        Task<S.Chat> Notice(Bot target, string message) => target.Expect<S.Chat>(token, chat => chat.Message == message);
    }
}
