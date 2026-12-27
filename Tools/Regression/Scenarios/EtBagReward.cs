using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(245, "ET 背包按件回收、装备保护和多币额上限")]
    public static async Task<string> EtBagReward(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "ET背包回收"));
        await lab.Start(port, token, "et-bag-reward");
        ulong sword, stone, helmet, upgraded, plain;
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            sword = a.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            upgraded = b.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            await Page(a, "@Reject", "R:000000000");
            Check.That(a.Bag.ContainsKey(sword) && a.Credit == 0, "非法回收动了原物品");
            await Page(a, "@Prepare", "READY");
            stone = (await a.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == 36)).Item.UniqueID;
            helmet = (await a.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == 37)).Item.UniqueID;
            await Page(a, "@TooMuch", "M:0:0:0");
            Check.That(a.Bag[stone].Count == 5 && a.Credit == 0 && a.Gold == Fixture.StartingGold,
                "单个余额超限仍扣物或发钱");
            await Page(a, "@Part", "P:2");
            await a.Expect<S.DeleteItem>(token, p => p.UniqueID == stone && p.Count == 2);
            await a.Expect<S.CurrencyDisplay>(token, p => p.Entries[1].Balance == 6 && p.Entries[2].Balance == 10 &&
                p.Entries[3].Balance == 8 && p.Entries[4].Balance == 12);
            Check.That(!a.HasBuffered<S.CurrencyDisplay>(p => p.Entries.Skip(1).Any(v => v.Balance != 0)),
                "同一回收分次发布了中间余额");
            Check.That(a.Bag[stone].Count == 3 && a.Credit == 2 && a.Gold == Fixture.StartingGold + 4, "分堆数或奖励不符");
            await Page(a, "@More", "A:4");
            await a.Expect<S.DeleteItem>(token, p => p.UniqueID == stone && p.Count == 3);
            await a.Expect<S.DeleteItem>(token, p => p.UniqueID == sword && p.Count == 1);
            await Page(a, "@More", "A:0");
            await Page(a, "@Read", "B:6:8:10:12:2");
            AuditFirst(a);

            await Page(b, "@Compare", "C:0");
            Check.That(b.Bag.ContainsKey(upgraded) && b.Credit == 0, "缺少可比装备时误收");
            await Equip(b, upgraded);
            await Page(b, "@Upgrade", "UP");
            plain = (await b.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == Fixture.Sword &&
                p.Item.UniqueID != upgraded)).Item.UniqueID;
            int slot = Array.FindLastIndex(b.InitialInventory, item => item == null);
            await b.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = slot, UniqueID = upgraded }, token);
            await b.Expect<S.RemoveItem>(token, p => p.Success && p.UniqueID == upgraded);
            await Equip(b, plain);
            await Page(b, "@Compare", "C:0");
            await Page(b, "@Skip", "S:0");
            await Page(b, "@SkipVar", "V:0");
            Check.That(b.Credit == 0, "装备对比或跳过极品没有保护");
            await Page(b, "@Only", "O:1");
            await b.Expect<S.DeleteItem>(token, p => p.UniqueID == upgraded && p.Count == 1);
            await Page(b, "@Only", "O:0");
            Check.That(b.Credit == 7 && b.Gold == Fixture.StartingGold + 8, "只收极品的余额不符");
            foreach (var (page, taken) in new[] { ("@Compare", "C:1"), ("@Skip", "S:1"), ("@SkipVar", "V:1") }) //最后一项写成变量也一样
            {
                await Page(b, "@Plain", "PLAIN");
                var given = (await b.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == Fixture.Sword)).Item;
                Check.That(given.UniqueID != plain && given.UniqueID != upgraded && given.AddedStats.Values.Count == 0 && given.Slots.Length == 0 && given.RefineAdded == 0, "新普通武器不符");
                await Page(b, "@Only", "O:0");
                await Page(b, page, taken);
                await b.Expect<S.DeleteItem>(token, p => p.UniqueID == given.UniqueID && p.Count == 1);
            }
            Check.That(b.Credit == 34 && b.Gold == Fixture.StartingGold + 38, "可回收普通装备未按件发放");
        }
        await lab.Stop();
        string node = lab.NodeDirectory(port);
        var log = Directory.GetFiles(Path.Combine(node, "Logs", "Recycle"), "*.log").SelectMany(path => File.ReadLines(path)).ToArray();
        Check.That(log.Count(line => line.Contains("脚本回收 2 件 合计 金币=4 元宝=2 经验=14")) == 1 &&
            log.Count(line => line.Contains("脚本回收 4 件 合计 金币=20 元宝=44 经验=0")) == 1 &&
            log.Count(line => line.Contains(" 件 合计 ")) == 6, "回收日志未按实物件数和成功次数记录");
        new InIReader(Path.Combine(node, "Configs", "Currencies.ini")).Write("Currency3", "ScriptCredit", false);
        await lab.Start(port, token, "resume-node");
        using var first = await Join(1, port, false, token);
        using var second = await Join(2, port, false, token);
        await Page(first, "@Read", "B:6:8:10:12:2");
        AuditFirst(first);
        Check.That(second.Credit == 34 && second.Gold == Fixture.StartingGold + 38 && !second.Bag.ContainsKey(upgraded) &&
            second.InitialEquipment[(int)EquipmentSlot.Weapon]?.UniqueID == plain, "重启后极品、穿戴或余额不符");
        var potion = first.Bag.Values.Single(i => i.ItemIndex == Fixture.Potion).UniqueID;
        await Page(first, "@Closed", "OFF:0");
        await Page(first, "@Read", "B:6:8:10:12:0");
        Check.That(first.Bag.ContainsKey(potion) && !first.HasBuffered<S.DeleteItem>(x => x.UniqueID == potion),
            "关闭灵符发放后仍扣物");
        AuditFirst(first);
        return "双端实收 2+4 件与 1+1+1+1 件，按唯一号、六种余额、角色经验和计数变量重启核对，超限、关闭灵符发放、装备保护及重复点击未多扣多发";

        void AuditFirst(Bot bot) => Check.That(!bot.Bag.ContainsKey(stone) && !bot.Bag.ContainsKey(sword) &&
            bot.Bag.ContainsKey(helmet) && bot.Credit == 46 && bot.Gold == Fixture.StartingGold + 24, "回收数量、禁售保护或实际余额不符");

        async Task Page(Bot bot, string page, string expected)
        {
            await bot.Select(await OpenGuide(bot, token), page, token);
            var r = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-TAKE:", StringComparison.Ordinal));
            Check.That(r.Message == "QA-TAKE:" + expected, $"{bot.Name} {page} 预期 {expected} 实际 {r.Message}");
            await Task.Delay(260, token);
        }

        async Task Equip(Bot bot, ulong id)
        {
            await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = id }, token);
            await bot.Expect<S.EquipItem>(token, p => p.UniqueID == id && p.Success);
        }
    }
}
