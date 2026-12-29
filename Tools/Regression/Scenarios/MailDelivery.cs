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

    [Scenario(1432, "玩家信箱容量与寄信间隔")]
    public static async Task<string> PlayerMailbox(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "两种寄信");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-PlayerMailbox");
        var rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        Check.That(rows.Length == 6 && rows.All(x => x.StartsWith("通过 ")), string.Join("，", rows.Where(x => !x.StartsWith("通过 "))));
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
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    });
}
