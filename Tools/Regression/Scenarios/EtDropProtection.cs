using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(217, "ET 防爆只保护物品自身")]
    public static async Task<string> EtDropProtection(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET物品防爆"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "et-own-protection");
        var retained = new HashSet<ulong>();
        var dropped = new HashSet<ulong>();
        var ground = new HashSet<uint>();
        var byOwner = new Dictionary<string, ulong[]>();
        using (var a = await Join(1, port, false, token))
        using (var b = await Join(2, port, false, token))
        {
            await Reply(a, "@Permanent", "QA-PROTECT-PERM");
            await Reply(a, "@Total", "QA-PROTECT-200");
            await Reply(b, "@Temporary", "QA-PROTECT-TEMP");
            await Reply(b, "@Total", "QA-PROTECT-300");
            await Test(a, b, false);
            await Test(b, a, true);
        }

        await lab.Stop();
        var accounts = ReadAccounts(lab);
        foreach (var (account, expectedIds) in byOwner)
        {
            var items = accounts.Single(p => p.AccountID == account).Characters.Single().Items;
            Check.That(items.Select(i => i.UniqueID).Order().SequenceEqual(expectedIds.Order()), account + " 的物品归属错位");
        }
        var all = accounts.SelectMany(p => p.Characters).SelectMany(p => p.Items).ToArray();
        Check.That(retained.Count == 7 && dropped.Count == 3 && ground.Count == 3 && all.Length == 7 &&
            retained.All(id => all.Count(i => i.UniqueID == id) == 1) && !all.Any(i => dropped.Contains(i.UniqueID)),
            "存档物品数量、唯一编号或归属有误");
        await lab.Start(port, token, "resume-node");
        using var first = await Join(1, port, false, token);
        using var second = await Join(2, port, false, token);
        foreach (var bot in new[] { first, second })
        {
            Check.That(bot.InitialEquipment[(int)EquipmentSlot.Necklace]!.AddedStats[Stat.EtItemProtection] == 60 &&
                bot.Bag.Values.Count(i => i.ItemIndex == Fixture.Potion && i.AddedStats[Stat.EtItemProtection] == 100) == 1,
                "重启后项链或药的永久防爆值不符");
        }
        Check.That(first.InitialEquipment[(int)EquipmentSlot.Weapon]!.AddedStats[Stat.EtItemProtection] == 100 &&
            second.InitialEquipment[(int)EquipmentSlot.Weapon] == null, "武器临时属性或在线加成影响了本次死亡判定");
        await Reply(first, "@Total", "QA-PROTECT-200");
        await Reply(second, "@Total", "QA-PROTECT-100");
        return "红名必掉区实测两条项链、两件绑定手镯、同模板两把剑及四瓶药，永久防爆按物品生效，人物和临时值无全身保护，原编号保留七掉三";

        async Task Reply(Bot bot, string page, string expected) =>
            await ScriptMessage(bot, await OpenGuide(bot, token), page, expected, token);

        async Task Test(Bot owner, Bot other, bool loseSword)
        {
            ulong sword = owner.InitialEquipment[(int)EquipmentSlot.Weapon]!.UniqueID;
            ulong necklace = owner.InitialEquipment[(int)EquipmentSlot.Necklace]!.UniqueID;
            ulong bracelet = owner.InitialEquipment[(int)EquipmentSlot.BraceletL]!.UniqueID;
            var potions = owner.Bag.Values.Where(i => i.ItemIndex == Fixture.Potion).ToArray();
            var safe = potions.Single(i => i.AddedStats[Stat.EtItemProtection] == 100);
            var plain = potions.Single(i => i.AddedStats[Stat.EtItemProtection] == 0);
            byOwner.Add(loseSword ? "QaAccount002" : "QaAccount001",
                loseSword ? [safe.UniqueID, necklace, bracelet] : [safe.UniqueID, necklace, bracelet, sword]);
            retained.UnionWith([safe.UniqueID, necklace, bracelet]);
            dropped.Add(plain.UniqueID);
            (loseSword ? dropped : retained).Add(sword);
            await owner.Select(await OpenGuide(owner, token), "@Die", token);
            await owner.Expect<S.Death>(token);
            await owner.Expect<S.DeleteItem>(token, p => p.UniqueID == plain.UniqueID && p.Count == 1);
            var potion = await other.Expect<S.ObjectItem>(token, p => p.Name == "验收药水" && !ground.Contains(p.ObjectID));
            ground.Add(potion.ObjectID);
            if (loseSword)
            {
                await owner.Expect<S.DeleteItem>(token, p => p.UniqueID == sword && p.Count == 1);
                var lost = await other.Expect<S.ObjectItem>(token, p => p.Name == "验收木剑" && !ground.Contains(p.ObjectID));
                ground.Add(lost.ObjectID);
            }
            await other.Ping(token);
            await owner.Ping(token);
            Check.That(!owner.HasBuffered<S.DeleteItem>(p => retained.Contains(p.UniqueID)) &&
                !other.HasBuffered<S.ObjectItem>(p => !ground.Contains(p.ObjectID) &&
                    p.Name is "验收项链" or "验收绑定手镯" or "验收木剑" or "验收药水"),
                "防爆或绑定装备被扣，或地面出现额外物品");
            await owner.Send(new C.TownRevive(), token);
            await owner.Expect<S.Revived>(token);
        }
    }
}
