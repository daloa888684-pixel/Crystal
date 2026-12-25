using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(121, "仓库存取与断线回读")]
    public static async Task<string> StorageCustody(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "仓库资产"));
        await lab.Start(Lab.FirstPort, token);
        ulong sword;
        int bagSlot;
        using (var owner = await Join(1, Lab.FirstPort, true, token))
        {
            sword = owner.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            bagSlot = Array.FindIndex(owner.InitialInventory, item => item?.UniqueID == sword);
            Check.That(bagSlot >= 0, "未定位起始木剑");
            await OpenStorage(owner, token);
            await owner.Send(new C.StoreItem { From = bagSlot, To = -1 }, token);
            await owner.Expect<S.StoreItem>(token, result => !result.Success && result.To == -1);
            await owner.Send(new C.StoreItem { From = bagSlot, To = 0 }, token);
            await owner.Expect<S.StoreItem>(token, result => result.Success && result.To == 0);
            await owner.Send(new C.StoreItem { From = bagSlot, To = 0 }, token);
            await owner.Expect<S.StoreItem>(token, result => !result.Success && result.To == 0);
        }

        await lab.Stop();
        var deposited = ReadAccounts(lab).Single();
        Check.That(deposited.Storage.Count(item => item.UniqueID == sword) == 1 &&
            deposited.Characters.Single().Items.All(item => item.UniqueID != sword), "存入后库袋归属不符");
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using (var owner = await Join(1, Lab.FirstPort, false, token))
        {
            var storage = await OpenStorage(owner, token);
            Check.That(storage[0]?.UniqueID == sword && !owner.Bag.ContainsKey(sword), "重登后仓库和背包的编号不符");
            await owner.Send(new C.TakeBackItem { From = 0, To = int.MaxValue }, token);
            await owner.Expect<S.TakeBackItem>(token, result => !result.Success && result.To == int.MaxValue);
            await owner.Send(new C.TakeBackItem { From = 0, To = bagSlot }, token);
            await owner.Expect<S.TakeBackItem>(token, result => result.Success && result.To == bagSlot);
            await owner.Send(new C.TakeBackItem { From = 0, To = bagSlot }, token);
            await owner.Expect<S.TakeBackItem>(token, result => !result.Success && result.To == bagSlot);
        }

        await lab.Stop();
        var final = ReadAccounts(lab).Single();
        Check.That(final.Storage.All(item => item.UniqueID != sword) &&
            final.Characters.Single().Items.Count(item => item.UniqueID == sword) == 1 &&
            final.Gold == Fixture.StartingGold && final.Credit == 0, "取回后资产数量或归属错误");
        return "越界及重复存取均被拒绝，断线停服后唯一木剑在仓库和角色间仅保留一份，金币元宝未变";
    }

    [Scenario(122, "邮件附件与重复领取")]
    public static async Task<string> ParcelCustody(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "邮件资产"));
        await lab.Start(Lab.FirstPort, token);
        ulong sword;
        uint fee;
        const uint gift = 100;
        using (var sender = await Join(1, Lab.FirstPort, true, token))
        using (var receiver = await Join(2, Lab.FirstPort, true, token))
        {
            sword = sender.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            await receiver.Send(new C.SendMail { Name = sender.Name, Message = "余额不足", Gold = Fixture.StartingGold + 1 }, token);
            await receiver.Expect<S.MailSent>(token, result => result.Result == -1);
            Check.That(receiver.Gold == Fixture.StartingGold, "拒发邮件扣减了金币");
            var attachment = new ulong[] { sword, 0, 0, 0, 0 };
            await sender.Send(new C.MailCost { Gold = gift, ItemsIdx = attachment }, token);
            fee = (await sender.Expect<S.MailCost>(token)).Cost;
            await sender.Send(new C.SendMail { Name = receiver.Name, Message = "QA-PARCEL", Gold = gift, ItemsIdx = attachment }, token);
            await sender.Expect<S.MailSent>(token, result => result.Result == 1);
            var delivered = await receiver.Expect<S.ReceiveMail>(token, packet => packet.Mail.Any(mail => mail.Message == "QA-PARCEL"));
            var parcel = delivered.Mail.Single(mail => mail.Message == "QA-PARCEL");
            Check.That(parcel.Gold == gift && parcel.Items.Single().UniqueID == sword, "寄出附件与预期不符");
            Check.That(sender.Gold == Fixture.StartingGold - gift - fee && !sender.Bag.ContainsKey(sword),
                "寄件人没有按附件及邮资实际结算");
            await receiver.Send(new C.CollectParcel { MailID = parcel.MailID }, token);
            await receiver.Expect<S.ParcelCollected>(token, result => result.Result == 1);
            await receiver.Send(new C.CollectParcel { MailID = parcel.MailID }, token);
            await receiver.Ping(token);
            Check.That(receiver.Gold == Fixture.StartingGold + gift && receiver.Bag.ContainsKey(sword),
                "领取或重复领取后金币、附件不符");
        }

        await lab.Stop();
        var accounts = ReadAccounts(lab);
        var recipient = accounts.Single(account => account.AccountID.Equals("QaAccount002", StringComparison.OrdinalIgnoreCase));
        Check.That(accounts.Sum(account => (long)account.Gold) == 2L * Fixture.StartingGold - fee &&
            accounts.All(account => account.Credit == 0) &&
            accounts.SelectMany(account => account.Characters).SelectMany(role => role.Items).Count(item => item.UniqueID == sword) == 1 &&
            recipient.Characters.Single().Items.Any(item => item.UniqueID == sword), "停服存档的币或附件归属不符");
        var persisted = recipient.Characters.Single().Mail.Single(mail => mail.Message == "QA-PARCEL");
        Check.That(persisted.Collected && persisted.Gold == 0 && persisted.Items.Length == 0, "已领附件仍留在邮件存档");
        return "余额不足拒发，附件和金币单次到账，重复领取无重复结算，停服存档只剩领取凭据";
    }

    private static async Task<UserItem?[]> OpenStorage(Bot owner, CancellationToken token)
    {
        uint guide = await OpenGuide(owner, token);
        await owner.Select(guide, "@Storage", token);
        await owner.Expect<S.NPCStorage>(token);
        return (await owner.Expect<S.UserStorage>(token)).Storage;
    }
}
