using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(209, "ET 邮件发放、满包与重启领取")]
    public static async Task<string> EtRewardMail(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        const byte version = C.ClientVersion.EtMailVersion;
        const string title = "奖励 标题\n正文\n第二行";
        await using var lab = new Lab(root, Path.Combine(evidence, "ET奖励邮件"));
        await lab.Start(port, token, "et-mail");
        ulong id, itemId;
        using (var a = await Join(1, port, true, token, version))
        using (var b = await Join(2, port, true, token, version))
        {
            await Select(a, "@Reject", "QA-ET-REJECT");
            for (int i = 0; i < 9; i++) await a.Expect<S.Chat>(token, m => m.Message.StartsWith("奖励邮件未发送。", StringComparison.Ordinal));
            await Select(a, "@Award", "QA-ET-POST");
            var list = await a.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Message == title));
            var mail = list.Mail.Single();
            id = mail.MailID;
            itemId = mail.Items.Single().UniqueID;
            Check.That(mail.Gold == 37 && mail.Credit == 125 && !mail.Collected && !mail.Opened &&
                mail.Items.Single().ItemIndex == Fixture.Sword && !a.Bag.ContainsKey(itemId), "待领邮件与脚本不符");
            await b.Send(new C.CollectParcel { MailID = id }, token);
            await b.Ping(token);
            Check.That(!b.HasBuffered<S.ReceiveMail>(p => p.Mail.Count != 0) && !b.HasBuffered<S.ParcelCollected>(_ => true) &&
                b.Credit == 0 && b.Gold == Fixture.StartingGold && !b.Bag.ContainsKey(itemId), "邮件发给了非本人或能被他人提取");
            await a.Send(new C.DeleteMail { MailID = id }, token);
            await a.Expect<S.Chat>(token, p => p.Message.Contains("先提取奖励附件", StringComparison.Ordinal));
            await a.Send(new C.ReadMail { MailID = id }, token);
            await a.Expect<S.Chat>(token, p => p.Message == "QA-READ:101");
            await a.Send(new C.ReadMail { MailID = id }, token);
            await Select(a, "@Pack", "QA-ET-PACK");
            await a.Until(() => a.Bag.Count == a.InitialInventory.Length, token);
            await a.Send(new C.CollectParcel { MailID = id }, token);
            await a.Expect<S.Chat>(token, p => p.Message.Contains("背包已满。", StringComparison.Ordinal));
            await a.Ping(token);
            Check.That(!a.HasBuffered<S.Chat>(Callback) && !a.HasBuffered<S.ParcelCollected>(_ => true) &&
                !a.Bag.ContainsKey(itemId) && a.Credit == 0 && a.Gold == Fixture.StartingGold, "重读或满包装入触发回调或到账");
            await Select(a, "@Groups", "QA-ET-GROUP");
            var aa = await a.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Message == "GOM\nGOM-ONLINE"));
            var bb = await b.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Message == "GOM\nGOM-ONLINE"));
            string[] common = ["QA-ONLINE\n测试在线", "QA-ALL\n测试全服", "100\n旧版标题", "GOM\nGOM-ONLINE"];
            Check.That(aa.Mail.Select(m => m.Message).Order().SequenceEqual(common.Append(title).Append("QA-SELF\n测试 自己").Order()) &&
                bb.Mail.Select(m => m.Message).Order().SequenceEqual(common.Order()), "SELF、ONLINE、ALL 或 GOM 发送方式分流错误");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var old = await Join(1, port, false, token))
        {
            var list = await old.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.MailID == id));
            var mail = list.Mail.Single(m => m.MailID == id);
            Check.That(mail.Credit == 0 && mail.Message.Contains("更新客户端", StringComparison.Ordinal) && mail.Opened &&
                mail.Gold == 37 && mail.Items.Single().UniqueID == itemId, "旧端元宝提示或其余附件错误");
            await old.Send(new C.CollectParcel { MailID = id }, token);
            await old.Expect<S.Chat>(token, p => p.Message.Contains("更新客户端", StringComparison.Ordinal));
            await Select(old, "@Offline", "QA-ET-OFFLINE");
            var offline = await old.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Message == "QA-EVERY\nBOTH"));
            Check.That(offline.Mail.Count(m => m.Message == "QA-WEB\nONLY") == 1 && old.Credit == 0,
                "ONLINE 遗漏当前在线角色或旧端提走了元宝");
            await old.Send(new C.LogOut(), token);
            await old.Expect<S.LogOutSuccess>(token);
        }
        using (var a = await Join(1, port, false, token, version))
        using (var b = await Join(2, port, false, token, version))
        {
            var aa = await a.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.MailID == id));
            var gift = aa.Mail.Single(m => m.MailID == id);
            var bb = await b.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Message == "QA-EVERY\nBOTH"));
            Check.That(gift.Gold == 37 && gift.Credit == 125 && gift.Items.Single().UniqueID == itemId &&
                !bb.Mail.Any(m => m.Message == "QA-WEB\nONLY") && bb.Mail.Count == 5, "重登后邮件内容或离线分流错误");
            await a.Send(new C.ReadMail { MailID = id }, token);
            await Select(a, "@Release", "QA-ET-RELEASE");
            await a.Until(() => a.Bag.Count == a.InitialInventory.Length - 1, token);
            await a.Send(new C.CollectParcel { MailID = id }, token);
            await a.Expect<S.ParcelCollected>(token, p => p.Result == 1);
            await a.Expect<S.Chat>(token, p => p.Message == "QA-TAKE:101");
            var details = await a.Expect<S.ItemInstanceDetails>(token, p => p.ItemId == itemId);
            Check.That((int)details.Restrictions == 7 && (int)details.MailRules == 504, "九项绑定限制未全部读回");
            await a.Send(new C.DropItem { UniqueID = itemId, Count = 1 }, token);
            await a.Expect<S.DropItem>(token, p => p.UniqueID == itemId && !p.Success);
            await a.Send(new C.CollectParcel { MailID = id }, token);
            await a.Ping(token);
            Check.That(a.Credit == 125 && a.Gold == Fixture.StartingGold + 37 && a.Bag.ContainsKey(itemId) &&
                !a.HasBuffered<S.Chat>(Callback) && !a.HasBuffered<S.ParcelCollected>(_ => true), "重复领取、重复回调或禁止丢弃失效");
            await Select(a, "@Limit", "QA-ET-LIMIT");
            var limit = await a.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Credit == uint.MaxValue));
            await a.Send(new C.CollectParcel { MailID = limit.Mail.Single(m => m.Credit == uint.MaxValue).MailID }, token);
            await a.Expect<S.Chat>(token, p => p.Message.Contains("元宝余额会超过上限", StringComparison.Ordinal));
            await Select(a, "@Text", "QA-ET-TEXT");
            var text = await a.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Message == "QA-TEXT\nORDINARY"));
            var note = text.Mail.Single(m => m.Message == "QA-TEXT\nORDINARY");
            Check.That(note.Collected && !note.HasAttachments && text.Mail.Any(m => m.Credit == uint.MaxValue) &&
                !a.HasBuffered<S.Chat>(Callback), "纯文本或余额上限处理错误");
            await a.Send(new C.ReadMail { MailID = note.MailID }, token);
            await a.Expect<S.Chat>(token, p => p.Message == "QA-READ:200");
        }

        await lab.Stop();
        var saved = ReadAccounts(lab);
        var role = saved.Single(a => a.AccountID == "QaAccount001").Characters.Single();
        var original = role.Mail.Single(m => m.Message == title);
        Check.That(original.Collected && original.Items.Length == 0 && original.Gold == 0 &&
            role.Items.Count(i => i.UniqueID == itemId) == 1 && saved.Sum(a => (long)a.Credit) == 125 &&
            saved.Sum(a => (long)a.Gold) == 2L * Fixture.StartingGold + 37, "存档币额、领取状态或唯一编号不符");
        return "九种错误整单拒绝，双账号及在线、离线投递，满包、旧端、重启保留，九项约束读回，重复领取、溢出保护及两类回调通过";

        async Task Select(Bot bot, string page, string expected) =>
            await ScriptMessage(bot, await OpenGuide(bot, token), page, expected, token);
        static bool Callback(S.Chat p) => p.Message.StartsWith("QA-READ:", StringComparison.Ordinal) ||
            p.Message.StartsWith("QA-TAKE:", StringComparison.Ordinal);
    }

    [Scenario(211, "ET 邮箱上限与分叠权限")]
    public static async Task<string> EtMailStacks(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        const byte version = C.ClientVersion.EtMailVersion;
        await using var lab = new Lab(root, Path.Combine(evidence, "ET邮件分叠"));
        await lab.Start(port, token, "et-mail-stack");
        ulong[] ids;
        ulong initial;
        using (var a = await Join(1, port, true, token, version))
        using (var b = await Join(2, port, true, token, version))
        {
            initial = a.Bag.Values.Single(i => i.ItemIndex == Fixture.Potion).UniqueID;
            await ScriptMessage(a, await OpenGuide(a, token), "@Stack", "QA-ET-STACK", token);
            await a.Expect<S.Chat>(token, p => p.Message.Contains("邮箱已满", StringComparison.Ordinal));
            var snapshot = await a.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Credit == 1));
            var stack = snapshot.Mail.Single(m => m.Message == "药品\n合包");
            var money = snapshot.Mail.Single(m => m.Credit == 1);
            ids = stack.Items.Select(i => i.UniqueID).ToArray();
            Check.That(snapshot.Mail.Count == 2 && stack.Items.Select(i => (int)i.Count).SequenceEqual(new[] { 10, 1, 2, 3 }) &&
                ids.Distinct().Count() == 4 && money.HasAttachments && money.Gold == 0 && money.Items.Count == 0,
                "邮箱上限、附件拆叠或纯元宝附件错误");
            foreach (ulong id in new[] { stack.MailID, money.MailID })
            {
                await a.Send(new C.CollectParcel { MailID = id }, token);
                await a.Expect<S.ParcelCollected>(token, p => p.Result == 1);
            }
            await a.Ping(token);
            await b.Ping(token);
            Check.That(a.Credit == 1 && b.Credit == 0 && !b.HasBuffered<S.ReceiveMail>(p => p.Mail.Count != 0),
                "纯元宝或收件人不符");
        }
        await lab.Stop();
        var actor = ReadAccounts(lab).Single(a => a.AccountID == "QaAccount001").Characters.Single();
        var potions = actor.Items.Where(i => i.ItemIndex == Fixture.Potion).ToDictionary(i => i.UniqueID, i => i.Count);
        using var details = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(lab.NodeDirectory(port), "Server.MirItemDetails.json")));
        Check.That(!details.RootElement.TryGetProperty(ids[2].ToString(), out _), "合叠后残留不存在的药品编号");
        Check.That(potions.Count == 4 && potions[initial] == 1 && potions[ids[0]] == 10 &&
            potions[ids[1]] == 3 && !potions.ContainsKey(ids[2]) && potions[ids[3]] == 3 &&
            actor.Mail.Length == 2 && actor.Mail.All(m => m.Collected && m.Items.Length == 0),
            "相同限制未合并或不同限制被合并");
        await lab.Start(port, token, "resume-node");
        using var relog = await Join(1, port, false, token, version);
        var bound = await relog.Expect<S.ItemInstanceDetails>(token, p => p.ItemId == ids[1]);
        var market = await relog.Expect<S.ItemInstanceDetails>(token, p => p.ItemId == ids[3]);
        Check.That(bound.Restrictions == S.InstanceItemRestrictions.Trade && market.MailRules == EtMailRule.Market &&
            relog.Bag[ids[1]].Count == 3 && relog.Bag[ids[3]].Count == 3 && relog.Credit == 1, "重启后两叠权限或币额不符");
        return "邮箱满时保留最早奖励，纯元宝领取、普通药与两种限制药分叠、相同限制合叠、重启读回通过";
    }

    [Scenario(210, "ET 邮件禁掉、销毁与死亡必掉一次")]
    public static async Task<string> EtMailDeathDrop(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        const byte version = C.ClientVersion.EtMailVersion;
        await using var lab = new Lab(root, Path.Combine(evidence, "ET邮件死亡规则"));
        await lab.Start(port, token, "et-mail");
        ulong once, keep, destroy, veto;
        using (var owner = await Join(1, port, true, token, version))
        using (var observer = await Join(2, port, true, token, version))
        {
            await ScriptMessage(owner, await OpenGuide(owner, token), "@Bound", "QA-ET-BOUND", token);
            var ids = await Collect("绑定规则\n1");
            (once, keep, destroy) = (ids[0], ids[1], ids[2]);
            await owner.Send(new C.DropItem { UniqueID = destroy, Count = 1 }, token);
            await owner.Expect<S.DropItem>(token, r => r.UniqueID == destroy && r.Success);
            await observer.Ping(token);
            Check.That(!observer.HasBuffered<S.ObjectItem>(p => p.Name == "验收木剑"), "扔掉即毁的武器落到地面");

            await Place(owner, 18, 15, token);
            await owner.Select(await OpenGuide(owner, token), "@NoDrop", token);
            await owner.Expect<S.Death>(token);
            await owner.Send(new C.TownRevive(), token);
            await owner.Expect<S.Revived>(token);
            await owner.Ping(token);
            Check.That(owner.Bag.ContainsKey(once) && owner.Bag.ContainsKey(keep) &&
                !owner.HasBuffered<S.ItemInstanceDetails>(p => p.ItemId == once && p.MailRules == EtMailRule.None),
                "禁止掉落的死亡消耗了一次性规则");

            await Place(owner, 18, 15, token);
            await owner.Select(await OpenGuide(owner, token), "@Dead", token);
            await owner.Expect<S.Death>(token);
            await owner.Expect<S.DeleteItem>(token, p => p.UniqueID == once);
            await owner.Expect<S.ItemInstanceDetails>(token, p => p.ItemId == once && p.MailRules == EtMailRule.None);
            var drop = await observer.Expect<S.ObjectItem>(token, p => p.Name == "验收木剑");
            await Place(observer, drop.Location.X, drop.Location.Y, token);
            await observer.PickUp(token);
            await observer.Expect<S.GainedItem>(token, p => p.Item.UniqueID == once);
            await owner.Send(new C.TownRevive(), token);
            await owner.Expect<S.Revived>(token);
            await ScriptMessage(owner, await OpenGuide(owner, token), "@Protect", "QA-ET-PROTECT", token);
            veto = (await Collect("禁止丢弃\n2")).Single();
            await owner.Send(new C.DropItem { UniqueID = veto, Count = 1 }, token);
            await owner.Expect<S.DropItem>(token, r => r.UniqueID == veto && !r.Success);
            Check.That(owner.Bag.ContainsKey(keep) && !owner.Bag.ContainsKey(once), "禁止死亡掉落未优先或已落地武器仍在背包");

            async Task<ulong[]> Collect(string message)
            {
                var snapshot = await owner.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Message == message));
                var mail = snapshot.Mail.Single(m => m.Message == message);
                await owner.Send(new C.CollectParcel { MailID = mail.MailID }, token);
                await owner.Expect<S.ParcelCollected>(token, p => p.Result == 1);
                return mail.Items.Select(i => i.UniqueID).ToArray();
            }
        }
        await lab.Stop();
        var accounts = ReadAccounts(lab);
        var source = accounts.Single(p => p.AccountID == "QaAccount001").Characters.Single().Items;
        var target = accounts.Single(p => p.AccountID == "QaAccount002").Characters.Single().Items;
        Check.That(source.Count(i => i.UniqueID == keep || i.UniqueID == veto) == 2 &&
            !source.Any(i => i.UniqueID == once || i.UniqueID == destroy) && target.Count(i => i.UniqueID == once) == 1 &&
            !target.Any(i => i.UniqueID == keep || i.UniqueID == veto || i.UniqueID == destroy), "武器落盘归属不符");
        await lab.Start(port, token, "resume-node");
        using var relogged = await Join(2, port, false, token, version);
        await relogged.Ping(token);
        Check.That(relogged.Bag.ContainsKey(once) && !relogged.HasBuffered<S.ItemInstanceDetails>(
            p => p.ItemId == once && p.MailRules.HasFlag(EtMailRule.DropOnce)), "已消费的必掉标记重登后重现");
        return "禁止丢弃优先于销毁、禁止死亡掉落优先于必掉一次，免掉死亡保留标记，实际掉落一次后原编号拾回、重启清除";
    }
}
