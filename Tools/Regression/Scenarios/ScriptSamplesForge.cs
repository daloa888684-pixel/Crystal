using static Regression.SampleBench;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(902, "样例库 打造")]
    public static async Task<string> SampleForge(string root, string evidence, CancellationToken token)
    {
        await using var bench = await Open(root, evidence, "样例打造", token);
        var hero = bench.Hero;
        async Task<ulong[]> Ids(string name) => (await bench.See()).Bag.Where(thing => thing.Name == name).Select(thing => thing.Id).ToArray();

        // 13 三合一升阶
        const string merge = "13_三合一升阶", recipe = "@选,炼狱,裁决之杖,50000,70";
        await bench.Set(hero, 49999, ("炼狱", 3), ("铁剑", 1));
        await bench.Pick(merge, recipe);
        var axes = await Ids("炼狱");
        await bench.PutSlots(axes[..2]);
        Has(await bench.Click(merge, "@合成"), "三个格子", "13 只放两把");
        await bench.PutSlots(axes[0], axes[1], (await Ids("铁剑"))[0]);
        Has(await bench.Click(merge, "@合成"), "三个格子", "13 混了别的");
        await bench.PutSlots(axes);
        Has(await bench.Click(merge, "@合成"), "金币不够", "13 金币不够");
        Same((await bench.See()).Has("炼狱"), 3, "13 没合成都还在");
        await bench.SetVar("样13_率", 0);
        await bench.Do("钱", hero, 100000);
        Has(await bench.Click(merge, "@合成"), "少了一把", "13 没成功");
        var look = await bench.See();
        Same((look.Has("炼狱"), look.Gold), (2, 50000u), "13 没成功少一把");
        Has(await bench.Click(merge, "@收起"), "三把一样", "13 收起");
        await bench.Do("给", hero, "炼狱", 1);
        await bench.Pick(merge, recipe);
        await bench.PutSlots(await Ids("炼狱"));
        hero = await bench.Rejoin(1);
        Same((await bench.See()).Has("炼狱"), 3, "13 放进去小退还在");
        await bench.Pick(merge, recipe);
        await bench.PutSlots(await Ids("炼狱"));
        await bench.SetVar("样13_率", 100);
        Has(await bench.Click(merge, "@合成"), "是你的了", "13 成功");
        look = await bench.See();
        Same((look.Has("炼狱"), look.Has("裁决之杖"), look.Gold), (0, 1, 0u), "13 三把变一把");

        // 14 铁匠打造
        const string smith = "14_铁匠打造";
        await bench.Set(hero, 20000, ("骨头", 29));
        Has(await bench.Pick(smith, "@打造"), "不够", "14 材料不够");
        await bench.Set(hero, 19999, ("骨头", 30));
        Has(await bench.Pick(smith, "@打造"), "工钱不够", "14 金币不够");
        await bench.Do("钱", hero, 20000);
        await bench.Fill(hero, 0);
        Has(await bench.Pick(smith, "@打造"), "背包满", "14 背包满");
        Same((await bench.See()).Has("骨头"), 30, "14 没打成材料还在");
        await bench.Set(hero, 1000000, ("骨头", 1000));
        await bench.Hammer(smith, "@打造", 30);
        look = await bench.See();
        int made = look.Has("炼狱");
        Check.That(made >= 30, "14 打三十把以上");
        Same((look.Has("骨头"), look.Gold), (1000 - 30 * made, (uint)(1000000 - 20000 * made)), "14 打几把收几份");
        var extras = look.Bag.Where(thing => thing.Name == "炼狱").Select(thing => thing.Extra.GetValueOrDefault("MaxDC")).ToArray();
        Check.That(extras.All(extra => extra is >= 0 and <= 8) && extras.Distinct().Count() > 1, "14 附加攻击不对 " + string.Join(',', extras));

        // 15 武器淬炼
        const string temper = "15_武器淬炼";
        await bench.Set(hero, 9999, ("铁剑", 1), ("沃玛之心", 1));
        await bench.Pick(temper, "@放");
        Has(await bench.Put("沃玛之心"), "只收武器", "15 放了别的");
        await bench.Pick(temper, "@放");
        Has(await bench.Put("铁剑"), "90%", "15 第一次成功率");
        Has(await bench.Click(temper, "@淬"), "不够", "15 没材料");
        await bench.Do("给", hero, "祝福油", 5);
        await bench.Pick(temper, "@放");
        await bench.Put("铁剑");
        Has(await bench.Click(temper, "@淬"), "金币不够", "15 没金币");
        Same((await bench.See()).Has("祝福油"), 5, "15 没淬成材料还在");
        await bench.Set(hero, 1000000, ("铁剑", 1), ("祝福油", 100));
        await bench.Pick(temper, "@放");
        await bench.Put("铁剑");
        int before = 0, tries = 0, won = 0, lost = 0;
        while (true)
        {
            string seen = await bench.Click(temper, "@淬");
            look = await bench.See();
            int now = look.Bag.Single(thing => thing.Name == "铁剑").Extra.GetValueOrDefault("MaxDC");
            if (seen.Contains("到顶")) { Same(now, 7, "15 到顶是 7 点"); break; }
            tries++;
            if (seen.Contains("成功！")) { won++; Same(now, before + 1, "15 成功加一"); }
            else { lost++; Same(now, Math.Max(0, before - 1), "15 没成功减一"); }
            Same((look.Gold, look.Has("祝福油")), ((uint)(1000000 - 10000 * tries), 100 - tries), "15 每次收一份");
            before = now;
            if (tries < 25) { await bench.Pick(temper, "@放"); await bench.Put("铁剑"); continue; }
            await bench.Set(hero, 1000000, ("祝福油", 100));
            await bench.Do("给", hero, "铁剑", 1, "MaxDC", 7);
            (before, tries) = (7, 0);
            await bench.Pick(temper, "@放");
            await bench.Put("铁剑");
        }
        Check.That(won > 0, $"15 淬了 {won + lost} 次一次没成");
        hero = await bench.Rejoin(1);
        Same((await bench.See()).Bag.Single(thing => thing.Name == "铁剑").Extra.GetValueOrDefault("MaxDC"), 7, "15 小退后点数还在");

        // 16 装备刻名
        const string engrave = "16_装备刻名";
        await bench.Set(hero, 49999, ("铁剑", 1));
        uint smithy = await bench.Npc(engrave);
        async Task<string> Name(string text)
        {
            await bench.Pick(engrave, "@放");
            Has(await bench.Put("铁剑"), "刻名字", "16 放装备");
            return await bench.Answer(hero, smithy, "@@刻", text);
        }
        foreach (string bad in new[] { "", "一二三四五六七八九", "<b", "a/b", "大 雄", "$x" })
            Has(await Name(bad), "1 到 8 个字", "16 乱填 " + bad);
        Has(await Name("我是管理员"), "不能用", "16 屏蔽词");
        Has(await Name("大雄的刀"), "金币不够", "16 金币不够");
        await bench.Do("钱", hero, 50000);
        Has(await Name("大雄的刀"), "现在叫 大雄的刀", "16 刻名");
        Same((await bench.See()).Gold, 0u, "16 收一次");
        hero = await bench.Rejoin(1);
        await bench.Pick(engrave, "@放");
        Has(await bench.Put("铁剑"), "大雄的刀", "16 小退后名字还在");
        // 刻过名的照样能回收，不会白收
        await bench.Pick("18_单件回收", "@放");
        Has(await bench.Put("铁剑"), "大雄的刀", "18 报价显示刻的名字");
        Has(await bench.Click("18_单件回收", "@卖"), "220 金币", "18 刻过名的照价收");
        Same((await bench.See()).Gold, 220u, "18 到手");
        await bench.Set(hero, 50000, ("铁剑", 1));
        await Name("大雄的刀");
        await bench.Pick(engrave, "@放");
        await bench.Put("铁剑");
        await bench.Click(engrave, "@洗");
        await bench.Pick(engrave, "@放");
        Has(await bench.Put("铁剑"), "铁剑，", "16 洗掉名字");

        // 17 洗练二选一
        const string reroll = "17_洗练二选一";
        await bench.Set(hero, 29999);
        await bench.Do("给", hero, "铁剑", 1, "MaxDC", 9);
        await bench.Pick(reroll, "@放");
        await bench.Put("铁剑");
        Has(await bench.Click(reroll, "@摇"), "金币不够", "17 金币不够");
        await bench.Do("钱", hero, 90000);
        await bench.Pick(reroll, "@放");
        await bench.Put("铁剑");
        await bench.Click(reroll, "@摇");
        look = await bench.See();
        Same((look.Bag[0].Extra["MaxDC"], look.Gold), (9, 60000u), "17 摇了旧的还在");
        await bench.Click(reroll, "@收起");
        Same((await bench.See()).Bag[0].Extra["MaxDC"], 9, "17 留旧的");
        await bench.Pick(reroll, "@放");
        await bench.Put("铁剑");
        await bench.Click(reroll, "@摇");
        await bench.SetVar("样17_攻", 3);
        await bench.SetVar("样17_魔", 0);
        await bench.SetVar("样17_血", 25);
        await bench.Click(reroll, "@要");
        var extra = (await bench.See()).Bag[0].Extra;
        Same((extra["MaxDC"], extra.GetValueOrDefault("MaxMC"), extra["HP"]), (3, 0, 25), "17 要新的");
        await bench.Pick(reroll, "@放");
        await bench.Put("铁剑");
        await bench.Click(reroll, "@摇");
        hero = await bench.Rejoin(1);
        Same((await bench.See()).Bag[0].Extra["HP"], 25, "17 摇完小退旧的还在");
        return "三合一升阶、铁匠打造、武器淬炼、装备刻名、洗练二选一";
    }

    [Scenario(903, "样例库 回收")]
    public static async Task<string> SampleRecycle(string root, string evidence, CancellationToken token)
    {
        await using var bench = await Open(root, evidence, "样例回收", token);
        var hero = bench.Hero;

        // 18 单件回收
        const string single = "18_单件回收";
        await bench.Set(hero, 0, ("裁决之杖", 1), ("沃玛之心", 1));
        await bench.Pick(single, "@放");
        Has(await bench.Put("沃玛之心"), "只收装备", "18 放别的");
        await bench.Pick(single, "@放");
        Has(await bench.Put("裁决之杖"), "10000 金币", "18 报价");
        hero = await bench.Rejoin(1);
        Same((await bench.See()).Has("裁决之杖"), 1, "18 报价后小退还在");
        await bench.Pick(single, "@放");
        await bench.Put("裁决之杖");
        for (int count = 0; count < 5; count++) await hero.Select(await bench.Npc(single), "@卖", token);
        await bench.Settle();
        var look = await bench.See();
        Same((look.Has("裁决之杖"), look.Gold), (0, 10000u), "18 连点只收一件给一次");
        await bench.Set(hero, 0);
        await bench.Do("给", hero, "裁决之杖", 1, "MaxDC", 3);
        await bench.Pick(single, "@放");
        Has(await bench.Put("裁决之杖"), "15000 金币", "18 有附加属性多给");

        // 店里几十块的木剑不收，不然买来就能赚
        await bench.Set(hero, 0, ("木剑", 1));
        await bench.Pick(single, "@放");
        Has(await bench.Put("木剑"), "不收", "18 不值钱的不收");
        await bench.Pick(single, "@放");
        await bench.Put("木剑");
        await hero.Select(await bench.Npc(single), "@卖", token);
        await bench.Settle();
        Same(((await bench.See()).Gold, (await bench.See()).Has("木剑")), (0u, 1), "18 硬点也不收");

        // 19 名单回收
        const string batch = "19_名单回收";
        await bench.Set(hero, 0, ("木剑", 3), ("铁剑", 2), ("屠龙", 1), ("修罗", 1), ("凝霜", 2));
        await bench.Do("给", hero, "铁剑", 1, "MaxDC", 2);
        Has(await bench.Pick(batch, "@收"), "收了 8 件，给你 6660", "19 一键回收");
        look = await bench.See();
        Same((look.Has("木剑"), look.Has("铁剑"), look.Has("屠龙"), look.Has("修罗") + look.Has("凝霜"), look.Gold), (0, 1, 1, 0, 6660u), "19 极品和名单外的不动");
        Has(await bench.Pick(batch, "@收"), "没有能收的", "19 再点一次");

        // 20 装备分解
        const string split = "20_装备分解";
        await bench.Set(hero, 0, ("沃玛之心", 1));
        await bench.Pick(split, "@放");
        Has(await bench.Put("沃玛之心"), "只收装备", "20 放别的");
        await bench.Set(hero, 0, ("木剑", 1));
        await bench.Pick(split, "@放");
        Has(await bench.Put("木剑"), "拆不出", "20 没有附加属性的不拆");
        await bench.Set(hero, 0);
        await bench.Do("给", hero, "铁剑", 1, "MaxDC", 2);
        await bench.Fill(hero, 0);
        await bench.Pick(split, "@放");
        Has(await bench.Put("铁剑"), "骨头 5 个", "20 能拆多少");
        for (int count = 0; count < 5; count++) await hero.Select(await bench.Npc(split), "@拆", token);
        await bench.Settle();
        look = await bench.See();
        Same((look.Has("铁剑"), look.Has("骨头")), (0, 5), "20 背包满也能拆，连点只拆一次");
        return "单件回收、名单回收、装备分解";
    }
}
