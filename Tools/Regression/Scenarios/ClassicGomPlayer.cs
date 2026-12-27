using Server;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class ClassicGomPlayerProfile() : ClassicGomProfile("Player")
{
    public override void World(Envir world) =>
        Item(world, "QaOldHelmet", ItemType.Helmet, item => (item.Price, item.Bind) = (100, BindMode.NoSRepair));
}

internal static partial class Scenarios
{
    [Scenario(312, "老 GOM 骰子、放装备窗口、一键特修、改伤害和属性点")]
    public static async Task<string> ClassicGomPlayer(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "老GOM人物命令"), errors;
        int attack, defence;
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "classic-gom-Player");
        using (var bot = await Join(1, Lab.FirstPort, true, token))
        {
            await bot.Until(() => bot.Bag.Values.Any(item => item.ItemIndex == Fixture.Sword), token);
            ulong sword = bot.Bag.Values.First(item => item.ItemIndex == Fixture.Sword).UniqueID;

            // 放装备窗口：放进去跑固定页面，能退、能收。收的那把留到最后。
            await ClassicGomPage(bot, "@Bad", token, "没放行");
            uint guide = await OpenGuide(bot, token);
            foreach (string page in new[] { "@UPGRADEDLGITEM", "@DiceEnd" }) await Refused(bot, guide, page);
            await bot.Select(guide, "@Box", token);
            await bot.Expect<S.ItemBox>(token, packet => packet.Mode == 1 && packet.Title == "请放入装备");
            await bot.Send(new C.ItemBoxPut { UniqueID = sword }, token);
            await Message(bot, "验收木剑:5:50000:50000");
            await bot.Select(await OpenGuide(bot, token), "@Return", token);
            await bot.Expect<S.ItemBox>(token, packet => packet.Mode == 2 && packet.UniqueID == 0);
            await Message(bot, "退了");
            Check.That(bot.Bag.ContainsKey(sword), "退回来的武器不在背包里");
            ulong potion = bot.Bag.Values.First(item => item.ItemIndex == Fixture.Potion).UniqueID;
            await bot.Send(new C.ItemBoxPut { UniqueID = potion }, token);
            string held = (await bot.Expect<S.Chat>(token, chat => chat.Message.StartsWith("QA-OLD:"))).Message;
            Check.That(held == "QA-OLD:验收药水:-1:0:0", held);
            await ClassicGomPage(bot, "@Take", token, "收了");
            await bot.Until(() => !bot.Bag.ContainsKey(potion), token);

            // 一键特修：先扣钱再修，没坏不扣，钱不够不修，修不了的不扣钱。
            await ClassicGomPage(bot, "@Wear", token, "穿了");
            await ClassicGomPage(bot, "@Repair", token, "修好");
            Check.That(!bot.HasBuffered<S.LoseGold>(_ => true), "没坏也扣了钱");
            await ClassicGomPage(bot, "@Break", token, "坏了");
            await ClassicGomPage(bot, "@Repair", token, "修好");
            uint price = (await bot.Expect<S.LoseGold>(token)).Gold;
            await Repaired(bot, sword);
            Check.That(price > 0, "特修没扣钱");
            await ClassicGomPage(bot, "@Break", token, "坏了");
            await ClassicGomPage(bot, "@Poor", token, "花光");
            await bot.Expect<S.LoseGold>(token);
            await ClassicGomPage(bot, "@Repair", token, "没修");
            Check.That(!bot.HasBuffered<S.ItemRepaired>(_ => true) && !bot.HasBuffered<S.LoseGold>(_ => true), "钱不够还是修了");
            await ClassicGomPage(bot, "@Free", token, "白修");
            await Repaired(bot, sword);
            await ClassicGomPage(bot, "@Helmet", token, "戴了");
            await ClassicGomPage(bot, "@Repair", token, "没修");
            await ClassicGomPage(bot, "@Free", token, "白修");
            Check.That(!bot.HasBuffered<S.ItemRepaired>(_ => true), "不能特修的头盔修了");

            // 骰子：脚本写好的点数照演；没写过的由引擎掷。
            Check.That(await Dice(bot, "@Dice", "@DiceEnd") is [4, 4], "没有演脚本写好的点数");
            Check.That(await Dice(bot, "@DiceElse", "@DiceEnd") is [>= 1 and <= 6 and var one, var total] && one == total, "写在 #ELSEACT 里的骰子没有跳页");
            for (int i = 0; i < 3; i++)
            {
                int[] rolled = await Dice(bot, "@Dices", "@DicesEnd");
                Check.That(rolled[0] == 4 && rolled[1] == 6 && rolled[2] is >= 1 and <= 6 && rolled[3] == rolled[2] && rolled[4] == rolled.Take(3).Sum(),
                    "三个骰子 " + string.Join(':', rolled));
            }
            await bot.Select(await OpenGuide(bot, token), "@Roll", token);
            await bot.Expect<S.Roll>(token);
            await bot.Expect<S.Chat>(token, chat => chat.Message.StartsWith("骰子点数：") && chat.Message.Count(letter => letter == '、') == 9);

            // 引擎掷的点数每次重掷，结果页里读过、改过也一样；没掷成的，结果页进不去。
            var luck = new List<int>();
            for (int i = 0; i < 10; i++) luck.Add((await Dice(bot, "@Luck", "@LuckEnd"))[0]);
            Check.That(luck.Distinct().Count() > 1, "骰子每次都一样 " + string.Join(',', luck));
            await Nothing(bot, "@Cheat", "属性点不够，要 9999 点，只剩 0 点。");
            await Refused(bot, await OpenGuide(bot, token), "@LuckEnd");
            await ClassicGomPage(bot, "@Broke", token, "3");
            await Nothing(bot, "@TakeNone", "窗口里的东西收不了。");
            await Nothing(bot, "@Outside", null);

            // 属性点：先扣后加，不够一点也不加，减了退点数，同一项属性的两个位置合起来算。
            int[] before = await Numbers(bot, "@Show");
            (attack, defence) = (before[4], before[5]);
            await ClassicGomPage(bot, "@Points", token, "三十");
            await ClassicGomPage(bot, "@Use", token, $"10:20:{attack + 20}:<$BONUSPOINT15>");
            await ClassicGomPage(bot, "@Short", token, "10:0");
            await bot.Expect<S.Chat>(token, chat => chat.Message.Contains("属性点不够，要 11 点，只剩 10 点"));
            await bot.Expect<S.Chat>(token, chat => chat.Message == "这一项最多加到 90。");
            await ClassicGomPage(bot, "@Back", token, $"15:15:0:{attack + 15}");
            await ClassicGomPage(bot, "@Pair", token, $"6:6:3:{defence + 9}");

            // 改伤害：点数和百分比。第一刀改成 0，一滴血的鸡不死；第二刀没改，死了。
            await HitHen(bot);
            foreach (string step in new[] { "定 40", "加 50", "减 30", "多一半 45", "少两成 36", "剩四分之一 9", "没了 0" }) await Message(bot, step);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.ObjectDied>(_ => true), "伤害改成 0 还是打死了");
            await DefeatFixtureChicken(bot, token);
        }
        await lab.Stop();
        errors = ClassicGomFixture.VerifyErrors(report, "ClassicGomPlayer.txt", "@Short");
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using (var again = await Join(1, Lab.FirstPort, false, token))
        {
            await ClassicGomPage(again, "@Show", token, $"6:15:6:3:{attack + 15}:{defence + 9}");
            await ClassicGomPage(again, "@Reset", token, $"30:0:0:{attack}:{defence}");
            await ClassicGomPage(again, "@Reset", token, $"30:0:0:{attack}:{defence}");
        }
        await lab.Stop();
        string config = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Configs", "BonusPoint.ini");
        File.WriteAllText(config, File.ReadAllText(config).Replace("扣点=1", "扣点=0"));
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var free = await Join(1, Lab.FirstPort, false, token);
        await ClassicGomPage(free, "@Plain", token, "0:7");
        await ClassicGomPage(free, "@Reset", token, $"0:0:0:{attack}:{defence}");
        return "骰子演脚本写好的点数，没写的由引擎掷；放装备窗口能放、退、收；一键特修扣一次钱，没坏、钱不够、不能修的都不扣；改伤害七种写法；属性点先扣后加，重启后还在，重置全退；" + errors;

        // 鸡会走动，挨着它再挥。
        async Task HitHen(Bot bot)
        {
            for (int aim = 0; ; aim++)
            {
                var hen = bot.Monsters.Values.Single(mob => mob.Name == "验收鸡" && !mob.Dead);
                Check.That(aim < 5, $"挨不到验收鸡，玩家 {bot.Location}，鸡 {hen.Location}");
                await Place(bot, hen.Location.X - 1, hen.Location.Y, token);
                await Task.Delay(650, token);
                await bot.Ping(token);
                if (Functions.MaxDistance(bot.Location, hen.Location) != 1) continue;
                await Swing(bot, Functions.DirectionFromPoint(bot.Location, hen.Location), token);
                return;
            }
        }

        async Task Nothing(Bot bot, string page, string? told)
        {
            await Task.Delay(400, token);
            await bot.Select(await OpenGuide(bot, token), page, token);
            if (told != null) await bot.Expect<S.Chat>(token, chat => chat.Message == told);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("QA-OLD:")), page + " 没做成，后面的动作还是跑了");
        }

        async Task Message(Bot bot, string text) => await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:" + text);
        async Task Repaired(Bot bot, ulong id) => await bot.Expect<S.ItemRepaired>(token, item => item.UniqueID == id && item.CurrentDura == item.MaxDura);
        async Task<int[]> Numbers(Bot bot, string page) => (await ClassicGomPage(bot, page, token))[0].Split(':').Select(int.Parse).ToArray();

        async Task<int[]> Dice(Bot bot, string page, string end)
        {
            await Task.Delay(400, token);
            uint guide = await OpenGuide(bot, token);
            await bot.Select(guide, page, token);
            var roll = await bot.Expect<S.Roll>(token, packet => packet.Page == end && packet.AutoRoll && packet.Type == 0);
            await Task.Delay(300, token);
            await bot.Select(guide, end, token); // 客户端放完动画就这样跳页
            string text = (await bot.Expect<S.Chat>(token, chat => chat.Message.StartsWith("QA-OLD:", StringComparison.Ordinal))).Message[7..];
            Check.That(text.StartsWith(roll.Result + ":", StringComparison.Ordinal), $"动画演 {roll.Result}，变量是 {text}");
            await Refused(bot, guide, end);
            return text.Split(':').Select(int.Parse).ToArray();
        }

        // 没放东西、没掷骰子、已经领过一次，都不能自己点结果页。
        async Task Refused(Bot bot, uint guide, string page)
        {
            await Task.Delay(300, token);
            await bot.Select(guide, page, token);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("QA-OLD:", StringComparison.Ordinal)), page + " 能自己点开");
        }
    }
}
