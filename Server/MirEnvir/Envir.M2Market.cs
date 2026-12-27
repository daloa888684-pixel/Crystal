using Server.MirDatabase;

namespace Server.MirEnvir;

public partial class Envir
{
    private AuctionInfo OpenListing(ulong id)
    {
        // 点按钮到执行之间可能已经成交、下架或被取走。
        var listing = Auctions.FirstOrDefault(entry => entry.AuctionID == id);
        return listing is { Sold: false, Expired: false } ? listing : throw new InvalidOperationException("这一单已经成交或下架，请刷新后再看。");
    }

    private void TakeOffListing(AuctionInfo listing)
    {
        Auctions.Remove(listing);
        listing.SellerInfo?.AccountInfo?.Auctions.Remove(listing);
    }

    /// <summary>M2 里让一单提前到期。寄售和拍卖等卖家自己来取，个人摊位没有到期这一步，直接寄回去。</summary>
    public void ExpireListing(ulong id)
    {
        var listing = OpenListing(id);
        if (listing.ItemType != MarketItemType.PersonalStall)
        {
            listing.Expired = true;
            return;
        }
        if (listing.SellerInfo == null) throw new InvalidOperationException("找不到卖家，没有动这一单。");
        MailCharacter(listing.SellerInfo, item: listing.Item, customMessage: $"{listing.Item.FriendlyName} 已由管理员下架，随信退回。");
        TakeOffListing(listing);
    }

    /// <summary>M2 里删掉一单，东西不还给卖家。已经有人出价的，把钱退给出价的人。</summary>
    public void DeleteListing(ulong id, string reason)
    {
        var listing = OpenListing(id);
        // 先把信寄出去再撤单，寄不成时单子还在。
        if (listing.CurrentBuyerInfo != null)
            MailCharacter(listing.CurrentBuyerInfo, gold: listing.CurrentBid, customMessage: $"{listing.Item.FriendlyName} 的拍卖已被管理员取消，出价 {listing.CurrentBid:N0} 金币退回。");
        TakeOffListing(listing);
        if (!string.IsNullOrWhiteSpace(reason)) listing.SellerInfo?.Player?.ReceiveChat(reason.Trim(), ChatType.Announcement);
    }
}
