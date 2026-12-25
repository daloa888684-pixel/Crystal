using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(192, "M2 禁言清单预检、续期保护与重启")]
    public static async Task<string> ChatBanList(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "M2禁言"));
        await lab.Start(port, token, "m2-chat-ban-list");
        using (var first = await Join(1, port, true, token))
        using (var second = await Join(2, port, true, token))
        {
            await Hear(second, first, "QA-MUTE-DEFAULT");
            await lab.RequestConfiguration(port, "chat-bans-seed", "QA-CHAT-BANS-PREVIEW-CHECKED", token);
            await Hear(first, second, "QA-MUTE-FIRST-CLEARED");
            await ExpectMuted(second, first, "QA-MUTE-SECOND-RENEWED");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var first = await Join(1, port, false, token))
        using (var second = await Join(2, port, false, token))
        {
            await Hear(first, second, "QA-MUTE-FIRST-REOPENED");
            await ExpectMuted(second, first, "QA-MUTE-SECOND-REOPENED");
            await lab.RequestConfiguration(port, "chat-bans-clear", "QA-CHAT-BANS-CLEARED", token);
            await Hear(second, first, "QA-MUTE-SECOND-CLEARED");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var afterA = await Join(1, port, false, token);
        using var afterB = await Join(2, port, false, token);
        await Hear(afterA, afterB, "QA-MUTE-ALL-CLEARED-A");
        await Hear(afterB, afterA, "QA-MUTE-ALL-CLEARED-B");
        return "双账号核对默认能聊天、预检无改动、仅清除未变化的禁言、续期保护、实际聊天阻断以及两次重启读回";

        async Task Hear(Bot sender, Bot receiver, string message)
        {
            await sender.Chat(message, token);
            await receiver.Expect<S.ObjectChat>(token, packet => packet.ObjectID == sender.ObjectId &&
                packet.Text.EndsWith(message, StringComparison.Ordinal));
        }

        async Task ExpectMuted(Bot sender, Bot receiver, string message)
        {
            await sender.Chat(message, token);
            await sender.Expect<S.Chat>(token, packet => packet.Message.Contains("banned from chatting", StringComparison.OrdinalIgnoreCase) ||
                packet.Message.Contains("禁言", StringComparison.Ordinal));
            await receiver.Ping(token);
            Check.That(!receiver.HasBuffered<S.ObjectChat>(packet => packet.Text.EndsWith(message, StringComparison.Ordinal)),
                "被禁言的角色仍向对方发出了聊天");
        }
    }
}
