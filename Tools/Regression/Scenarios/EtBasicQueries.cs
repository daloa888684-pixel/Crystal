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
            "StringEtOperator", "StringEtLess", "StringEmpty", "StringEtInvalid", "TextLengthResult"
        })
        {
            Check.That(reply.Page.Any(line => line.Contains($"ET-{name}-OK", StringComparison.Ordinal)),
                $"查询或边界返回不符 {name}");
        }
        Check.That(!reply.Page.Any(line => line.Contains("-FAIL", StringComparison.Ordinal)), "有脚本条件进入错误分支");
        return "17 个正反用例通过，涵盖本人与指定角色背包、实队伍、地图、GBK 文本宽度和返回变量";
    }
}
