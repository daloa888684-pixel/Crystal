using System.Drawing;
using System.Text.RegularExpressions;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class ClassicGomLifeProfile() : ClassicGomProfile("Life")
{
    public override void World(Envir world)
    {
        ItemInfo potion = Item(world, "验收药", ItemType.Potion, item => item.StackSize = 20);
        for (int id = 1; id <= 3; id++)
        {
            CharacterInfo role = Role(world, id, false, 40, id == 1 ? [potion] : []);
            role.CurrentLocation = role.BindLocation = new Point(18 + id, 18);
            if (id == 1) role.Inventory[0].Count = 10;
            // 十分钟前走的，只买了五分钟。
            if (id == 3) CharacterExtraStore.Get(role).OfflinePlay = new OfflinePlayRecord { FromUtc = DateTime.UtcNow.AddMinutes(-10), Minutes = 5, ExpPerMinute = 1000 };
        }
        world.SaveAccounts();
        CharacterExtraStore.TrySave();
    }

    public override void Scripts()
    {
        base.Scripts();
        Directory.CreateDirectory(Settings.NameListPath);
        File.WriteAllText(Path.Combine(Settings.NameListPath, "QaNames.txt"), "别人\nQaRole001\n");
        string diary = Path.Combine(Settings.EnvirPath, "QuestDiary");
        Directory.CreateDirectory(diary);
        File.WriteAllText(Path.Combine(diary, "QaVip.txt"), "QaRole001\n[QaRole001]\nQaRole001 30\nQaRole0012\n");
    }
}

internal static partial class Scenarios
{
    [Scenario(323, "老 GOM 在线改名、离线挂机和摆摊触发")]
    public static async Task<string> ClassicGomLife(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "老GOM改名挂机摆摊"), errors;
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "classic-gom-Life");
        using (var one = await Join(1, Lab.FirstPort, false, token))
        using (var two = await Join(2, Lab.FirstPort, false, token))
        {
            // 离线挂机：十分钟前走、买了五分钟的，只给五分钟；再上来就没有了。刚走就回来的没有。
            using (var three = await Join(3, Lab.FirstPort, false, token))
            {
                await Notice(three, "离线挂机算了 5 分钟，得到 5,000 点经验。");
                await three.Select(await OpenGuide(three, token), "@Leave", token);
                bool kicked = false;
                try { await three.Expect<S.Chat>(token, chat => chat.Message == "不会来的"); }
                catch (Exception error) when (error.Message.Contains("主动断开")) { kicked = true; }
                Check.That(kicked, "OFFLINEPLAY 没有让人下线");
            }
            await Task.Delay(1500, token);
            using (var three = await Join(3, Lab.FirstPort, false, token)) await Notice(three, "离线挂机不到一分钟，没有经验。");
            await Task.Delay(1500, token);
            using (var three = await Join(3, Lab.FirstPort, false, token))
            {
                await three.Ping(token);
                Check.That(!three.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("离线挂机")), "同一次离线挂机算了两回");
            }
            await one.Ping(token);
            await two.Ping(token);

            // 挂机：触发页里没叫开始就停；叫了才挂；停的时候再跑一页。
            var hunting = new C.AutoPlayState { Hunting = true, Center = new Point(19, 18), Radius = 5 };
            await one.Send(hunting, token);
            await Said(one, "不准挂");
            await one.Expect<S.AutoPlayStop>(token);
            await ClassicGomPage(one, "@Hunting", token, "没挂");
            await ClassicGomPage(one, "@Hunt", token, "叫他挂");
            await one.Expect<S.AutoPlayRules>(token, packet => packet.Window == S.AutoPlayWindowRequest.Start);
            await one.Send(hunting, token);
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.Chat>(chat => chat.Message is "QA-OLD:不准挂"), "脚本自己叫开始的又问了一遍");
            await ClassicGomPage(one, "@Hunting", token, "在挂");
            await ClassicGomPage(one, "@Halt", token, "叫他停");
            await one.Expect<S.AutoPlayStop>(token);
            await ClassicGomPage(one, "@Hunting", token, "没挂");
            await ClassicGomPage(one, "@Set1", token, "一开");
            await one.Send(hunting, token);
            await Said(one, "准挂");
            await one.Send(new C.AutoPlayState { Center = new Point(19, 18), Radius = 5 }, token);
            await Said(one, "挂完了");
            await two.Ping(token);

            // 摆摊：开摊、上架、下架、买，每一步脚本都能拦；拦住的东西不丢不多。
            await ClassicGomPage(two, "@Shop", token, "店 一号店");
            await ClassicGomPage(two, "@Stall", token, "不准开摊", "关着");
            await ClassicGomPage(one, "@Shop", token, "店 "); // 店名重了
            await ClassicGomPage(one, "@Stall", token, "关着");
            await one.Chat("@摆摊 建店 二号店", token);
            await ClassicGomPage(one, "@Stall", token, "开着");
            await ClassicGomPage(one, "@Title", token, "店 【极品摊位】");
            await one.Select(await OpenGuide(one, token), "@Add", token);
            await Said(one, "不准上 QaRole001:验收药:金币:2:100");
            await Never(one, "上了");
            await ClassicGomPage(one, "@Potions", token, "药 10");
            await ClassicGomPage(one, "@Set2", token, "二开");
            await ClassicGomPage(one, "@Add", token, "上了");
            await one.Expect<S.DeleteItem>(token, packet => packet.Count == 3);
            await ClassicGomPage(one, "@Potions", token, "药 7");
            await ClassicGomPage(one, "@Count", token, "摊上 1");
            await one.Select(await OpenGuide(one, token), "@AddMore", token);
            await Never(one, "不该到这里");
            await one.Select(await OpenGuide(one, token), "@Down", token);
            await Said(one, "不准下 验收药");
            await Never(one, "下了");
            await ClassicGomPage(one, "@Count", token, "摊上 1");
            await ClassicGomPage(two, "@See", token, "看了");

            await two.Chat("@摆摊 查看 QaRole001", token);
            string row = (await two.Expect<S.Chat>(token, chat => chat.Message.StartsWith("挂单 "))).Message, sale = Regex.Match(row, @"\d+").Value;
            await two.Chat("@摆摊 购买 " + sale, token);
            await Said(two, "不准买 QaRole001:QaRole002");
            await ClassicGomPage(two, "@Potions", token, "没药");
            await ClassicGomPage(two, "@Set3", token, "三开");
            await two.Chat("@摆摊 购买 " + sale, token);
            await Said(two, "买到 QaRole001:QaRole002:验收药:100");
            await Said(one, "收钱 QaRole002:100");
            await two.Expect<S.LoseGold>(token, packet => packet.Gold == 100);
            await one.Expect<S.GainedGold>(token, packet => packet.Gold == 95);
            await ClassicGomPage(two, "@Potions", token, "药 3");
            await ClassicGomPage(one, "@Count", token, "摊上 0");

            // 下架放回来、下架删掉、停业。
            await ClassicGomPage(one, "@Set3", token, "三开");
            await ClassicGomPage(one, "@Add", token, "上了");
            await ClassicGomPage(one, "@Down", token, "下了");
            await ClassicGomPage(one, "@Potions", token, "药 7");
            await ClassicGomPage(one, "@Add", token, "上了");
            await ClassicGomPage(one, "@Burn", token, "下了");
            await ClassicGomPage(one, "@Potions", token, "药 3");
            await ClassicGomPage(one, "@Close", token, "停了");
            await ClassicGomPage(one, "@Stall", token, "关着");
            await ClassicGomPage(one, "@Reopen", token, "恢复了");
            await ClassicGomPage(one, "@Stall", token, "开着");

            // 改名：查得对；重名的改不成，后面不跑；改成的名单跟着换，别人马上看得到。
            await ClassicGomPage2(one, "@Taken", "有人用 QaRole002");
            await ClassicGomPage2(one, "@Odd", "有怪字");
            await ClassicGomPage2(one, "@Short", "长短不对");
            await ClassicGomPage2(one, "@Free", "能用 新名字一");
            await ClassicGomPage2(one, "@RenameTaken", "有人用 QaRole002");
            await Never(one, "不该到这里");
            await ClassicGomPage2(one, "@Rename", "改完 新名字一");
            await Said(one, "有人用 新名字一"); // 改名那一页里又写了一次改名：不会套着再改
            await one.Expect<S.ObjectName>(token, packet => packet.ObjectID == one.ObjectId && packet.Name == "新名字一");
            await two.Expect<S.ObjectName>(token, packet => packet.ObjectID == one.ObjectId && packet.Name == "新名字一");
            await Never(one, "不该到这里");
            await ClassicGomPage(one, "@Who", token, "我是 新名字一");
            await ClassicGomPage(one, "@Lists", token, "名单都换了");
            await ClassicGomPage2(two, "@Free", "有人用 新名字一");
            await ClassicGomPage2(two, "@Old", "能用 QaRole001");
            await ClassicGomPage(two, "@Bad", token, "报完");
        }
        await lab.Stop();
        errors = ClassicGomFixture.VerifyErrors(report, "ClassicGomLife.txt");

        // 重启以后还是新名字，店名和药都在。
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var again = new Bot();
        await again.Open(Lab.FirstPort, token);
        await again.Enter("QaAccount001", Lab.Password, "新名字一", false, token);
        await ClassicGomPage(again, "@Who", token, "我是 新名字一");
        await ClassicGomPage(again, "@Potions", token, "药 3");
        await ClassicGomPage(again, "@Title", token, "店 【极品摊位】");
        return "离线挂机按买的分钟数给一次；挂机能准、能停；开摊、上架、下架、买都能拦，东西和钱对得上；改名查得对，名单跟着换，重启后还在；" + errors;

        async Task Said(Bot bot, string text) => await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:" + text);
        async Task Notice(Bot bot, string text) => await bot.Expect<S.Chat>(token, chat => chat.Message == text);
        async Task Never(Bot bot, string text)
        {
            await Task.Delay(400, token);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(chat => chat.Message == "QA-OLD:" + text), "不该跑到：" + text);
        }
        async Task ClassicGomPage2(Bot bot, string page, string text)
        {
            await bot.Select(await OpenGuide(bot, token), page, token);
            await Said(bot, text);
        }
    }
}
