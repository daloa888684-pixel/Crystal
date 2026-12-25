using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(125, "商城限量与币额结算")]
    public static async Task<string> ShopCustody(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "商城资产"));
        await lab.Start(Lab.FirstPort, token, "shop-assets");
        ulong goldItem;
        ulong creditItem;
        const int listing = 1;
        const uint goldPrice = 31;
        const uint creditPrice = 11;
        using (var goldBuyer = await Join(1, Lab.FirstPort, true, token))
        using (var creditBuyer = await Join(2, Lab.FirstPort, true, token))
        {
            await creditBuyer.Send(new C.GameshopBuy { GIndex = listing, Quantity = 1, PType = 0 }, token);
            await creditBuyer.Ping(token);
            Check.That(creditBuyer.Gold == Fixture.StartingGold && creditBuyer.Credit == 0 &&
                creditBuyer.Bag.Values.Count(item => item.ItemIndex == Fixture.Potion) == 1, "余额不足时发放了商城商品");
            uint guide = await OpenGuide(creditBuyer, token);
            await ScriptMessage(creditBuyer, guide, "@GiftSeed", "QA-GIFT-SEED", token);
            await creditBuyer.Until(() => creditBuyer.Credit == 40, token);

            await goldBuyer.Send(new C.GameshopBuy { GIndex = listing, Quantity = 0, PType = 1 }, token);
            await goldBuyer.Send(new C.GameshopBuy { GIndex = listing, Quantity = 1, PType = -1 }, token);
            await goldBuyer.Ping(token);
            Check.That(goldBuyer.Gold == Fixture.StartingGold && goldBuyer.Credit == 0 &&
                goldBuyer.Bag.Values.Count(item => item.ItemIndex == Fixture.Potion) == 1, "无效规格改变了商城买家的资产");

            await goldBuyer.Send(new C.GameshopBuy { GIndex = listing, Quantity = 1, PType = 1 }, token);
            goldItem = (await goldBuyer.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Potion)).Item.UniqueID;
            await goldBuyer.Expect<S.GameShopStock>(token, packet => packet.GIndex == listing && packet.StockLevel == 1);
            await creditBuyer.Send(new C.GameshopBuy { GIndex = listing, Quantity = 1, PType = 0 }, token);
            creditItem = (await creditBuyer.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Potion)).Item.UniqueID;
            await creditBuyer.Expect<S.GameShopStock>(token, packet => packet.GIndex == listing && packet.StockLevel == 0);

            await creditBuyer.Send(new C.GameshopBuy { GIndex = listing, Quantity = 1, PType = 0 }, token);
            await creditBuyer.Ping(token);
            Check.That(goldItem != creditItem && goldBuyer.Gold == Fixture.StartingGold - goldPrice && goldBuyer.Credit == 0 &&
                creditBuyer.Gold == Fixture.StartingGold && creditBuyer.Credit == 40 - creditPrice &&
                creditBuyer.Bag.Values.Count(item => item.ItemIndex == Fixture.Potion) == 2, "商城售罄重试后实物或两种币余额不符");
        }
        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using (var reopened = await Join(1, Lab.FirstPort, false, token))
        {
            await reopened.Send(new C.GameshopBuy { GIndex = listing, Quantity = 1, PType = 1 }, token);
            await reopened.Expect<S.GameShopStock>(token, packet => packet.GIndex == listing && packet.StockLevel == 0);
            await reopened.Ping(token);
            Check.That(reopened.Gold == Fixture.StartingGold - goldPrice && reopened.Bag.ContainsKey(goldItem),
                "商城库存重启回读后再次结算");
        }
        await lab.Stop();
        var state = ReadAccounts(lab);
        var left = state[0].Characters.Single().Items;
        var right = state[1].Characters.Single().Items;
        var all = left.Concat(right).ToArray();
        Check.That(state.Sum(account => (long)account.Gold) == 2L * Fixture.StartingGold - goldPrice &&
            state.Sum(account => (long)account.Credit) == 40 - creditPrice &&
            left.Count(item => item.UniqueID == goldItem) == 1 && right.Count(item => item.UniqueID == creditItem) == 1 &&
            all.Select(item => item.UniqueID).Distinct().Count() == all.Length &&
            all.Count(item => item.ItemIndex == Fixture.Potion) == 4, "商城重启停服存档不守恒");
        return "无效数量、币种和余额不足均拒绝；两种币各成功结算一次，售罄重试与重启后资产不变";
    }
}
