using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal sealed class ActivityInviteProfile : FixtureProfile
{
    public override string Name => "activity-invites";
    public override void World(Envir world)
    {
        Role(world, 1, false, 40);
        Role(world, 2, false, 40);
        world.SaveAccounts();
    }

    public override void Scripts()
    {
        GuideScript("""
            [@MAIN]
            #SAY
            <路线甲/@First> <路线乙/@Second> <检查/@Other>
            [@First]
            #ACT
            ACTIVITYINVITE 807
            LOCALMESSAGE "验收公告甲" System
            [@Second]
            #ACT
            ACTIVITYINVITE 807
            LOCALMESSAGE "验收公告乙" System
            [@Other]
            #ACT
            ACTIVITYINVITE 808
            ACTIVITYINVITE 809
            GMEXECUTE @TRIGGER 808
            """);
        DefaultScript("""
            [@_Trigger(807)]
            #ACT
            MESSAGEBOX 验收活动要参加吗 @Go @Stay
            [@Go]
            #ACT
            LOCALMESSAGE "验收同意" System
            [@Stay]
            #ACT
            LOCALMESSAGE "验收谢绝" System
            [@_Trigger(808)]
            #ACT
            LOCALMESSAGE "验收非邀请" System
            [@_Trigger(809)]
            #ACT
            MESSAGEBOX 验收不完整 @Missing @Exit
            """);
    }
}

internal static partial class Scenarios
{
    [Scenario(1952, "活动两条路线邀请在线玩家各自选择")]
    public static async Task<string> ActivityInvites(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "活动邀请"));
        await lab.Start(Lab.FirstPort, token, "activity-invites");
        using var first = await Join(1, Lab.FirstPort, false, token);
        using var second = await Join(2, Lab.FirstPort, false, token);
        async Task Respond(Bot player, bool agree)
        {
            var page = await player.Expect<S.NPCResponse>(token, response => response.Page.Any(line => line.Contains("验收活动要参加吗")));
            Check.That(page.Page.Any(line => line.Contains("@Go", StringComparison.OrdinalIgnoreCase) &&
                line.Contains("@Stay", StringComparison.OrdinalIgnoreCase)), "确认和取消都能点");
            uint npc = (await player.Expect<S.NPCUpdate>(token)).NPCID;
            await player.Select(npc, agree ? "@Go" : "@Stay", token);
            await player.Expect<S.Chat>(token, chat => chat.Message == (agree ? "验收同意" : "验收谢绝"));
        }
        async Task Verify(Bot player)
        {
            await player.Ping(token);
            Check.That(!player.HasBuffered<S.Chat>(chat => chat.Message is "验收非邀请" or "验收同意" or "验收谢绝") &&
                !player.HasBuffered<S.NPCResponse>(reply => reply.Page.Any(line => line.Contains("验收活动") || line.Contains("验收不完整"))),
                "重复消息、串人或误执行其他页");
        }
        foreach (bool route in new[] { true, false })
        {
            var sender = route ? first : second;
            await sender.Select(await OpenGuide(sender, token), route ? "@First" : "@Second", token);
            await sender.Expect<S.Chat>(token, chat => chat.Message == (route ? "验收公告甲" : "验收公告乙"));
            await Respond(first, route);
            await Respond(second, !route);
            await Verify(first);
            await Verify(second);
        }
        await first.Select(await OpenGuide(first, token), "@Other", token);
        await first.Ping(token);
        await Task.Delay(250, token);
        await Verify(first);
        await Verify(second);
        return "两名普通玩家从不同路线发起，双方各收一份，确认和谢绝独立，非邀请页及缺少确认页的邀请不发";
    }
}
