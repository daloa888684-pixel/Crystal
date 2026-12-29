using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1431, "玩家包裹先领取后删除")]
    public static async Task<string> PlayerParcels(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "玩家包裹"));
        await lab.Start(port, token);
        ulong sword;
        uint fee;
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            sword = a.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            ulong[] items = [sword, 0, 0, 0, 0];
            await a.Send(new C.MailCost { ItemsIdx = items }, token);
            fee = (await a.Expect<S.MailCost>(token)).Cost;
            await a.Send(new C.SendMail { Name = b.Name, Message = "物品", ItemsIdx = items }, token);
            await b.Send(new C.SendMail { Name = a.Name, Message = "金币", Gold = 70 }, token);
            await a.Expect<S.MailSent>(token, p => p.Result == 1);
            await b.Expect<S.MailSent>(token, p => p.Result == 1);
            foreach (var recipient in new[] { a, b })
            {
                var mail = (await recipient.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Message is "金币" or "物品")))
                    .Mail.Single(m => m.Message is "金币" or "物品");
                // 进图时的空信箱也在队列里，只检查这次删除返回的列表。
                while (recipient.HasBuffered<S.ReceiveMail>(_ => true)) await recipient.Expect<S.ReceiveMail>(token);
                await recipient.Send(new C.DeleteMail { MailID = mail.MailID }, token);
                await recipient.Ping(token);
                var update = await recipient.Expect<S.ReceiveMail>(token);
                var kept = update.Mail.SingleOrDefault(m => m.MailID == mail.MailID);
                Check.That(kept != null && (recipient == a ? kept.Gold == 70 : kept.Items.Single().UniqueID == sword), mail.Message + "未保留");
                Check.That(recipient.HasBuffered<S.Chat>(m => m.Message.Contains("请先领走里面的东西，再删除邮件")), "缺少领取提示");
                await recipient.Send(new C.CollectParcel { MailID = mail.MailID }, token);
                await recipient.Expect<S.ParcelCollected>(token, p => p.Result == 1);
                await recipient.Send(new C.CollectParcel { MailID = mail.MailID }, token);
                await recipient.Send(new C.DeleteMail { MailID = mail.MailID }, token);
                await recipient.Expect<S.ReceiveMail>(token, p => p.Mail.All(m => m.MailID != mail.MailID));
            }
            Check.That(a.Gold == Fixture.StartingGold - fee + 70 && b.Gold == Fixture.StartingGold - 70 &&
                !a.Bag.ContainsKey(sword) && b.Bag.ContainsKey(sword), "收件后金币或物品不符");
        }
        await lab.Stop();
        var saved = ReadAccounts(lab);
        Check.That(saved.Sum(a => (long)a.Gold) == 2 * Fixture.StartingGold - fee &&
            saved.SelectMany(a => a.Characters).All(c => c.Mail.All(m => m.Message is not ("物品" or "金币"))) &&
            saved.SelectMany(a => a.Characters).Single(c => c.Items.Any(i => i.UniqueID == sword)).Name == "QaRole002", "包裹结算存档不符");
        return "金币和装备分别核对，领取一次，清空后可删";
    }

    [Scenario(1473, "穿戴绑定与包裹邮资结算")]
    public static async Task<string> BoundParcels(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        const uint gift = 1000;
        await using var lab = new Lab(root, evidence);
        await lab.Start(port, token, "market-assets");
        uint fee;
        SavedCharacter senderItems, receiverItems;
        using (var sender = await Join(1, port, true, token))
        using (var receiver = await Join(2, port, true, token))
        {
            senderItems = ItemsBeforeTrade(sender);
            receiverItems = ItemsBeforeTrade(receiver);
            var sword = senderItems.Items.Single(i => i.ItemIndex == Fixture.Sword);
            ulong[] parcel = [sword.UniqueID, 0, 0, 0, 0];
            await lab.RequestConfiguration(port, "deal-已绑定", "QA-DEAL-已绑定", token);
            await sender.Send(new C.MailCost { ItemsIdx = parcel, Gold = gift }, token);
            fee = (await sender.Expect<S.MailCost>(token)).Cost;
            Check.That(fee > 0 && fee + gift <= sender.Gold, "验收需要足够的金币和非零邮费");
            var request = new C.SendMail { Name = receiver.Name, Message = "寄装备", ItemsIdx = parcel, Gold = gift };
            await sender.Send(request, token);
            var reply = await sender.Expect<S.MailSent>(token);
            await receiver.Ping(token);
            Check.That(reply.Result == -1 && sender.Gold == Fixture.MarketGold && sender.Bag.ContainsKey(sword.UniqueID) &&
                sender.HasBuffered<S.Chat>(p => p.Message.Contains("绑定") && p.Message.Contains("邮寄")) &&
                !receiver.HasBuffered<S.ReceiveMail>(p => p.Mail.Any(m => m.Message == request.Message)),
                "绑定装备的寄信提示、原物、邮费或收件箱不符");

            await lab.RequestConfiguration(port, "deal-未穿过", "QA-DEAL-未穿过", token);
            await sender.Send(request, token);
            await sender.Expect<S.MailSent>(token, p => p.Result == 1);
            var mail = (await receiver.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Message == request.Message)))
                .Mail.Single(m => m.Message == request.Message);
            Check.That(mail.Gold == gift && mail.Items.Single().UniqueID == sword.UniqueID &&
                sender.Gold == Fixture.MarketGold - gift - fee && !sender.Bag.ContainsKey(sword.UniqueID), "未穿装备的寄件扣款或编号不符");
            await receiver.Send(new C.CollectParcel { MailID = mail.MailID }, token);
            await receiver.Ping(token);
            Check.That(receiver.Gold == Fixture.MarketGold + gift && receiver.Bag.ContainsKey(sword.UniqueID), "装备或金币未到账");
            senderItems = senderItems with { Items = senderItems.Items.Where(i => i.UniqueID != sword.UniqueID).ToArray() };
            receiverItems = receiverItems with { Items = receiverItems.Items.Append(sword).OrderBy(i => i.UniqueID).ToArray() };
        }
        await lab.Stop();
        CheckTradeAccounts(lab, Fixture.MarketGold - gift - fee, Fixture.MarketGold + gift, senderItems, receiverItems);
        return $"绑定装备留在寄件人背包，未穿装备可寄。实扣邮费 {fee}，附金 {gift}，停服后逐件对账";
    }

    [Scenario(1432, "玩家信箱容量与寄信间隔")]
    public static async Task<string> PlayerMailbox(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "两种寄信");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-PlayerMailbox");
        var rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        Check.That(rows.Length == 7 && rows.All(x => x.StartsWith("通过 ")), string.Join("，", rows.Where(x => !x.StartsWith("通过 "))));
        return "两种寄信均按设置核对容量、重试、邮资与成功后的十秒间隔";
    }

    internal static void RulesPlayerMailbox(Envir world, string report) => WithRuntimeConnection(line =>
    {
        var rows = new List<string>();
        var sender = new CharacterInfo { Index = 91, Name = "验收寄件", AccountInfo = new AccountInfo { Gold = 5000 }, Heroes = [] };
        var receiver = new CharacterInfo { Index = 92, Name = "验收收件", AccountInfo = new AccountInfo() };
        world.CharacterList.AddRange([sender, receiver]);
        var player = new PlayerObject { Info = sender, Connection = line, Account = sender.AccountInfo, Stats = new Stats() };
        sender.Mount = new MountInfo(player);
        foreach (bool parcel in new[] { false, true })
        foreach (int capacity in new[] { 2, 51, 100 })
            RecordContinuity(rows, (parcel ? "包裹" : "文字") + capacity, () =>
            {
                Settings.MailCapacity = (uint)capacity;
                player.NextMailTime = 0;
                uint gold = sender.AccountInfo.Gold;
                receiver.Mail.Clear();
                for (int i = 0; i < capacity; i++) receiver.Mail.Add(new MailInfo(receiver.Index));
                void Send(string name)
                {
                    if (parcel) player.SendMail(name, "验收包裹", 37, new ulong[5], false);
                    else player.SendMail(name, "验收文字");
                }
                Send(receiver.Name);
                Check.That(player.NextMailTime == 0 && receiver.Mail.Count == capacity && sender.AccountInfo.Gold == gold, "满箱仍寄出或开始计时");
                receiver.Mail.RemoveAt(0);
                Send("未登记");
                Check.That(player.NextMailTime == 0 && sender.AccountInfo.Gold == gold, "收件人无效时开始计时");
                Send(receiver.Name);
                Check.That(receiver.Mail.Count == capacity && receiver.Mail.Last().Gold == (parcel ? 37 : 0) &&
                    player.NextMailTime == world.Time + 10000 && sender.AccountInfo.Gold == gold - (parcel ? 37 : 0), "容量、扣款或间隔不符");
                receiver.Mail.RemoveAt(0);
                Send(receiver.Name);
                Check.That(receiver.Mail.Count == capacity - 1 && sender.AccountInfo.Gold == gold - (parcel ? 37 : 0), "间隔内又寄了一封");
            });
        RecordContinuity(rows, "整件包裹", () =>
        {
            player.NextMailTime = 0;
            receiver.Mail.Clear();
            uint gold = sender.AccountInfo.Gold;
            var stamp = new UserItem(new ItemInfo { Type = ItemType.Nothing, Shape = 1 }) { UniqueID = 11, Count = 2 };
            var first = new UserItem(new ItemInfo { Type = ItemType.Weapon }) { UniqueID = 12, Count = 1 };
            var gem = new UserItem(new ItemInfo { Type = ItemType.Socket }) { UniqueID = 13, Count = 1, SoulBoundId = sender.Index };
            var ring = new UserItem(new ItemInfo { Type = ItemType.Ring }) { UniqueID = 14, Count = 1, Slots = [gem] };
            sender.Inventory[0] = stamp;
            sender.Inventory[1] = first;
            sender.Inventory[2] = ring;
            player.SendMail(receiver.Name, "装备", 37, [first.UniqueID, ring.UniqueID, 0, 0, 0], true);
            Check.That(sender.Inventory[0] == stamp && stamp.Count == 2 && sender.Inventory[1] == first &&
                sender.Inventory[2] == ring && ring.Slots[0] == gem && sender.AccountInfo.Gold == gold &&
                receiver.Mail.Count == 0 && player.NextMailTime == 0, "整件包裹、邮票、金币或间隔不符");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    });
}
