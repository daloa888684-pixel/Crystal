using System.Globalization;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class ClassicGomValuesProfile() : ClassicGomProfile("Values")
{
    public override void World(Envir world)
    {
        Item(world, "QaOldScroll", ItemType.Script, item => item.Shape = 77);
        var hen = world.MonsterInfoList.First(monster => monster.Name == "RegressionHen");
        (hen.AI, hen.Undead) = (hen.AI, true);
    }

    public override void Scripts()
    {
        base.Scripts();
        string diary = Path.Combine(Settings.EnvirPath, "QuestDiary");
        Directory.CreateDirectory(diary);
        File.WriteAllText(Path.Combine(diary, "qa-cut.txt"), "; 切割\nRegressionSword\n100\n没有的\n20\n");
        File.WriteAllText(Path.Combine(diary, "qa-bad.txt"), "RegressionSword\n一百\n");
        File.WriteAllText(Path.Combine(Settings.NPCPath, "qa-old.txt"), "放在 NPCs 里的");
        File.WriteAllText(Path.Combine(diary, "qa-one.txt"), "; 说明\n\n只有这行\n");
    }
}

internal static partial class Scenarios
{
    [Scenario(314, "老 GOM 显示变量、随机验证码、取名字和物品资料")]
    public static async Task<string> ClassicGomValues(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "老GOM显示变量"), errors;
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "classic-gom-Values");
        using (var first = await Join(1, Lab.FirstPort, true, token))
        using (var second = await Join(2, Lab.FirstPort, true, token))
        {
            await Face(first, MirDirection.Down);
            string[] self = await ClassicGomPage(first, "@Self", token, $"{first.Name}:15:2:46:Regression:Regression:96:96:{(byte)MirDirection.Down}:0:0",
                $"2:0:0:[]:[]:[]:300:0:0:{first.Location.X}:{first.Location.Y}");
            Check.That(self.Length == 2, "人物变量");
            string[] clock = (await ClassicGomPage(first, "@Clock", token))[0].Split('|');
            var now = DateTime.ParseExact(clock[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            var time = DateTime.ParseExact(clock[1], "HH:mm:ss", CultureInfo.InvariantCulture).TimeOfDay;
            Check.That((time - now.TimeOfDay).Duration() < TimeSpan.FromSeconds(3) && int.Parse(clock[2]) == now.Hour && int.Parse(clock[3]) is >= 0 and < 60 &&
                Math.Abs(long.Parse(clock[4]) / 1000 - long.Parse(clock[5])) <= 2 && clock[4].Length == 13 && clock[6].Length <= 9 &&
                DateTime.ParseExact(clock[7], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) < now, "时间 " + string.Join('|', clock));

            await ClassicGomPage(first, "@Pick(20,麻痹戒指)", token, "买 麻痹戒指");
            await ClassicGomPage(first, "@Pick(20,别的)", token, "不卖");
            await ClassicGomPage(first, "@Monster", token, $"1:{(int)Monster.Hen}:0:1:1");
            await ClassicGomPage(first, "@Text", token, "[  武器]:[ab  ]:[太长了的字]:N0", "空的认得出");

            // 面对面才算
            await Place(first, 30, 30, token);
            await Place(second, 31, 30, token);
            await Face(first, MirDirection.Right);
            await Face(second, MirDirection.Right);
            await ClassicGomPage(first, "@Name", token, $"{first.Name}:{first.Name}:[]");
            await Face(second, MirDirection.Left);
            await ClassicGomPage(first, "@Name", token, $"{first.Name}:{first.Name}:[{second.Name}]");

            // 装备：穿上、身上的资料、文件加成、脱下
            ulong sword = first.Bag.Values.First(item => item.ItemIndex == Fixture.Sword).UniqueID;
            await ClassicGomPage(first, "@File", token, "1000:只有这行::[]");
            await ClassicGomPage(first, "@OldFile", token, "旧写法 放在 NPCs 里的"); // 引擎原来的写法，从 NPCs 目录算
            await ClassicGomPage(first, "@Worn", token,
                $"{sword}:{sword}:0:RegressionSword:5:50000:[]:0:RegressionSword:[]:验收木剑:[]:验收木剑:[]:[]:0:0", "穿 验收木剑:5:0:50000:1");
            await ClassicGomPage(first, "@File", token, "1100:只有这行::[]");
            await first.Select(await OpenGuide(first, token), "@BadFile", token);
            await first.Ping(token);
            await first.Send(new C.RemoveItem { Grid = MirGridType.Inventory, UniqueID = sword, To = 20 }, token);
            await ClassicGomPage(first, "@Naked", token, "0:[]");

            // 验证码：对的只认一次，错了就作废，别人的不算
            string mine = await Number(first), other = await Number(second);
            await Guess(first, mine, "对:[]");
            await Guess(first, mine, "不对:[]");
            await Guess(second, other == "1000" ? "1001" : "1000", "不对:[]");
            await Guess(second, other, "不对:[]");

            // 触发里的变量
            await ClassicGomPage(first, "@Exp", token, "得经验 100", "给了");
            ulong scroll = first.Bag.Values.First(item => item.ItemIndex > Fixture.Potion).UniqueID;
            await first.Send(new C.UseItem { UniqueID = scroll, Grid = MirGridType.Inventory }, token);
            await Message(first, $"用了 QaOldScroll:{scroll}");
            await ClassicGomPage(first, "@Later", token, "等着");
            await Message(first, "到了");
            Check.That(!first.HasBuffered<S.Chat>(chat => chat.Message == "QA-OLD:错"), "清掉的延时还是跳了");
            await first.Select(await OpenGuide(first, token), "@Bad", token);
            await first.Ping(token);
        }
        await lab.Stop();
        errors = ClassicGomFixture.VerifyErrors(report, "ClassicGomValues.txt", "@BadFile");
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var again = await Join(1, Lab.FirstPort, false, token);
        await Guess(again, "", "不对:[]");
        await ClassicGomPage(again, "@File", token, "1000:只有这行::[]");
        return "人物、地图、时间、装备和触发变量逐项核对，验证码猜一次就作废，参数检查、补空格、文件加成、清延时跳转都对；" + errors;

        async Task Message(Bot bot, string text) => await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:" + text);

        async Task Face(Bot bot, MirDirection direction)
        {
            await Task.Delay(400, token);
            await bot.Send(new C.Turn { Direction = direction }, token);
            await bot.Ping(token);
        }

        async Task<string> Number(Bot bot)
        {
            string number = (await ClassicGomPage(bot, "@Number", token))[0];
            Check.That(number.Length == 4 && number.All(char.IsAsciiDigit), "验证码 " + number);
            return number;
        }

        async Task Guess(Bot bot, string value, string expected)
        {
            await Task.Delay(400, token);
            await bot.Select(await OpenGuide(bot, token), "@@CheckNo", token);
            var ask = await bot.Expect<S.NPCRequestInput>(token);
            await bot.Send(new C.NPCConfirmInput { NPCID = ask.NPCID, PageName = ask.PageName, Value = value }, token);
            await Message(bot, expected);
        }
    }
}
