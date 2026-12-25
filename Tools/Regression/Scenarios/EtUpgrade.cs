using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(162, "ET 强化拦截、成功、归零与破碎回调")]
    public static async Task<string> EtUpgrade(string root, string evidence, CancellationToken token)
    {
        foreach (bool broken in new[] { false, true })
        {
            string profile = broken ? "et-upgrade-break" : "et-upgrade-reset";
            await using var lab = new Lab(root, Path.Combine(evidence, profile));
            await lab.Start(Lab.FirstPort, token, profile);
            using var first = await Join(1, Lab.FirstPort, true, token);
            using var observer = await Join(2, Lab.FirstPort, true, token);
            var item = first.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword);
            var material = first.Bag.Values.Single(item => item.ItemIndex == Fixture.Potion);
            uint npc = await OpenGuide(first, token);
            await ScriptMessage(first, npc, "@Outside", "QA-ET-UPGRADE-OUTSIDE-CLEAN", token);
            npc = await OpenGuide(first, token);
            await ScriptMessage(first, npc, "@Block", "QA-ET-UPGRADE-BLOCK", token);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                await TryUpgrade(StrengthenResultType.Error, 0);
                await Notice("QA-ET-UPGRADE-DENIED-1");
            }
            Check.That(first.Gold == Fixture.StartingGold && first.Bag.ContainsKey(material.UniqueID) &&
                first.Bag[item.UniqueID].StrengthenLevel == 0, "脚本拦截扣了材料或改变了强化等级");

            npc = await OpenGuide(first, token);
            await ScriptMessage(first, npc, "@Allow", "QA-ET-UPGRADE-ALLOW", token);
            await TryUpgrade(StrengthenResultType.Success, 1);
            await Notice("QA-ET-UPGRADE-SUCCESS-验收木剑-0-1");
            await Notice("QA-ET-UPGRADE-SLOT-OK");
            Check.That(first.Gold == Fixture.StartingGold - 7 && !first.Bag.ContainsKey(material.UniqueID) &&
                first.Bag[item.UniqueID].StrengthenLevel == 1, "成功未按配置扣一次费用并提高等级");

            var outcome = broken ? StrengthenResultType.FailBreak : StrengthenResultType.FailReset;
            await TryUpgrade(outcome, 0);
            await Notice($"QA-ET-UPGRADE-FAIL-{outcome}-1-0");
            if (broken) await Notice($"QA-ET-UPGRADE-BROKEN-{item.UniqueID}");
            await Notice("QA-ET-UPGRADE-SLOT-FAIL");
            if (!broken) await Notice("QA-ET-UPGRADE-SLOT-CLEAR");
            await first.Ping(token);
            Check.That(first.Gold == Fixture.StartingGold - 18 && (broken
                ? !first.Bag.ContainsKey(item.UniqueID)
                : first.Bag.TryGetValue(item.UniqueID, out var kept) && kept.StrengthenLevel == 0),
                "强化失败未按配置归零或删除原物");
            Check.That(!first.HasBuffered<S.Chat>(chat => chat.Message.StartsWith(broken ? "QA-ET-UPGRADE-SLOT-CLEAR" :
                "QA-ET-UPGRADE-BROKEN", StringComparison.Ordinal)), "归零和破碎事件没有分开");
            await observer.Ping(token);
            Check.That(!observer.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("QA-ET-UPGRADE-", StringComparison.Ordinal)),
                "强化事件发给了其他玩家");

            async Task TryUpgrade(StrengthenResultType result, byte level)
            {
                await first.Send(new C.StrengthenItem { UniqueID = item.UniqueID }, token);
                await first.Expect<S.StrengthenResult>(token, packet =>
                    packet.UniqueID == item.UniqueID && packet.Result == result && packet.Level == level);
            }

            Task<S.Chat> Notice(string message) => first.Expect<S.Chat>(token, packet => packet.Message == message);
        }

        return "双角色隔离验证强化前拒绝保持金币、材料和装备，实际成功、属性归零、装备破碎和武器位置页各按结果触发";
    }
}
