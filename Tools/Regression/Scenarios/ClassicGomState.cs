using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class ClassicGomStateProfile() : ClassicGomProfile("State")
{
    public override void World(Envir world)
    {
        Item(world, "QaOldHorse", ItemType.Mount, item => item.Durability = 30000);
        Item(world, "QaOldSaddle", ItemType.Saddle);
        Item(world, "QaOldHerb", ItemType.Potion, item => item.StackSize = 5);
    }
}

internal static partial class Scenarios
{
    [Scenario(315, "老 GOM 换技能、快捷键、骑马、自动加减元宝和按名字收东西")]
    public static async Task<string> ClassicGomState(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "老GOM人物状态"), errors;
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "classic-gom-State");
        using (var bot = await Join(1, Lab.FirstPort, true, token))
        {
            await ClassicGomPage(bot, "@Skill", token, "49:76:0");
            await ClassicGomPage(bot, "@Convert", token, "0:49:76");
            var learned = await bot.Expect<S.NewMagic>(token, packet => packet.Magic.Spell == Spell.ThunderBolt);
            Check.That(learned.Magic.Level == 2 && learned.Magic.Key == 1, $"换来的雷电术 {learned.Magic.Level} 级，键 {learned.Magic.Key}");
            await ClassicGomPage(bot, "@Keys", token, "0:49");
            await ClassicGomPage(bot, "@Fresh", token, "换了");
            learned = await bot.Expect<S.NewMagic>(token, packet => packet.Magic.Spell == Spell.IceStorm);
            Check.That(learned.Magic.Level == 0 && learned.Magic.Key == 0, "不继承的技能带了等级");

            // 上马下马各跑各的页；在上马页里不让骑，人还在地上。
            await ClassicGomPage(bot, "@NoHorse", token, "没骑");
            await ClassicGomPage(bot, "@Horse", token, "有马");
            await ClassicGomPage(bot, "@NoHorse", token, "没骑"); // 没有马鞍骑不了
            ulong saddle = bot.Bag.Values.Single(item => item.ItemIndex == Fixture.Potion + 2).UniqueID;
            await bot.Send(new C.EquipSlotItem { Grid = MirGridType.Inventory, UniqueID = saddle, To = (int)MountSlot.Saddle, GridTo = MirGridType.Mount }, token);
            await bot.Expect<S.EquipSlotItem>(token, packet => packet.Success);
            await ClassicGomPage(bot, "@Ride", token, "骑上了", "上马");
            await ClassicGomPage(bot, "@Off", token, "下来了", "下马");
            await bot.Select(await OpenGuide(bot, token), "@Ban", token);
            foreach (string text in new[] { "试骑", "上马", "不让骑", "下马" }) await Message(bot, text);
            await ClassicGomPage(bot, "@Off", token, "下来了");

            await ClassicGomPage(bot, "@Find", token, "找到");
            await ClassicGomPage(bot, "@Take", token, "收了");
            Check.That(Herbs(bot) == 2, $"收 6 件后剩 {Herbs(bot)} 件，应剩 2 件");
            await bot.Select(await OpenGuide(bot, token), "@Short", token);
            await bot.Expect<S.Chat>(token, chat => chat.Message == "背包里的QaOldHerb不够 3 件。");
            await bot.Ping(token);
            Check.That(Herbs(bot) == 2 && !bot.HasBuffered<S.Chat>(chat => chat.Message == "QA-OLD:错"), "不够也收了，或者后面照跑");
            await ClassicGomPage(bot, "@Part", token, "收完");
            Check.That(Herbs(bot) == 0, "按几个字没收完");
            await ClassicGomPage(bot, "@Dura", token, "48000:48000");
            await ClassicGomPage(bot, "@Time", token, "计时");
            string day = (await ClassicGomPage(bot, "@Day", token))[0];
            Check.That(day is "白天" or "晚上" or "傍晚" or "清晨", day);

            // 元宝：一秒一次，扣到不够就停，一点不多扣。
            await ClassicGomPage(bot, "@Add", token, "加");
            for (int i = 0; i < 3; i++) Check.That((await bot.Expect<S.GainedCredit>(token)).Credit == 7, "自动加的元宝数不对");
            await ClassicGomPage(bot, "@Sub", token, "扣");
            await bot.Expect<S.GainedCredit>(token, packet => packet.Credit == 25);
            for (int i = 0; i < 2; i++) await bot.Expect<S.LoseCredit>(token, packet => packet.Credit == 10);
            while (bot.HasBuffered<S.LoseCredit>(_ => true)) await bot.Expect<S.LoseCredit>(token); // 开头清零的那一笔
            while (bot.HasBuffered<S.GainedCredit>(_ => true)) await bot.Expect<S.GainedCredit>(token);
            await Task.Delay(2500, token);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.LoseCredit>(_ => true) && !bot.HasBuffered<S.GainedCredit>(packet => packet.Credit == 7), "元宝不够还在扣，或者停了还在加");
            await ClassicGomPage(bot, "@Add", token, "加");
            await bot.Expect<S.GainedCredit>(token);
            await ClassicGomPage(bot, "@Bad", token, "报完");
        }
        await lab.Stop();
        errors = ClassicGomFixture.VerifyErrors(report, "ClassicGomState.txt");
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var again = await Join(1, Lab.FirstPort, false, token);
        await Task.Delay(2500, token);
        await again.Ping(token);
        Check.That(!again.HasBuffered<S.GainedCredit>(_ => true), "重新上线还在自动加元宝");
        await ClassicGomPage(again, "@Stop", token, "停");
        await ClassicGomPage(again, "@Keys", token, "0:49");
        return "换技能带等级和不带等级、快捷键抢占和重启保留、上马下马触发和禁止骑马、模糊和改名找物品、不够不收、改持久、元宝自动加减到不够就停、下线失效；" + errors;

        async Task Message(Bot bot, string text) => await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:" + text);
        static int Herbs(Bot bot) => bot.Bag.Values.Where(item => item.ItemIndex > Fixture.Potion + 2).Sum(item => item.Count);
    }
}
