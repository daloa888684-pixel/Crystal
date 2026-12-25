using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    internal bool ProcessPersonalStall(string[] parts)
    {
        if (!parts[0].Equals("PERSONALSTALL", StringComparison.OrdinalIgnoreCase) && parts[0] != "摆摊") return false;
        if (!CanOperatePersonalStall()) return true;

        switch (parts.Length > 1 ? parts[1].ToUpperInvariant() : string.Empty)
        {
            case "OPEN":
            case "开张":
                SetPersonalStallOpen(true);
                break;
            case "CLOSE":
            case "收摊":
                SetPersonalStallOpen(false);
                break;
            case "TOGGLE":
            case "切换":
                if (!ScriptTriggers.OnEtStallEvent(this, "ShopStall")) TogglePersonalStall();
                break;
            case "CREATE" or "建店" when parts.Length > 2:
                CreatePersonalStall(string.Join(" ", parts.Skip(2)));
                break;
            case "BAG":
            case "背包":
                ShowStallBag(StallPage(parts, 2));
                break;
            case "VIEW":
            case "查看":
                var owner = parts.Length > 2 ? Envir.GetCharacterInfo(parts[2]) : Info;
                ShowPersonalStall(owner, StallPage(parts, 3));
                break;
            case "LIST" or "上架" when parts.Length == 4 && ulong.TryParse(parts[2], out ulong itemId) &&
                uint.TryParse(parts[3], out uint price):
                ListPersonalStallItem(itemId, price);
                break;
            case "UNLIST" or "下架" when parts.Length == 3 && ulong.TryParse(parts[2], out ulong unlist):
                UnlistPersonalStallItem(unlist);
                break;
            case "BUY" or "购买" when parts.Length == 3 && ulong.TryParse(parts[2], out ulong buy):
                BuyPersonalStallItem(buy);
                break;
            default:
                StallNotice("@摆摊 开张 / 收摊 / 切换 / 建店 店名 / 背包 [页] / 查看 [店主] [页] / 上架 物品编号 金币 / 下架 挂单号 / 购买 挂单号");
                break;
        }
        return true;
    }

    internal bool HasPersonalStall =>
        Extra.PersonalStallName != null || Extra.PersonalStallOpen ||
        Account.Auctions.Any(item => IsStallItem(item) && item.SellerIndex == Info.Index);

    internal bool PersonalStallIsOpen => Extra.PersonalStallOpen;

    internal void CreatePersonalStall(string title)
    {
        if (!CanOperatePersonalStall()) return;

        title = title.Trim();
        string failure = title.Length is < 1 or > 24 ||
            title.Any(ch => !char.IsLetterOrDigit(ch) && ch is not (' ' or '-' or '_'))
            ? "店名需为 1–24 个字符，可用文字、数字、空格、连字符和下划线。"
            : CharacterExtraStore.TrySetStallName(Info, title);
        if (failure != null)
        {
            StallNotice(failure);
            ScriptTriggers.OnEtStallEvent(this, "CreateMyShopFail", title);
            return;
        }

        StallNotice($"个人商店「{title}」已创建。");
        ScriptTriggers.OnEtStallEvent(this, "CreateMyShopOK", title);
    }

    internal void TogglePersonalStall()
    {
        if (!CanOperatePersonalStall()) return;
        if (!HasPersonalStall)
        {
            StallNotice("请先创建个人商店。");
            return;
        }
        SetPersonalStallOpen(!PersonalStallIsOpen);
    }

    private bool CanOperatePersonalStall()
    {
        if (CrossSiege.IsCenter)
        {
            StallNotice("请返回原区操作个人摊位。");
            return false;
        }
        if (!Dead) return true;
        StallNotice("死亡状态不能操作摊位。");
        return false;
    }

    private void SetPersonalStallOpen(bool open)
    {
        if (open || HasPersonalStall) Extra.PersonalStallName ??= string.Empty;
        Extra.PersonalStallOpen = open;
        StallNotice(open ? "摊位已开张。" : "已收摊，未售物品可下架取回。");
    }

    private static int StallPage(string[] words, int index) =>
        words.Length > index && int.TryParse(words[index], out int parsed) ? Math.Clamp(parsed, 1, 20) : 1;

    private void StallNotice(string message) => ReceiveChat(message, ChatType.System);

    private static bool IsStallItem(AuctionInfo listing) =>
        listing is { ItemType: MarketItemType.PersonalStall, Item: not null, Sold: false, Expired: false };

    private void ShowStallBag(int page)
    {
        var items = Info.Inventory.Where(item => item?.Info != null).Skip((page - 1) * 10).Take(10).ToArray();
        if (items.Length == 0)
        {
            StallNotice("这一页没有可查看的背包物品。");
            return;
        }
        foreach (var item in items)
            StallNotice($"物品编号 {item.UniqueID}：{item.FriendlyName} ×{item.Count}");
    }

    private void ShowPersonalStall(CharacterInfo owner, int page)
    {
        if (owner?.AccountInfo == null || owner.Deleted ||
            owner != Info && !CharacterExtraStore.Get(owner).PersonalStallOpen)
        {
            StallNotice("摊位未开放。");
            return;
        }

        if (owner == Info && !HasPersonalStall)
            ScriptTriggers.OnEtStallEvent(this, "QueryMyShopFail");

        var listings = owner.AccountInfo.Auctions.Where(item => IsStallItem(item) && item.SellerIndex == owner.Index)
            .Skip((page - 1) * 10).Take(10).ToArray();
        if (listings.Length == 0)
        {
            StallNotice("这一页没有挂单。");
            return;
        }
        foreach (var listing in listings)
            StallNotice($"挂单 {listing.AuctionID}：{listing.Item.FriendlyName} ×{listing.Item.Count}，{listing.Price:N0} 金币");
    }

    private void ListPersonalStallItem(ulong id, uint price)
    {
        if (!Extra.PersonalStallOpen || price == 0)
        {
            StallNotice("请先开张并填写正数金币价格。");
            return;
        }
        if (Account.Auctions.Count(IsStallItem) >= PersonalStallRules.MaximumListings)
        {
            StallNotice("已到摊位挂单上限。");
            return;
        }

        int slot = Array.FindIndex(Info.Inventory, item => item != null && item.UniqueID == id);
        if (slot < 0 || !CanListMarketItem(Info.Inventory[slot]))
        {
            StallNotice("物品不在背包或禁止交易。");
            return;
        }

        UserItem item = Info.Inventory[slot];
        var listing = new AuctionInfo(Info, item, price, MarketItemType.PersonalStall);
        Account.Auctions.AddLast(listing);
        Envir.Auctions.AddFirst(listing);
        Info.Inventory[slot] = null;
        Enqueue(new S.DeleteItem { UniqueID = id, Count = item.Count });
        RefreshBagWeight();
        StallNotice($"摊位上架成功，挂单 {listing.AuctionID}。");
    }

    private void UnlistPersonalStallItem(ulong id)
    {
        var listing = Account.Auctions.FirstOrDefault(entry => IsStallItem(entry) && entry.AuctionID == id && entry.SellerIndex == Info.Index);
        if (listing == null)
        {
            StallNotice("没有可取回的本人挂单。");
            return;
        }
        if (!ReceiveDelivery([listing.Item])) return;

        Account.Auctions.Remove(listing);
        Envir.Auctions.Remove(listing);
        StallNotice("挂单已下架，物品已退回。");
    }

    private void BuyPersonalStallItem(ulong id)
    {
        var listing = Envir.Auctions.FirstOrDefault(entry => entry.AuctionID == id && IsStallItem(entry));
        var seller = listing?.SellerInfo;
        var sellerAccount = seller?.AccountInfo;
        if (sellerAccount == null || sellerAccount == Account || seller.Deleted ||
            !sellerAccount.Auctions.Contains(listing) || !CharacterExtraStore.Get(seller).PersonalStallOpen)
        {
            StallNotice("挂单已撤销、售出或摊位未开放。");
            return;
        }
        if (listing.Price > Account.Gold)
        {
            StallNotice("金币不足。");
            return;
        }

        uint fee = (uint)((ulong)listing.Price * (uint)PersonalStallRules.CommissionPercent / 100);
        uint earnings = listing.Price - fee;
        if (earnings > uint.MaxValue - sellerAccount.Gold)
        {
            StallNotice("卖家金币余额已达上限，交易取消。");
            return;
        }

        if (!ReceiveDelivery([listing.Item])) return;

        Account.Gold -= listing.Price;
        sellerAccount.Gold += earnings;
        sellerAccount.Auctions.Remove(listing);
        Envir.Auctions.Remove(listing);
        Enqueue(new S.LoseGold { Gold = listing.Price });
        var onlineSeller = sellerAccount.Characters.Select(role => role.Player).FirstOrDefault(role => role?.Node != null);
        onlineSeller?.Enqueue(new S.GainedGold { Gold = earnings });
        MessageQueue.Enqueue($"摊位成交 {id}：{seller.Name} → {Name}，物品 {listing.Item.UniqueID}，金币 {listing.Price}，手续费 {fee}。");
        onlineSeller?.StallNotice($"摊位成交 {listing.Item.FriendlyName}，入账 {earnings:N0} 金币，手续费 {fee:N0}。");
        StallNotice($"摊位购买成功，支付 {listing.Price:N0} 金币。");
    }
}
