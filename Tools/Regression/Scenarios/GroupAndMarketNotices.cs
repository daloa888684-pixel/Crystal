using System.Reflection;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1454, "组队成员离开时的通知次数")]
    public static async Task<string> GroupLeaveMessages(string root, string evidence, CancellationToken token)
    {
        var errors = new List<string>();
        foreach (string kind in new[] { "队长移除", "自行退出", "队长解散", "队友离线" })
        {
            await using var lab = new Lab(root, Path.Combine(evidence, kind));
            await lab.Start(Lab.FirstPort, token);
            using var leader = await Join(1, Lab.FirstPort, true, token);
            using var member = await Join(2, Lab.FirstPort, true, token);
            foreach (var bot in new[] { leader, member })
            {
                await bot.Send(new C.SwitchGroup { AllowGroup = true }, token);
                await bot.Expect<S.SwitchGroup>(token, p => p.AllowGroup);
            }
            await leader.Send(new C.AddMember { Name = member.Name }, token);
            await member.Expect<S.GroupInvite>(token, invite => invite.Name == leader.Name);
            await member.Send(new C.GroupInvite { AcceptInvite = true }, token);
            await leader.Expect<S.AddMember>(token, p => p.Name == member.Name);
            await member.Expect<S.AddMember>(token, p => p.Name == leader.Name);

            switch (kind)
            {
                case "队长移除":
                    await leader.Send(new C.DelMember { Name = member.Name }, token);
                    break;
                case "自行退出":
                    await member.Send(new C.SwitchGroup { AllowGroup = false }, token);
                    await member.Expect<S.SwitchGroup>(token, p => !p.AllowGroup);
                    break;
                case "队长解散":
                    await leader.Send(new C.DelMember { Name = leader.Name }, token);
                    break;
                case "队友离线":
                    member.Dispose();
                    break;
            }

            async Task OneNotice(Bot bot)
            {
                await bot.Expect<S.DeleteGroup>(token);
                await bot.Ping(token);
                if (bot.HasBuffered<S.DeleteGroup>(_ => true)) errors.Add(kind + " " + bot.Name + " 重复通知");
            }

            await OneNotice(leader);
            if (kind != "队友离线") await OneNotice(member);
        }
        Check.That(errors.Count == 0, string.Join("，", errors));
        return "移除、退出、解散和掉线，仍在线的双方只收到一次退队通知";
    }

    [Scenario(1455, "交易取消的原因和通知次数")]
    public static async Task<string> TradeCloseMessages(string root, string evidence, CancellationToken token)
    {
        var errors = new List<string>();
        foreach (bool unlocked in new[] { false, true })
        {
            byte[] bytes = new S.TradeCancel { Unlock = unlocked }.GetDeliveryBytes(false);
            Check.That(bytes.Length == Packet.HeaderSize + 1 && bytes[^1] == (unlocked ? 1 : 0) &&
                Packet.ReadServerFrame(bytes, 0, bytes.Length) is S.TradeCancel old && old.Unlock == unlocked,
                "旧取消或解锁消息的长度和内容不符");
        }
        foreach (string kind in new[] { "下线", "转身", "走开" })
        {
            await using var lab = new Lab(root, Path.Combine(evidence, kind));
            await lab.Start(Lab.FirstPort, token);
            using var first = await Join(1, Lab.FirstPort, true, token);
            using var second = await Join(2, Lab.FirstPort, true, token);
            await OpenTrade(first, second, token);
            await first.Send(new C.TradeGold { Amount = 20 }, token);
            await second.Expect<S.TradeGold>(token, p => p.Amount == 20);
            switch (kind)
            {
                case "下线": second.Dispose(); break;
                case "转身": await second.Send(new C.Turn { Direction = MirDirection.Down }, token); break;
                case "走开": await second.Send(new C.Walk { Direction = MirDirection.Right }, token); break;
            }
            async Task CheckNotice(Bot bot)
            {
                var message = await bot.Expect<S.TradeCancel>(token, p => !p.Unlock);
                await bot.Ping(token);
                byte[] frame = message.GetDeliveryBytes(false);
                bool valid = kind == "下线" ? frame.Length == Packet.HeaderSize + 2 && frame[^1] == 1
                    : frame.Length == Packet.HeaderSize + 1;
                if (!valid || bot.HasBuffered<S.TradeCancel>(p => !p.Unlock) || bot.Gold != Fixture.StartingGold)
                    errors.Add($"{kind} {bot.Name} 通知长度 {frame.Length}，金币 {bot.Gold}");
            }

            await CheckNotice(first);
            if (kind != "下线") await CheckNotice(second);
        }
        Check.That(errors.Count == 0, string.Join("，", errors));
        return "对方离线、转身和走开各一次，解锁和普通取消保持原消息，金币退回";
    }

    [Scenario(1456, "寄售与拍卖费率和实收提示")]
    public static Task<string> MarketAmounts(string root, string evidence, CancellationToken token)
    {
        foreach (var (rate, shown) in new[] { (0.05F, "5%"), (0.125F, "12.5%"), (0F, "0%") })
        {
            var (consignment, auction) = GameLanguage.MarketRules(rate);
            Check.That(consignment.Contains(shown) && auction.Contains(shown), $"寄售和拍卖应显示 {shown}");
        }
        return Task.FromResult("寄售与拍卖说明显示当前费率，含整数、小数和免手续费");
    }

    [Scenario(1457, "配方数量提醒和实际收取")]
    public static async Task<string> RecipeStackNotice(string root, string evidence, CancellationToken token)
    {
        string dir = Path.Combine(evidence, "配方限量");
        await using var lab = new Lab(root, dir);
        await StartWithScripts(lab, "early-features", token, node =>
        {
            string folder = Path.Combine(node, "Envir", "Recipe");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "RegressionSword.txt"),
                "[Recipe]\nAmount 1\nChance 100\nGold 17\n[Ingredients]\n; 数量\n\nQaEarlyStone 18 0 ; 石头\n");
            File.WriteAllText(Path.Combine(folder, "QaEarlyHat.txt"), "[Ingredients]\nQaEarlyStone 10\n");
            WriteNpc(node, "RegressionGuide", "[@Main]\n#SAY\n配方\n<材料/@Prepare> <制作/@Craft>\n\n" +
                "[@Prepare]\n#ACT\nGIVE QaEarlyStone 10\n\n[@Craft]\n#SAY\n选择配方\n\n[Recipe]\nRegressionSword\n");
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);
        var recipe = (await bot.Expect<S.NewRecipeInfo>(token, p => p.Info.Item.ItemIndex == Fixture.Sword)).Info;
        var normal = (await bot.Expect<S.NewRecipeInfo>(token, p => p.Info.Item.ItemIndex == 40)).Info;
        Check.That(recipe.Ingredients.Single().Count == 10 && normal.Ingredients.Single().Count == 10,
            "显示的材料数量或正常配方不符");
        await bot.Select(await OpenGuide(bot, token), "@Prepare", token);
        await bot.Ping(token);
        var stones = bot.Bag.Values.Single(item => item.ItemIndex == 42);
        Check.That(stones.Count == 10, "制作前的材料数不符");
        uint before = bot.Gold;
        int swords = bot.Bag.Values.Count(item => item.ItemIndex == Fixture.Sword);
        await bot.Select(await OpenGuide(bot, token), "@Craft", token);
        var list = await bot.Expect<S.NPCGoods>(token, goods => goods.Type == PanelType.Craft);
        var item = list.List.Single(i => i.ItemIndex == Fixture.Sword);
        await bot.Send(new C.CraftItem { UniqueID = item.UniqueID, Count = 1, Slots = Enumerable.Range(0, bot.InitialInventory.Length).ToArray() }, token);
        var craft = await bot.Expect<S.CraftItem>(token);
        await bot.Ping(token);
        Check.That(craft.Success && !bot.Bag.ContainsKey(stones.UniqueID) && bot.Gold == before - 17 &&
            bot.Bag.Values.Count(i => i.ItemIndex == Fixture.Sword) == swords + 1, "制作收取或成品数量不符");
        await lab.Stop();
        var log = File.ReadAllLines(Path.Combine(dir, $"server-{Lab.FirstPort}-reopen.log"));
        var warnings = log.Where(line => line.Contains("配方") && line.Contains("QaEarlyStone")).ToArray();
        Check.That(warnings.Length == 1 && new[] { "RegressionSword.txt", "第 8 行", "18", "10" }.All(warnings[0].Contains),
            $"材料限量提醒 {warnings.Length} 条，要求只有一条并标明文件、原行号、原数和实收数");
        return "材料写 18，显示和实收 10，成品 1 件，金币 17，正常数量不提醒";
    }

    [Scenario(1458, "拍卖到期时卖方提示的实收金额")]
    public static async Task<string> AuctionNetMessage(string root, string evidence, CancellationToken token)
    {
        string dir = Path.Combine(evidence, "拍卖实收");
        await using (var lab = new Lab(root, dir)) await lab.Start(Lab.FirstPort, token, "storage-AuctionNetMessage");
        string message = File.ReadAllText(Path.Combine(dir, "结算提示.txt"));
        Check.That(message.Contains(NetPrice(6001).ToString("#,##0")) && !message.Contains(6001.ToString("#,##0")),
            $"拍卖实收应为 {NetPrice(6001)}，提示为 {message}");
        return "拍卖到期消息与实际结算一致，原买家收到拍品一次";
    }

    internal static void RulesAuctionNetMessage(Envir world, string report) => WithRuntimeConnection(line =>
    {
        const BindingFlags inner = BindingFlags.NonPublic | BindingFlags.Instance;
        var seller = new CharacterInfo { Index = 1, Name = "卖家", AccountInfo = new AccountInfo() };
        var buyer = new CharacterInfo { Index = 2, Name = "买家", AccountInfo = new AccountInfo() };
        seller.AccountInfo.Characters.Add(seller);
        buyer.AccountInfo.Characters.Add(buyer);
        world.CharacterList.AddRange([seller, buyer]);
        var player = new PlayerObject { Info = seller, Account = seller.AccountInfo, Connection = line };
        seller.Player = player;
        var sword = world.CreateFreshItem(world.ItemInfoList.Single(i => i.Index == Fixture.Sword));
        var auction = new AuctionInfo(seller, sword, 5000, MarketItemType.Auction)
        {
            ConsignmentDate = world.Now.AddDays(-Globals.ConsignmentLength - 1),
            CurrentBuyerInfo = buyer, CurrentBuyerIndex = buyer.Index, CurrentBid = 6001
        };
        world.Auctions.AddLast(auction);
        var settle = typeof(Envir).GetMethod("ProcessAuction", inner)!;
        settle.Invoke(world, null);
        settle.Invoke(world, null);
        var queue = (IEnumerable<Packet>)typeof(MirConnection).GetField("_sendList", inner)!.GetValue(line)!;
        var text = queue.OfType<S.Chat>().Single(p => p.Type == ChatType.Hint).Message;
        Check.That(auction.Sold && buyer.Mail.SelectMany(m => m.Items).Count(i => i.UniqueID == sword.UniqueID) == 1,
            "到期后拍品归属不符");
        File.WriteAllText(Path.Combine(report, "结算提示.txt"), text);
    });
}