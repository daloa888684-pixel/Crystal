using Server.MirDatabase;
using Server.MirObjects;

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

    private void RefundListingBid(AuctionInfo listing)
    {
        if (listing.CurrentBuyerInfo == null) return;
        MailCharacter(listing.CurrentBuyerInfo, gold: listing.CurrentBid, customMessage: $"{listing.Item.FriendlyName} 的拍卖已被管理员取消，出价 {listing.CurrentBid:N0} 金币退回。");
        // 退款信寄出后再清掉出价。旧单还留着买家，卖家取回时照常退。
        (listing.CurrentBuyerInfo, listing.CurrentBuyerIndex, listing.CurrentBid) = (null, 0, listing.Price);
    }

    /// <summary>M2 里让一单提前到期。寄售和拍卖等卖家自己来取，个人摊位没有到期这一步，直接寄回去。</summary>
    public void ExpireListing(ulong id)
    {
        var listing = OpenListing(id);
        if (listing.ItemType != MarketItemType.PersonalStall)
        {
            if (listing.ItemType == MarketItemType.Auction) RefundListingBid(listing);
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
        RefundListingBid(listing);
        TakeOffListing(listing);
        if (!string.IsNullOrWhiteSpace(reason)) listing.SellerInfo?.Player?.ReceiveChat(reason.Trim(), ChatType.Announcement);
    }

    /// <summary>M2 里把一个人移出行会。最后一个会长不能移，不然行会没人能管，领地和跨服也要用到会长。</summary>
    public void RemoveGuildMember(GuildObject guild, string name)
    {
        if (!Guilds.Contains(guild)) throw new InvalidOperationException("这个行会已经不在了。");
        var rank = guild.FindRank(name) ?? throw new InvalidOperationException($"{name} 已经不在这个行会里。");
        if (guild.Ranks.IndexOf(rank) == 0 && rank.Members.Count < 2)
            throw new InvalidOperationException($"{name} 是唯一的会长，不能移出。先让行会换一个会长，或者由会长自己解散行会。");
        guild.DeleteMember(name);
    }

    /// <summary>M2 里改行会公告，行数和每行字数跟游戏里一样。</summary>
    public void ChangeGuildNotice(GuildObject guild, List<string> notice)
    {
        if (!Guilds.Contains(guild)) throw new InvalidOperationException("这个行会已经不在了。");
        if (notice.Count > Globals.MaxGuildNoticeLines) throw new InvalidOperationException($"行会公告最多 {Globals.MaxGuildNoticeLines} 行。");
        if (notice.Any(row => row.Length > Globals.MaxGuildNoticeLineLength))
            throw new InvalidOperationException($"行会公告每行最多 {Globals.MaxGuildNoticeLineLength} 字，请分行后再保存。");
        guild.NewNotice(notice);
    }
}
