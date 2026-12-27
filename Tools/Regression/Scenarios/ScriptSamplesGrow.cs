using static Regression.SampleBench;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(905, "样例库 成长")]
    public static async Task<string> SampleGrow(string root, string evidence, CancellationToken token)
    {
        await using var bench = await Open(root, evidence, "样例成长", token, 2);
        var hero = bench.Hero;
        var mate = bench[1];

        async Task<long> Hunt()
        {
            long had = (await bench.See()).Exp;
            await bench.Do("打死", hero, "Oma", 1);
            return (await bench.See()).Exp - had;
        }
        await bench.Do("等级", hero, 15);
        long plain = await Hunt();

        // 28 洗红名
        const string wash = "28_洗红名";
        await bench.Set(hero, 1000000);
        Has(await bench.Pick(wash, "@洗,99999"), "不用洗", "28 白名");
        await bench.Do("红名", hero, 1);
        await Task.Delay(500, token); // 先让服务端自己减掉这一点，后面十分钟内不会再自然减
        await bench.Do("红名", hero, 250);
        await bench.Do("钱", hero, 249999);
        Has(await bench.Pick(wash, "@洗,99999"), "250000 金币，你的不够", "28 钱差一点");
        Same((await bench.See()).Pk, 250, "28 没钱不洗");
        await bench.Do("钱", hero, 1000000);
        await bench.Pick(wash, "@洗,100");
        var look = await bench.See();
        Same((look.Pk, look.Gold), (150, 900000u), "28 洗一百");
        await bench.Hammer(wash, "@洗,99999", 4);
        look = await bench.See();
        Same((look.Pk, look.Gold), (0, 750000u), "28 全洗，连点只收一次");
        await bench.Do("红名", hero, 30);
        await bench.Pick(wash, "@洗,100");
        Same((await bench.See()).Gold, 720000u, "28 只有 30 点就收 30 份");

        // 29 属性丹
        await bench.Set(hero, 0, ("深绿六角盒", 22));
        int life = (await bench.See()).MaxHp;
        Has(await bench.Use("深绿六角盒"), "1/20", "29 吃一颗");
        Same((await bench.See()).MaxHp, life + 10, "29 生命加十");
        for (int count = 0; count < 20; count++) await bench.Use("深绿六角盒");
        Has(await bench.Use("深绿六角盒"), "上限", "29 吃到上限");
        look = await bench.See();
        Same((look.Has("深绿六角盒"), look.MaxHp), (2, life + 200), "29 到上限丹不少");
        hero = await bench.Rejoin(1);
        Same((await bench.See()).MaxHp, life + 200, "29 小退后还在");
        life += 200;

        // 30 境界修炼
        const string realm = "30_境界修炼";
        await bench.Do("等级", hero, 19);
        Has(await bench.Pick(realm, "@突破"), "要 20 级", "30 等级不够");
        await bench.Do("等级", hero, 39);
        life = (await bench.See()).MaxHp;
        int attack = (await bench.See()).Dc;
        await bench.Do("钱", hero, 9999);
        Has(await bench.Pick(realm, "@突破"), "金币不够", "30 金币不够");
        await bench.Do("钱", hero, 60000);
        await bench.Hammer(realm, "@突破", 5);
        look = await bench.See();
        Same((look.MaxHp, look.Dc, look.Gold), (life + 120, attack + 3, 0u), "30 连点按钱升两层，属性不叠");
        hero = await bench.Rejoin(1);
        look = await bench.See();
        Same((look.MaxHp, look.Dc), (life + 120, attack + 3), "30 小退后还在");
        await bench.Do("等级", hero, 40);
        await bench.Do("钱", hero, 200000);
        await bench.Pick(realm, "@突破");
        Has(await bench.Talk(realm), "最高一层", "30 到顶");

        // 31 祝福
        const string bless = "31_祝福";
        await bench.Do("钱", hero, 4999);
        Has(await bench.Pick(bless, "@买"), "金币不够", "31 金币不够");
        await bench.Do("钱", hero, 100000);
        await bench.Hammer(bless, "@买", 10);
        Same((await bench.See()).Gold, 70000u, "31 到封顶为止，多点不收钱");
        hero = await bench.Rejoin(1);
        string left = await bench.Talk(bless);
        Check.That(!left.Contains("还剩 0 秒"), "31 小退后时间没了 " + left);

        // 32 双倍经验
        const string twice = "32_双倍经验";
        await bench.Do("元宝", hero, 0);
        Has(await bench.Pick(twice, "@领"), "领到了", "32 免费领");
        Has(await bench.Pick(twice, "@领"), "领过了", "32 只免费一次");
        Has(await bench.Pick(twice, "@买"), "元宝不够", "32 元宝不够");
        await bench.Do("元宝", hero, 100);
        await bench.Hammer(twice, "@买", 5);
        Same((await bench.See()).Credit, 60u, "32 一天买两次");
        Has(await bench.Pick(twice, "@买"), "明天", "32 每天上限");
        Check.That((await bench.Talk(twice)).Contains("还剩 5"), "32 三次时间没叠上 " + await bench.Talk(twice));
        await bench.Do("等级", hero, 15);
        Same(await Hunt(), plain * 2, "32 杀怪经验真的翻倍");
        await bench.SetVar("样32_日子", 20200101);
        Has(await bench.Pick(twice, "@领"), "领到了", "32 换天又能领");

        // 33 新手保护（验收时把死亡掉落调成必掉）
        async Task<int> Fall(int level, int pk)
        {
            await bench.Do("去", mate, "3", 200, 200);
            await bench.Do("等级", mate, level);
            await bench.Do("红名", mate, pk);
            await bench.Set(mate, 0, ("沃玛之心", 10));
            await bench.Settle(mate);
            await bench.Do("死", mate);
            await Task.Delay(200, token);
            int kept = (await bench.See(mate)).Has("沃玛之心");
            await bench.Do("复活", mate);
            return kept;
        }
        Same(await Fall(34, 0), 10, "33 新手不掉");
        Has(await bench.Settle(mate), "新手保护", "33 提示");
        Check.That(await Fall(34, 300) < 10, "33 红名新手也被保护了");
        int grown = 10;
        for (int times = 0; times < 20 && grown == 10; times++) grown = await Fall(35, 0);
        Check.That(grown < 10, "33 三十五级死了二十次一件没掉");
        return "洗红名、属性丹、境界修炼、祝福、双倍经验、新手保护";
    }
}
