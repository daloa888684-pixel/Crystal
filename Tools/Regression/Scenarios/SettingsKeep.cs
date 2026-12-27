using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1562, "设置存回时保留别的内容")]
    public static Task<string> SettingsKeepRest(string root, string evidence, CancellationToken token) =>
        SettingsProbe.Check(root, evidence, "KeepRest", 13, token);

    private static void Settings_KeepRest(Envir world, int port, Action<string, Func<bool>> track)
    {
        string At(string name) => Path.Combine("Configs", name);
        bool Refused(Action save)
        {
            try { save(); }
            catch (IOException) { return true; }
            return false;
        }
        // 每一节塞一条备注和一个程序不认识的键，文件末尾再加一整节。
        void Mark(string name)
        {
            var rows = File.ReadAllLines(At(name)).SelectMany(row => row.StartsWith('[') ? new[] { row, "; 手写备注", "MyKey=7" } : [row]);
            File.WriteAllLines(At(name), rows.Concat(["[MySection]", "; 尾注", "Other=8"]));
        }
        int Marks(string name) => File.ReadAllLines(At(name)).Count(row => row is "; 手写备注" or "MyKey=7" or "[MySection]" or "; 尾注" or "Other=8");
        void Kept(string title, string name, Action save, Action load, Action change, string expected)
        {
            save();
            Mark(name);
            int marks = Marks(name);
            load();
            change();
            save();
            track(title + "改一格再存，手写的内容都在", () => Marks(name) == marks && File.ReadAllLines(At(name)).Contains(expected));
        }

        Kept("钓鱼", "FishingSystem.ini", Settings.SaveFishing, Settings.LoadFishing, () => Settings.FishingAttempts = 41, "Attempts=41");
        Kept("邮件", "MailSystem.ini", Settings.SaveMail, Settings.LoadMail, () => Settings.MailCapacity = 62, "MailCapacity=62");
        Kept("师徒", "MentorSystem.ini", Settings.SaveMentor, Settings.LoadMentor, () => Settings.MentorLength = 8, "MentorshipLength=8");
        Kept("结婚", "MarriageSystem.ini", Settings.SaveMarriage, Settings.LoadMarriage, () => Settings.MarriageCooldown = 9, "MarriageCooldown=9");
        Kept("职业属性", "BaseStatsWarrior.ini", () => Settings.SaveBaseStats(), Settings.LoadBaseStats,
            () => Settings.ClassBaseStats[0].Stats[0].Base = 91, "Base=91");
        Kept("行会", "GuildSettings.ini", Settings.SaveGuildSettings, () =>
        {
            Settings.Guild_CreationCostList.Clear();
            Settings.Guild_ExperienceList.Clear();
            Settings.Guild_MembercapList.Clear();
            Settings.Guild_BuffList.Clear();
            Settings.LoadGuildSettings();
        }, () => { Settings.Guild_WarCost = 4321; Settings.BuyGTGold = 1234567; Settings.GTDays = 12; }, "WarCost=4321");
        track("行会领地的价格和天数存得下", () =>
        {
            Settings.BuyGTGold = Settings.GTDays = 1;
            Settings.LoadGuildSettings();
            return Settings.BuyGTGold == 1234567 && Settings.GTDays == 12;
        });

        var stats = Settings.ClassBaseStats[0].Stats;
        string gone = stats[^1].Type.ToString();
        stats.RemoveAt(stats.Count - 1);
        Settings.SaveBaseStats();
        track("删掉的属性不留在文件里", () => !File.ReadAllLines(At("BaseStatsWarrior.ini")).Contains($"[{gone}]"));

        Settings.MineSetList.Clear();
        for (int i = 0; i < 12; i++) Settings.MineSetList.Add(new MineSet(1) { Name = "矿" + i });
        Settings.SaveMines();
        File.AppendAllLines(At("Mines.ini"), ["[MineNote]", "Text=不是矿区编号"]);
        Settings.MineSetList.Clear();
        Settings.LoadMines();
        int drops = Settings.MineSetList[0].Drops.Count;
        Settings.MineSetList.RemoveRange(9, 3);
        Settings.MineSetList[0].Drops.RemoveAt(drops - 1);
        Settings.SaveMines();
        var mines = File.ReadAllLines(At("Mines.ini"));
        track("删掉的矿区和掉落整条去掉，别的节还在", () => mines.Contains("[Mine8]") && !mines.Any(row => row is "[Mine9]" or "[Mine10]" or "[Mine11]" or "Name=矿9") &&
            mines.Contains("[MineNote]") && mines.TakeWhile(row => row != "[Mine1]").Count(row => row.StartsWith("D" + (drops - 1) + "-")) == 0);
        Settings.MineSetList.Clear();
        Settings.LoadMines();
        track("读回来条数对", () => Settings.MineSetList.Count == 9 && Settings.MineSetList[0].Drops.Count == drops - 1 && Settings.MineSetList[1].Drops.Count == drops);

        string mail = At("MailSystem.ini");
        File.AppendAllText(mail, "; 开着的时候加的备注\n");
        Settings.MailCapacity = 63;
        track("开着的时候只加了备注，照常存，备注也在", () => !Refused(Settings.SaveMail) &&
            File.ReadAllText(mail).Contains("开着的时候加的备注") && File.ReadAllLines(mail).Contains("MailCapacity=63"));
        File.WriteAllLines(mail, File.ReadAllLines(mail).Select(row => row.StartsWith("MailCapacity=") ? "MailCapacity=99" : row));
        Settings.MailCostPer1KGold = 17;
        track("开着的时候手改了数值，不覆盖并说明", () => Refused(Settings.SaveMail) && File.ReadAllLines(mail).Contains("MailCapacity=99"));
        Settings.LoadMail();
        Settings.MailCostPer1KGold = 18;
        track("重新读过以后又能存", () => !Refused(Settings.SaveMail) && File.ReadAllLines(mail).Contains("MailCapacity=99") && File.ReadAllLines(mail).Contains("CostPer1k=18"));
    }

    [Scenario(1563, "M2 里管理寄售和行会")]
    public static Task<string> MarketAdministration(string root, string evidence, CancellationToken token) =>
        SettingsProbe.Check(root, evidence, "Market", 9, token);

    private static void Settings_Market(Envir world, int port, Action<string, Func<bool>> track)
    {
        CharacterInfo Role(int index)
        {
            var account = new AccountInfo { Index = index, AccountID = "market" + index };
            var role = new CharacterInfo { Index = index, Name = "寄售" + index, AccountInfo = account };
            account.Characters.Add(role);
            world.AccountList.Add(account);
            world.CharacterList.Add(role);
            return role;
        }
        CharacterInfo seller = Role(9001), bidder = Role(9002);
        ulong next = 7000;
        AuctionInfo Put(MarketItemType type, uint price)
        {
            var listing = new AuctionInfo
            {
                AuctionID = ++next, SellerIndex = seller.Index, SellerInfo = seller, ItemType = type, Price = price, CurrentBid = price,
                ConsignmentDate = world.Now, Item = new UserItem(new ItemInfo { Index = 1, Name = "木剑", StackSize = 1 }) { UniqueID = next, Count = 1 }
            };
            world.Auctions.AddLast(listing);
            seller.AccountInfo.Auctions.AddLast(listing);
            return listing;
        }
        bool Refused(Action work)
        {
            try { work(); }
            catch (InvalidOperationException) { return true; }
            return false;
        }

        var consign = Put(MarketItemType.Consign, 100);
        world.ExpireListing(consign.AuctionID);
        track("寄售到期后留着等卖家取", () => consign.Expired && seller.AccountInfo.Auctions.Contains(consign));
        var stall = Put(MarketItemType.PersonalStall, 200);
        world.ExpireListing(stall.AuctionID);
        track("个人摊位的东西寄回卖家，单子撤掉", () => !world.Auctions.Contains(stall) && !seller.AccountInfo.Auctions.Contains(stall) &&
            seller.Mail.Count == 1 && seller.Mail[0].Items.Single() == stall.Item);
        var auction = Put(MarketItemType.Auction, 300);
        auction.CurrentBid = 555;
        auction.CurrentBuyerInfo = bidder;
        world.DeleteListing(auction.AuctionID, "");
        track("删掉有人出价的拍卖，钱退给出价的人", () => !world.Auctions.Contains(auction) && !seller.AccountInfo.Auctions.Contains(auction) &&
            bidder.Mail.Count == 1 && bidder.Mail[0].Gold == 555 && seller.Mail.Count == 1);
        var sold = Put(MarketItemType.Consign, 400);
        sold.Sold = true;
        track("已经成交的不能再删或下架", () => Refused(() => world.DeleteListing(sold.AuctionID, "")) && Refused(() => world.ExpireListing(sold.AuctionID)) &&
            world.Auctions.Contains(sold) && !sold.Expired);
        track("没有的单号说明白", () => Refused(() => world.DeleteListing(1, "")));

        var head = (PlayerObject)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PlayerObject));
        head.Info = seller;
        var guild = new GuildObject(new GuildInfo(head, "验收管理会") { GuildIndex = 9900 });
        guild.Ranks[0].Members[0].Player = null;
        var members = new GuildRank { Name = "会员", Index = 1 };
        members.Members.Add(new GuildMember { Name = bidder.Name, Id = bidder.Index });
        guild.Ranks.Add(members);
        guild.Info.Membercount = 2;
        track("唯一的会长移不出去", () => Refused(() => world.RemoveGuildMember(guild, seller.Name)) && guild.Ranks[0].Members.Count == 1 && guild.Info.Membercount == 2);
        world.RemoveGuildMember(guild, bidder.Name);
        track("普通会员照常移出", () => members.Members.Count == 0 && guild.Info.Membercount == 1 && Refused(() => world.RemoveGuildMember(guild, bidder.Name)));
        world.ChangeGuildNotice(guild, ["第一行", "", "第三行"]);
        track("公告照行存", () => guild.Info.Notice.SequenceEqual(["第一行", "", "第三行"]));
        track("公告一行太长时说明白，原来的不动", () => Refused(() => world.ChangeGuildNotice(guild, [new string('长', Globals.MaxGuildNoticeLineLength + 1)])) &&
            guild.Info.Notice.Count == 3);
    }
}
