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
        await second.Expect<S.SwitchGroup>(token, reply => reply.AllowGroup);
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
        await first.Select(first.Npcs.Values.Single(npc => npc.Name == "ET 查询验收").ObjectID, "@EtNumbers", token);
        var amounts = await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("ET-NUMBER"));
        foreach (string label in new[] { "ET-ITEM-COUNTS", "ET-MAP-COUNTS", "ET-EMPTY-TITLES",
            "ET-TWO-TITLES", "ET-ONE-TITLE", "ET-TITLE-LIMIT" })
        {
            Check.That(amounts.Page.Contains(label), $"数值场景未通过 {label}");
        }
        Check.That(!amounts.Page.Any(line => line.Contains("-FAIL", StringComparison.Ordinal)), "数值场景进入错误分支");
        await first.Call(first.Npcs.Values.Single(npc => npc.Name == "ET 查询验收").ObjectID, token);
        await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("ET-QUERY"));
        await first.Select(first.Npcs.Values.Single(npc => npc.Name == "ET 查询验收").ObjectID, "@EtText", token);
        var text = await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("ET-TEXT"));
        Check.That(new[] { "ET-TEXT-POSITIVE", "ET-TEXT-CASE", "ET-TEXT-DIFFERENT", "ET-TEXT-EMPTY" }
            .All(text.Page.Contains) && !text.Page.Contains("ET-TEXT-FAIL"), $"ET 文本包含或替换回包不符 {string.Join(" / ", text.Page)}");
        uint guide = first.Npcs.Values.Single(npc => npc.Name == "ET 查询验收").ObjectID;
        await first.Call(guide, token);
        await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("ET-QUERY"));
        await first.Select(guide, "@EtTitle", token);
        var titles = await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("ET-TITLE-DEPRIVE"));
        Check.That(titles.Page.Contains("ET-TITLE-BY-NAME") && titles.Page.Contains("ET-TITLE-ALL") &&
            !titles.Page.Contains("ET-TITLE-DEPRIVE-FAIL"), "按名删除、无效名称、清空或重复清空的称号结果不符");
        foreach (var placement in new[] { (Item: Fixture.Potion, Slot: 18), (Item: Fixture.Sword, Slot: 24) })
        {
            int from = Array.FindIndex(first.InitialInventory, item => item?.ItemIndex == placement.Item);
            Check.That(from >= 0 && from != placement.Slot, "起始背包位与验收前置不符");
            await first.Send(new C.MoveItem { Grid = MirGridType.Inventory, From = from, To = placement.Slot }, token);
            await first.Expect<S.MoveItem>(token, packet => packet.Success && packet.From == from && packet.To == placement.Slot);
        }
        await first.Call(guide, token);
        await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("ET-QUERY"));
        await first.Select(guide, "@EtBag", token);
        var bag = await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("ET-BAG-INFO"));
        Check.That(bag.Page.Contains("ET-BAG-INFO-PASS") && !bag.Page.Contains("ET-BAG-INFO-FAIL"),
            $"背包格数、列表或字段回包不符 {string.Join(" / ", bag.Page)}");
        await first.Expect<S.Chat>(token, packet => packet.Message.Contains("背包已整理。", StringComparison.Ordinal));
        await first.Expect<S.MoveItem>(token, packet => packet.Success && packet.From is 18 or 24 && packet.To < 18);
        await first.Until(() => first.Monsters.Values.Any(monster => monster.Name == "验收鸡"), token);
        await first.Call(guide, token);
        await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("ET-QUERY"));
        await first.Select(guide, "@EtMobs", token);
        var mobs = await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("ET-MONSTER-LOCATION"));
        Check.That(mobs.Page.Contains("ET-MONSTER-FOUND") && mobs.Page.Contains("ET-MONSTER-THRESHOLD") &&
            mobs.Page.Contains("ET-MONSTER-MISSING") && !mobs.Page.Contains("ET-MONSTER-FAIL"),
            $"地图怪物数量或坐标回包不符 {string.Join(" / ", mobs.Page)}");
        await first.Call(guide, token);
        await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("ET-QUERY"));
        await first.Select(guide, "@EtTime", token);
        var times = await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("ET-TIME"));
        Check.That(times.Page.Contains("ET-TIME-FORMATS") && times.Page.Contains("ET-TIME-REVERSED") &&
            times.Page.Contains("ET-TIME-NEGATIVE") && !times.Page.Contains("ET-TIME-FAIL"),
            $"时间查询脚本回包不符 {string.Join(" / ", times.Page)}");
        await first.Call(guide, token);
        await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("ET-QUERY"));
        await first.Select(guide, "@EtDelay", token);
        await first.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("ET-DELAY-READY"));
        await first.Expect<S.Chat>(token, packet => packet.Message.Contains("ET-DELAY-ARG:本次参数", StringComparison.Ordinal));
        await first.Expect<S.Chat>(token, packet => packet.Message.Contains("ET-DELAY-DONE", StringComparison.Ordinal));
        await first.Ping(token);
        Check.That(!first.HasBuffered<S.Chat>(packet => packet.Message.Contains("CANCELLED-ERROR", StringComparison.Ordinal)),
            "定时回调取消后仍执行");
        first.Dispose();
        second.Dispose();
        await lab.Stop();
        var saved = ReadAccounts(lab).Single(account => account.AccountID == "QaAccount001");
        var potions = saved.Characters.Single().Items.Where(item => item.ItemIndex == Fixture.Potion).ToArray();
        Check.That(potions is [{ Count: 3 }], "三瓶药水未按一格堆叠写入存档");
        return "两角色核对普通背包与堆叠、队伍、地图和怪物坐标、文本替换、称号移除、跨日和时间戳";
    }
}
