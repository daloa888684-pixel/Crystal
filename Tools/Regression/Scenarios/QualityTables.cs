using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(235, "极品机率整页、神秘三表与三种制造来源")]
    public static async Task<string> QualityTables(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "极品机率表"));
        await lab.Start(port, token, "quality-tables");
        ulong old, gm, dropped;
        var saved = new Dictionary<ulong, (int Id, int DC)>();
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            await Page(a, "@Old", "OLD");
            var first = await Received(a, Fixture.Sword);
            old = first.UniqueID;
            Check.That(first.AddedStats.Count == 0 && first.MaxDura == 50000, "未配置的旧服不应加点");
            await lab.RequestConfiguration(port, "quality-save", "QA-QUALITY-SAVED", token);
            await Page(b, "@Old", "OLD");
            Check.That((await Received(b, Fixture.Sword)).AddedStats.Count == 0, "未重启就更换了机率表");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var a = await Join(1, port, false, token))
        using (var b = await Join(2, port, false, token))
        {
            Check.That(a.Bag[old].AddedStats.Count == 0, "旧武器重新抽取");
            await b.Chat("@MAKE 验收木剑", token);
            var sword = await Received(b, Fixture.Sword);
            gm = sword.UniqueID;
            Check.That(sword.GMMade && Sword(sword, 2, 1), "命令造物或最高持久封顶错误");
            await Page(a, "@All", "ALL");
            int[] expected = [3,4,5,6,7,8,8,9,10,11,12,13,14,15,0];
            for (int id = 51; id <= 65; id++)
            {
                var item = await Received(a, id);
                Check.That(item.AddedStats[Stat.MaxDC] == expected[id - 51],
                    $"物品 {id} 应加 {expected[id - 51]} 攻击，实加 {item.AddedStats[Stat.MaxDC]}");
                Check.That(item.AddedStats[Stat.Luck] == (id == 52 ? 1 : 0), $"幸运属性串表 {id}");
                if (id == 64)
                    Check.That(new[] { Stat.MaxAC, Stat.MaxSC, Stat.MaxMAC, Stat.MaxMC }.All(stat => item.AddedStats[stat] == 1),
                        "神秘头盔的攻防道魔未分别判定");
                saved.Add(item.UniqueID, (id, item.AddedStats[Stat.MaxDC]));
            }
            await Page(a, "@Exact", "EXACT");
            var explicitItem = await Received(a, Fixture.Sword);
            Check.That(Sword(explicitItem, 18, 0), "脚本明确的非零值或零值遭覆盖");
            await DefeatFixtureChicken(b, token);
            await b.Until(() => b.Drops.Values.Any(i => i.Name == "验收木剑"), token);
            var drop = b.Drops.Values.Single(i => i.Name == "验收木剑");
            if (Functions.MaxDistance(b.Location, drop.Location) > 1) await Place(b, drop.Location.X - 1, drop.Location.Y, token);
            if (b.Location != drop.Location) await Step(b, () => drop.Location, token);
            await b.PickUp(token);
            var loot = await Received(b, Fixture.Sword);
            dropped = loot.UniqueID;
            Check.That(dropped != gm && !saved.ContainsKey(dropped) && Sword(loot, 2, 1),
                "怪物掉落未应用独立武器表或编号冲突");
            await lab.RequestConfiguration(port, "quality-switch", "QA-QUALITY-SWITCHED", token);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var one = await Join(1, port, false, token);
        using var two = await Join(2, port, false, token);
        foreach (var (uid, entry) in saved)
            Check.That(one.Bag[uid].ItemIndex == entry.Id && one.Bag[uid].AddedStats[Stat.MaxDC] == entry.DC,
                $"重启重抽或丢失物品 {uid}");
        Check.That(Sword(two.Bag[gm], 2, 1) && Sword(two.Bag[dropped], 2, 1), "重启丢失命令或怪物道具");
        await Page(one, "@Old", "OLD");
        var fresh = await Received(one, Fixture.Sword);
        Check.That(fresh.AddedStats.Count == 0 && fresh.MaxDura == 50000, "脚本概率为零未恢复原行为");
        await two.Chat("@MAKE 验收木剑", token);
        Check.That(Sword(await Received(two, Fixture.Sword), 2, 1), "关闭脚本概率影响命令制造");
        return "旧区默认、14 个部位表、指定物品优先、脚本显式 0、持久上限、怪物掉落与拾取、命令、脚本和两次重启读回";

        bool Sword(UserItem item, int dc, int speed) => item.AddedStats[Stat.MaxDC] == dc &&
            item.AddedStats[Stat.AttackSpeed] == speed && item.AddedStats[Stat.MaxMC] == 0 &&
            item.MaxDura == ushort.MaxValue && item.CurrentDura <= item.MaxDura;
        async Task<UserItem> Received(Bot bot, int id) =>
            (await bot.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == id)).Item;
        async Task Page(Bot bot, string name, string expected)
        {
            await bot.Select(await OpenGuide(bot, token), name, token);
            var msg = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-TABLE:", StringComparison.Ordinal));
            Check.That(msg.Message == "QA-TABLE:" + expected, $"{name} 预期 {expected}，回包 {msg.Message}");
            await Task.Delay(180, token);
        }
    }
}
