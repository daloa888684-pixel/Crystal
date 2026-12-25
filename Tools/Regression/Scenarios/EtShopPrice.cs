using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(147, "ET 商城折扣、固定价商品和成交回调")]
    public static async Task<string> EtShopPrice(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "商城折扣"));
        await lab.Start(Lab.FirstPort, token, "et-shop-price");
        using var customer = await Join(1, Lab.FirstPort, true, token, C.ClientVersion.ShopQuoteUiVersion);
        using var observer = await Join(2, Lab.FirstPort, true, token);
        await ExpectQuote(customer, 1, 31, 11);
        await ExpectQuote(customer, 2, 33, 13);
        await ExpectQuote(observer, 1, 31, 11);

        uint npc = await OpenGuide(customer, token);
        await customer.Select(npc, "@Half", token);
        await ExpectQuote(customer, 1, 16, 6);
        await ExpectQuote(customer, 2, 33, 13);
        await customer.Select(await OpenGuide(customer, token), "@Invalid", token);
        await customer.Send(new C.GameshopBuy { GIndex = 1, Quantity = 1, PType = 1 }, token);
        await customer.Expect<S.LoseGold>(token, packet => packet.Gold == 16);
        await customer.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Potion);
        var firstCallback = await customer.Expect<S.Chat>(token, packet => packet.Message.StartsWith("QA-SHOP-", StringComparison.Ordinal));
        Check.That(firstCallback.Message == "QA-SHOP-验收药水", $"首笔商城回调字段不符：{firstCallback.Message}");

        await customer.Send(new C.GameshopBuy { GIndex = 2, Quantity = 1, PType = 1 }, token);
        await customer.Expect<S.LoseGold>(token, packet => packet.Gold == 33);
        await customer.Expect<S.Chat>(token, packet => packet.Message == "QA-SHOP-验收木剑");
        await customer.Select(await OpenGuide(customer, token), "@Reset", token);
        await ExpectQuote(customer, 1, 31, 11);

        await observer.Select(await OpenGuide(observer, token), "@Half", token);
        await observer.Send(new C.GameshopBuy { GIndex = 1, Quantity = 1, PType = 1 }, token);
        await observer.Expect<S.LoseGold>(token, packet => packet.Gold == 31);
        await observer.Expect<S.Chat>(token, packet => packet.Message == "QA-SHOP-验收药水");
        await observer.Send(new C.GameshopBuy { GIndex = 1, Quantity = 1, PType = 1 }, token);
        await observer.Ping(token);
        Check.That(!observer.HasBuffered<S.Chat>(packet => packet.Message.StartsWith("QA-SHOP-", StringComparison.Ordinal)),
            "售罄失败还执行了成交回调");
        Check.That(customer.Gold == Fixture.StartingGold - 16 - 33 && observer.Gold == Fixture.StartingGold - 31,
            "商城折扣影响了其他角色或改变库存失败结算");

        return "验证 50% 私人报价、固定价商品、恢复原价、老客户端、库存失败及 ET 成交商品名回调";

        Task<S.GameShopInfo> ExpectQuote(Bot bot, int id, uint gold, uint credit) =>
            bot.Expect<S.GameShopInfo>(token, packet =>
                packet.Item.GIndex == id && packet.Item.GoldPrice == gold && packet.Item.CreditPrice == credit);
    }
}
