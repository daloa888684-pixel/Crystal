using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(145, "死亡保险只挡一次，金币按配置落地")]
    public static async Task<string> DeathProtection(string root, string evidence, CancellationToken token)
    {
        foreach (bool enabled in new[] { false, true })
        {
            string profile = enabled ? "death-protection" : "death-protection-default";
            await using var lab = new Lab(root, Path.Combine(evidence, profile));
            await lab.Start(Lab.FirstPort, token, profile);
            using var player = await Join(1, Lab.FirstPort, false, token);
            using var observer = await Join(2, Lab.FirstPort, false, token);
            uint npc = await OpenGuide(player, token);
            uint observerNpc = await OpenGuide(observer, token);

            await player.Select(npc, "@TestDeath", token);
            await player.Expect<S.Death>(token);
            if (enabled)
            {
                await player.Expect<S.Chat>(token, packet => packet.Message.Contains("死亡投保已生效", StringComparison.Ordinal));
                await observer.Expect<S.ObjectItem>(token, packet => packet.Name == "验收项链");
                await observer.Expect<S.ObjectGold>(token, packet => packet.Gold == 17);
            }
            await player.Ping(token);
            await observer.Ping(token);
            Check.That(!observer.HasBuffered<S.ObjectItem>(packet => packet.Name is "验收木剑" or "验收绑定手镯"),
                "投保装备或绑定装备发生掉落");
            Check.That(enabled || !observer.HasBuffered<S.ObjectGold>(_ => true), "旧配置产生额外金币");
            Check.That(player.Gold == (enabled ? 83u : 100u), "死亡后金币扣减不符");

            await observer.Select(observerNpc, "@TestNoDrop", token);
            await observer.Expect<S.Death>(token);
            await observer.Ping(token);
            Check.That(observer.Gold == 100 && !observer.HasBuffered<S.Chat>(packet =>
                packet.Message.Contains("死亡投保已生效", StringComparison.Ordinal)), "免掉落死亡触发了保险或金币扣减");

            await lab.Stop();
            var saved = ReadAccounts(lab);
            var first = saved.Single(account => account.AccountID == "QaAccount001");
            var second = saved.Single(account => account.AccountID == "QaAccount002");
            AssertInventory(first, enabled);
            AssertInventory(second, false);
        }

        return "双端及停服存档核对旧配置、红名装备保险仅扣一件、绑定保留、17 金币落地，以及脚本免掉落";

        static void AssertInventory(SavedAccount account, bool lost)
        {
            var items = account.Characters.Single().Items;
            Check.That(items.Any(item => item.ItemIndex == Fixture.Sword) && items.Any(item => item.ItemIndex == 32) &&
                items.Any(item => item.ItemIndex == 31) == !lost &&
                items.Where(item => item.ItemIndex == Fixture.Potion).Sum(item => item.Count) == (lost ? 1 : 2) &&
                account.Gold == (lost ? 83u : 100u), $"死亡后存档资产不符：{account.AccountID}");
        }
    }
}
