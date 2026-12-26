// SPDX-License-Identifier: GPL-3.0-only
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace DropTool;

/// <summary>模拟结果里的一行。Expected 是算出来的平均数，Got 是真抽出来的。</summary>
public sealed record SimRow(ItemInfo? Item, string Name, double Expected, long Got, long Blocked, bool Quest);

public sealed record SimResult(int Kills, List<SimRow> Rows, long Gold, double ExpectedGold, long GoldPiles);

/// <summary>
/// 杀 N 只。每一条中不中由引擎自己的 DropInfo.AttemptDrop 抽，这里只照 MonsterObject.DropAtRate 的顺序调用它。
/// </summary>
public static class Simulator
{
    public static SimResult Run(DropTable table, int kills, Rates rates, IReadOnlyDictionary<string, int>? dailyLimits = null, Action<int>? progress = null, CancellationToken stop = default)
    {
        if (table.Kind != TableKind.Monster) throw new UserException("只能模拟怪物的爆率。");
        if (table.Bad.Any(b => b.Reason.StartsWith("引用"))) throw new UserException("这个文件引用了不存在的文件，先改好再模拟。");
        List<DropInfo> drops;
        try { drops = EngineHost.ReadFile(table.File).Drops; }
        catch (Exception error) when (error is ArgumentException or IOException) { throw new UserException("引擎读这个爆率文件会出错，先到「检查」里把标红的行改好。"); }

        var got = new Dictionary<(ItemInfo Item, bool Quest), long>();
        var blocked = new Dictionary<ItemInfo, long>();
        long gold = 0, piles = 0;
        Settings.DropRate = rates.Global;
        double map = rates.Map / 100.0;
        for (int kill = 0; kill < kills; kill++)
        {
            if ((kill & 1023) == 0) { stop.ThrowIfCancellationRequested(); progress?.Invoke(kill); }
            var type = rates.Rarity && !rates.Harvest && Settings.MonsterRarityEnabled ? MonsterRarityData.Roll(RandomProvider.GetThreadRandom()) : MonsterType.Normal;
            var (itemBonus, goldBonus) = rates.Bonus(type);
            foreach (var drop in drops)
            {
                if (drop.AttemptDrop(itemBonus, goldBonus, map) is not { } reward) continue;
                if (reward.Gold > 0 && !rates.Harvest)
                {
                    gold += (long)Math.Min(uint.MaxValue, Math.Round(reward.Gold * MonsterRarityData.GetProfile(type).GoldMultiplier));
                    piles++;
                }
                foreach (var item in reward.Items)
                {
                    var key = (item, drop.QuestRequired);
                    long before = got.GetValueOrDefault(key);
                    if (!drop.QuestRequired && dailyLimits != null && dailyLimits.TryGetValue(item.Name, out int limit) && before >= limit)
                    {
                        blocked[item] = blocked.GetValueOrDefault(item) + 1;
                        continue;
                    }
                    got[key] = before + 1;
                }
            }
        }

        var each = Odds.PerKill(table.Nodes, rates);
        var expected = new Dictionary<(ItemInfo, bool), double>();
        foreach (var (leaf, odds) in each.Where(e => e.Key.Item != null))
        {
            var key = (leaf.Item!, leaf.Top.Quest);
            expected[key] = expected.GetValueOrDefault(key) + odds * kills;
        }
        var rows = expected.Keys.Union(got.Keys).Select(key => new SimRow(key.Item1, Names.Item(key.Item1), expected.GetValueOrDefault(key), got.GetValueOrDefault(key),
            key.Item2 ? 0 : blocked.GetValueOrDefault(key.Item1), key.Item2)).OrderByDescending(r => r.Expected).ToList();
        return new SimResult(kills, rows, gold, Odds.GoldPerKill(table.Nodes, rates) * kills, piles);
    }
}
