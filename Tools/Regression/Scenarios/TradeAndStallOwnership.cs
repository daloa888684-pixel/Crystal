using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    private static SavedCharacter ItemsBeforeTrade(Bot bot) => new(bot.Name,
        bot.InitialInventory.Concat(bot.InitialEquipment).OfType<UserItem>()
            .Select(i => new SavedItem(i.UniqueID, i.ItemIndex, i.Count)).OrderBy(i => i.UniqueID).ToArray(), []);

    private static void CheckTradeAccounts(Lab lab, uint first, uint second, params SavedCharacter[] expected)
    {
        var accounts = ReadAccounts(lab).OrderBy(a => a.AccountID).ToArray();
        Check.That(accounts.Length == 2 && accounts[0].Gold == first && accounts[1].Gold == second &&
            accounts.All(a => a.Credit == 0 && a.Storage.Length == 0), "停服后双方余额或仓库不符");
        var roles = accounts.SelectMany(a => a.Characters).ToArray();
        Check.That(roles.Length == expected.Length, "角色数不符");
        foreach (var before in expected)
        {
            var after = roles.Single(r => r.Name == before.Name);
            Check.That(after.Items.OrderBy(i => i.UniqueID).SequenceEqual(before.Items) &&
                !after.Mail.Any(m => m.Gold != 0 || m.Items.Length != 0), before.Name + " 物品编号、数量或邮件不符");
        }
    }

    [Scenario(1459, "交易邀请核对当前在线角色")]
    public static async Task<string> TradeInvitations(string root, string evidence, CancellationToken token)
    {
        var failures = new List<string>();
        foreach (string kind in new[] { "下线", "换人", "重登", "断开中" })
        {
            await using var lab = new Lab(root, Path.Combine(evidence, kind));
            await lab.Start(Lab.FirstPort, token, "market-assets");
            using var one = await Join(1, Lab.FirstPort, true, token);
            using var two = await Join(2, Lab.FirstPort, true, token);
            await Place(one, 24, 19, token);
            await Place(two, 25, 19, token);
            await one.Send(new C.Turn { Direction = MirDirection.Right }, token);
            await two.Send(new C.Turn { Direction = MirDirection.Left }, token);
            await two.Send(new C.ChangeTrade { AllowTrade = true }, token);
            await two.Ping(token);
            await one.Send(new C.TradeRequest(), token);
            await two.Expect<S.TradeRequest>(token, p => p.Name == one.Name);
            var items = new List<SavedCharacter> { ItemsBeforeTrade(one), ItemsBeforeTrade(two) };
            uint first = one.Gold;
            if (kind == "下线")
            {
                while (two.HasBuffered<S.ObjectRemove>(p => p.ObjectID == one.ObjectId))
                    await two.Expect<S.ObjectRemove>(token, p => p.ObjectID == one.ObjectId);
                one.Dispose();
                await two.Expect<S.ObjectRemove>(token, p => p.ObjectID == one.ObjectId);
            }
            else if (kind != "断开中")
            {
                await one.Send(new C.LogOut(), token);
                int id = (await one.Expect<S.LogOutSuccess>(token)).Characters.Single().Index;
                if (kind == "换人")
                {
                    await one.Send(new C.NewCharacter { Name = "QaOther", Class = MirClass.Warrior }, token);
                    id = (await one.Expect<S.NewCharacterSuccess>(token)).CharInfo.Index;
                }
                await one.Send(new C.StartGame { CharacterIndex = id }, token);
                await one.Expect<S.UserInformation>(token);
                Check.That(one.Name == (kind == "换人" ? "QaOther" : "QaRole001"), "重新选角不符");
                if (kind == "换人")
                {
                    items.Add(ItemsBeforeTrade(one));
                    first += Fixture.MarketGold;
                }
                Check.That(one.Gold == first, "重新选角的初始金币不符");
            }

            if (kind == "断开中")
                await lab.RequestConfiguration(Lab.FirstPort, "deal-邀请", "QA-DEAL-邀请", token);
            else
                await two.Send(new C.TradeReply { AcceptInvite = true }, token);
            await two.Ping(token);
            if (two.HasBuffered<S.TradeAccept>(_ => true))
                failures.Add(kind + " 错收邀请");
            else if (!two.HasBuffered<S.Chat>(p => p.Message.Contains("对方不在线")))
                failures.Add(kind + " 没有离线提示");
            else
            {
                await two.Expect<S.Chat>(token, p => p.Message.Contains("对方不在线"));
                await two.Send(new C.TradeReply { AcceptInvite = true }, token);
                await two.Ping(token);
                if (two.HasBuffered<S.Chat>(p => p.Message.Contains("对方不在线")) ||
                    two.HasBuffered<S.TradeAccept>(_ => true)) failures.Add(kind + " 邀请未清掉");
            }
            one.Dispose();
            two.Dispose();
            await lab.Stop();
            CheckTradeAccounts(lab, first, Fixture.MarketGold, items.ToArray());
        }
        Check.That(failures.Count == 0, string.Join("，", failures));
        return "离线、换人、本人重登和连接退出中各核对一次邀请，双方金币和逐件编号保持原值";
    }

    [Scenario(1460, "交易确认时的双方状态与原物退回")]
    public static Task<string> TradeBothPresent(string root, string evidence, CancellationToken token) =>
        CheckDealChanges(root, evidence, token, ["确认"]);

    [Scenario(1461, "交易和租借中断后的原物退回")]
    public static Task<string> TradeAndRentalReturns(string root, string evidence, CancellationToken token) =>
        CheckDealChanges(root, evidence, token, ["死亡", "传送点", "回城", "普通传送"]);

    private static async Task<string> CheckDealChanges(string root, string evidence, CancellationToken token, string[] steps)
    {
        var results = new List<string>();
        const int port = Lab.FirstPort;
        foreach (string step in steps)
        foreach (bool rent in new[] { false, true })
        {
            if (step == "确认" && rent) continue;
            string name = (rent ? "租借" : "交易") + step;
            string dir = Path.Combine(evidence, name);
            await using var lab = new Lab(root, dir);
            await lab.Start(port, token, "market-assets");
            using var one = await Join(1, port, true, token);
            using var two = await Join(2, port, true, token);
            var before = new[] { ItemsBeforeTrade(one), ItemsBeforeTrade(two) };
            int Slot(Bot bot) => Array.FindIndex(bot.InitialInventory, i => i?.ItemIndex == Fixture.Sword);
            if (rent)
            {
                await Place(one, 24, 19, token);
                await Place(two, 25, 19, token);
                await one.Send(new C.Turn { Direction = MirDirection.Right }, token);
                await two.Send(new C.Turn { Direction = MirDirection.Left }, token);
                await two.Ping(token);
                await one.Send(new C.ItemRentalRequest(), token);
                await two.Expect<S.ItemRentalRequest>(token);
                await one.Send(new C.DepositRentalItem { From = Slot(one) }, token);
                await two.Expect<S.UpdateRentalItem>(token, p => p.LoanItem?.ItemIndex == Fixture.Sword);
                await two.Send(new C.ItemRentalFee { Amount = 73 }, token);
                await one.Expect<S.ItemRentalFee>(token, p => p.Amount == 73);
            }
            else
            {
                await OpenTrade(one, two, token);
                foreach (var (bot, amount) in new[] { (one, 32U), (two, 73U) })
                {
                    await bot.Send(new C.DepositTradeItem { From = Slot(bot) }, token);
                    await bot.Expect<S.DepositTradeItem>(token, p => p.Success);
                    await bot.Send(new C.TradeGold { Amount = amount }, token);
                    await bot.Expect<S.LoseGold>(token, p => p.Gold == amount);
                }
            }
            await lab.RequestConfiguration(port, "deal-" + step, "QA-DEAL-" + step, token);
            var row = File.ReadAllText(Path.Combine(dir, "交接.txt"));
            if (!row.StartsWith("通过 ")) results.Add(name + " " + row);
            else
            {
                foreach (var bot in new[] { one, two })
                {
                    if (rent) await bot.Expect<S.CancelItemRental>(token);
                    else await bot.Expect<S.TradeCancel>(token, p => !p.Unlock);
                    await bot.Ping(token);
                    Check.That(bot.Gold == Fixture.MarketGold && !bot.HasBuffered<S.CancelItemRental>(_ => true) &&
                        !bot.HasBuffered<S.TradeCancel>(p => !p.Unlock), name + " 重复通知或退钱不符");
                }
            }
            one.Dispose();
            two.Dispose();
            await lab.Stop();
            RecordContinuity(results, name, () => CheckTradeAccounts(lab, Fixture.MarketGold, Fixture.MarketGold, before));
        }
        Check.That(results.All(r => r.StartsWith("通过 ")), string.Join("，", results.Where(r => !r.StartsWith("通过 "))));
        return $"{results.Count} 组双方当场解锁，钱和逐件编号停服读回相符";
    }

    internal static void InspectDeal(Envir world, string report, string step)
    {
        var rows = new List<string>();
        lock (world.Connections)
        {
            var one = world.GetCharacterInfo("QaRole001").Player;
            var two = world.GetCharacterInfo("QaRole002").Player;
            if (step == "邀请")
            {
                // 连接已在退出，角色对象尚未从地图撤下。
                Check.That(two.TradeInvitation == one, "邀请人不符");
                var line = one.Connection;
                long timeout = line.TimeOutTime;
                line.Disconnecting = true;
                try { two.TradeReply(true); }
                finally { line.Disconnecting = false; line.TimeOutTime = timeout; }
                return;
            }
            if (step == "旧挂单")
            {
                var item = one.Account.Auctions.Single().Item;
                item.Info.Bind |= BindMode.BindOnEquip;
                item.SoulBoundId = one.Info.Index;
                return;
            }
            if (step is "已绑定" or "未穿过")
            {
                var weapon = one.Info.Inventory.Single(i => i?.ItemIndex == Fixture.Sword);
                weapon.Info.Bind |= BindMode.BindOnEquip;
                weapon.SoulBoundId = step == "已绑定" ? one.Info.Index : -1;
                return;
            }
            RecordContinuity(rows, step, () =>
            {
                bool rented = one.ItemRentalPartner == two;
                Check.That(rented ? one.ItemRentalDepositedItem != null && two.ItemRentalFeeAmount == 73 :
                    one.TradePartner == two && one.Info.Trade[0] != null && two.Info.Trade[0] != null &&
                    one.TradeGoldAmount == 32 && two.TradeGoldAmount == 73, "交接还没准备好");
                var landing = new Point(30, 27);
                switch (step)
                {
                    case "确认":
                        two.TradeConfirm(true);
                        Check.That(two.TradeLocked, "第一方未锁定");
                        var stage = two.Connection.Stage;
                        two.Connection.Stage = GameStage.Select;
                        try { one.TradeConfirm(true); }
                        finally { two.Connection.Stage = stage; }
                        break;
                    case "死亡":
                        one.CurrentMap.Info.NoDropPlayer = true;
                        one.Die();
                        Check.That(one.Dead, "未倒地");
                        break;
                    case "传送点":
                        one.MovementTime = 0;
                        one.CurrentMap.Info.Movements.Add(new MovementInfo { Source = one.CurrentLocation,
                            Destination = landing, MapIndex = one.CurrentMap.Info.Index });
                        Check.That(one.CheckMovement(one.CurrentLocation) && one.CurrentLocation == landing, "未走传送点");
                        break;
                    case "回城":
                        one.Dead = true;
                        one.BindMapIndex = one.CurrentMap.Info.Index;
                        one.BindLocation = landing;
                        one.TownRevive();
                        Check.That(!one.Dead && one.CurrentLocation == landing, "未回城复活");
                        break;
                    case "普通传送":
                        Check.That(one.Teleport(one.CurrentMap, landing), "未普通传送");
                        break;
                    default: throw new InvalidDataException(step);
                }
                foreach (var player in new[] { one, two })
                    Check.That(player.TradePartner == null && player.ItemRentalPartner == null &&
                        player.Info.Trade.All(i => i == null) && player.ItemRentalDepositedItem == null &&
                        !player.TradeLocked && player.TradeGoldAmount == 0 && player.ItemRentalFeeAmount == 0 &&
                        player.Account.Gold == Fixture.MarketGold, player.Name + " 交接状态或余额不符");
            });
        }
        File.WriteAllText(Path.Combine(report, "交接.txt"), rows.Single());
    }

    private static async Task<int> SelectTradingRole(Bot player, CancellationToken token)
    {
        await player.Send(new C.LogOut(), token);
        return (await player.Expect<S.LogOutSuccess>(token)).Characters.Single(c => c.Name == player.Name).Index;
    }

    [Scenario(1462, "个人摊位的角色归属和挂单取回")]
    public static async Task<string> StallRoleItems(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "摊位归属"));
        await lab.Start(Lab.FirstPort, token);
        using var owner = await Join(1, Lab.FirstPort, true, token);
        using var buyer = await Join(2, Lab.FirstPort, true, token);
        var before = new[] { ItemsBeforeTrade(owner), ItemsBeforeTrade(buyer) };
        var item = owner.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword);
        await owner.Chat("@PERSONALSTALL OPEN", token);
        await owner.Expect<S.Chat>(token, p => p.Message.Contains("摊位已开张"));
        await owner.Chat($"@PERSONALSTALL LIST {item.UniqueID} 500", token);
        var listed = await owner.Expect<S.Chat>(token, p => p.Message.Contains("摊位上架成功"));
        ulong number = ulong.Parse(listed.Message.Split(' ')[^1].TrimEnd('。'));
        await owner.Chat("@PERSONALSTALL CLOSE", token);
        await owner.Expect<S.Chat>(token, p => p.Message.Contains("已收摊"));
        int id = await SelectTradingRole(owner, token);
        await owner.Send(new C.DeleteCharacter { CharacterIndex = id }, token);
        await owner.Ping(token);
        Check.That(owner.HasBuffered<S.DeleteCharacter>(p => p.Result == 4) &&
            !owner.HasBuffered<S.DeleteCharacterSuccess>(_ => true), "摊位还有物品时的角色状态不符");
        await owner.Send(new C.StartGame { CharacterIndex = id }, token);
        await owner.Expect<S.UserInformation>(token);
        await owner.Chat($"@PERSONALSTALL UNLIST {number}", token);
        await owner.Expect<S.Chat>(token, p => p.Message.Contains("物品已退回"));
        Check.That(owner.Bag.ContainsKey(item.UniqueID), "摊位原物没有退回");
        await SelectTradingRole(owner, token);
        await owner.Send(new C.DeleteCharacter { CharacterIndex = id }, token);
        await owner.Expect<S.DeleteCharacterSuccess>(token, p => p.CharacterIndex == id);
        owner.Dispose();
        buyer.Dispose();
        await lab.Stop();
        CheckTradeAccounts(lab, Fixture.StartingGold, Fixture.StartingGold, before);
        return "收摊与取回分别核对，原物按编号退回以后才可删，双方钱物读回相符";
    }

    [Scenario(1463, "市场挂单和结款的账号归属")]
    public static async Task<string> MarketAccountItems(string root, string evidence, CancellationToken token)
    {
        foreach (var kind in new[] { "寄售", "拍卖", "寄售结款" })
        {
            await using var lab = new Lab(root, Path.Combine(evidence, kind));
            await lab.Start(Lab.FirstPort, token, "market-assets");
            bool sold = kind == "寄售结款";
            bool auction = kind == "拍卖";
            const uint price = 6000;
            ulong sword, listing;
            SavedCharacter previous, buyer;
            SavedItem original;
            using (var one = await Join(1, Lab.FirstPort, true, token))
            using (var two = await Join(2, Lab.FirstPort, true, token))
            {
                previous = ItemsBeforeTrade(one);
                buyer = ItemsBeforeTrade(two);
                original = previous.Items.Single(i => i.ItemIndex == Fixture.Sword);
                sword = original.UniqueID;
                await OpenMarket(one, token);
                await ListItem(one, sword, price, auction ? MarketPanelType.Auction : MarketPanelType.Consign, token);
                listing = await FindListing(two, sword, token);
                if (sold)
                {
                    await two.Send(new C.MarketBuy { AuctionID = listing }, token);
                    await two.Expect<S.MarketSuccess>(token);
                    buyer = buyer with { Items = buyer.Items.Append(original).OrderBy(i => i.UniqueID).ToArray() };
                }
                int role = await SelectTradingRole(one, token);
                await one.Send(new C.NewCharacter { Name = "QaOther", Class = MirClass.Warrior }, token);
                await one.Expect<S.NewCharacterSuccess>(token);
                await one.Send(new C.DeleteCharacter { CharacterIndex = role }, token);
                await one.Expect<S.DeleteCharacterSuccess>(token, p => p.CharacterIndex == role);
            }
            await lab.Stop();
            await lab.Start(Lab.FirstPort, token, "resume-node");
            using var next = new Bot();
            await next.Open(Lab.FirstPort, token);
            await next.Enter("QaAccount001", Lab.Password, "QaOther", false, token);
            var other = ItemsBeforeTrade(next);
            await OpenMarket(next, token);
            await next.Send(new C.MarketGetBack { AuctionID = listing, Mode = MarketCollectionMode.Any }, token);
            if (sold) await next.Expect<S.MarketSuccess>(token);
            else
            {
                await next.Until(() => next.Bag.ContainsKey(sword), token);
                other = other with { Items = other.Items.Append(original).OrderBy(i => i.UniqueID).ToArray() };
            }
            await next.Send(new C.MarketGetBack { AuctionID = listing, Mode = MarketCollectionMode.Any }, token);
            await next.Ping(token);
            next.Dispose();
            await lab.Stop();
            uint fee = auction ? Globals.AuctionCost : Globals.ConsignmentCost;
            CheckTradeAccounts(lab, 2 * Fixture.MarketGold - fee + (sold ? NetPrice(price) : 0),
                Fixture.MarketGold - (sold ? price : 0), previous with { Items = previous.Items.Except([original]).ToArray() }, other, buyer);
        }
        return "寄售、拍卖和已售货款用同账号另一角色重开后各取一次，钱和物品编号全部对上";
    }

    [Scenario(1464, "拍卖出价人的角色和拍品归属")]
    public static async Task<string> MarketBidRole(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "出价归属"));
        await lab.Start(Lab.FirstPort, token, "market-assets");
        using var seller = await Join(1, Lab.FirstPort, true, token);
        using var buyer = await Join(2, Lab.FirstPort, true, token);
        var a = ItemsBeforeTrade(seller);
        var b = ItemsBeforeTrade(buyer);
        var item = a.Items.Single(i => i.ItemIndex == Fixture.Sword);
        await OpenMarket(seller, token);
        await ListItem(seller, item.UniqueID, 6000, MarketPanelType.Auction, token);
        ulong listing = await FindListing(buyer, item.UniqueID, token);
        await buyer.Send(new C.MarketBuy { AuctionID = listing, BidPrice = 7000 }, token);
        await buyer.Expect<S.MarketSuccess>(token);
        int id = await SelectTradingRole(buyer, token);
        await buyer.Send(new C.DeleteCharacter { CharacterIndex = id }, token);
        await buyer.Ping(token);
        Check.That(buyer.HasBuffered<S.DeleteCharacter>(p => p.Result == 5) &&
            !buyer.HasBuffered<S.DeleteCharacterSuccess>(_ => true), "出价尚未结算时角色状态不符");
        await buyer.Send(new C.StartGame { CharacterIndex = id }, token);
        await buyer.Expect<S.UserInformation>(token);
        await seller.Send(new C.MarketSellNow { AuctionID = listing }, token);
        await seller.Expect<S.MarketSuccess>(token);
        var incoming = await buyer.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Items.Any(i => i.UniqueID == item.UniqueID)));
        var mail = incoming.Mail.Single(m => m.Items.Any(i => i.UniqueID == item.UniqueID));
        await buyer.Send(new C.CollectParcel { MailID = mail.MailID }, token);
        await buyer.Expect<S.ParcelCollected>(token, p => p.Result == 1);
        await SelectTradingRole(buyer, token);
        await buyer.Send(new C.DeleteCharacter { CharacterIndex = id }, token);
        await buyer.Expect<S.DeleteCharacterSuccess>(token, p => p.CharacterIndex == id);
        seller.Dispose();
        buyer.Dispose();
        await lab.Stop();
        CheckTradeAccounts(lab, Fixture.MarketGold - Globals.AuctionCost + NetPrice(7000), Fixture.MarketGold - 7000,
            a with { Items = a.Items.Except([item]).ToArray() }, b with { Items = b.Items.Append(item).OrderBy(i => i.UniqueID).ToArray() });
        return "出价人先留在选角界面，结算领件后可删，买卖双方实收和拍品编号正确";
    }

    [Scenario(1465, "旧摊位与竞拍登记的开服提示")]
    public static async Task<string> OldStallOwners(string root, string evidence, CancellationToken token)
    {
        string dir = Path.Combine(evidence, "旧挂单");
        await using var lab = new Lab(root, dir);
        await lab.Start(Lab.FirstPort, token, "storage-OldStallOwners");
        var checks = File.ReadAllLines(Path.Combine(dir, "核对.txt"));
        Check.That(checks.Length == 3 && checks.All(r => r.StartsWith("通过 ")), string.Join("，", checks));
        return "旧摊位、竞拍角色各提示一次，原钱物、挂单及已删标记重开不变";
    }

    internal static void RulesOldStallOwners(Envir world, string report)
    {
        world.LoadAccounts();
        world.LoadGuilds();
        CharacterInfo Role(string name, bool deleted)
        {
            var account = new AccountInfo { AccountID = name, Index = ++world.NextAccountID, Gold = 9000 };
            var role = new CharacterInfo { Index = ++world.NextCharacterID, AccountInfo = account, Name = name,
                Level = 10, CreationIP = "127.0.0.1", CreationDate = world.Now, Heroes = new HeroInfo[1], Deleted = deleted,
                DeleteDate = deleted ? world.Now : DateTime.MinValue };
            account.Characters.Add(role);
            world.AccountList.Add(account);
            world.CharacterList.Add(role);
            return role;
        }

        var owner = Role("QaOldStall", true);
        var bidder = Role("QaOldBid", true);
        var seller = Role("QaActive", false);
        var sword = world.ItemInfoList.Single(i => i.Index == Fixture.Sword);
        var stall = new AuctionInfo(owner, world.CreateFreshItem(sword), 200, MarketItemType.PersonalStall);
        var bid = new AuctionInfo(seller, world.CreateFreshItem(sword), 300, MarketItemType.Auction)
            { CurrentBuyerIndex = bidder.Index, CurrentBuyerInfo = bidder, CurrentBid = 400 };
        world.Auctions.AddLast(stall);
        world.Auctions.AddLast(bid);
        world.SaveAccounts();
        world.LoadAccounts();
        var rows = new List<string>();
        void Notice(CharacterInfo role, AuctionInfo listing) =>
            RecordContinuity(rows, role.Name, () => Check.That(MessageQueue.Instance.MessageLog.Count(s =>
                s.Contains(role.Name) && s.Contains("已删") && s.Contains(listing.AuctionID.ToString()) &&
                s.Contains(listing.Item.UniqueID.ToString())) == 1, "原角色、挂单号、物品编号提示不符"));
        Notice(owner, stall);
        Notice(bidder, bid);
        world.SaveAccounts();
        world.LoadAccounts();
        RecordContinuity(rows, "读回", () =>
        {
            foreach (var old in new[] { owner, bidder, seller })
            {
                var role = world.GetCharacterInfo(old.Index);
                Check.That(role.Deleted == old.Deleted && role.AccountInfo.Gold == 9000 && role.Mail.Count == 0,
                    "旧角色、余额或邮件变了");
            }
            Check.That(world.Auctions.Count == 2 && new[] { stall, bid }.All(old => world.Auctions.Any(now =>
                now.AuctionID == old.AuctionID && now.Item.UniqueID == old.Item.UniqueID && now.ItemType == old.ItemType &&
                now.SellerIndex == old.SellerIndex && now.CurrentBuyerIndex == old.CurrentBuyerIndex &&
                now.Price == old.Price && now.CurrentBid == Math.Max(old.Price, old.CurrentBid) &&
                !now.Sold && !now.Expired)), "挂单或钱物变了");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }


    [Scenario(1467, "旧挂单里的绑定物品保留给卖家")]
    public static async Task<string> BoundListings(string root, string evidence, CancellationToken token)
    {
        var errors = new List<string>();
        foreach (string kind in new[] { "摊位", "寄售", "拍卖" })
        {
            await using var lab = new Lab(root, Path.Combine(evidence, kind));
            const int port = Lab.FirstPort;
            await lab.Start(port, token, "market-assets");
            using var one = await Join(1, port, true, token);
            using var two = await Join(2, port, true, token);
            var before = new[] { ItemsBeforeTrade(one), ItemsBeforeTrade(two) };
            ulong id = one.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            ulong listing;
            uint fee = 0;
            if (kind == "摊位")
            {
                await one.Chat("@PERSONALSTALL OPEN", token);
                await one.Expect<S.Chat>(token, p => p.Message.Contains("摊位已开张"));
                await one.Chat($"@PERSONALSTALL LIST {id} 6000", token);
                var listed = await one.Expect<S.Chat>(token, p => p.Message.Contains("摊位上架成功"));
                listing = ulong.Parse(listed.Message.Split(' ')[^1].TrimEnd('。'));
            }
            else
            {
                await OpenMarket(one, token);
                await ListItem(one, id, 6000, kind == "寄售" ? MarketPanelType.Consign : MarketPanelType.Auction, token);
                listing = await FindListing(two, id, token);
                fee = kind == "寄售" ? Globals.ConsignmentCost : Globals.AuctionCost;
            }
            await lab.RequestConfiguration(port, "deal-旧挂单", "QA-DEAL-旧挂单", token);
            if (kind == "摊位") await two.Chat($"@PERSONALSTALL BUY {listing}", token);
            else await two.Send(new C.MarketBuy { AuctionID = listing, BidPrice = kind == "拍卖" ? 7000U : 0 }, token);
            await two.Ping(token);
            if (two.Gold != Fixture.MarketGold || two.Bag.ContainsKey(id) ||
                !(kind == "摊位" ? two.HasBuffered<S.Chat>(p => p.Message.Contains("绑定")) :
                    two.HasBuffered<S.MarketFail>(p => p.Reason == 11)))
            {
                errors.Add($"{kind} 买家余额 {two.Gold}，提示或编号不符");
                continue;
            }
            if (kind == "摊位")
            {
                await one.Chat($"@PERSONALSTALL UNLIST {listing}", token);
                await one.Expect<S.Chat>(token, p => p.Message.Contains("物品已退回"));
            }
            else
            {
                await one.Send(new C.MarketGetBack { AuctionID = listing, Mode = MarketCollectionMode.Any }, token);
                await one.Expect<S.GainedItem>(token, p => p.Item.UniqueID == id);
            }
            one.Dispose();
            two.Dispose();
            await lab.Stop();
            CheckTradeAccounts(lab, Fixture.MarketGold - fee, Fixture.MarketGold, before);
        }
        Check.That(errors.Count == 0, string.Join("，", errors));
        return "旧摊位、寄售和拍卖都可取回绑定物，买家不扣金币，双方原编号和余额相符";
    }

    [Scenario(1466, "穿戴绑定装备的交易与上架提示")]
    public static async Task<string> WornItemMarket(string root, string evidence, CancellationToken token)
    {
        var errors = new List<string>();
        foreach (string kind in new[] { "交易", "寄售", "拍卖", "摊位" })
        {
            await using var lab = new Lab(root, Path.Combine(evidence, kind));
            const int port = Lab.FirstPort;
            await lab.Start(port, token, "market-assets");
            using var one = await Join(1, port, true, token);
            using var two = await Join(2, port, true, token);
            var before = new[] { ItemsBeforeTrade(one), ItemsBeforeTrade(two) };
            ulong id = one.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            if (kind == "交易") await OpenTrade(one, two, token);
            else if (kind == "摊位")
            {
                await one.Chat("@PERSONALSTALL OPEN", token);
                await one.Expect<S.Chat>(token, p => p.Message.Contains("摊位已开张"));
            }
            else await OpenMarket(one, token);

            async Task<bool> Offer(string step)
            {
                await lab.RequestConfiguration(port, "deal-" + step, "QA-DEAL-" + step, token);
                if (kind == "交易")
                {
                    int slot = Array.FindIndex(one.InitialInventory, i => i?.UniqueID == id);
                    await one.Send(new C.DepositTradeItem { From = slot }, token);
                    return (await one.Expect<S.DepositTradeItem>(token)).Success;
                }
                if (kind == "摊位")
                {
                    await one.Chat($"@PERSONALSTALL LIST {id} 6000", token);
                    await one.Ping(token);
                    return one.HasBuffered<S.Chat>(p => p.Message.Contains("摊位上架成功"));
                }
                await one.Send(new C.ConsignItem { UniqueID = id, Price = 6000,
                    Type = kind == "寄售" ? MarketPanelType.Consign : MarketPanelType.Auction }, token);
                return (await one.Expect<S.ConsignItem>(token, p => p.UniqueID == id)).Success;
            }

            bool accepted = await Offer("已绑定");
            await one.Ping(token);
            if (accepted || !one.HasBuffered<S.Chat>(p => p.Message.Contains("绑定")) || one.Gold != Fixture.MarketGold)
            {
                errors.Add(kind + (accepted ? " 收下已绑定物品" : " 原因或余额不符"));
                continue;
            }
            Check.That(await Offer("未穿过"), kind + " 不接受未穿过的装备");
            uint fee = 0;
            if (kind == "交易")
            {
                await one.Send(new C.TradeCancel(), token);
                await two.Expect<S.TradeCancel>(token);
            }
            else if (kind == "摊位")
            {
                var listed = await one.Expect<S.Chat>(token, p => p.Message.Contains("摊位上架成功"));
                ulong listing = ulong.Parse(listed.Message.Split(' ')[^1].TrimEnd('。'));
                await one.Chat($"@PERSONALSTALL UNLIST {listing}", token);
                await one.Expect<S.Chat>(token, p => p.Message.Contains("物品已退回"));
            }
            else
            {
                fee = kind == "寄售" ? Globals.ConsignmentCost : Globals.AuctionCost;
                ulong listing = await FindListing(two, id, token);
                await one.Send(new C.MarketGetBack { AuctionID = listing, Mode = MarketCollectionMode.Any }, token);
                await one.Expect<S.GainedItem>(token, p => p.Item.UniqueID == id);
            }
            await one.Ping(token);
            one.Dispose();
            two.Dispose();
            await lab.Stop();
            CheckTradeAccounts(lab, Fixture.MarketGold - fee, Fixture.MarketGold, before);
        }
        Check.That(errors.Count == 0, string.Join("，", errors));
        return "交易、寄售、拍卖和个人摊位都提示绑定，未穿过的可正常交接，收回原编号及双方余额正确";
    }
}