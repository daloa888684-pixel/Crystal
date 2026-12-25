using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(128, "仓库密码、重启和解锁")]
    public static async Task<string> StoragePasswordCustody(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "仓库密码"));
        await lab.Start(Lab.FirstPort, token);
        const string password = "QaStorage723";
        int originalSlot;
        ulong sword;
        using (var owner = await Join(1, Lab.FirstPort, true, token))
        {
            sword = owner.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            originalSlot = Array.FindIndex(owner.InitialInventory, item => item?.UniqueID == sword);
            Check.That(originalSlot >= 0, "未找到木剑所在格");
            await OpenStorage(owner, token);
            await owner.Send(new C.StoreItem { From = originalSlot, To = 0 }, token);
            await owner.Expect<S.StoreItem>(token, result => result.Success && result.To == 0);
            await owner.Send(new C.SetStoragePassword { NewPassword = password }, token);
            await owner.Expect<S.StoragePasswordResult>(token, result => result.Result == 4 && result.HasPassword);
        }

        await lab.Stop();
        Check.That(ReadAccounts(lab).Single().Storage.Single().UniqueID == sword, "上锁前的木剑未留在仓库");
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using (var owner = await Join(1, Lab.FirstPort, false, token))
        {
            uint guide = await OpenGuide(owner, token);
            await owner.Select(guide, "@Storage", token);
            await owner.Expect<S.NPCStorage>(token);

            await owner.Send(new C.TakeBackItem { From = 0, To = originalSlot }, token);
            await owner.Expect<S.TakeBackItem>(token, result => !result.Success);
            await owner.Send(new C.UnlockStorage { Password = "QaStorage724" }, token);
            await owner.Expect<S.StorageUnlockResult>(token, result => result.Result == 2 && result.HasPassword);
            await owner.Ping(token);
            Check.That(!owner.HasBuffered<S.UserStorage>(_ => true) && !owner.Bag.ContainsKey(sword),
                "仓库尚未解锁时已发出内容或道具");

            await owner.Send(new C.UnlockStorage { Password = password }, token);
            await owner.Expect<S.StorageUnlockResult>(token, result => result.Result == 0 && result.HasPassword);
            var stock = await owner.Expect<S.UserStorage>(token);
            Check.That(stock.Storage[0]?.UniqueID == sword, "正确解锁后未读到原有道具");
            await owner.Send(new C.TakeBackItem { From = 0, To = originalSlot }, token);
            await owner.Expect<S.TakeBackItem>(token, result => result.Success && result.To == originalSlot);
        }

        await lab.Stop();
        var final = ReadAccounts(lab).Single();
        Check.That(final.Storage.Length == 0 && final.Characters.Single().Items.Count(item => item.UniqueID == sword) == 1 &&
            final.Gold == Fixture.StartingGold && final.Credit == 0, "解锁取回后的物品、币额或归属不符");
        return "重启后仓库保持锁定，错误口令被拒，正确口令可取回唯一原物，金币元宝保持原值";
    }

    [Scenario(129, "脚本邮件、满包及腾位领取")]
    public static async Task<string> FullBagParcel(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "邮件满包"));
        await lab.Start(Lab.FirstPort, token);
        const string subject = "QA-SCRIPT-PARCEL";
        const uint gift = 100;
        ulong sword;
        using (var sender = await Join(1, Lab.FirstPort, true, token))
        using (var recipient = await Join(2, Lab.FirstPort, true, token))
        {
            uint recipientGuide = await OpenGuide(recipient, token);
            await ScriptMessage(recipient, recipientGuide, "@FillPack", "QA-BAG-FILLED", token);
            await recipient.Until(() => recipient.Bag.Count == recipient.InitialInventory.Length, token);

            uint senderGuide = await OpenGuide(sender, token);
            await ScriptMessage(sender, senderGuide, "@PostFixture", "QA-MAIL-SENT", token);
            var message = await recipient.Expect<S.ReceiveMail>(token, packet => packet.Mail.Any(mail => mail.Message == subject));
            var mail = message.Mail.Single(mail => mail.Message == subject);
            Check.That(mail.Gold == gift && mail.Items.Count == 1, "脚本草稿中的金币或附件数量不符");
            sword = mail.Items.Single().UniqueID;
            Check.That(sword > 0 && !sender.Bag.ContainsKey(sword) && !recipient.Bag.ContainsKey(sword),
                "脚本创建的附件应有独立编号");

            recipientGuide = await OpenGuide(recipient, token);
            await ScriptMessage(recipient, recipientGuide, "@UnreadBefore", "QA-UNREAD:1", token);
            await recipient.Send(new C.CollectParcel { MailID = mail.MailID }, token);
            await recipient.Expect<S.Chat>(token, chat => chat.Message.Contains("背包已满。", StringComparison.Ordinal));
            await recipient.Ping(token);
            Check.That(recipient.Gold == Fixture.StartingGold && !recipient.Bag.ContainsKey(sword) &&
                !recipient.HasBuffered<S.ParcelCollected>(_ => true), "满包领取产生了部分结算");

            await recipient.Send(new C.ReadMail { MailID = mail.MailID }, token);
            var pending = await recipient.Expect<S.ReceiveMail>(token, packet => packet.Mail.Any(entry =>
                entry.MailID == mail.MailID && entry.Opened && entry.Gold == gift && entry.Items.Any(item => item.UniqueID == sword)));
            Check.That(pending.Mail.Count(entry => entry.MailID == mail.MailID) == 1, "同一邮件出现重复记录");
            recipientGuide = await OpenGuide(recipient, token);
            await ScriptMessage(recipient, recipientGuide, "@UnreadAfter", "QA-UNREAD:0", token);
            recipientGuide = await OpenGuide(recipient, token);
            await ScriptMessage(recipient, recipientGuide, "@ReleasePack", "QA-BAG-SPACE", token);
            await recipient.Until(() => recipient.Bag.Count == recipient.InitialInventory.Length - 1, token);

            await recipient.Send(new C.CollectParcel { MailID = mail.MailID }, token);
            await recipient.Expect<S.ParcelCollected>(token, result => result.Result == 1);
            await recipient.Send(new C.CollectParcel { MailID = mail.MailID }, token);
            await recipient.Ping(token);
            Check.That(recipient.Gold == Fixture.StartingGold + gift && recipient.Bag.ContainsKey(sword) &&
                !recipient.HasBuffered<S.ParcelCollected>(_ => true), "腾位重试和重复领取后的结算不符");
        }

        await lab.Stop();
        var state = ReadAccounts(lab);
        var target = state.Single(account => account.AccountID == "QaAccount002").Characters.Single();
        var parcel = target.Mail.Single(mail => mail.Message == subject);
        Check.That(state.Sum(account => (long)account.Gold) == 2L * Fixture.StartingGold + gift &&
            state.All(account => account.Credit == 0) && parcel.Collected && parcel.Gold == 0 && parcel.Items.Length == 0 &&
            target.Items.Count(item => item.UniqueID == sword) == 1 &&
            state.SelectMany(account => account.Characters).SelectMany(role => role.Items).Count(item => item.UniqueID == sword) == 1,
            "满包邮件脚本用例的落盘币额、邮件或物品不符");
        return "邮件草稿、发送、未读条件和背包脚本通过，满包附件连同金币留存，腾位后只领一次";
    }

    [Scenario(130, "拍卖到期、流拍回收和中标结算")]
    public static async Task<string> AuctionExpiryCustody(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "拍卖到期"));
        await lab.Start(Lab.FirstPort, token, "auction-expiry");
        ulong expiredItem, soldItem;
        using (var seller = await Join(1, Lab.FirstPort, false, token))
        using (var buyer = await Join(2, Lab.FirstPort, false, token))
        {
            var visible = await OpenMarket(buyer, token);
            Check.That(visible.Listings.Count == 0, "到期前的数据仍作为可购拍卖显示");
            var delivered = await buyer.Expect<S.ReceiveMail>(token, packet => packet.Mail.Any(mail =>
                mail.Items.Any(item => item.ItemIndex == Fixture.Sword)));
            var winningMail = delivered.Mail.Single(mail => mail.Items.Any(item => item.ItemIndex == Fixture.Sword));
            soldItem = winningMail.Items.Single().UniqueID;
            await buyer.Send(new C.CollectParcel { MailID = winningMail.MailID }, token);
            await buyer.Expect<S.ParcelCollected>(token, result => result.Result == 1);

            await OpenMarket(seller, token);
            await seller.Send(new C.MarketSearch { Usermode = true, MarketType = MarketPanelType.Auction }, token);
            var mine = await seller.Expect<S.NPCMarket>(token, market => market.UserMode && market.Listings.Count == 2);
            var expired = mine.Listings.Single(item => item.Seller == "Expired");
            var sold = mine.Listings.Single(item => item.Seller == "Sold");
            expiredItem = expired.Item.UniqueID;
            Check.That(sold.Item.UniqueID == soldItem && expiredItem != soldItem, "两件拍卖资产的编号或状态不符");
            await seller.Send(new C.MarketGetBack { Mode = MarketCollectionMode.Expired }, token);
            await seller.Until(() => seller.Bag.ContainsKey(expiredItem), token);
            await seller.Send(new C.MarketGetBack { Mode = MarketCollectionMode.Expired }, token);
            await seller.Expect<S.MarketFail>(token);

            await seller.Send(new C.MarketGetBack { Mode = MarketCollectionMode.Sold }, token);
            await seller.Expect<S.MarketSuccess>(token);
            await seller.Send(new C.MarketGetBack { Mode = MarketCollectionMode.Sold }, token);
            await seller.Expect<S.MarketFail>(token);

            Check.That(seller.Gold == Fixture.MarketGold - 2 * Globals.AuctionCost + NetPrice(Fixture.ExpiryBid) &&
                buyer.Gold == Fixture.MarketGold - Fixture.ExpiryBid && buyer.Bag.ContainsKey(soldItem),
                "拍卖到期结算的两端币额或归属不符");
        }
        await lab.Stop();
        var state = ReadAccounts(lab);
        var items = state.SelectMany(account => account.Characters).SelectMany(role => role.Items).ToArray();
        Check.That(state.All(account => account.Credit == 0) &&
            state.Sum(account => (long)account.Gold) == 2L * Fixture.MarketGold - 2 * Globals.AuctionCost -
                Fixture.ExpiryBid + NetPrice(Fixture.ExpiryBid) &&
            items.Count(item => item.UniqueID == expiredItem) == 1 && items.Count(item => item.UniqueID == soldItem) == 1 &&
            state[0].Characters.Single().Items.Any(item => item.UniqueID == expiredItem) &&
            state[1].Characters.Single().Items.Any(item => item.UniqueID == soldItem), "到期拍卖的停服归属或余额不符");
        return "隔离库中两笔真实旧挂单经服务端到期处理，无人竞价仅能取回一次，中标装备与卖家款各到账一次";
    }
}
