using static Regression.SampleBench;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(907, "样例库 定时和全服")]
    public static async Task<string> SampleTimed(string root, string evidence, CancellationToken token)
    {
        await using var bench = await Open(root, evidence, "样例定时", token, 3);
        var hero = bench.Hero;
        var mate = bench[1];
        var third = bench[2];

        // 40 在线奖励（每分钟记一次的快慢放到「定时快跑」里验）
        const string online = "40_在线奖励", first = "@领,1,30,5000,随机传送卷";
        await bench.Set(hero, 0);
        Has(await bench.Pick(online, first), "要在线 30", "40 没到时间");
        await bench.SetVar("样40_分钟", 60);
        await bench.Fill(hero, 0);
        Has(await bench.Pick(online, first), "背包满", "40 背包满");
        await bench.Set(hero, 0);
        await bench.Hammer(online, first, 5);
        var look = await bench.See();
        Same((look.Gold, look.Has("随机传送卷")), (5000u, 1), "40 连点只领一次");
        hero = await bench.Rejoin(1);
        Has(await bench.Talk(online), "60 分钟", "40 小退后分钟数还在");
        Has(await bench.Pick(online, first), "领过了", "40 小退后还是领过");
        await bench.SetVar("样40_日子", 20200101);
        Has(await bench.Talk(online), "在线 0 分钟", "40 换天清零");
        Same(await bench.Var("样40_领_1"), 0, "40 换天能再领");

        // 42 全服捐献
        const string donate = "42_全服捐献";
        await bench.Set(hero, 9999);
        Has(await bench.Pick(donate, "@捐,10000"), "金币不够", "42 金币不够");
        await bench.Set(hero, 6000000);
        await bench.Set(mate, 200000);
        await bench.Hammer(donate, "@捐,1000000", 4);
        await bench.Hammer(donate, "@捐,100000", 2, mate);
        Same(await bench.World("样42_凑了"), 4200000L, "42 凑了多少");
        string board = await bench.Talk(donate);
        Has(board, "捐得最多：QaRole001 4000000", "42 第一名");
        Has(board, "第二：QaRole002 200000", "42 第二名");
        await bench.Do("等级", third, 15);
        async Task<long> Hunt()
        {
            long had = (await bench.See(third)).Exp;
            await bench.Do("打死", third, "Oma", 1);
            return (await bench.See(third)).Exp - had;
        }
        long plain = await Hunt();
        await bench.Pick(donate, "@捐,1000000");
        await bench.Hear("全服双倍经验开始", mate);
        Same(await bench.World("样42_凑了"), 200000L, "42 多出来的留到下一轮");
        Same(await Hunt(), plain * 2, "42 别人的杀怪经验也翻倍");

        // 44 全服喊话
        const string shout = "44_全服喊话";
        async Task<string> Cry(Bot who, string text)
        {
            await bench.Talk(shout, who);
            return await bench.Answer(who, await bench.Npc(shout, who), "@@喊", text);
        }
        await bench.Do("元宝", hero, 4);
        foreach (string bad in new[] { "", "<红/@x>", new string('长', 41) }) Has(await Cry(hero, bad), "1 到 40 个字", "44 乱填 " + bad);
        Has(await Cry(hero, "我是客服加我"), "不让说", "44 屏蔽词");
        Has(await Cry(hero, "大家好"), "元宝不够", "44 元宝不够");
        await bench.Do("元宝", hero, 20);
        Has(await Cry(hero, "大家好 一起打怪"), "喊出去", "44 喊话");
        await bench.Hear("QaRole001：大家好 一起打怪", mate);
        await bench.Do("元宝", mate, 20);
        Has(await Cry(mate, "我也喊"), "还要等", "44 全服冷却");
        Same(((await bench.See()).Credit, (await bench.See(mate)).Credit), (15u, 20u), "44 喊成才收钱");

        // 45 我的信息
        await bench.SetVar("样例积分", 77);
        string mine = await bench.Say("@我的");
        Has(mine, "积分：77", "45 积分");
        Has(mine, "QaRole001", "45 名字");

        // 46 杀怪周榜
        const string weekly = "46_杀怪周榜";
        await bench.Do("打死", hero, "Oma", 5);
        await bench.Do("打死", mate, "Oma", 8);
        await bench.Do("打死", hero, "Hen", 9);
        await Task.Delay(400, token);
        board = await bench.Talk(weekly);
        Has(board, "1. QaRole002  8 只", "46 第一名");
        Has(board, "2. QaRole001  5 只", "46 第二名，小怪不算");
        Has(await bench.Pick(weekly, "@领"), "没有你", "46 上周没有名次");
        await bench.SetWorld("样46_周", 202001);
        await bench.Do("打死", third, "Oma", 1);
        await Task.Delay(300, token);
        board = await bench.Talk(weekly);
        Has(board, "上周前三：QaRole002，QaRole001，QaRole003", "46 换周结算");
        Same(await bench.Var("样46_周杀", mate), 0, "46 换周清零");
        await bench.Fill(mate, 0);
        Has(await bench.Pick(mate, weekly, "@领"), "背包满", "46 背包满");
        await bench.Set(mate, 0);
        await bench.Hammer(weekly, "@领", 5, mate);
        Same((await bench.See(mate)).Has("金条"), 1, "46 第一名只领一次");
        await bench.Set(hero, 0);
        await bench.Pick(weekly, "@领");
        Same((await bench.See()).Gold, 500000u, "46 第二名");
        await bench.Restart();
        hero = await bench.Join(1);
        Has(await bench.Pick(weekly, "@领"), "领过了", "46 重启后还记得领过");
        Same(await bench.World("样42_凑了"), 200000L, "42 重启后进度还在");
        return "在线奖励、全服捐献、全服喊话、我的信息、杀怪周榜";
    }

    [Scenario(908, "样例库 单人守关")]
    public static async Task<string> SampleHold(string root, string evidence, CancellationToken token)
    {
        await using var bench = await Open(root, evidence, "样例守关", token, 2);
        var hero = bench.Hero;
        var mate = bench[1];
        const string gate = "47_单人守关", arena = "DYMine25";
        await bench.Set(hero, 19999);
        Has(await bench.Pick(gate, "@进"), "门票不够", "47 门票不够");
        await bench.Do("等级", hero, 60);
        await bench.Do("钱", hero, 100000);
        await bench.Hammer(gate, "@进", 4);
        var look = await bench.See();
        Same((look.Map, look.Gold, await bench.Do("数怪", arena, "Oma")), (arena, 80000u, "10"), "47 连点只进一次，出第一波");
        await bench.Set(mate, 100000);
        Has(await bench.Pick(mate, gate, "@进"), "里面有人", "47 别人进不来");
        Same((await bench.See(mate)).Gold, 100000u, "47 别人没被收钱");
        await bench.Do("回血", hero);
        await bench.Do("清怪", hero, "Oma");
        await bench.Hear("第 2 波");
        Same(await bench.Do("数怪", arena, "WhiteBoar"), "5", "47 第二波");
        await bench.Do("回血", hero);
        await bench.Do("清怪", hero, "WhiteBoar");
        await bench.Hear("第 3 波");
        await bench.Do("回血", hero);
        await bench.Do("清怪", hero, "RedThunderZuma");
        await bench.Hear("守住了", mate);
        look = await bench.See();
        Same((look.Map, look.Has("祝福油"), look.Gold), ("3", 3, 140000u), "47 全清给大奖送回城");

        // 中途小退
        await bench.Do("去", hero, "0", 288, 616);
        await bench.Pick(gate, "@进");
        hero = await bench.Rejoin(1);
        await bench.Hear("算失败");
        Same((await bench.See()).Map, "3", "47 小退回来送回城");
        await bench.Do("去", hero, "0", 288, 616);
        Has(await bench.Pick(gate, "@进"), "明天", "47 一天两次");
        await Task.Delay(11000, token);
        await bench.Do("等级", mate, 60);
        await bench.Pick(mate, gate, "@进");
        Same(((await bench.See(mate)).Map, await bench.Do("数怪", arena, "Oma")), (arena, "10"), "47 前一个走了别人能进，旧怪清干净");
        // 自己跑出去
        await bench.Do("去", mate, "0", 288, 616);
        await bench.Hear("守关失败", mate);
        Same(await bench.Do("数怪", arena, "Oma"), "0", "47 跑了算输，怪清掉");
        // 带着宝宝也能出下一波；第三波碰一下首领就跑，什么都没有
        await bench.SetVar("样47_进过", 0, mate);
        await bench.Do("去", mate, "0", 288, 616);
        await bench.Pick(mate, gate, "@进");
        await bench.Do("宝宝", mate, "Deer");
        await bench.Do("回血", mate);
        await bench.Do("清怪", mate, "Oma");
        await bench.Hear("第 2 波", mate);
        await bench.Do("回血", mate);
        await bench.Do("清怪", mate, "WhiteBoar");
        await bench.Hear("第 3 波", mate);
        var before = await bench.See(mate);
        long hunted = await bench.Var("样46_周杀", mate);
        await bench.Do("碰怪", mate, "RedThunderZuma");
        await bench.Do("去", mate, "0", 288, 616);
        await bench.Hear("守关失败", mate);
        await Task.Delay(500, token);
        look = await bench.See(mate);
        Same((look.Gold, look.Exp, await bench.Var("样46_周杀", mate), await bench.Do("数怪", arena, "RedThunderZuma")),
            (before.Gold, before.Exp, hunted, "0"), "47 碰一下就跑，不算打死");
        await bench.SetVar("样47_进过", 0, mate);
        await bench.Pick(mate, gate, "@进");
        await bench.Do("死", mate);
        await bench.Hear("守关失败", mate);
        return "单人守关：门票、连点、占用、三波、大奖、小退、带宝宝、逃跑、死亡、每天次数";
    }

    [Scenario(911, "样例库 定时快跑")]
    public static async Task<string> SampleRobots(string root, string evidence, CancellationToken token)
    {
        // 分钟级的定时改成秒，看钟的时段改成「现在」，其余照样例原样跑
        var now = DateTime.UtcNow.AddHours(8);
        Environment.SetEnvironmentVariable("ENGINE_SAMPLE_EDIT",
            $"MIN 10 @样41=SEC 2 @样41|MIN 1 @样43=SEC 2 @样43|CHKTIME 12:00 12:10=CHKTIME {now.AddMinutes(-3):HH:mm} {now.AddMinutes(20):HH:mm}|SETONTIMER 243 60=SETONTIMER 243 2");
        await using var bench = await Open(root, evidence, "样例定时快跑", token);
        Environment.SetEnvironmentVariable("ENGINE_SAMPLE_EDIT", null);
        // 41 轮播：四次里说完三句再回到第一句
        await bench.Hear("欢迎来到本区");
        await bench.Hear("谨防骗子");
        await bench.Hear("每天 12 点");
        await bench.Hear("欢迎来到本区");
        // 43 整点 BOSS：到点只刷一只
        Same(await bench.Do("数怪", "D515", "WoomaTaurus"), "1", "43 到点只刷一只");
        await Task.Delay(5000, token);
        Same(await bench.Do("数怪", "D515", "WoomaTaurus"), "1", "43 同一个钟点不重复");
        // 40 在线分钟自己在涨
        long minutes = await bench.Var("样40_分钟");
        Check.That(minutes >= 3, $"40 在线分钟没涨，只有 {minutes}");
        await bench.Restart();
        await bench.Join(1);
        await Task.Delay(5000, token);
        Same(await bench.Do("数怪", "D515", "WoomaTaurus"), "0", "43 重启后同一个钟点不再刷");
        return "公告轮播、整点BOSS、在线分钟";
    }
}
