using static Regression.SampleBench;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(900, "样例库 传送进图")]
    public static async Task<string> SampleTravel(string root, string evidence, CancellationToken token)
    {
        await using var bench = await Open(root, evidence, "样例传送", token, 2);
        var hero = bench.Hero;
        var mate = bench[1];
        async Task Home(Bot who) => await bench.Do("去", who, "0", 288, 616);

        // 01 传送员
        const string porter = "01_传送员", far = "@去,3,330,330,15,500";
        await bench.Set(hero, 499);
        await bench.Do("等级", hero, 14);
        Has(await bench.Pick(porter, far), "15 级", "01 等级不够");
        await bench.Do("等级", hero, 40);
        Has(await bench.Pick(porter, far), "不够", "01 金币不够");
        Same((await bench.See()).Map, "0", "01 没钱不动");
        await bench.Do("钱", hero, 1200);
        await bench.Hammer(porter, far, 5);
        var look = await bench.See();
        Same((look.Map, look.Gold), ("3", 700u), "01 连点只传一次收一次");
        await Home(hero);
        await bench.Pick(porter, "@去,5,140,337,22,2000", "@MAIN", "@去,0,288,616,1,0");
        Same((await bench.See()).Gold, 700u, "01 免费的不收钱");

        // 02 记忆传送
        Has(await bench.Say("@回位置"), "还没记过", "02 没记过");
        await bench.Do("去", hero, "3", 335, 335);
        Has(await bench.Say("@记位置"), "记住", "02 记位置");
        await Home(hero);
        await bench.Do("钱", hero, 499);
        Has(await bench.Say("@回位置"), "金币不够", "02 金币不够");
        await bench.Do("钱", hero, 2000);
        hero = await bench.Rejoin(1);
        Has(await bench.Say("@回位置"), "回来了", "02 小退后还能回");
        look = await bench.See();
        Same((look.Map, look.X, look.Y, look.Gold), ("3", 335, 335, 1500u), "02 回到原点收一次");
        Has(await bench.Say("@回位置"), "冷却", "02 冷却");
        await bench.Do("去", hero, "D515", 26, 26);
        Has(await bench.Say("@记位置"), "不能记", "02 不让记的图");
        await Home(hero);

        // 03 计时练级房
        const string room = "03_计时练级房";
        await bench.Do("钱", hero, 999);
        Has(await bench.Pick(room, "@买,600,1000"), "不够", "03 金币不够");
        Has(await bench.Pick(room, "@进"), "没有时间", "03 没买不让进");
        await bench.Do("钱", hero, 2500);
        await bench.Pick(room, "@买,600,1000");
        Has(await bench.Pick(room, "@买,600,1000"), "分", "03 买第二次");
        Same((await bench.See()).Gold, 500u, "03 收两次钱");
        long left = await bench.Var("样03_到期") - DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Check.That(left is > 1190 and <= 1200, $"03 两次时间没有累加，剩 {left}");
        await bench.Pick(room, "@进");
        Same((await bench.See()).Map, "D001", "03 进房间");
        hero = await bench.Rejoin(1);
        Same((await bench.See()).Map, "D001", "03 没到点小退还在");
        await bench.SetVar("样03_到期", DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 3);
        await bench.Hear("用完了");
        look = await bench.See();
        Same((look.Map, look.X, look.Y), ("3", 330, 330), "03 到点送回城");
        await bench.Do("去", hero, "D001", 91, 84);
        await bench.Leave(1);
        hero = await bench.Join(1);
        await bench.Hear("用完了");
        Same((await bench.See()).Map, "3", "03 下线过点，上线送回");
        await Home(hero);

        foreach (var (map, x, y) in new[] { ("D001", 91, 84), ("D002", 92, 145), ("D011", 240, 269), ("DYMine25", 32, 81), ("DYMine4Boss", 81, 58) })
        {
            await bench.Do("去", hero, map, x, y);
            Has(await bench.Say("@记位置"), "不能记", "02 收费的图不让记 " + map);
        }
        await Home(hero);

        // 04 组队进图
        const string squad = "04_组队进图";
        await bench.Do("钱", hero, 10000);
        await bench.Do("等级", mate, 19);
        Has(await bench.Pick(squad, "@出发"), "人不够", "04 没组队");
        await bench.Do("组队", hero, mate);
        Has(await bench.Pick(mate, squad, "@出发"), "队长", "04 队员点");
        await bench.Pick(squad, "@出发");
        Same(((await bench.See()).Map, (await bench.See(mate)).Map), ("D002", "0"), "04 队员等级不够，留在原地");
        await Home(hero);
        await bench.SetVar("样04_已进", 0);
        await bench.Do("等级", mate, 20);
        await bench.Do("去", mate, "3", 330, 330);
        Has(await bench.Pick(squad, "@出发"), "没到我身边", "04 队员不在身边");
        await Home(mate);
        await bench.Do("钱", hero, 2999);
        Has(await bench.Pick(squad, "@出发"), "不够", "04 门票不够");
        Same((await bench.See(mate)).Map, "0", "04 不够谁都不动");
        await bench.Do("钱", hero, 10000);
        for (int round = 1; round <= 3; round++)
        {
            await bench.Hammer(squad, "@出发", 3);
            Same(((await bench.See()).Map, (await bench.See(mate)).Map), ("D002", "D002"), "04 一起进图");
            Same((await bench.See()).Gold, (uint)(10000 - 3000 * round), "04 只收一次门票");
            await Home(hero);
            await Home(mate);
        }
        Has(await bench.Pick(squad, "@出发"), "明天", "04 次数用完");
        await bench.SetVar("样04_日子", 20200101);
        await bench.Do("钱", hero, 3000);
        await bench.Pick(squad, "@出发");
        Same((await bench.See()).Map, "D002", "04 换天后又能进");
        return "传送员、记忆传送、计时练级房、组队进图";
    }

    [Scenario(909, "样例库 限时地图")]
    public static async Task<string> SampleOpenHours(string root, string evidence, CancellationToken token)
    {
        // 时段按当前北京时间改成一开一关两种，跑两遍
        foreach (bool open in new[] { true, false })
        {
            var now = DateTime.UtcNow.AddHours(8);
            string span = open ? $"{now.AddHours(-1):HH:mm} {now.AddHours(1):HH:mm}" : $"{now.AddHours(2):HH:mm} {now.AddHours(3):HH:mm}";
            Environment.SetEnvironmentVariable("ENGINE_SAMPLE_EDIT", $"CHKTIME 12:00 14:00=CHKTIME {span}|CHKTIME 20:00 22:00=CHKTIME {span}|MIN 1 @样05=SEC 2 @样05");
            await using var bench = await Open(root, evidence, "样例限时" + open, token);
            string seen = await bench.Pick("05_限时地图", "@进");
            if (open)
            {
                Same((await bench.See()).Map, "D011", "05 开放时能进");
                await Task.Delay(5000, token);
                Same((await bench.See()).Map, "D011", "05 开放时不清人");
                continue;
            }
            Has(seen, "没开放", "05 没到点");
            await bench.Do("去", bench.Hero, "D011", 240, 269);
            await Task.Delay(5000, token);
            Same((await bench.See()).Map, "3", "05 过点清人");
        }
        Environment.SetEnvironmentVariable("ENGINE_SAMPLE_EDIT", null);
        return "限时地图开放、关闭、清人";
    }
}
