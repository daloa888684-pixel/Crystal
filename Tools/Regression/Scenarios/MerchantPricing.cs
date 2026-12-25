using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(146, "NPC 金币买卖倍率和旧配置报价")]
    public static async Task<string> MerchantPricing(string root, string evidence, CancellationToken token)
    {
        foreach (bool changed in new[] { false, true })
        {
            string profile = changed ? "merchant-pricing" : "merchant-pricing-default";
            await using var lab = new Lab(root, Path.Combine(evidence, profile));
            await lab.Start(Lab.FirstPort, token, profile);
            using var player = await Join(1, Lab.FirstPort, true, token);
            using var observer = await Join(2, Lab.FirstPort, true, token);
            var sword = player.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword);
            sword.Info = player.Items[Fixture.Sword];
            uint originalSale = sword.Price() / 2;
            Check.That(originalSale > 0, "验收木剑缺少基础回收价格");
            uint npc = await OpenGuide(player, token);
            await player.Select(npc, "@BUYSELL", token);
            var goods = await player.Expect<S.NPCGoods>(token);
            uint percent = changed ? 200u : 100u;
            var sell = await player.Expect<S.NPCSell>(token);
            Check.That(goods.Rate == percent / 100F && sell.PricePercent == percent, "买卖报价倍率不一致");

            var potion = goods.List.Single(item => item.ItemIndex == Fixture.Potion);
            uint buyCost = changed ? 4u : 2u;
            await player.Send(new C.BuyItem { Count = 1, ItemIndex = potion.UniqueID, Type = PanelType.Buy }, token);
            await player.Expect<S.LoseGold>(token, packet => packet.Gold == buyCost);
            await player.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Potion);
            await player.Send(new C.SellItem { Count = 1, UniqueID = sword.UniqueID }, token);
            await player.Expect<S.SellItem>(token, packet => packet.UniqueID == sword.UniqueID && packet.Success);
            uint sale = changed ? originalSale * 2 : originalSale;
            await player.Expect<S.GainedGold>(token, packet => packet.Gold == sale);

            await player.Send(new C.SellItem { Count = 1, UniqueID = sword.UniqueID }, token);
            await player.Expect<S.SellItem>(token, packet => packet.UniqueID == sword.UniqueID && !packet.Success);
            await player.Ping(token);
            await observer.Ping(token);
            uint expected = Fixture.StartingGold - buyCost + sale;
            Check.That(player.Gold == expected && observer.Gold == Fixture.StartingGold, "NPC 买卖余额或旁观者余额异常");
            await lab.Stop();
            var account = ReadAccounts(lab).Single(entry => entry.AccountID == "QaAccount001");
            Check.That(account.Gold == expected && account.Characters.Single().Items.All(item => item.UniqueID != sword.UniqueID),
                "存档未保留金币或重复保留已售武器");
        }

        return "双账号实测旧配置 100%、自定义 200% 的报价、成交、重复卖出、配置回读及停服存档";
    }
}
