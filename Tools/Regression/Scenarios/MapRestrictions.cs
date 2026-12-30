using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1605, "地图死亡保护保留穿戴物，背包和金币分开结算")]
    public static async Task<string> MapEquipmentProtection(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        foreach (bool white in new[] { true, false })
        {
            string mode = white ? "white" : "insured";
            await using var lab = new Lab(root, Path.Combine(evidence, "地图保护-" + mode));
            await lab.Start(port, token, "death-table-" + mode);
            await lab.Stop();
            string configs = Path.Combine(lab.NodeDirectory(port), "Configs");
            File.WriteAllText(Path.Combine(configs, "MapRestrictions.txt"), "REGRESSION\t死亡保装备\n");
            if (white)
            {
                string rules = Path.Combine(configs, "PKRules.ini");
                File.WriteAllText(rules, File.ReadAllText(rules).Replace("ProtectBag=False", "ProtectBag=True"));
            }
            await lab.Start(port, token, "resume-node");
            var expected = new Dictionary<ulong, uint>();
            uint gold = white ? 87u : 100u;
            using (var a = await Join(1, port, false, token))
            using (var b = await Join(2, port, false, token))
            {
                foreach (var item in a.InitialEquipment.OfType<UserItem>().Concat(a.Bag.Values))
                    expected.Add(item.UniqueID, item.Count);
                Check.That(expected.Count == 5, mode + " 初始物品不齐");
                if (white) await Place(a, 18, 16, token);
                await a.Select(await OpenGuide(a, token), "@TestDeath", token);
                await a.Expect<S.Death>(token);
                await Task.WhenAll(a.Ping(token), b.Ping(token));
                Check.That(!b.HasBuffered<S.ObjectItem>(p => p.Name is "验收木剑" or "验收绑定手镯" or "验收项链") &&
                    !a.HasBuffered<S.Chat>(p => p.Message.Contains("死亡投保已生效")), mode + " 穿戴物或保险发生扣减");
                if (white)
                    await b.Expect<S.ObjectGold>(token, p => p.Gold == 13);
                else
                {
                    await b.Expect<S.ObjectItem>(token, p => p.Name.StartsWith("验收药水", StringComparison.Ordinal));
                    var lost = await a.Expect<S.DeleteItem>(token);
                    Check.That(a.InitialEquipment.OfType<UserItem>().All(i => i.UniqueID != lost.UniqueID) &&
                        expected.Remove(lost.UniqueID) && lost.Count == 1, "背包应掉一瓶药");
                }
                Check.That(a.Gold == gold && !a.HasBuffered<S.DeleteItem>(_ => true) &&
                    !b.HasBuffered<S.ObjectItem>(_ => true) && !b.HasBuffered<S.ObjectGold>(_ => true), mode + " 掉落账不符");
            }
            await lab.Stop();
            var saved = ReadAccounts(lab).Single(a => a.AccountID == "QaAccount001");
            var items = saved.Characters.Single().Items;
            Check.That(items.Length == expected.Count && items.All(i => expected.Remove(i.UniqueID, out uint count) && count == i.Count)
                && saved.Gold == gold, mode + " 存档编号、数量或余额不符");
        }
        return "白名保留装备和背包、掉落 13 金币，红名保留装备、掉落一瓶药且未消耗保险，存盘前后逐件相符";
    }
}
