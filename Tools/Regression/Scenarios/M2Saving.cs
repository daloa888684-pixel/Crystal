using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class M2AuctionProfile : FixtureProfile
{
    public override string Name => "m2-auctions";

    public override void World(Envir world)
    {
        var seller = Role(world, 1, false, 10);
        var bidder = Role(world, 2, false, 10);
        world.CharacterList.Add(bidder);
        var sword = world.ItemInfoList.Single(i => i.Index == Fixture.Sword);
        AuctionInfo Listing(uint bid)
        {
            var listing = new AuctionInfo(seller, world.CreateFreshItem(sword), 6000, MarketItemType.Auction)
            {
                CurrentBuyerInfo = bidder, CurrentBuyerIndex = bidder.Index, CurrentBid = bid
            };
            world.Auctions.AddLast(listing);
            return listing;
        }

        var current = Listing(7100);
        Listing(8200).Expired = true; // 旧存档里还等着卖家取回的那一笔
        world.ExpireListing(current.AuctionID);
        Check.That(current.Expired && !current.Sold && bidder.Mail.Count == 1 && bidder.Mail[0].Gold == 7100,
            "下架时应给出价人寄一封全额退款信");
        Check.That(current.CurrentBuyerInfo == null && current.CurrentBuyerIndex == 0 && current.CurrentBid == current.Price,
            "下架的拍卖应保留原价和物品，清掉已结清的出价");
    }
}

internal static partial class Scenarios
{
    [Scenario(1572, "M2 三份设置保留原文")]
    public static Task<string> M2SettingsBytes(string root, string evidence, CancellationToken token) =>
        SettingsProbe.Check(root, evidence, "M2Bytes", 6, token);

    private static void Settings_M2Bytes(Envir world, int port, Action<string, Func<bool>> track)
    {
        void Compare(string name, string removed, Action clear, Action load, Action save)
        {
            string path = Path.Combine(Settings.ConfigPath, name);
            save();
            File.AppendAllLines(path, ["; 手写的备注", "", "[Extra]", "Other= 甲=乙 ", "", ""]);
            byte[] original = File.ReadAllBytes(path);
            track(name + " 连续读写三次，原文字节一致", () =>
            {
                for (int i = 0; i < 3; i++)
                {
                    clear();
                    load();
                    save();
                    if (!original.AsSpan().SequenceEqual(File.ReadAllBytes(path))) return false;
                }
                return true;
            });

            // 删掉旧的列表节，只应带走程序加在节前的一个空行。
            string rows = File.ReadAllText(path).ReplaceLineEndings("\n");
            const string tail = "[Notes]\r\n; 保留原来的行尾\nNote=甲  \r\n# 末行";
            var encoding = new System.Text.UTF8Encoding(true);
            File.WriteAllText(path, rows + tail, encoding);
            byte[] expected = File.ReadAllBytes(path);
            File.WriteAllText(path, rows + $"\n[{removed}]\nObsolete=1\n" + tail, encoding);
            clear();
            load();
            save();
            track(name + " 删节保留签名、相邻空行和末行", () => expected.AsSpan().SequenceEqual(File.ReadAllBytes(path)));
        }
        Compare("Mines.ini", "Mine9999", Settings.MineSetList.Clear, Settings.LoadMines, Settings.SaveMines);
        Compare("RandomItemStats.ini", "Item9999", Settings.RandomItemStatsList.Clear, Settings.LoadRandomItemStats, Settings.SaveRandomItemStats);
        Compare("GuildSettings.ini", "Required-9999", () =>
        {
            Settings.Guild_CreationCostList.Clear();
            Settings.Guild_ExperienceList.Clear();
            Settings.Guild_MembercapList.Clear();
            Settings.Guild_BuffList.Clear();
        }, Settings.LoadGuildSettings, Settings.SaveGuildSettings);
    }

    [Scenario(1573, "M2 拍卖下架退款和卖家取回")]
    public static async Task<string> M2AuctionRefund(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "下架退款"));
        await lab.Start(Lab.FirstPort, token, "m2-auctions");
        using (var seller = await Join(1, Lab.FirstPort, false, token))
        {
            await OpenMarket(seller, token);
            await seller.Send(new C.MarketGetBack { Mode = MarketCollectionMode.Expired }, token);
            await seller.Until(() => seller.Bag.Values.Count(i => i.ItemIndex == Fixture.Sword) == 2, token);
            await seller.Send(new C.MarketGetBack { Mode = MarketCollectionMode.Expired }, token);
            await seller.Expect<S.MarketFail>(token);
        }
        await lab.Stop();
        var accounts = ReadAccounts(lab);
        var refunds = accounts[1].Characters.Single().Mail.Select(m => m.Gold).Order().ToArray();
        Check.That(refunds.SequenceEqual(new uint[] { 7100, 8200 }), "新旧拍卖均应各退一笔原额");
        return "下架即退款，读档后卖家取回两件装备，新旧两笔出价各退一次";
    }
}
