using static Regression.SampleBench;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(904, "样例库 打怪")]
    public static async Task<string> SampleHunt(string root, string evidence, CancellationToken token)
    {
        await using var bench = await Open(root, evidence, "样例打怪", token, 2);
        var hero = bench.Hero;
        var mate = bench[1];
        async Task<string> Kill(string beast, int count = 1)
        {
            await bench.Settle();
            await bench.Do("打死", hero, beast, count);
            await Task.Delay(250, token);
            return await bench.Settle();
        }
        await bench.Set(hero, 0);

        // 21 杀怪得积分
        await Kill("Hen", 3);
        Same(await bench.Var("样例积分"), 0, "21 小怪不给分");
        long before = await bench.Var("原来的页");
        await Kill("Hen", 2);
        Same(await bench.Var("原来的页"), before + 2, "接线以后，触发页里原来的内容照跑，一次一遍");
        await Kill("Oma", 2);
        await Kill("WhiteBoar");
        Same(await bench.Var("样例积分"), 22, "21 按等级给分");
        await bench.SetVar("样21_今得", 499);
        Has(await Kill("Oma"), "得满了", "21 到上限提示");
        await Kill("WhiteBoar", 3);
        Same(await bench.Var("样例积分"), 23, "21 到上限不再给");
        hero = await bench.Rejoin(1);
        await Kill("WhiteBoar");
        Same(await bench.Var("样例积分"), 23, "21 小退后还是到上限");
        await bench.SetVar("样21_日子", 20200101);
        await Kill("WhiteBoar");
        Same(await bench.Var("样例积分"), 43, "21 换天又能得");

        // 22 杀怪任务
        const string task = "22_杀怪任务";
        await bench.Pick(task, "@接,半兽人,20,5000,祝福油");
        await Kill("Hen", 2);
        await Kill("Oma", 12);
        Has(await bench.Pick(task, "@领奖"), "12/20", "22 没杀够");
        hero = await bench.Rejoin(1);
        await Kill("Oma", 9);
        Has(await bench.Talk(task), "20/20", "22 小退后接着数，不超过要的数");
        await bench.Fill(hero, 0);
        Has(await bench.Pick(task, "@领奖"), "背包满", "22 背包满");
        await bench.Set(hero, 0);
        await bench.Hammer(task, "@领奖", 5);
        var look = await bench.See();
        Same((look.Gold, look.Has("祝福油")), (5000u, 1), "22 连点只给一次");
        await bench.SetVar("样22_已领", 5);
        Has(await bench.Pick(task, "@接,鸡,10,1000,随机传送卷"), "明天", "22 每天上限");
        await bench.SetVar("样22_日子", 20200101);
        await bench.Pick(task, "@接,鸡,10,1000,随机传送卷");
        Has(await bench.Pick(task, "@放弃"), "放弃了", "22 放弃");

        // 23 BOSS 额外奖
        await bench.Set(hero, 0);
        await bench.Settle(mate);
        await Kill("WoomaTaurus");
        Has(await bench.Settle(mate), "额外奖励", "23 别人看到公告");
        look = await bench.See();
        Same((look.Gold, look.Has("金条")), (50000u, 1), "23 额外奖到手");
        Same(System.Text.RegularExpressions.Regex.Matches(await bench.Talk("27_极品掉落榜"), "出了 屠龙").Count, 1, "27 掉一件只记一条");
        await bench.Fill(hero, 0);
        Has(await Kill("WoomaTaurus"), "寄到邮箱", "23 背包满寄邮件");
        Same(await bench.Do("邮件", hero, "金条"), "1", "23 邮件里有金条");
        await Kill("WhiteBoar");
        Same((await bench.See()).Gold, 100000u, "23 别的怪没有");
        await bench.Set(hero, 0);
        await Kill("WoomaTaurus");
        Has(await Kill("WoomaTaurus"), "拿满了", "23 每天三次");
        Same(((await bench.See()).Gold, (await bench.See()).Has("金条")), (50000u, 1), "23 第四次没有");

        // 24 召唤BOSS
        const string summon = "24_召唤BOSS";
        await bench.Set(hero, 0);
        Has(await bench.Pick(summon, "@召唤"), "不够", "24 没材料");
        await bench.Set(hero, 0, ("沃玛之心", 9));
        await bench.Hammer(summon, "@召唤", 5);
        Same(((await bench.See()).Has("沃玛之心"), await bench.Do("数怪", "DYMine4Boss", "RedThunderZuma")), (6, "1"), "24 连点只召一只收一份");
        Has(await bench.Pick(mate, summon, "@召唤"), "还在", "24 上一只没死");
        await bench.Do("去", hero, "DYMine4Boss", 81, 58);
        await bench.Do("清怪", hero, "RedThunderZuma");
        await bench.Do("去", hero, "0", 288, 616);
        await Task.Delay(400, token);
        Has(await bench.Pick(summon, "@召唤"), "还要等", "24 冷却");
        Same((await bench.See()).Has("沃玛之心"), 6, "24 冷却时不收材料");
        await bench.SetWorld("样24_下次", 0);
        await bench.Do("改怪名", "RedThunderZuma", "祖玛统领");
        Has(await bench.Pick(summon, "@召唤"), "快去", "24 冷却到了，数据库改成中文名照样召得出");
        await bench.SetWorld("样24_下次", 0);
        Has(await bench.Pick(summon, "@召唤"), "还在", "24 数据库改成中文名，上一只没死一样召不了第二只");
        await bench.Do("改怪名", "祖玛统领", "RedThunderZuma");

        // 25 连杀
        await bench.SetVar("样例积分", 0);
        await bench.Do("等级", hero, 30);
        async Task Slay()
        {
            await bench.Do("杀人", hero, mate);
            await Task.Delay(250, token);
            await bench.Do("复活", mate);
        }
        await Slay();
        Same(await bench.Var("样25_连杀"), 1, "25 杀一个");
        await Slay();
        Same(await bench.Var("样25_连杀"), 1, "25 马上再杀同一个不算");
        await bench.SetVar("样25_上次", 1);
        await bench.Do("等级", mate, 19);
        await Slay();
        Same(await bench.Var("样25_连杀"), 1, "25 低太多不算");
        await bench.Do("等级", mate, 30);
        await Slay();
        await bench.SetVar("样25_上次", 1);
        await bench.Settle(mate);
        await Slay();
        Has(await bench.Settle(mate), "三连杀", "25 公告");
        Same((await bench.Var("样25_连杀"), await bench.Var("样例积分")), (3L, 10L), "25 三连杀给分");
        // 两个小号轮着杀也有每天的上限
        await bench.SetVar("样25_今得", 200);
        await bench.SetVar("样25_连杀", 4);
        await bench.SetVar("样25_上次", 1);
        await Slay();
        Same((await bench.Var("样25_连杀"), await bench.Var("样例积分")), (5L, 10L), "25 今天得满了不加分");
        await bench.Do("死", hero);
        await Task.Delay(250, token);
        await bench.Do("复活", hero);
        Same(await bench.Var("样25_连杀"), 0, "25 自己死了归零");

        // 27 极品掉落榜（验收时让沃玛教主必掉屠龙）
        for (int count = 1; count <= 6; count++) await Kill("WoomaTaurus");
        string board = await bench.Talk("27_极品掉落榜");
        Same(System.Text.RegularExpressions.Regex.Matches(board, "QaRole001 打 沃玛教主 出了 屠龙").Count, 5, "27 只留五条");
        await bench.Restart();
        hero = await bench.Join(1);
        Same(System.Text.RegularExpressions.Regex.Matches(await bench.Talk("27_极品掉落榜"), "出了 屠龙").Count, 5, "27 重启后还在");
        Has(await bench.Talk("22_杀怪任务"), "今天领了 0/5", "22 重启后次数还在");
        return "杀怪得积分、杀怪任务、BOSS额外奖、召唤BOSS、连杀、极品掉落榜";
    }

    [Scenario(910, "样例库 幸运撒宝")]
    public static async Task<string> SampleTreasure(string root, string evidence, CancellationToken token)
    {
        Environment.SetEnvironmentVariable("ENGINE_SAMPLE_EDIT", "RANDOM 2000=RANDOM 1");
        await using var bench = await Open(root, evidence, "样例撒宝", token, 2);
        Environment.SetEnvironmentVariable("ENGINE_SAMPLE_EDIT", null);
        var hero = bench.Hero;
        await bench.Do("打死", hero, "Hen", 1);
        await Task.Delay(300, token);
        Same(hero.Drops.Count, 0, "26 小怪没有");
        await bench.Do("打死", hero, "Oma", 1);
        await bench.Hear("一地宝贝", bench[1]);
        await hero.Ping(token);
        int gold = 0;
        while (hero.HasBuffered<ServerPackets.ObjectGold>(_ => true)) gold += (int)(await hero.Expect<ServerPackets.ObjectGold>(token)).Gold;
        Same((hero.Drops.Count, gold), (10, 3000), "26 地上的药和金币");
        await bench.Do("打死", hero, "Hen", 1);
        await Task.Delay(300, token);
        Same(hero.Drops.Count, 10, "26 后面的小怪不再撒");
        return "幸运撒宝";
    }
}
