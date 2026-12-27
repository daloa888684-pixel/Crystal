using static Regression.SampleBench;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(901, "样例库 买卖")]
    public static async Task<string> SampleShops(string root, string evidence, CancellationToken token)
    {
        await using var bench = await Open(root, evidence, "样例买卖", token, 2);
        var hero = bench.Hero;
        var mate = bench[1];

        // 06 材料兑换
        const string swap = "06_材料兑换", sword = "@换,骨头,100,30000,屠龙,1";
        await bench.Set(hero, 30000, ("骨头", 99));
        Has(await bench.Pick(swap, sword), "不够", "06 材料不够");
        await bench.Set(hero, 29999, ("骨头", 100));
        Has(await bench.Pick(swap, sword), "金币不够", "06 金币不够");
        Same((await bench.See()).Has("骨头"), 100, "06 金币不够不收材料");
        await bench.Do("钱", hero, 40000);
        await bench.Fill(hero, 0);
        Has(await bench.Pick(swap, sword), "空出", "06 背包满");
        Same((await bench.See()).Has("骨头"), 100, "06 背包满不收材料");
        await bench.Set(hero, 100000, ("骨头", 230));
        await bench.Hammer(swap, sword, 10);
        var look = await bench.See();
        Same((look.Has("骨头"), look.Has("屠龙"), look.Gold), (30, 2, 40000u), "06 连点只按材料给");

        // 07 积分商店
        const string points = "07_积分商店", potion = "@换,强效太阳水,10,100";
        await bench.Set(hero, 0);
        await bench.SetVar("样例积分", 99);
        Has(await bench.Pick(points, potion), "只有 99", "07 积分不够");
        Same(await bench.Var("样例积分"), 99, "07 不够不扣");
        await bench.SetVar("样例积分", 250);
        await bench.Fill(hero, 9);
        Has(await bench.Pick(points, potion), "空出", "07 背包满");
        Same(await bench.Var("样例积分"), 250, "07 背包满不扣");
        await bench.Set(hero, 0);
        await bench.Hammer(points, potion, 6);
        Same((await bench.Var("样例积分"), (await bench.See()).Has("强效太阳水")), (50L, 20), "07 连点只够两次");

        // 08 限购商店
        const string limited = "08_限购商店", oil = "@买,1,祝福油,8000,3,5";
        await bench.Set(hero, 7999);
        Has(await bench.Pick(limited, oil), "金币不够", "08 金币不够");
        await bench.Do("钱", hero, 100000);
        await bench.Fill(hero, 0);
        Has(await bench.Pick(limited, oil), "背包满", "08 背包满");
        Same(await bench.Var("样08_我买_1"), 0, "08 没买到不记次数");
        await bench.Set(hero, 100000);
        await bench.Hammer(limited, oil, 6);
        look = await bench.See();
        Same((look.Has("祝福油"), look.Gold), (3, 76000u), "08 每人三个");
        await bench.Set(mate, 100000);
        Has(await bench.Pick(limited, oil), "买够 3", "08 个人上限");
        await bench.Hammer(limited, oil, 6, mate);
        Same((await bench.See(mate)).Has("祝福油"), 2, "08 全服只剩两个");
        Has(await bench.Pick(mate, limited, oil), "卖完", "08 全服上限");
        hero = await bench.Rejoin(1);
        Has(await bench.Pick(limited, oil), "卖完", "08 小退后还是卖完");
        await bench.SetVar("样08_日子", 20200101);
        await bench.SetWorld("样08_日子", 20200101);
        Has(await bench.Pick(limited, oil), "买到", "08 换天补货");
        Same((await bench.Var("样08_我买_1"), await bench.World("样08_卖出_1")), (1L, 1L), "08 换天后重新数");

        // 09 批量购买
        const string bulk = "09_批量购买", choose = "@选,强效太阳水,2000,20";
        uint seller = await bench.Npc(bulk);
        await bench.Set(hero, 60000);
        foreach (string bad in new[] { "0", "-5", "abc", "", "101", "99999999999999999999", "3 4", "<$GAMEGOLD>" })
        {
            await bench.Pick(bulk, choose);
            Has(await bench.Answer(hero, seller, "@@买多少", bad), "只能填", "09 乱填 " + bad);
        }
        await bench.Pick(bulk, choose);
        Has(await bench.Answer(hero, seller, "@@买多少", "31"), "一共要 62000", "09 钱差一点");
        Same((await bench.See()).Gold, 60000u, "09 没买到不收钱");
        await bench.Fill(hero, 1);
        await bench.Pick(bulk, choose);
        Has(await bench.Answer(hero, seller, "@@买多少", "21"), "空出 2 格", "09 格子不够");
        await bench.Set(hero, 60000);
        await bench.Pick(bulk, choose);
        Has(await bench.Answer(hero, seller, "@@买多少", "30"), "买到", "09 买 30 瓶");
        look = await bench.See();
        Same((look.Has("强效太阳水"), look.Gold), (30, 0u), "09 数量和钱都对");

        // 10 金条兑换
        const string bank = "10_金条兑换";
        await bench.Set(hero, 1009999);
        Has(await bench.Pick(bank, "@换金条"), "才能换", "10 差一块");
        Has(await bench.Pick(bank, "@换金币"), "没有金条", "10 没有金条");
        await bench.Do("钱", hero, 2020000);
        await bench.Fill(hero, 0);
        Has(await bench.Pick(bank, "@换金条"), "背包满", "10 背包满");
        await bench.Set(hero, 2020000);
        await bench.Hammer(bank, "@换金条", 5);
        look = await bench.See();
        Same((look.Has("金条"), look.Gold), (2, 0u), "10 连点只换够钱的");
        await bench.Hammer(bank, "@换金币", 5);
        look = await bench.See();
        Same((look.Has("金条"), look.Gold), (0, 2000000u), "10 换回来");
        await bench.Do("钱", hero, 2000000001);
        await bench.Do("给", hero, "金条", 1);
        Has(await bench.Pick(bank, "@换金币"), "太多", "10 到上限不换");

        // 11 神秘宝箱
        await bench.Set(hero, 0, ("深蓝六角盒", 1));
        await bench.Fill(hero, 0);
        Has(await bench.Use("深蓝六角盒"), "空出", "11 背包满");
        Same((await bench.See()).Has("深蓝六角盒"), 1, "11 没开箱子还在");
        await bench.Set(hero, 0, ("深蓝六角盒", 12));
        for (int count = 0; count < 12; count++) await bench.Use("深蓝六角盒");
        look = await bench.See();
        Same(look.Has("深蓝六角盒"), 0, "11 开完");
        int prizes = look.Has("屠龙") + look.Has("祝福油") + (int)(look.Gold / 5000) + look.Has("强效太阳水") / 2;
        Same(prizes, 12, "11 十二个箱子十二份奖");

        // 12 抽奖保底
        const string lottery = "12_抽奖保底";
        await bench.Set(hero, 9999);
        await bench.SetVar("样12_次数", 0);
        Has(await bench.Pick(lottery, "@抽"), "金币不够", "12 金币不够");
        await bench.Do("钱", hero, 1000000);
        await bench.Fill(hero, 0);
        Has(await bench.Pick(lottery, "@抽"), "背包满", "12 背包满");
        Same(((await bench.See()).Gold, await bench.Var("样12_次数")), (1000000u, 0L), "12 没抽成不收钱不计次");
        await bench.Set(hero, 1000000);
        await bench.SetVar("样12_次数", 48);
        string draw = await bench.Pick(lottery, "@抽");
        if (!draw.Contains("大奖"))
        {
            hero = await bench.Rejoin(1);
            Same(await bench.Var("样12_次数"), 49, "12 小退次数还在");
            Has(await bench.Pick(lottery, "@抽"), "大奖", "12 第 50 次必出");
        }
        Same(await bench.Var("样12_次数"), 0, "12 出了从头算");
        look = await bench.See();
        Check.That(look.Has("屠龙") >= 1, "12 大奖没到手");
        return "材料兑换、积分商店、限购商店、批量购买、金条兑换、神秘宝箱、抽奖保底";
    }
}
