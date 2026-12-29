using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>脚本管摆摊（claude/gom-cmd5-life）。上架、下架、成交都走 PlayerObject.PersonalStall.cs 原来的代码。</summary>
public partial class PlayerObject
{
    internal int StallCount => Account.Auctions.Count(entry => IsStallItem(entry) && entry.SellerIndex == Info.Index);

    /// <returns>null = 改好了。</returns>
    internal string RenamePersonalStall(string title)
    {
        title = title.Trim();
        if (title.Length is < 1 or > 24 || title.Any(ch => !char.IsLetterOrDigit(ch) && ch is not (' ' or '-' or '_' or '【' or '】'))) return "店名要 1 到 24 个字，不能有特别的符号";
        return HasPersonalStall ? CharacterExtraStore.TrySetStallName(Info, title, rename: true) : "还没有个人商店，先用 CREATEMYSHOP 建";
    }

    internal void ShowStalls(bool mine)
    {
        if (mine) { ShowPersonalStall(Info, 1); return; }
        var stalls = Envir.Auctions.Where(IsStallItem).GroupBy(entry => entry.SellerInfo).Where(group => group.Key is { Deleted: false } && CharacterExtraStore.Get(group.Key).PersonalStallOpen).Take(20).ToArray();
        if (stalls.Length == 0) { StallNotice("现在没有人开着店。"); return; }
        foreach (var stall in stalls) StallNotice($"{stall.Key.Name}　{CharacterExtraStore.Get(stall.Key).PersonalStallName}　{stall.Count()} 件，用 @摆摊 查看 {stall.Key.Name}");
    }

    /// <summary>按名字上架几个。背包里要有一堆够数的，多出来的留在背包。</summary>
    internal bool StallAdd(string name, ushort count, uint price)
    {
        var matching = Info.Inventory.Where(entry => entry?.Info != null &&
            (entry.Info.Name == name || entry.Info.FriendlyName == name) && entry.Count >= count);
        var item = matching.FirstOrDefault(CanListMarketItem);
        if (item == null)
        {
            StallNotice(matching.Any(WearBound) ? WearBoundNotice : $"背包里没有够 {count} 个能卖的「{name}」。");
            return false;
        }
        return ListPersonalStallItem(item.UniqueID, price, count);
    }

    internal bool StallRemove(string name, ushort count, bool destroy)
    {
        var listing = Account.Auctions.FirstOrDefault(entry => IsStallItem(entry) && entry.SellerIndex == Info.Index && entry.Item.Count == count && (entry.Item.Info.Name == name || entry.Item.Info.FriendlyName == name));
        if (listing == null) { StallNotice($"摊位上没有 {count} 个一份的「{name}」。"); return false; }
        return UnlistPersonalStallItem(listing.AuctionID, destroy);
    }
}
