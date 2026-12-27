using static Regression.SampleBench;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(906, "样例库 社交")]
    public static async Task<string> SampleSocial(string root, string evidence, CancellationToken token)
    {
        await using var bench = await Open(root, evidence, "样例社交", token, 3);
        var hero = bench.Hero;
        var mate = bench[1];
        var third = bench[2];
        async Task<string> Fill(Bot who, string npc, string page, string text)
        {
            string seen = await bench.Talk(npc, who);
            return await bench.Answer(who, await bench.Npc(npc, who), page, text);
        }

        // 34 行会捐献
        const string guild = "34_行会捐献";
        Has(await bench.Talk(guild), "还没有行会", "34 没行会");
        await bench.Do("清包", hero);
        await bench.Do("建行会", hero, "验收行会");
        await bench.Set(hero, 9999);
        Has(await bench.Pick(guild, "@捐"), "金币不够", "34 金币不够");
        await bench.Do("钱", hero, 1000000);
        await bench.Hammer(guild, "@捐", 20);
        Same(((await bench.See()).Gold, await bench.Var("样34_贡献")), (900000u, 100L), "34 一天捐十次");
        Has(await bench.Pick(guild, "@捐"), "明天", "34 每天上限");
        Has(await bench.Pick(guild, "@领福利"), "现在是 100", "34 建筑度不够");
        await bench.SetVar("样34_线", 100);
        for (int day = 0; day < 4; day++)
        {
            await bench.SetVar("样34_日子", 20200101);
            await bench.Hammer(guild, "@捐", 10);
        }
        await bench.Fill(hero, 0);
        Has(await bench.Pick(guild, "@领福利"), "背包满", "34 背包满");
        await bench.Set(hero, 0);
        await bench.SetVar("样34_捐了", 0);
        Has(await bench.Pick(guild, "@领福利"), "捐过一次", "34 今天没捐的不能领");
        await bench.SetVar("样34_捐了", 1);
        await bench.Hammer(guild, "@领福利", 5);
        var look = await bench.See();
        Same((look.Has("祝福油"), look.Gold), (1, 2000u), "34 福利一天一次");
        hero = await bench.Rejoin(1);
        Has(await bench.Talk(guild), "建筑度 500", "34 小退后建筑度还在");

        // 35 积分转赠
        const string give = "35_积分转赠";
        await bench.SetVar("样例积分", 150);
        await bench.SetVar("样例积分", 0, mate);
        Has(await Fill(hero, give, "@@谁", "没有这个人"), "没有叫这个名字", "35 名字不存在");
        Has(await Fill(hero, give, "@@谁", "qarole001"), "不能送给自己", "35 送自己");
        Has(await Fill(hero, give, "@@谁", "QaRole001 "), "空格", "35 名字后面多打空格");
        await bench.Leave(2);
        uint clerk = await bench.Npc(give);
        foreach (string bad in new[] { "0", "-5", "abc", "9", "" })
        {
            await Fill(hero, give, "@@谁", "QaRole002");
            Has(await bench.Answer(hero, clerk, "@@多少", bad), "只能填", "35 乱填 " + bad);
        }
        await Fill(hero, give, "@@谁", "QaRole002");
        Has(await bench.Answer(hero, clerk, "@@多少", "151"), "没有这么多", "35 送太多");
        await Fill(hero, give, "@@谁", "QaRole002");
        Has(await bench.Answer(hero, clerk, "@@多少", "100"), "QaRole002 收到 90", "35 对方不在线也能送");
        Same(await bench.Var("样例积分"), 50, "35 自己少一百");
        mate = await bench.Join(2);
        Same(await bench.Var("样例积分", mate), 90, "35 对方上线多九十");

        // 36 组队打卡
        const string sign = "36_组队打卡";
        foreach (var who in new[] { hero, mate, third }) await bench.SetVar("样例积分", 0, who);
        Has(await bench.Pick(sign, "@打卡"), "先组队", "36 没组队");
        await bench.Do("组队", hero, mate);
        Has(await bench.Pick(mate, sign, "@打卡"), "队长", "36 队员点");
        await bench.Hammer(sign, "@打卡", 5);
        await Task.Delay(300, token);
        Same((await bench.Var("样例积分"), await bench.Var("样例积分", mate)), (20L, 20L), "36 每人一份");
        await Task.Delay(2500, token); // 引擎两次邀请要隔一会儿
        await bench.Do("组队", hero, third);
        await bench.Do("去", third, "3", 330, 330);
        Has(await bench.Pick(sign, "@打卡"), "没到", "36 有人没到");
        await bench.Do("去", third, "0", 288, 616);
        await bench.Pick(sign, "@打卡");
        await Task.Delay(300, token);
        Same((await bench.Var("样例积分"), await bench.Var("样例积分", third)), (20L, 20L), "36 只有新来的加");

        // 37 推荐人
        const string invite = "37_推荐人";
        foreach (var who in new[] { hero, mate, third }) await bench.SetVar("样例积分", 0, who);
        await bench.Do("等级", hero, 40);
        Has(await Fill(hero, invite, "@@填", "QaRole002"), "级以下能填", "37 不是新人");
        await bench.Do("等级", mate, 20);
        Has(await Fill(mate, invite, "@@填", "QaRole002"), "不能填自己", "37 填自己");
        Has(await Fill(mate, invite, "@@填", "QaRole002 "), "空格", "37 名字后面多打空格");
        Has(await Fill(mate, invite, "@@填", "谁啊"), "没有叫这个名字", "37 名字不存在");
        Has(await Fill(mate, invite, "@@填", "QaRole001"), "记下了", "37 填对了");
        Has(await Fill(mate, invite, "@@填", "QaRole003"), "填过了", "37 只能一次");
        Same((await bench.Var("样例积分", mate), await bench.Var("样例积分"), await bench.Var("样37_拉了")), (100L, 50L, 1L), "37 两边都得");
        await bench.SetVar("样37_拉了", 20);
        await bench.Do("等级", third, 20);
        await Fill(third, invite, "@@填", "QaRole001");
        Same((await bench.Var("样例积分", third), await bench.Var("样例积分")), (100L, 50L), "37 推荐人到上限不再加");

        // 38 全服红包
        const string packet = "38_全服红包", five = "@发,100000,5";
        await bench.Set(hero, 99999);
        Has(await bench.Pick(packet, five), "金币不够", "38 金币不够");
        await bench.Set(hero, 300000);
        await bench.Set(mate, 0);
        await bench.Set(third, 0);
        await bench.Pick(packet, five);
        await bench.Hammer(packet, "@抢", 5);
        await bench.Hammer(packet, "@抢", 5, mate);
        await bench.Hammer(packet, "@抢", 5, third);
        long[] got = [(await bench.See()).Gold - 200000L, (await bench.See(mate)).Gold, (await bench.See(third)).Gold];
        Check.That(got.All(part => part > 0), "38 有人没抢到 " + string.Join(',', got));
        Same((await bench.World("样38_剩份"), await bench.World("样38_剩钱")), (2L, 100000 - got.Sum()), "38 每人一份，钱对得上");
        Has(await bench.Pick(packet, "@抢"), "抢过了", "38 不能抢两次");
        long rest = await bench.World("样38_剩钱");
        await bench.SetWorld("样38_到期", 1);
        await bench.Talk(packet, mate);
        uint money = (await bench.See()).Gold;
        await bench.Hammer(packet, "@领回", 4);
        Same((await bench.See()).Gold, (uint)(money + rest), "38 过期的退给发的人，只退一次");
        for (int round = 0; round < 5; round++)
        {
            await bench.Set(hero, 100000);
            await bench.Pick(packet, five);
            await bench.SetWorld("样38_剩份", 3);
            await bench.Set(mate, 0);
            await bench.Set(third, 0);
            foreach (var who in new[] { hero, mate, third }) await bench.Pick(who, packet, "@抢");
            long sum = (await bench.See()).Gold + (await bench.See(mate)).Gold + (await bench.See(third)).Gold;
            Same(sum, 100000L, "38 抢完总数不多不少");
        }

        // 39 悬赏
        const string bounty = "39_悬赏";
        Has(await Fill(hero, bounty, "@@挑人", "QaRole001"), "不能悬赏自己", "39 悬赏自己");
        Has(await Fill(hero, bounty, "@@挑人", "QaRole001 "), "空格", "39 名字后面多打空格");
        Has(await Fill(hero, bounty, "@@挑人", "谁啊"), "没有叫这个名字", "39 名字不存在");
        await bench.Do("钱", hero, 109999);
        await Fill(hero, bounty, "@@挑人", "QaRole003");
        Has(await bench.Click(bounty, "@挂,100000"), "你的不够", "39 金币不够");
        await bench.Do("钱", hero, 110000);
        await Fill(hero, bounty, "@@挑人", "QaRole003");
        await bench.Click(bounty, "@挂,100000");
        Same(((await bench.See()).Gold, await bench.Var("样39_赏", third)), (0u, 100000L), "39 挂上了");
        await bench.Set(mate, 0);
        for (int times = 0; times < 2; times++)
        {
            await bench.Do("杀人", mate, third);
            await Task.Delay(300, token);
            await bench.Do("复活", third);
        }
        Same(((await bench.See(mate)).Gold, await bench.Var("样39_赏", third)), (100000u, 0L), "39 杀两次只领一次");
        return "行会捐献、积分转赠、组队打卡、推荐人、全服红包、悬赏";
    }
}
