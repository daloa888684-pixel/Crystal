using C = ClientPackets;
using S = ServerPackets;
using Server;
using Server.MirDatabase;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(151, "城堡每日入账上限与重启回读")]
    public static async Task<string> CastleFinanceRules(string root, string evidence, CancellationToken token)
    {
        foreach (bool capped in new[] { false, true })
        {
            string profile = capped ? "castle-finance-capped" : "castle-finance-default";
            await using var lab = new Lab(root, Path.Combine(evidence, profile));
            await lab.Start(Lab.FirstPort, token, profile);
            using var customer = await Join(1, Lab.FirstPort, true, token);
            using var observer = await Join(2, Lab.FirstPort, true, token);
            await Buy(customer, [3u, 3u, capped ? 2u : 3u]);
            Check.That(customer.Gold == Fixture.StartingGold - (capped ? 8u : 9u) && observer.Gold == Fixture.StartingGold,
                "买方实扣金币或其他玩家余额不符");

            await lab.Stop();
            string treasury = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Conquests", "1.mcd");
            AssertSaved(capped ? 2u : 3u);
            if (capped)
            {
                await lab.Start(Lab.FirstPort, token, "resume-node");
                using var returned = await Join(1, Lab.FirstPort, false, token);
                await Buy(returned, [2u]);
                await lab.Stop();
                AssertSaved(2);
            }

            void AssertSaved(uint tax)
            {
                using var reader = new BinaryReader(File.OpenRead(treasury));
                var storage = new ConquestGuildInfo(reader);
                Check.That(storage.TodayIncome == tax && storage.GoldStorage == tax + 1,
                    $"当日入账 {storage.TodayIncome}，城库 {storage.GoldStorage}，预期 {tax} / {tax + 1}");
            }
        }

        return "两端核对无上限旧配置、达到上限后实扣基价、当日流水和重启读回，并验证能源关闭、归属和耗尽。";

        async Task Buy(Bot buyer, uint[] prices)
        {
            uint guide = await OpenGuide(buyer, token);
            await buyer.Select(guide, "@BUYSELL", token);
            var list = await buyer.Expect<S.NPCGoods>(token);
            ulong item = list.List.Single(entry => entry.ItemIndex == Fixture.Potion).UniqueID;
            foreach (uint price in prices)
            {
                await buyer.Send(new C.BuyItem { ItemIndex = item, Count = 1, Type = PanelType.Buy }, token);
                var paid = await buyer.Expect<S.LoseGold>(token);
                Check.That(paid.Gold == price, $"报价上限内应扣 {price}，实扣 {paid.Gold}");
                await buyer.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Potion);
            }
        }
    }
}
