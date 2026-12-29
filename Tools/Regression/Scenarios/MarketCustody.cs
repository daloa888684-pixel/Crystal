using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(123, "寄售成交与结款")]
    public static async Task<string> ConsignmentCustody(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "寄售资产"));
        await lab.Start(Lab.FirstPort, token, "market-assets");
        ulong sword;
        const uint price = 6000;
        using (var seller = await Join(1, Lab.FirstPort, true, token))
        using (var buyer = await Join(2, Lab.FirstPort, true, token))
        {
            sword = seller.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            await OpenMarket(seller, token);
            await seller.Send(new C.ConsignItem { UniqueID = sword, Price = 0, Type = MarketPanelType.Consign }, token);
            await seller.Expect<S.ConsignItem>(token, result => !result.Success && result.UniqueID == sword);
            await ListItem(seller, sword, price, MarketPanelType.Consign, token);

            ulong listing = await FindListing(buyer, sword, token);
            await buyer.Send(new C.MarketBuy { AuctionID = listing }, token);
            await buyer.Expect<S.MarketSuccess>(token);
            await buyer.Send(new C.MarketBuy { AuctionID = listing }, token);
            await buyer.Expect<S.MarketFail>(token);
            Check.That(buyer.Gold == Fixture.MarketGold - price && buyer.Bag.ContainsKey(sword),
                "寄售重试后的买家金币或装备不符");

            await seller.Send(new C.MarketGetBack { AuctionID = listing, Mode = MarketCollectionMode.Any }, token);
            await seller.Expect<S.MarketSuccess>(token);
            await seller.Send(new C.MarketGetBack { AuctionID = listing, Mode = MarketCollectionMode.Any }, token);
            await seller.Ping(token);
            Check.That(seller.HasBuffered<S.Chat>(p => p.Type == ChatType.Hint && p.Message.Contains(NetPrice(price).ToString("#,##0"))) &&
                !seller.HasBuffered<S.Chat>(p => p.Type == ChatType.Hint && p.Message.Contains(price.ToString("#,##0"))),
                "寄售提示与实收不符");
            Check.That(seller.Gold == Fixture.MarketGold - Globals.ConsignmentCost + NetPrice(price),
                "寄售结款未按一次销售计算");
        }

        await lab.Stop();
        var state = ReadAccounts(lab);
        Check.That(state.Sum(account => (long)account.Gold) ==
            2L * Fixture.MarketGold - Globals.ConsignmentCost - price + NetPrice(price) &&
            state.All(account => account.Credit == 0) &&
            state.SelectMany(account => account.Characters).SelectMany(role => role.Items).Count(item => item.UniqueID == sword) == 1 &&
            state[1].Characters.Single().Items.Any(item => item.UniqueID == sword), "寄售停服存档的币和装备不守恒");
        return "无效定价拒绝、上架只确认一次，重复购买和结款均未多扣或多发，装备编号归买家";
    }

    [Scenario(124, "拍卖竞价退款与结算")]
    public static async Task<string> AuctionCustody(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "拍卖资产"));
        await lab.Start(Lab.FirstPort, token, "market-assets");
        ulong sword;
        const uint price = 6000;
        const uint firstBid = 7000;
        const uint winningBid = 8000;
        using (var seller = await Join(1, Lab.FirstPort, true, token))
        using (var bidder = await Join(2, Lab.FirstPort, true, token))
        using (var winner = await Join(3, Lab.FirstPort, true, token))
        {
            sword = seller.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            await OpenMarket(seller, token);
            await ListItem(seller, sword, price, MarketPanelType.Auction, token);
            ulong listing = await FindListing(bidder, sword, token);
            await bidder.Send(new C.MarketBuy { AuctionID = listing, BidPrice = price - 1 }, token);
            await bidder.Expect<S.MarketFail>(token);
            await bidder.Send(new C.MarketBuy { AuctionID = listing, BidPrice = firstBid }, token);
            await bidder.Expect<S.MarketSuccess>(token);

            Check.That(await FindListing(winner, sword, token) == listing, "买家看到的拍卖编号不一致");
            await winner.Send(new C.MarketBuy { AuctionID = listing, BidPrice = winningBid }, token);
            await winner.Expect<S.MarketSuccess>(token);
            var refundMail = await bidder.Expect<S.ReceiveMail>(token, packet => packet.Mail.Any(mail => mail.Gold == firstBid));
            var refund = refundMail.Mail.Single(mail => mail.Gold == firstBid);
            await bidder.Send(new C.CollectParcel { MailID = refund.MailID }, token);
            await bidder.Expect<S.ParcelCollected>(token, result => result.Result == 1);
            await bidder.Send(new C.CollectParcel { MailID = refund.MailID }, token);
            await bidder.Ping(token);
            Check.That(bidder.Gold == Fixture.MarketGold, "退款邮件导致净余额变化");

            await seller.Send(new C.MarketSellNow { AuctionID = listing }, token);
            await seller.Expect<S.MarketSuccess>(token);
            var winMail = await winner.Expect<S.ReceiveMail>(token, packet =>
                packet.Mail.Any(mail => mail.Items.Any(item => item.UniqueID == sword)));
            var shipment = winMail.Mail.Single(mail => mail.Items.Any(item => item.UniqueID == sword));
            await winner.Send(new C.CollectParcel { MailID = shipment.MailID }, token);
            await winner.Expect<S.ParcelCollected>(token, result => result.Result == 1);
            await seller.Send(new C.MarketSellNow { AuctionID = listing }, token);
            await seller.Expect<S.MarketFail>(token);
            Check.That(seller.Gold == Fixture.MarketGold - Globals.AuctionCost + NetPrice(winningBid) &&
                winner.Gold == Fixture.MarketGold - winningBid && winner.Bag.ContainsKey(sword), "拍卖结算金额或道具错误");
        }

        await lab.Stop();
        var state = ReadAccounts(lab);
        Check.That(state.Sum(account => (long)account.Gold) ==
            3L * Fixture.MarketGold - Globals.AuctionCost - winningBid + NetPrice(winningBid) &&
            state.All(account => account.Credit == 0) &&
            state.SelectMany(account => account.Characters).SelectMany(role => role.Items).Count(item => item.UniqueID == sword) == 1 &&
            state[2].Characters.Single().Items.Any(item => item.UniqueID == sword), "拍卖停服存档的金币或装备归属不符");
        Check.That(state.SelectMany(account => account.Characters).SelectMany(role => role.Mail)
            .All(mail => mail.Collected && mail.Gold == 0 && mail.Items.Length == 0), "拍卖已领取邮件仍承载资产");
        return "不足起拍价被拒绝，竞价退款一次，卖家一次结算，胜方收到唯一装备，停服存档守恒";
    }

    private static uint NetPrice(uint price) => (uint)Math.Max(0, price - price * Globals.Commission);

    private static async Task<S.NPCMarket> OpenMarket(Bot player, CancellationToken token)
    {
        uint guide = await OpenGuide(player, token);
        await player.Select(guide, "@Market", token);
        return await player.Expect<S.NPCMarket>(token);
    }

    private static async Task<ulong> FindListing(Bot player, ulong sword, CancellationToken token)
    {
        var market = await OpenMarket(player, token);
        return market.Listings.Single(item => item.Item.UniqueID == sword).AuctionID;
    }

    private static async Task ListItem(Bot seller, ulong sword, uint asking, MarketPanelType type, CancellationToken token)
    {
        await seller.Send(new C.ConsignItem { UniqueID = sword, Price = asking, Type = type }, token);
        await seller.Expect<S.ConsignItem>(token, result => result.UniqueID == sword && result.Success);
        await seller.Ping(token);
        Check.That(!seller.HasBuffered<S.ConsignItem>(result => result.UniqueID == sword && result.Success),
            "一次上架返回了重复成功确认");
    }
}
