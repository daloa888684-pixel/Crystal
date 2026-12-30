using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    private const string ClosedNotice = "本区没开";
    private static InIReader SwitchSettings(Lab lab) =>
        new(Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Configs", "Setup.ini"));

    private static async Task ExpectClosed(Bot bot, CancellationToken token)
    {
        await bot.Ping(token);
        Check.That(bot.HasBuffered<S.Chat>(c => c.Message == ClosedNotice), "应只提示「本区没开」");
        await bot.Expect<S.Chat>(token, c => c.Message == ClosedNotice);
        Check.That(!bot.HasBuffered<S.Chat>(c => c.Message == ClosedNotice), "关闭提示重复");
    }

    [Scenario(1612, "关闭寄售时保留本人取物、货款和竞价退款")]
    public static async Task<string> DisabledMarket(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        const uint price = 6000, bid = 7000;
        await using var lab = new Lab(root, Path.Combine(evidence, "寄售取回"));
        await lab.Start(port, token, "market-assets");
        ulong sold, pending, auction, unsold, listing, pendingId;
        static ulong Sword(Bot bot) => bot.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
        using (var seller = await Join(1, port, true, token))
        using (var buyer = await Join(2, port, true, token))
        using (var owner = await Join(3, port, true, token))
        {
            sold = Sword(seller);
            auction = Sword(owner);
            pending = owner.Bag.Values.Single(item => item.ItemIndex == Fixture.Potion).UniqueID;
            unsold = Sword(buyer);
            await OpenMarket(seller, token);
            await ListItem(seller, sold, price, MarketPanelType.Consign, token);
            await OpenMarket(owner, token);
            await ListItem(owner, auction, price, MarketPanelType.Auction, token);
            await ListItem(owner, pending, price, MarketPanelType.Consign, token);
            var market = await OpenMarket(buyer, token);
            Check.That(!market.UserMode, "默认市场应开放");
            ulong Id(ulong item) => market.Listings.Single(x => x.Item.UniqueID == item).AuctionID;
            listing = Id(auction);
            pendingId = Id(pending);
            await buyer.Send(new C.MarketBuy { AuctionID = Id(sold) }, token);
            await buyer.Expect<S.MarketSuccess>(token);
            await buyer.Send(new C.MarketBuy { AuctionID = listing, BidPrice = bid }, token);
            await buyer.Expect<S.MarketSuccess>(token);
        }
        await lab.Stop();
        SwitchSettings(lab).Write("功能开关", "寄售", false);
        await lab.Start(port, token, "resume-node");
        using (var seller = await Join(1, port, false, token))
        using (var buyer = await Join(2, port, false, token))
        using (var owner = await Join(3, port, false, token))
        {
            var mine = await OpenMarket(seller, token);
            Check.That(mine.UserMode && mine.Listings.Single().Item.UniqueID == sold, "关闭后应只列本人的寄售");
            uint guide = await OpenGuide(buyer, token);
            await buyer.Select(guide, "@Market", token);
            await ExpectClosed(buyer, token);
            Check.That(!buyer.HasBuffered<S.NPCMarket>(_ => true), "没有本人挂单时不打开市场");

            await buyer.Send(new C.ConsignItem { UniqueID = unsold, Price = price, Type = MarketPanelType.Consign }, token);
            await buyer.Expect<S.ConsignItem>(token, x => !x.Success && x.UniqueID == unsold);
            await ExpectClosed(buyer, token);
            await buyer.Send(new C.MarketSearch { MarketType = MarketPanelType.Market }, token);
            await ExpectClosed(buyer, token);
            await buyer.Send(new C.MarketBuy { AuctionID = pendingId }, token);
            await ExpectClosed(buyer, token);
            await buyer.Send(new C.MarketBuy { AuctionID = listing, BidPrice = bid + 1 }, token);
            await ExpectClosed(buyer, token);
            await seller.Send(new C.MarketGetBack { AuctionID = pendingId }, token);
            await seller.Expect<S.MarketFail>(token);

            await OpenMarket(owner, token);
            await owner.Send(new C.MarketSearch { Usermode = true, MarketType = MarketPanelType.Auction }, token);
            await owner.Expect<S.NPCMarket>(token, m => m.UserMode && m.Listings.SingleOrDefault()?.AuctionID == listing);
            await owner.Send(new C.MarketSellNow { AuctionID = listing }, token);
            await ExpectClosed(owner, token);
            Check.That(buyer.Gold == Fixture.MarketGold - price - bid && buyer.Bag.ContainsKey(unsold),
                "关闭后上架或竞价改变了资产");
            await owner.Send(new C.MarketGetBack { AuctionID = listing }, token);
            await owner.Until(() => owner.Bag.ContainsKey(auction), token);
            var refund = (await buyer.Expect<S.ReceiveMail>(token, m => m.Mail.Any(x => x.Gold == bid))).Mail.Single(x => x.Gold == bid);
            await buyer.Send(new C.CollectParcel { MailID = refund.MailID }, token);
            await buyer.Expect<S.ParcelCollected>(token, result => result.Result == 1);

            await owner.Send(new C.MarketGetBack { AuctionID = pendingId }, token);
            await owner.Until(() => owner.Bag.ContainsKey(pending), token);
            await seller.Send(new C.MarketGetBack { Mode = MarketCollectionMode.Sold }, token);
            await seller.Expect<S.MarketSuccess>(token);
            foreach (var (role, id) in new[] { (owner, listing), (owner, pendingId), (seller, mine.Listings.Single().AuctionID) })
            {
                await role.Send(new C.MarketGetBack { AuctionID = id }, token);
                await role.Expect<S.MarketFail>(token);
            }
        }
        await lab.Stop();
        var accounts = ReadAccounts(lab);
        uint[] balances = [Fixture.MarketGold - Globals.ConsignmentCost + NetPrice(price), Fixture.MarketGold - price,
            Fixture.MarketGold - Globals.AuctionCost - Globals.ConsignmentCost];
        Check.That(accounts.Select(a => a.Gold).SequenceEqual(balances) && accounts.All(a => a.Credit == 0), "三人货款、佣金、退款不一致");
        var all = accounts.SelectMany(a => a.Characters).SelectMany(c => c.Items).ToArray();
        foreach (var (item, owner) in new[] { (sold, 1), (unsold, 1), (auction, 2), (pending, 2) })
            Check.That(all.Count(i => i.UniqueID == item) == 1 && accounts[owner].Characters.Single().Items.Any(i => i.UniqueID == item),
                "停服后物品归属或件数不符");
        Check.That(accounts.SelectMany(a => a.Characters).SelectMany(c => c.Mail).All(m => m.Gold == 0 && m.Items.Length == 0), "退款仍留在邮件");
        return "已成交可取钱，未成交可取货，竞价原额退回，重复取、跨账号和关停后逐笔核对通过";
    }

    private static void VerifySwitchPackets()
    {
        var n = new S.PickupNotice(true, 3, 4, 50, 60, true);
        var pickup = new S.PickupPanelOptions(true, false, true, false, 5, n, n, n);
        bool server = Packet.IsServer;
        try
        {
            Packet.IsServer = false;
            foreach (bool tail in new[] { false, true })
            {
                var display = tail ? new S.ClientDisplayOptions().WithBagLayout(BagLayoutKind.Wide) with
                    { Pickup = pickup, PlayerBagLayout = true } : new S.ClientDisplayOptions();
                var tip = tail ? new S.ItemTipOptions(1, 0, 2, 7, 99) : null;
                int normal = 0;
                for (int flags = 0; flags <= byte.MaxValue; flags++)
                {
                    var send = new S.ExtraEquipInfo { Disabled = (GameFeature)flags, Display = display, Tooltip = tip };
                    var bytes = send.GetPacketBytes().ToArray();
                    if (flags == 0) normal = bytes.Length;
                    else Check.That(bytes.Length == normal + (tail ? 1 : 15), "开关占位或长度错误");
                    var got = (S.ExtraEquipInfo)Packet.ReceivePacket(bytes, out byte[] rest);
                    Check.That(rest.Length == 0 && got.Disabled == send.Disabled && got.Display == display && got.Tooltip == tip,
                        $"开关 {flags} 与背包或物品提示相互干扰");
                }
            }
        }
        finally { Packet.IsServer = server; }
    }

    [Scenario(1613, "功能开关按项下发与关闭提示")]
    public static async Task<string> FeatureSwitches(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string path = Path.Combine(evidence, "功能开关");
        await using var lab = new Lab(root, path);
        VerifySwitchPackets();
        await lab.Start(port, token);
        using (var created = await Join(1, port, true, token))
            Check.That((await created.Expect<S.ExtraEquipInfo>(token)).Disabled == GameFeature.None, "未配时默认全开");
        await lab.Stop();
        string configs = Path.Combine(lab.NodeDirectory(port), "Configs");
        var ini = SwitchSettings(lab);
        foreach (string key in new[] { "排行", "F12内挂", "外观页" }) ini.Write("功能开关", key, false);
        ini.Write("功能开关", "寄售", "无效值");
        int row = Array.IndexOf(File.ReadAllLines(Path.Combine(configs, "Setup.ini")), "寄售=无效值") + 1;
        await lab.Start(port, token, "resume-node");
        using (var bot = await Join(1, port, false, token))
        {
            Check.That((await bot.Expect<S.ExtraEquipInfo>(token)).Disabled ==
                (GameFeature.Ranking | GameFeature.AutoPlay | GameFeature.Appearance), "开关影响了别的功能");
            var rules = await bot.Expect<S.AutoPlayRules>(token);
            Check.That(!rules.AllowAttack && !rules.AllowPotion && rules.Message == ClosedNotice, "内挂规则没有随总开关关闭");
            await bot.Send(new C.GetRanking(), token);
            await ExpectClosed(bot, token);
            await bot.Send(new C.Inspect { Ranking = true, ObjectID = 1 }, token);
            await ExpectClosed(bot, token);
            await bot.Chat("@称号", token);
            await ExpectClosed(bot, token);
            Check.That(!bot.HasBuffered<S.UserExtraInfo>(x => x.OpenDialog), "外观页关闭后不应弹窗");
            await bot.Send(new C.AutoPlayState { Hunting = true, Center = bot.Location, Radius = 1 }, token);
            await bot.Expect<S.AutoPlayStop>(token, x => x.Reason == ClosedNotice);
            await bot.Send(new C.AutoPlayUseItem { UniqueID = 1 }, token);
            await bot.Expect<S.UseItem>(token, x => x.UniqueID == 1 && !x.Success);
            await ExpectClosed(bot, token);
        }
        await lab.Stop();
        Check.That(row > 0 && File.ReadLines(Path.Combine(path, $"server-{port}-reopen.log"))
            .Count(s => s.Contains($"Setup.ini｜第 {row} 行｜[功能开关] 寄售｜开关须写 True 或 False")) == 1,
            "开关写错时没有报出原配置、行号和原因");
        SwitchSettings(lab).Write("功能开关", "寄售", true);
        foreach (string key in new[] { "Rebirth", "Title", "Fashion" })
            new InIReader(Path.Combine(configs, "RebirthTitle.ini")).Write(key, "Enabled", false);
        new InIReader(Path.Combine(configs, "Strengthen.ini")).Write("Strengthen", "Enabled", false);
        SwitchSettings(lab).Write("功能开关", "外观页", true);
        await lab.Start(port, token, "resume-node");
        using (var bot = await Join(1, port, false, token))
        {
            Check.That((await bot.Expect<S.ExtraEquipInfo>(token)).Disabled ==
                (GameFeature.AutoPlay | GameFeature.Ranking | GameFeature.Titles | GameFeature.Fashion | GameFeature.Rebirth),
                "重开外观页或单独禁用旧功能后下发错误");
            foreach (string cmd in new[] { "@转生", "@转生信息", "@时装", "@称号", "@强化" })
            {
                await bot.Chat(cmd, token);
                await ExpectClosed(bot, token);
            }
            Check.That(!bot.HasBuffered<S.Chat>(x => x.Message.StartsWith("请找") && x.Message.Contains("NPC")),
                "功能已经关闭时不再提示找 NPC");
        }
        return "查看排行、脚本和快捷入口、内挂与外观页及四项旧开关使用统一提示";
    }

    [Scenario(1614, "关闭内置套装保留原装备并能恢复加成")]
    public static async Task<string> EquipmentSwitch(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "内置套装"));
        await lab.Start(port, token, "equipment-sets-stacked");
        ulong[] worn;
        using (var bot = await Join(1, port, false, token, customTooltip: true))
        {
            await bot.Expect<S.CustomItemTooltipInfo>(token, p => p.EquipmentSetStats?[Stat.HP] == 80);
            worn = Equipment(bot);
            Check.That(worn.Count(id => id != 0) >= 5, "没有穿够验收用装备");
        }
        await lab.Stop();
        foreach (bool enabled in new[] { false, true })
        {
            SwitchSettings(lab).Write("功能开关", "内置套装", enabled);
            await lab.Start(port, token, "resume-node");
            using (var bot = await Join(1, port, false, token, customTooltip: true))
            {
                var info = await bot.Expect<S.CustomItemTooltipInfo>(token, p => p.EquipmentSetStats != null);
                Check.That(Equipment(bot).SequenceEqual(worn), "装备槽位或编号改变");
                Check.That(enabled ? info.EquipmentSetStats[Stat.HP] == 80 : info.EquipmentSetStats.Count == 0, "内置套装开关没有生效");
            }
            await lab.Stop();
        }
        return "同一角色原件原位，关时不计内置加成，重开恢复";
        static ulong[] Equipment(Bot bot) => bot.InitialEquipment.Select(i => i?.UniqueID ?? 0).ToArray();
    }

    [Scenario(1615, "寄售关闭期间保留到期挂单与竞价")]
    public static async Task<string> PausedAuction(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "保留挂单"));
        await lab.Start(port, token, "auction-expiry-disabled");
        ulong unsold, sold;
        using (var seller = await Join(1, port, false, token))
        using (var buyer = await Join(2, port, false, token))
        {
            var mine = await OpenMarket(seller, token);
            Check.That(mine.UserMode && mine.Listings.Count == 2 && mine.Listings.All(x => x.ItemType == MarketItemType.Auction),
                "只有拍卖时应直接列出本人拍卖");
            unsold = mine.Listings.Single(x => x.Seller == "No Bid").Item.UniqueID;
            sold = mine.Listings.Single(x => x.Seller == "Bid Met").Item.UniqueID;
            await buyer.Ping(token);
            Check.That(!buyer.HasBuffered<S.ReceiveMail>(m => m.Mail.Any(x => x.Items.Any() || x.Gold > 0)),
                "关闭期间不应发货或退款");
            await seller.Send(new C.MarketGetBack { Mode = MarketCollectionMode.Sold }, token);
            await seller.Expect<S.MarketFail>(token);
            Check.That(seller.Gold == Fixture.MarketGold - 2 * Globals.AuctionCost && buyer.Gold == Fixture.MarketGold - Fixture.ExpiryBid,
                "关停期间结算了到期竞价");
        }
        await lab.Stop();
        SwitchSettings(lab).Write("功能开关", "寄售", true);
        await lab.Start(port, token, "resume-node");
        using (var seller = await Join(1, port, false, token))
        using (var buyer = await Join(2, port, false, token))
        {
            var delivery = await buyer.Expect<S.ReceiveMail>(token, m => m.Mail.Any(x => x.Items.Any(i => i.UniqueID == sold)));
            var mail = delivery.Mail.Single(x => x.Items.Any(i => i.UniqueID == sold));
            await buyer.Send(new C.CollectParcel { MailID = mail.MailID }, token);
            await buyer.Expect<S.ParcelCollected>(token, x => x.Result == 1);
            Check.That(!(await OpenMarket(seller, token)).UserMode, "重开后应回到公共列表");
            await seller.Send(new C.MarketGetBack { Mode = MarketCollectionMode.Expired }, token);
            await seller.Until(() => seller.Bag.ContainsKey(unsold), token);
            await seller.Send(new C.MarketGetBack { Mode = MarketCollectionMode.Sold }, token);
            await seller.Expect<S.MarketSuccess>(token);
            await seller.Send(new C.MarketGetBack { Mode = MarketCollectionMode.Sold }, token);
            await seller.Expect<S.MarketFail>(token);
        }
        await lab.Stop();
        var accounts = ReadAccounts(lab);
        Check.That(accounts[0].Gold == Fixture.MarketGold - 2 * Globals.AuctionCost + NetPrice(Fixture.ExpiryBid) &&
            accounts[1].Gold == Fixture.MarketGold - Fixture.ExpiryBid, "重开后货款不符");
        var roles = accounts.Select(a => a.Characters.Single()).ToArray();
        Check.That(roles[0].Items.Count(i => i.UniqueID == unsold) == 1 && roles[1].Items.Count(i => i.UniqueID == sold) == 1 &&
            roles.SelectMany(r => r.Items).Count(i => i.UniqueID == sold || i.UniqueID == unsold) == 2 &&
            roles.SelectMany(r => r.Mail).All(m => m.Items.Length == 0 && m.Gold == 0), "重开发货有遗漏或重复");
        return "无出价和有出价各保留一笔，重开按原日期流拍或成交，货款及物品只到一次";
    }

    [Scenario(1616, "关闭外观页保留已穿戴的时装与称号")]
    public static async Task<string> HiddenAppearance(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "外观保留"));
        await lab.Start(port, token, "npc-cosmetics");
        using (var bot = await Join(1, port, true, token))
        {
            foreach (var (key, message) in new[] { ("@Grant", "G:边城卫士"), ("@Wear", "W:守城校尉") })
            {
                await bot.Select(await OpenGuide(bot, token), key, token);
                await bot.Expect<S.Chat>(token, c => c.Message == "QA-LOOK:" + message);
                await Task.Delay(270, token);
            }
        }
        await lab.Stop();
        foreach (bool open in new[] { false, true })
        {
            SwitchSettings(lab).Write("功能开关", "外观页", open);
            await lab.Start(port, token, "resume-node");
            using (var bot = await Join(1, port, false, token))
            {
                Verify(await bot.Expect<S.UserExtraInfo>(token, x => !x.OpenDialog));
                await bot.Chat("@称号", token);
                if (open) Verify(await bot.Expect<S.UserExtraInfo>(token, x => x.OpenDialog));
                else
                {
                    await ExpectClosed(bot, token);
                    Check.That(!bot.HasBuffered<S.UserExtraInfo>(x => x.OpenDialog), "关停期间弹出了外观页");
                }
            }
            await lab.Stop();
        }
        return "称号、时装、翅膀原样保留，关停及重开后生命加成、外观编号和选中项不变";

        static void Verify(S.UserExtraInfo p)
        {
            var worn = p.Entries.Where(e => e.Active).OrderBy(e => e.Kind).Select(e => (int)e.Index);
            Check.That(p.Entries.Count == 6 && worn.SequenceEqual([12, 22, 32]) && p.ExtraStats[Stat.HP] == 31 &&
                p.FashionArmour == 5 && p.FashionWeapon == 6 && p.FashionWing == 2, "套用开关后外观或加成改变");
        }
    }

    [Scenario(1617, "脚本开窗遵守功能开关并允许关闭窗口")]
    public static async Task<string> FeatureWindowRequests(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        foreach (string profile in new[] { "auto-panel", "et-dialogs" })
        {
            await using var lab = new Lab(root, Path.Combine(evidence, profile));
            await lab.Start(port, token, profile);
            using (var actor = await Join(1, port, true, token))
                if (profile == "auto-panel") await lab.RequestConfiguration(port, "panel-save", "QA-PANEL-SAVED", token);
            await lab.Stop();
            var ini = SwitchSettings(lab);
            foreach (string key in new[] { "排行", "F12内挂", "外观页" }) ini.Write("功能开关", key, false);
            await lab.Start(port, token, "resume-node");
            using var bot = await Join(1, port, false, token, C.ClientVersion.EtDialogVersion);
            if (profile == "auto-panel")
            {
                foreach (string page in new[] { "@Panel", "@Hunt" })
                {
                    await bot.Select(await OpenGuide(bot, token), page, token);
                    await ExpectClosed(bot, token);
                    Check.That(!bot.HasBuffered<S.AutoPlayRules>(p => p.Window != S.AutoPlayWindowRequest.None),
                        "停用内挂后脚本调起了面板");
                }
                await bot.Select(await OpenGuide(bot, token), "@Hide", token);
                await bot.Expect<S.AutoPlayRules>(token, p => p.Window == S.AutoPlayWindowRequest.Hide);
            }
            else
            {
                await bot.Send(new C.GomMessagesReady(), token);
                await bot.Select(await OpenGuide(bot, token), "@Windows", token);
                await bot.Expect<S.Chat>(token, c => c.Message == "QA-DLG-ALL");
                await bot.Ping(token);
                Check.That(bot.HasBuffered<S.GomClientAction>(a => a.Kind == GomClientActionKind.EtDialog &&
                    a.EtDialog.Id == EtDialogId.Equipment), "不应影响其他窗口");
                Check.That(!bot.HasBuffered<S.GomClientAction>(a => a.Kind == GomClientActionKind.EtDialog &&
                    a.EtDialog.Id is EtDialogId.Ranking or EtDialogId.Title or EtDialogId.Fashion),
                    "停用的窗口仍发出了脚本动作");
                for (int i = 0; i < 3; i++) await bot.Expect<S.Chat>(token, c => c.Message == ClosedNotice);
                Check.That(!bot.HasBuffered<S.Chat>(c => c.Message == ClosedNotice), "同一请求重复提示");
            }
        }
        return "内挂、排行、称号和时装停止脚本开窗，关闭动作及其他窗口保持原样";
    }
}
