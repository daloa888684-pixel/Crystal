using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(213, "信息控制整页与国家等级边界")]
    public static async Task<string> NationMessageLevel(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "信息控制"));
        await lab.Start(port, token, "chat-extra-style");
        using (var first = await Join(1, port, true, token))
        using (var second = await Join(2, port, false, token))
        {
            foreach (var bot in new[] { first, second })
                await ScriptMessage(bot, await OpenGuide(bot, token), "@Join", "QA-JOIN:青山", token);
            await first.Chat("@国家聊天 旧配置", token);
            await second.Expect<S.Chat>(token, m => m.Message == "[青山] QaRole001：旧配置");
            await lab.RequestConfiguration(port, "nation-level-save", "QA-NATION-LEVEL-SAVED", token);
            await Denied(first, second, "本次保存");
        }
        await lab.Stop();
        string config = Path.Combine(lab.NodeDirectory(port), "Configs", "Setup.ini");
        var lines = File.ReadAllLines(config);
        foreach (string entry in new[] { "MinimumNationLevel=11", "MinimumNationLevelTuning=默认值待调",
            "MinimumShoutLevel=12", "ShowWhisperLevel=True", "WhisperLevelSuffix=段", "NationalNames1=青山" })
            Check.That(lines.Contains(entry), "整页保存缺少 " + entry);
        await lab.Start(port, token, "resume-node");
        using (var first = await Join(1, port, false, token))
        using (var second = await Join(2, port, false, token))
        {
            await Denied(first, second, "重登禁止");
            await first.Chat("/QaRole002 私聊验收", token);
            await second.Expect<S.Chat>(token, p => p.Type == ChatType.WhisperIn &&
                p.Message.Contains("[10段]", StringComparison.Ordinal) && p.Message.Contains("私聊验收", StringComparison.Ordinal));
            await first.Chat("!普通喊话不达标", token);
            await first.Expect<S.Chat>(token, p => p.Type == ChatType.System && p.Message.Contains("12", StringComparison.Ordinal));
            await lab.RequestConfiguration(port, "nation-level-edge", "QA-NATION-LEVEL-EDGE", token);
            await first.Chat("@国家聊天 正好十级", token);
            await second.Expect<S.Chat>(token, p => p.Message == "[青山] QaRole001：正好十级");
            Check.That(!second.HasBuffered<S.Chat>(p => p.Message.Contains("普通喊话不达标", StringComparison.Ordinal)),
                "普通喊话低于门槛仍到达接收端");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var receiver = await Join(1, port, false, token);
        using var sender = await Join(2, port, false, token);
        await sender.Chat("@国家聊天 第二次重启", token);
        await receiver.Expect<S.Chat>(token, m => m.Message == "[青山] QaRole002：第二次重启");
        return "旧服无额外等级，10 级被 11 级门槛拒绝、等于 10 级可发言，普通喊话 12 级独立生效，私聊等级和自定义后缀读回";

        async Task Denied(Bot from, Bot to, string text)
        {
            await from.Chat("@国家聊天 " + text, token);
            await from.Expect<S.Chat>(token, p => p.Type == ChatType.System && p.Message == "国家聊天需要 11 级。");
            await to.Ping(token);
            Check.That(!to.HasBuffered<S.Chat>(p => p.Message.Contains(text, StringComparison.Ordinal)), "被拒绝的国家消息仍送达");
        }
    }
}
