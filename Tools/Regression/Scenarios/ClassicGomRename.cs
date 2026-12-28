using System.Diagnostics;
using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class ClassicGomRenameProfile() : ClassicGomProfile("Rename")
{
    /// <summary>建世界时定的到期时间：开服那次检查还没到，重启那次已经过了。</summary>
    public const int RentSeconds = 60;

    public override void World(Envir world)
    {
        ItemInfo blade = Item(world, "验收租剑", ItemType.Weapon), other = Item(world, "验收租刀", ItemType.Weapon);
        world.MapInfoList.Add(new MapInfo { Index = 2, FileName = "regression-dull", Title = "验收没经验", NoExperience = true });
        world.MapIndex = 2;
        CharacterInfo lender = Role(world, 1, true, 40), renter = Role(world, 2, false, 40, blade), admin = Role(world, 3, true, 40), second = Role(world, 4, false, 40);
        var due = DateTime.Now.AddSeconds(RentSeconds);
        // 1 号租给 2 号一把，放背包；4 号租给 1 号一把，放身上。
        Rent(lender, renter, renter.Inventory[0]);
        Rent(second, lender, lender.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(other));
        // 3 号离线挂了五分钟，回来的地图不给经验。
        admin.CurrentMapIndex = admin.BindMapIndex = 2;
        CharacterExtraStore.Get(admin).OfflinePlay = new OfflinePlayRecord { FromUtc = DateTime.UtcNow.AddMinutes(-10), Minutes = 5, ExpPerMinute = 1000 };
        world.SaveAccounts();
        CharacterExtraStore.TrySave();

        void Rent(CharacterInfo owner, CharacterInfo borrower, UserItem item)
        {
            item.RentalInformation = new RentalInformation { OwnerName = owner.Name, ExpiryDate = due };
            owner.RentedItems.Add(new ItemRentalInformation { ItemId = item.UniqueID, ItemName = item.Info.Name, RentingPlayerName = borrower.Name, ItemReturnDate = due });
            borrower.HasRentedItem = true;
        }
    }

    public override void Scripts()
    {
        base.Scripts();
        File.Copy(Path.Combine(Settings.MapPath, "regression.map"), Path.Combine(Settings.MapPath, "regression-dull.map"));
    }
}

internal static partial class Scenarios
{
    [Scenario(324, "老 GOM 改名后的租借、行会、排行榜和断电")]
    public static async Task<string> ClassicGomRename(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "老GOM改名以后");
        var due = DateTime.Now.AddSeconds(ClassicGomRenameProfile.RentSeconds + 20);
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "classic-gom-Rename");
        using (var one = await Join(1, Lab.FirstPort, false, token))
        using (var admin = await Join(3, Lab.FirstPort, false, token))
        {
            // 不给经验的地图：先留着。换张地图再上线才给，中间在线的时间不算。
            await Notice(admin, "离线挂机算了 5 分钟。这张地图不给经验，先留着，换张地图再上线就给你。");
            await admin.Ping(token);
            Check.That(!admin.HasBuffered<S.GainExperience>(_ => true), "不给经验的地图上给了经验");
            await one.Chat("@CREATEGUILD QaGuildA", token);
            await one.Expect<S.GuildStatus>(token, packet => packet.GuildName == "QaGuildA");
            await admin.Chat("@MAPMOVE regression 22 18", token);
            await admin.Expect<S.MapChanged>(token);
        }
        await lab.Stop(); // 行会先存一次，里面是旧名字

        await lab.Start(Lab.FirstPort, token, "resume-node");
        using (var one = await Join(1, Lab.FirstPort, false, token))
        using (var admin = await Join(3, Lab.FirstPort, false, token))
        using (var renter = await Join(2, Lab.FirstPort, false, token))
        {
            Check.That(admin.EnteredLevel == 40 && admin.EnteredExperience == 0, "经验在人物资料前面就给了");
            await Notice(admin, "离线挂机算了 5 分钟，得到 5,000 点经验。");
            await admin.Expect<S.GainExperience>(token, packet => packet.Amount == 5000);
            await one.Select(await OpenGuide(one, token), "@Rename", token);
            await one.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:改完 出租人新名");
            await renter.Select(await OpenGuide(renter, token), "@Rename2", token);
            await renter.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:改完 租客新名");
        }
        await Task.Delay(1500, token);
        using (var renter = new Bot()) // 重新上线会再排一次名。管理员不上榜，所以看租客
        {
            await Enter(renter, "QaAccount002", "租客新名");
            await renter.Send(new C.GetRanking { RankType = 0, RankIndex = 0 }, token);
            var ranking = await renter.Expect<S.Rankings>(token);
            Check.That(ranking.ListingDetails.Count(row => row.Name == "租客新名") == 1 && ranking.ListingDetails.All(row => row.Name != "QaRole002") && ranking.Listings.Distinct().Count() == ranking.Listings.Count,
                "排行榜上不是刚好一行新名字：" + string.Join('、', ranking.ListingDetails.Select(row => row.Name)));
        }

        // 行会还没轮到存盘就断电。再开服：会长还是会长，到期的东西各回各家。
        string[] ready = File.ReadAllText(Directory.GetFiles(lab.NodeDirectory(Lab.FirstPort), "ready-*.json").MaxBy(File.GetLastWriteTimeUtc)!).Split(':');
        using (var host = Process.GetProcessById(int.Parse(ready[1])))
        {
            host.Kill();
            await host.WaitForExitAsync(token);
        }
        if (due > DateTime.Now) await Task.Delay(due - DateTime.Now, token);
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var back = new Bot();
        await Enter(back, "QaAccount001", "出租人新名");
        var status = await back.Expect<S.GuildStatus>(token);
        Check.That(status.GuildName == "QaGuildA" && status.GuildRankName == "Leader", $"断电以后行会不对：{status.GuildName} {status.GuildRankName}");
        await Mailed(back, "验收租剑", "租客新名");
        Check.That(back.InitialEquipment[(int)EquipmentSlot.Weapon] == null, "到期的租刀还在身上");
        using var second = await Join(4, Lab.FirstPort, false, token);
        await Mailed(second, "验收租刀", "出租人新名");
        using var last = new Bot();
        await Enter(last, "QaAccount002", "租客新名");
        Check.That(last.InitialInventory.All(item => item == null), "到期的租剑还在租的人包里");
        return "改名以后租出去的东西到期照样还给主人；行会没存盘就断电，会长还是会长；排行榜只有一行；离线经验在人物资料后面给，不给经验的地图上先留着";

        async Task Enter(Bot bot, string account, string name)
        {
            await bot.Open(Lab.FirstPort, token);
            await bot.Enter(account, Lab.Password, name, false, token);
        }
        async Task Notice(Bot bot, string text)
        {
            var chat = await bot.Expect<S.Chat>(token, chat => chat.Message.StartsWith("离线挂机"));
            Check.That(chat.Message == text, "离线挂机的提示不对：" + chat.Message);
        }
        async Task Mailed(Bot bot, string item, string sender)
        {
            var letters = await bot.Expect<S.ReceiveMail>(token, packet => packet.Mail.Any(mail => mail.Items.Count > 0));
            Check.That(letters.Mail.Any(mail => mail.SenderName == sender && mail.Items.Any(entry => bot.Items[entry.ItemIndex].Name == item)), $"没收到「{item}」");
        }
    }
}
