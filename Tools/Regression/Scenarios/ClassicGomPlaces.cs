using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class ClassicGomPlacesProfile() : ClassicGomProfile("Places")
{
    public override void World(Envir world)
    {
        Item(world, "QaOldOre", ItemType.Ore, item => item.Durability = 5000);
        world.MapInfoList.Add(new MapInfo { Index = 2, FileName = "regression-far", Title = "验收远方" });
        world.MapIndex = 2;
        world.ConquestInfoList.Add(new ConquestInfo { Index = 3, Name = "验收沙城", MapIndex = 1, PalaceIndex = 2, Location = new Point(70, 70), Size = 3, WarLength = 5 });
        world.ConquestIndex = 3;
        Directory.CreateDirectory(Settings.ConquestsPath);
        using var writer = new BinaryWriter(File.Create(Path.Combine(Settings.ConquestsPath, "3.mcd")));
        new ConquestGuildInfo { Owner = -1, GoldStorage = 500, AttackerID = -1 }.Save(writer);
        // 3 号和 4 号是师徒，测师徒传送。
        CharacterInfo master = Role(world, 3, true, 40), pupil = Role(world, 4, true, 20);
        (master.Mentor, pupil.Mentor, pupil.IsMentor) = (pupil.Index, master.Index, false);
        master.IsMentor = true;
        master.MentorDate = pupil.MentorDate = world.Now;
        world.SaveAccounts();
    }

    public override void Scripts()
    {
        base.Scripts();
        (Settings.RangePickupEnabled, Settings.RangePickupAuto, Settings.RangePickupRange, Settings.RangePickupStartDelay) = (true, false, 12, 0);
        File.WriteAllText(Path.Combine(Settings.ConfigPath, "PickupSystem.ini"), "[General]\nEnabled=True\nAutoPickup=False\nRange=12\n[Speed]\nStartDelay=0\nInterval=100\n");
        File.Copy(Path.Combine(Settings.MapPath, "regression.map"), Path.Combine(Settings.MapPath, "regression-far.map"), true);
        string diary = Path.Combine(Settings.EnvirPath, "QuestDiary");
        Directory.CreateDirectory(diary);
        foreach (string name in new[] { "qa-del.txt", "qa.ini" }) File.WriteAllText(Path.Combine(diary, name), "内容\n");
    }
}

internal static partial class Scenarios
{
    [Scenario(316, "老 GOM 依次传送、动态地图连接、矿石、金库和绑定装备")]
    public static async Task<string> ClassicGomPlaces(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "老GOM地图和物品"), errors;
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "classic-gom-Places");
        using (var bot = await Join(1, Lab.FirstPort, true, token))
        {
            // 丢一瓶药给后来的人捡：自己丢的，自动捡取不捡。
            ulong potion = bot.Bag.Values.First(item => item.ItemIndex == Fixture.Potion).UniqueID;
            await Place(bot, 24, 24, token);
            await bot.Send(new C.DropItem { UniqueID = potion, Count = 1 }, token);
            await bot.Expect<S.DropItem>(token, packet => packet.UniqueID == potion && packet.Success);
            string home = bot.MapTitle;
            await ClassicGomPage(bot, "@Tour", token, "出发");
            foreach (string title in new[] { "验收远方", home, "验收远方", home }) await bot.Until(() => bot.MapTitle == title, token);
            await Task.Delay(1500, token);
            await bot.Ping(token);
            Check.That(bot.MapTitle == home, "走完还在传");

            // 传送点：开、查、踩、关、到时间自己没了。
            await Place(bot, 20, 20, token);
            await ClassicGomPage(bot, "@Where", token, "-1:-1:[]");
            await ClassicGomPage(bot, "@Gate", token, "20:24:regression-far:40:41");
            await Place(bot, 19, 21, token);
            await Step(bot);
            await Step(bot);
            await bot.Until(() => bot.MapTitle == "验收远方" && bot.Location == new Point(40, 41), token);
        }
        using (var bot = await Join(2, Lab.FirstPort, true, token))
        {
            await ClassicGomPage(bot, "@Where", token, "20:24:[regression-far]");
            await ClassicGomPage(bot, "@Close", token, "关了");
            await ClassicGomPage(bot, "@Where", token, "-1:-1:[]");
            string home = bot.MapTitle;
            await Place(bot, 19, 21, token);
            await Step(bot);
            await Step(bot);
            await Task.Delay(700, token);
            await bot.Ping(token);
            Check.That(bot.MapTitle == home, "关掉的传送点还能走");
            await ClassicGomPage(bot, "@Brief", token, "一秒");
            await Task.Delay(1500, token);
            await ClassicGomPage(bot, "@Where", token, "-1:-1:[]");

            for (int i = 0; i < 6; i++) // 刚到点就重开，每次都要开得成
            {
                await ClassicGomPage(bot, "@Again", token, "又开了");
                await Task.Delay(1010, token);
            }

            await ClassicGomPage(bot, "@Mine", token, "三块");
            await ClassicGomPage(bot, "@TakeMine", token, "收了");
            await Refuses(bot, "@Short", "背包里纯度够的QaOldOre不到 2 件。");
            Check.That(bot.Bag.Values.Count(item => item.ItemIndex > Fixture.Potion) == 1, "矿石收错了数");
            await ClassicGomPage(bot, "@Castle", token, "80");
            await Refuses(bot, "@CastleTake", "沙城金库里的钱不够。");

            await ClassicGomPage(bot, "@Added", token, "4:0");
            // 查和改写一样的数字，指的是同一件、同一条，加到上限就停。
            await ClassicGomPage(bot, "@Cap", token, "加到 2");
            await ClassicGomPage(bot, "@Cap", token, "加到 3");
            await ClassicGomPage(bot, "@Cap", token, "加到 3");
            await ClassicGomPage(bot, "@Stone", token, "0:0");
            await ClassicGomPage(bot, "@Bound", token, "给了");
            await bot.Ping(token);
            ulong bound = bot.Bag.Values.Where(item => item.ItemIndex == Fixture.Sword).Max(item => item.UniqueID);
            await bot.Send(new C.DropItem { UniqueID = bound, Count = 1 }, token);
            await bot.Expect<S.DropItem>(token, packet => packet.UniqueID == bound && !packet.Success);
            await ClassicGomPage(bot, "@Delete", token, "删了");
            await Place(bot, 24, 24, token);
            await Task.Delay(1000, token);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.GainedItem>(packet => packet.Item.ItemIndex == Fixture.Potion), "没开自动捡取就捡回来了");
            await ClassicGomPage(bot, "@Pick", token, "开了");
            await bot.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Potion);
            await ClassicGomPage(bot, "@Stop", token, "停了");
            await ClassicGomPage(bot, "@Fill", token, "塞完");
            int before = bot.Bag.Count;
            await ClassicGomPage(bot, "@BoundAgain", token, "寄了");
            Check.That(bot.Bag.Count == before, "背包满了还多出东西");
            await ClassicGomPage(bot, "@Bad", token, "报完");
        }
        using (var master = await Join(3, Lab.FirstPort, false, token))
        using (var pupil = await Join(4, Lab.FirstPort, false, token))
        {
            await Place(master, 30, 30, token);
            await ClassicGomPage(pupil, "@NoRecall", token, "不让传");
            Point start = pupil.Location;
            await pupil.Chat("@MENTORRECALL", token);
            await pupil.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:师徒页");
            await Task.Delay(700, token);
            await pupil.Ping(token);
            Check.That(pupil.Location == start, "CONFIRMMOVE 1 没拦住师徒传送");
            await ClassicGomPage(pupil, "@NoRecall", token, "让传");
            await pupil.Chat("@MENTORRECALL", token);
            await pupil.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:师徒页");
            await pupil.Until(() => Math.Abs(pupil.Location.X - 30) <= 1 && Math.Abs(pupil.Location.Y - 30) <= 1, token);
        }
        await lab.Stop();
        errors = ClassicGomFixture.VerifyErrors(report, "ClassicGomPlaces.txt");
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var again = await Join(2, Lab.FirstPort, false, token);
        await ClassicGomPage(again, "@Where", token, "-1:-1:[]");
        await Refuses(again, "@CastleTake", "沙城金库里的钱不够。");
        return "四张图依次走完就停；传送点能开、能查、能踩、能关、到时间没了；矿石按纯度查和收；金库不够不扣，重启后数还在；师徒传送跑自己的页、能拦；绑定装备扔不掉，背包满了寄到邮箱；" + errors;

        async Task Step(Bot bot)
        {
            await Task.Delay(700, token);
            await bot.Walk(MirDirection.Down, token);
            await bot.Ping(token);
        }

        async Task Refuses(Bot bot, string page, string text)
        {
            await Task.Delay(400, token);
            await bot.Select(await OpenGuide(bot, token), page, token);
            await bot.Expect<S.Chat>(token, chat => chat.Message == text);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("QA-OLD:")), page + " 没做成，后面的动作还是跑了");
        }
    }
}
