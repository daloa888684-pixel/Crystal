using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(127, "ET 基础脚本查询与文本长度")]
    public static async Task<string> EtBasicQueries(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET基础查询"));
        await lab.Start(Lab.FirstPort, token, "et-queries");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        await first.Send(new C.SwitchGroup { AllowGroup = true }, token);
        await second.Send(new C.SwitchGroup { AllowGroup = true }, token);
        await second.Expect<S.SwitchGroup>(token);
        await first.Send(new C.AddMember { Name = second.Name }, token);
        await second.Expect<S.GroupInvite>(token, invite => invite.Name == first.Name);
        await second.Send(new C.GroupInvite { AcceptInvite = true }, token);
        await first.Expect<S.AddMember>(token, member => member.Name == second.Name);

        await first.Until(() => first.Npcs.Values.Any(npc => npc.Name == "ET 查询验收"), token);
        await first.Call(first.Npcs.Values.Single(npc => npc.Name == "ET 查询验收").ObjectID, token);
        var reply = await first.Expect<S.NPCResponse>(token);
        foreach (string name in new[]
        {
            "BagEnough", "BagTooLarge", "BagNegative", "OtherBag", "MissingRole", "GroupTwo",
            "GroupTooLarge", "MapName", "MapWrong", "MapPlayers", "MapMissing", "StringWidth",
            "StringEtOperator", "StringEtLess", "StringEmpty", "StringEtInvalid", "TextLengthResult",
            "MapAlias", "MapAliasMissing", "ExactText", "ExactTextDifferent"
        })
        {
            Check.That(reply.Page.Any(line => line.Contains($"ET-{name}-OK", StringComparison.Ordinal)),
                $"查询或边界返回不符 {name}");
        }
        Check.That(!reply.Page.Any(line => line.Contains("-FAIL", StringComparison.Ordinal)), "有脚本条件进入错误分支");
        Check.That(reply.Page.Contains("ET-GROUP-LEADER"), "组长的身份识别错误");
        await second.Until(() => second.Npcs.Values.Any(npc => npc.Name == "ET 查询验收"), token);
        uint secondNpc = second.Npcs.Values.Single(npc => npc.Name == "ET 查询验收").ObjectID;
        await second.Call(secondNpc, token);
        var memberReply = await second.Expect<S.NPCResponse>(token);
        Check.That(memberReply.Page.Contains("ET-GROUP-MEMBER") && !memberReply.Page.Contains("ET-GROUP-LEADER"),
            "普通队员错误通过组长检查");
        return "两角色核对背包、队伍人数及组长、地图资源键与显示名、GBK 文本长度以及忽略大小写的完整文本比较";
    }
}
