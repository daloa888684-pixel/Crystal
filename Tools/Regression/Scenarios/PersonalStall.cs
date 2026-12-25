using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(152, "个人摊位金币手续费与离线结算一次")]
    public static async Task<string> PersonalStall(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "个人摊位"));
        await lab.Start(Lab.FirstPort, token);
        ulong itemId;
        ulong listingId;
        var chatBurst = new Dictionary<Bot, int>();
        using (var seller = await Join(1, Lab.FirstPort, true, token))
        using (var buyer = await Join(2, Lab.FirstPort, true, token))
        {
            itemId = seller.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            await Command(seller, "OPEN", "摊位已开张");
            await Command(seller, $"LIST {itemId} 0", "正数金币");
            var expensive = await Command(seller, $"LIST {itemId} 1200", "摊位上架成功");
            ulong expensiveId = ListingId(expensive);
            await Command(buyer, $"BUY {expensiveId}", "金币不足");
            await Command(seller, $"UNLIST {expensiveId}", "物品已退回");
            Check.That(seller.Bag.Values.Count(item => item.UniqueID == itemId) == 1 &&
                buyer.Gold == Fixture.StartingGold, "余额不足后的挂单取回未保留原资产");
            var listed = await Command(seller, $"LIST {itemId} 300", "摊位上架成功");
            listingId = ListingId(listed);
            await Command(seller, "VIEW", $"挂单 {listingId}");
            await Command(seller, $"LIST {itemId} 300", "物品不在背包");
            await Command(seller, "CLOSE", "已收摊");
            await Command(buyer, $"BUY {listingId}", "摊位未开放");
            Check.That(buyer.Gold == Fixture.StartingGold, "收摊后购买仍被扣款");
            await Command(seller, "OPEN", "摊位已开张");
        }

        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using (var buyer = await Join(2, Lab.FirstPort, false, token))
        {
            await Command(buyer, "VIEW QaRole001", $"挂单 {listingId}");
            await Command(buyer, $"BUY {listingId}", "摊位购买成功");
            await Command(buyer, "VIEW QaRole001", "这一页没有挂单");
            await Command(buyer, $"BUY {listingId}", "挂单已撤销、售出");
            Check.That(buyer.Gold == Fixture.StartingGold - 300 &&
                buyer.Bag.Values.Count(item => item.UniqueID == itemId) == 1, "买方扣款或物品编号不符");
        }

        await lab.Stop();
        var saved = ReadAccounts(lab);
        var sellerAccount = saved.Single(account => account.AccountID == "QaAccount001");
        var buyerAccount = saved.Single(account => account.AccountID == "QaAccount002");
        Check.That(sellerAccount.Gold == Fixture.StartingGold + 285 && buyerAccount.Gold == Fixture.StartingGold - 300,
            "卖家离线手续费或买家付款金额不符");
        Check.That(saved.SelectMany(account => account.Characters.SelectMany(character => character.Items))
            .Count(item => item.UniqueID == itemId) == 1 &&
            buyerAccount.Characters.Single().Items.Any(item => item.UniqueID == itemId),
            "物品唯一编号未随成交仅写入买方");
        return "双账号验证开张、收摊、非法价格、离线重启、5%卖家手续费和重复购买防重";

        static ulong ListingId(S.Chat response)
        {
            string suffix = response.Message[(response.Message.LastIndexOf(' ') + 1)..].TrimEnd('。');
            Check.That(ulong.TryParse(suffix, out ulong id), "上架回包缺少挂单编号");
            return id;
        }

        async Task<S.Chat> Command(Bot bot, string arguments, string expected)
        {
            int sent = chatBurst.GetValueOrDefault(bot);
            if (sent >= 5)
            {
                await Task.Delay(2100, token);
                sent = 0;
            }
            chatBurst[bot] = sent + 1;
            await bot.Chat("@PERSONALSTALL " + arguments, token);
            return await bot.Expect<S.Chat>(token, packet => packet.Message.Contains(expected, StringComparison.Ordinal));
        }
    }
}
