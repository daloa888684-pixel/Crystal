using Server;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class GiveOverflowProfile() : ClassicGomProfile("Overflow")
{
    public override void World(Envir world) => world.ItemInfoList.Single(info => info.Index == Fixture.Potion).StackSize = 10;

    public override void Scripts()
    {
        base.Scripts();
        Settings.MailCapacity = 3; // 信箱只显示三封，看多出来的会不会丢
        File.WriteAllText(Path.Combine(Settings.ConfigPath, "MailSystem.ini"), "[General]\nMailCapacity=3\n");
        Directory.CreateDirectory(Settings.DropPath);
        File.WriteAllText(Path.Combine(Settings.DropPath, "QaOverflow.txt"), "1/1 RegressionPotion\n");
    }
}

internal static partial class Scenarios
{
    [Scenario(1107, "背包满时脚本给的东西寄到邮箱")]
    public static async Task<string> GiveOverflow(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string report = Path.Combine(evidence, "放不下寄邮箱"), errors;
        await using var lab = new Lab(root, report);
        await lab.Start(port, token, "classic-gom-Overflow");
        int slots, swords, potions;
        using (var bot = await Join(1, port, true, token))
        {
            slots = bot.InitialInventory.Length;
            int free = slots - bot.Bag.Count;
            swords = bot.Bag.Values.Count(item => item.ItemIndex == Fixture.Sword) + 60;
            potions = bot.Bag.Values.Where(item => item.ItemIndex == Fixture.Potion).Sum(item => item.Count) + 25 + 40;

            // 一次给 60 把：放得下的进包，剩下的五件一封。
            await ClassicGomPage(bot, "@Fill", token, "塞完");
            Check.That(bot.Bag.Count == slots, $"放得下的没有先进背包：{bot.Bag.Count}/{slots}");
            await bot.Expect<S.Chat>(token, chat => chat.Message == $"背包放不下，{60 - free} 件东西寄到邮箱了，腾出空位再去领。");
            var first = await bot.Expect<S.ReceiveMail>(token, packet => packet.Mail.Any(mail => mail.SenderName == "系统"));
            Check.That(first.Mail.Count == Math.Min(3, (60 - free + 4) / 5) && first.Mail.All(mail => mail.Items.Count is > 0 and <= 5 && !mail.CanReply),
                $"寄出的封数不对：{string.Join("、", first.Mail.Select(mail => mail.Items.Count))}");

            // 限时、绑定、改名和加的属性跟着走；同样的药先补满背包里那一叠。
            await ClassicGomPage(bot, "@Timed", token, "限时");
            await ClassicGomPage(bot, "@Bound", token, "绑定");
            Check.That(bot.Bag.Count == slots, "背包满了还多出东西");
            int had = bot.Bag.Values.Where(item => item.ItemIndex == Fixture.Potion).Sum(item => item.Count);
            await ClassicGomPage(bot, "@Potion", token, "药");
            await ClassicGomPage(bot, "@Many", token, "给完");
            var topped = await bot.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Potion);
            Check.That(topped.Item.Count == 10 - had, $"背包里那叠没有补满：{had}+{topped.Item.Count}");
            await ClassicGomPage(bot, "@Loot", token, "爆");
            potions += 1;
            await ClassicGomPage(bot, "@TooMany", token, "太多");
            await bot.Expect<S.Chat>(token, chat => chat.Message == "一次给得太多，没有给。");

            // 里面还有东西的不能删；背包没空位，领不了也不会少。
            ulong id = first.Mail[0].MailID;
            await bot.Send(new C.DeleteMail { MailID = id }, token);
            await bot.Expect<S.Chat>(token, chat => chat.Message == "请先领走里面的东西，再删除邮件。");
            await bot.Send(new C.CollectParcel { MailID = id }, token);
            await bot.Expect<S.Chat>(token, chat => chat.Message == "背包已满。");
            await bot.Ping(token);
            // 循环给了几十次，提示也只有几条。
            int told = 0;
            while (bot.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("背包放不下，", StringComparison.Ordinal)))
            {
                await bot.Expect<S.Chat>(token, chat => chat.Message.StartsWith("背包放不下，", StringComparison.Ordinal));
                told++;
            }
            Check.That(told <= 2, $"提示刷屏了：{told} 条");
        }

        // 只剩一格时连着给两把、各加各的属性：第二把寄走了，也不能加到第一把上。
        using (var smith = await Join(2, port, true, token))
        {
            await ClassicGomPage(smith, "@Nearly", token, "留一格");
            Check.That(smith.Bag.Count == slots - 1, $"应该只剩一格：{smith.Bag.Count}/{slots}");
            await ClassicGomPage(smith, "@Link", token, "加了");
            await ClassicGomPage(smith, "@LinkPile", token, "试过");
        }

        await lab.Stop();
        errors = ClassicGomFixture.VerifyErrors(report, "ClassicGomOverflow.txt", "@TooMany", "@LinkPile");
        await lab.Start(port, token, "resume-node");
        using (var smith = await Join(2, port, false, token))
        {
            var mails = (await smith.Expect<S.ReceiveMail>(token, packet => packet.Mail.Any(mail => mail.HasAttachments))).Mail;
            string Added(IEnumerable<UserItem?> items) => string.Join(",", items.Where(item => item?.ItemIndex == Fixture.Sword)
                .Select(item => item!.AddedStats[Stat.MaxDC]).Where(value => value != 0));
            string bag = Added(smith.InitialInventory), sent = Added(mails.SelectMany(mail => mail.Items));
            Check.That(bag == "2" && sent == "3" && mails.Sum(mail => mail.Items.Count) == 2, $"属性加错了东西：背包里加了 {bag}，邮箱里加了 {sent}");
        }
        using var again = await Join(1, port, false, token);
        var pending = (await again.Expect<S.ReceiveMail>(token, packet => packet.Mail.Any(mail => mail.HasAttachments))).Mail;
        await ClassicGomPage(again, "@Empty", token, "腾开");
        int letters = 0;
        var received = new List<UserItem>();
        // 信箱只显示三封，领走一封就露出后面的一封，一直领到没有。
        while (pending.FirstOrDefault(mail => mail.HasAttachments) is { } mail)
        {
            Check.That(pending.Count <= 3 && mail.SenderName == "系统", "信箱显示的封数或寄件人不对");
            await again.Send(new C.CollectParcel { MailID = mail.MailID }, token);
            await again.Expect<S.ParcelCollected>(token, _ => true);
            foreach (var item in mail.Items)
                received.Add((await again.Expect<S.GainedItem>(token, packet => packet.Item.UniqueID == item.UniqueID)).Item);
            pending = (await again.Expect<S.ReceiveMail>(token, packet => packet.Mail.All(entry => entry.MailID != mail.MailID || !entry.HasAttachments))).Mail;
            Check.That(++letters < 20, "邮件一直领不完");
            await Task.Delay(300, token);
        }
        await again.Ping(token);
        int gotSwords = received.Count(item => item.ItemIndex == Fixture.Sword), gotPotions = received.Where(item => item.ItemIndex == Fixture.Potion).Sum(item => item.Count);
        int inBag = again.InitialInventory.Count(item => item?.ItemIndex == Fixture.Sword);
        int potionsInBag = again.InitialInventory.Where(item => item?.ItemIndex == Fixture.Potion).Sum(item => item!.Count);
        Check.That(gotSwords + inBag == swords + 3 && gotPotions + potionsInBag == potions,
            $"数量对不上：剑 {inBag}+{gotSwords}，应 {swords + 3}；药 {potionsInBag}+{gotPotions}，应 {potions}");
        var timed = received.Single(item => item.ExpireInfo != null);
        double left = (timed.ExpireInfo.ExpiryDate - DateTime.Now).TotalMinutes;
        Check.That(left is > 60 and <= 121 && timed.SoulBoundId != -1 && timed.AddedStats[Stat.MaxDC] == 7, $"限时、绑定或属性没跟着走：剩 {left:0} 分钟，绑定 {timed.SoulBoundId}");
        Check.That(letters == (swords - inBag + 3 + 5 + 4) / 5, $"该合成一封的没有合：{letters} 封");

        // 脚本绑定的两把，领回来还是扔不掉。
        ulong[] tail = received.Where(item => item.ItemIndex == Fixture.Sword).OrderByDescending(item => item.UniqueID).Take(2).Select(item => item.UniqueID).ToArray();
        foreach (ulong sword in tail)
        {
            await again.Send(new C.DropItem { UniqueID = sword, Count = 1 }, token);
            await again.Expect<S.DropItem>(token, packet => packet.UniqueID == sword && !packet.Success);
        }
        // 领空以后可以删。
        ulong empty = pending[0].MailID;
        await again.Send(new C.DeleteMail { MailID = empty }, token);
        await again.Expect<S.ReceiveMail>(token, packet => packet.Mail.All(mail => mail.MailID != empty));
        // 有空位时照旧直接进包，不寄。
        await ClassicGomPage(again, "@Later", token, "再给");
        await again.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Potion && packet.Item.Count == 3);
        Check.That(!again.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("背包放不下，", StringComparison.Ordinal)), "有空位还寄了邮件");
        return $"给 60 把剑、66 瓶药，放得下的进包，其余合成 {letters} 封；重启后领完一件不少，限时、绑定、改名和属性都在；信箱只显示 3 封也不丢；" + errors;
    }
}
