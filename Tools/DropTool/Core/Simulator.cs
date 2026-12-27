// SPDX-License-Identifier: GPL-3.0-only
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace DropTool;

/// <summary>
/// 模拟结果里的一行。Expected 是算出来的平均数，Got 是真抽出来的。
/// PerKill 是平均杀一只中几次，限量的不折进去。Refused 是中了几率、脚本没放行的次数。
/// 几条限量不一样的共用一个变量时，谁先中说不准，Expected 是 NaN。
/// </summary>
public sealed record SimRow(ItemInfo? Item, string Name, double Expected, long Got, long Blocked, bool Quest, double PerKill = 0, long Refused = 0, PageRule? Page = null);

public sealed record SimResult(int Kills, List<SimRow> Rows, long Gold, double ExpectedGold, long GoldPiles);

/// <summary>
/// 杀 N 只。每一条中不中由引擎自己的 DropInfo.AttemptDrop 抽，这里只照 MonsterObject.DropAtRate 的顺序调用它。
/// 写成「物品|@页面」的，中了以后引擎要问杀怪的人的脚本，工具里没有人，所以先把页面摘下来抽，抽中了再按 PageRule 说掉不掉。
/// 限量从 0 件数起。allow 是「看脚本」的那些当成放行还是不放行。
/// </summary>
public static class Simulator
{
    public static SimResult Run(DropTable table, int kills, Rates rates, IReadOnlyDictionary<string, int>? dailyLimits = null, Action<int>? progress = null, CancellationToken stop = default, bool allow = true)
    {
        if (table.Kind != TableKind.Monster) throw new UserException("只能模拟怪物的爆率。");
        if (table.Bad.Any(b => b.Fatal)) throw new UserException("这个文件里有让引擎出错的行，先到「检查」里改好最上面那几条再模拟。");
        List<DropInfo> drops;
        try { drops = EngineHost.ReadFile(table.File).Drops; }
        catch (Exception error) when (error is ArgumentException or IOException) { throw new UserException("引擎读这个爆率文件会出错，先到「检查」里把标红的行改好。"); }

        var rules = table.Leaves.Where(l => l.Page != null).Select(l => l.Page!).DistinctBy(p => p.Page).ToDictionary(p => p.Page, StringComparer.OrdinalIgnoreCase);
        var pages = new Dictionary<DropInfo, PageRule>();
        void Take(DropInfo drop)
        {
            if (drop.Page != null) pages[drop] = rules.GetValueOrDefault(drop.Page) ?? new PageRule(drop.Page, Gate.看脚本);
            drop.Page = null;
            drop.GroupedDrop?.ForEach(Take);
        }
        drops.ForEach(Take);

        var got = new Dictionary<(ItemInfo Item, bool Quest, PageRule? Page), long>();
        var refused = new Dictionary<(ItemInfo Item, bool Quest, PageRule? Page), long>();
        var blocked = new Dictionary<(ItemInfo Item, bool Quest, PageRule? Page), long>();
        var today = new Dictionary<ItemInfo, long>();
        var used = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        bool Pass(PageRule page)
        {
            if (page.Shut) return false;
            if (page.Gate == Gate.看脚本) return allow;
            if (page.Gate != Gate.限量) return true;
            long before = used.GetValueOrDefault(page.Var);
            if (before >= page.Most) return false;
            used[page.Var] = before + 1;
            return true;
        }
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
                var sources = pages.Count > 0 && reward.Items.Count > 0 ? EngineHost.SourcesOf(reward) : null;
                for (int i = reward.Items.Count - 1; i >= 0; i--) // 引擎从最后一件往前问脚本，限量剩一件时才对得上
                {
                    var item = reward.Items[i];
                    var page = sources == null ? null : pages.GetValueOrDefault(sources[i]);
                    var key = (item, drop.QuestRequired, page);
                    if (page != null && !Pass(page)) { refused[key] = refused.GetValueOrDefault(key) + 1; continue; }
                    if (!drop.QuestRequired && dailyLimits != null && dailyLimits.TryGetValue(item.Name, out int limit))
                    {
                        long before = today.GetValueOrDefault(item);
                        if (before >= limit) { blocked[key] = blocked.GetValueOrDefault(key) + 1; continue; }
                        today[item] = before + 1;
                    }
                    got[key] = got.GetValueOrDefault(key) + 1;
                }
            }
        }

        var each = Odds.PerKill(table.Nodes, rates);
        var rate = new Dictionary<(ItemInfo Item, bool Quest, PageRule? Page), double>();
        foreach (var (leaf, odds) in each.Where(e => e.Key.Item != null))
        {
            var key = (leaf.Item!, leaf.Top.Quest, leaf.Page);
            rate[key] = rate.GetValueOrDefault(key) + odds;
        }
        // 用同一个变量数着的，名额一起算，按中的次数分
        var shared = rate.Where(r => r.Key.Page is { Gate: Gate.限量 }).GroupBy(r => r.Key.Page!.Var, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Value) is > 0 and var all ? g.Select(r => r.Key.Page!.Most).Distinct().Count() > 1 ? double.NaN : Odds.Capped(all, kills, g.First().Key.Page!.Most) / all : 0, StringComparer.OrdinalIgnoreCase);
        double Expected(PageRule? page, double odds) => page?.Gate switch { Gate.限量 => odds * shared[page.Var], Gate.看脚本 when !allow => 0, _ => odds * kills };
        var rows = rate.Keys.Union(got.Keys).Select(key => new SimRow(key.Item, Names.Item(key.Item), Expected(key.Page, rate.GetValueOrDefault(key)), got.GetValueOrDefault(key),
            blocked.GetValueOrDefault(key), key.Quest, rate.GetValueOrDefault(key), refused.GetValueOrDefault(key), key.Page)).OrderByDescending(r => r.PerKill).ToList();
        return new SimResult(kills, rows, gold, Odds.GoldPerKill(table.Nodes, rates) * kills, piles);
    }
}
