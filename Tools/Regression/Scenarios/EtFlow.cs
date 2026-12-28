using System.Drawing;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(166, "ET 循环、定向脚本与自动寻路入口")]
    public static async Task<string> EtFlow(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET循环与定向脚本"));
        await lab.Start(Lab.FirstPort, token, "et-flow");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);

        await Click("@Loops");
        await Notice(first, "QA-ET-LOOPS:3:2:3:2:6:3:5");
        await Click("@Map");
        await Both("QA-ET-MAP-QaRole001");

        await second.Send(new C.SwitchGroup { AllowGroup = true }, token);
        await second.Expect<S.SwitchGroup>(token, reply => reply.AllowGroup);
        await first.Send(new C.AddMember { Name = second.Name }, token);
        await second.Expect<S.GroupInvite>(token, invite => invite.Name == first.Name);
        await second.Send(new C.GroupInvite { AcceptInvite = true }, token);
        await first.Expect<S.AddMember>(token, member => member.Name == second.Name);
        await Click("@Team");
        await Both("QA-ET-TEAM-QaRole001");
        await first.Ping(token);
        Check.That(!first.HasBuffered<S.Chat>(chat => chat.Message == "QA-ET-UNEXPECTED-RECURSION"), "转发回调重复派发");

        await first.Chat("@CREATEGUILD QAFlowGuild", token);
        await first.Expect<S.GuildStatus>(token, packet => packet.GuildName == "QAFlowGuild");
        await second.Chat("@ALLOWGUILD", token);
        await second.Ping(token);
        await first.Send(new C.EditGuildMember { Name = second.Name }, token);
        await second.Expect<S.GuildInvite>(token, packet => packet.Name == "QAFlowGuild");
        await second.Send(new C.GuildInvite { AcceptInvite = true }, token);
        await second.Expect<S.GuildStatus>(token, packet => packet.GuildName == "QAFlowGuild");
        await Click("@Guild");
        await Both("QA-ET-GUILD-QaRole001");

        await Place(second, 17, 15, token);
        await Click("@GroupQf");
        await Both("QA-ET-GROUPQF-QaRole001");
        await Click("@GuildNpc");
        await Both("QA-ET-GUILDNPC-QaRole001");
        await Place(second, 20, 15, token);
        await Click("@Near");
        await Notice(first, "QA-ET-NEAR-QaRole001");
        await second.Ping(token);
        Check.That(!second.HasBuffered<S.Chat>(chat => chat.Message == "QA-ET-NEAR-QaRole001"), "超出范围的人收到附近字段");
        await Click("@Named");
        await Notice(second, "QA-ET-NAMED-QaRole001");
        await first.Ping(token);
        Check.That(!first.HasBuffered<S.Chat>(chat => chat.Message == "QA-ET-NAMED-QaRole001"), "指定人物字段发给了发起人");

        await Click("@Route");
        await first.Expect<S.ClientConvenience>(token, packet => packet.Action == ConvenienceAction.Route &&
            packet.Destination == new Point(21, 19) && packet.Text == "regression");
        return "实测循环次数、上下步进、内外退出、旧循环、队伍/行会/地图/附近/指定人物范围及有效寻路目标";

        async Task Click(string label)
        {
            uint guide = await OpenGuide(first, token);
            await first.Select(guide, label, token);
        }

        async Task Both(string message)
        {
            await Notice(first, message);
            await Notice(second, message);
        }

        async Task Notice(Bot player, string expected)
        {
            string prefix = expected.StartsWith("QA-ET-LOOPS", StringComparison.Ordinal) ? "QA-ET-LOOPS:" : expected;
            var packet = await player.Expect<S.Chat>(token, chat => chat.Message.StartsWith(prefix, StringComparison.Ordinal));
            Check.That(packet.Message == expected, $"应得到 {expected}，实际 {packet.Message}");
        }
    }
}
