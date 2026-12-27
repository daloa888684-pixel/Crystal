// SPDX-License-Identifier: GPL-3.0-only
using Server;
using Server.MirDatabase;

namespace DropTool;

/// <summary>算几率时用的条件。</summary>
public sealed record Rates
{
    /// <summary>全服爆率倍数，Setup.ini 的 DropRate。</summary>
    public float Global { get; init; } = 1;
    /// <summary>人物身上的物品爆率加成，百分比。</summary>
    public int Item { get; init; }
    /// <summary>人物身上的金币加成，百分比。</summary>
    public int Gold { get; init; }
    /// <summary>个人杀怪爆率倍数，100 是一倍（脚本 KILLMONBURSTRATE）。</summary>
    public int Burst { get; init; } = 100;
    /// <summary>地图爆率，100 是一倍（MapParameters.json 的 DropPercent）。</summary>
    public int Map { get; init; } = 100;
    /// <summary>算不算随机出现的优质、稀有、精英怪。</summary>
    public bool Rarity { get; init; } = true;
    /// <summary>这只怪要挖尸体才有东西：引擎对它不算品级和个人倍数，也不给金币。</summary>
    public bool Harvest { get; init; }

    /// <summary>换成这张表适用的条件：挖尸体的怪规矩不一样。几只怪共用一张表时，说清楚是哪一只；不说就要全是挖尸体的才算。</summary>
    public Rates For(DropTable table, MonsterInfo? monster = null) => this with { Harvest = monster != null ? World.IsHarvest(monster) : table.Monsters.Count > 0 && table.Monsters.All(World.IsHarvest) };

    /// <summary>和引擎的 MonsterObject.DropAtRate 一样，把几种加成合成两个百分比。</summary>
    public (int Item, int Gold) Bonus(MonsterType type)
    {
        if (Harvest) return (Item, Gold);
        var profile = MonsterRarityData.GetProfile(type);
        int item = Item + profile.ItemDropBonusPercent, gold = Gold + profile.GoldDropBonusPercent;
        if (Burst > 0 && Burst != 100) item = (int)Math.Round(100 - (100 - Math.Clamp(item, 0, 99)) * 100.0 / Burst);
        return (item, gold);
    }

    /// <summary>引擎最后拿来抽的分母，和 DropInfo.AttemptDrop 一样取整。</summary>
    public int Denominator(int chance, int itemBonus)
    {
        int rate = (int)(chance / Global);
        if (itemBonus > 0) rate -= (int)((long)rate * Math.Min(itemBonus, 100) / 100);
        if (rate < 1) rate = 1;
        double map = Map / 100.0;
        if (map != 1) rate = Math.Clamp((int)Math.Min(int.MaxValue, Math.Ceiling(rate / map)), 1, int.MaxValue);
        return rate;
    }

    public (MonsterType Type, double Weight)[] Types()
    {
        if (!Rarity || Harvest || !Settings.MonsterRarityEnabled) return [(MonsterType.Normal, 1)];
        static double Share(double percent) => Math.Round(Math.Clamp(percent, 0, 100) * 100, MidpointRounding.AwayFromZero) / 10000;
        double elite = Math.Min(1, Share(Settings.MonsterRarityEliteChancePercent));
        double rare = Math.Min(1 - elite, Share(Settings.MonsterRarityRareChancePercent));
        double uncommon = Math.Min(1 - elite - rare, Share(Settings.MonsterRarityUncommonChancePercent));
        return [(MonsterType.Normal, 1 - elite - rare - uncommon), (MonsterType.Uncommon, uncommon), (MonsterType.Rare, rare), (MonsterType.Elite, elite)];
    }
}

/// <summary>
/// 直接算出每一条平均杀一只掉几件。随机组要考虑“同时中了几件再挑一件”，
/// 用母函数求：每个节点在一组取样点 t 上记 E[t^件数]，挑一件的几率就是对 t 从 0 到 1 的积分。
/// </summary>
public static class Odds
{
    private static readonly double[] Points, Weights;
    private const int Zero = 0, One = 1, Samples = 48;

    static Odds()
    {
        (Points, Weights) = (new double[Samples + 2], new double[Samples + 2]);
        Points[One] = 1;
        for (int i = 0; i < Samples; i++)
        {
            double x = Math.Cos(Math.PI * (i + 0.75) / (Samples + 0.5)), slope = 0;
            for (int step = 0; step < 60; step++)
            {
                double p0 = 1, p1 = x;
                for (int k = 2; k <= Samples; k++) (p0, p1) = (p1, ((2 * k - 1) * x * p1 - (k - 1) * p0) / k);
                slope = Samples * (x * p1 - p0) / (x * x - 1);
                double move = p1 / slope;
                x -= move;
                if (Math.Abs(move) < 1e-15) break;
            }
            Points[i + 2] = (x + 1) / 2;
            Weights[i + 2] = 1 / ((1 - x * x) * slope * slope);
        }
    }

    private sealed record Result(double Hit, double[] Count, List<(DropNode Leaf, double[] Here)> Leaves);

    /// <summary>
    /// 每一条平均杀一只掉几件（金币是掉几次）。地图不许掉东西时全是 0。
    /// 写成「物品|@页面」的算的是中几次：脚本肯定不放行的是 0，限量和要看脚本的另外说，不折进来。
    /// 随机组先挑好一件才问脚本，没放行就什么都不掉，所以同组别的东西不受影响。
    /// </summary>
    public static Dictionary<DropNode, double> PerKill(IEnumerable<DropNode> nodes, Rates rates)
    {
        var top = nodes.ToList();
        var total = top.SelectMany(n => n.Leaves).ToDictionary(n => n, _ => 0.0);
        foreach (var (type, weight) in rates.Types())
            if (weight > 0) foreach (var (leaf, odds) in Hits(top, rates, rates.Bonus(type).Item)) total[leaf] += weight * odds;
        foreach (var leaf in total.Keys.Where(l => l.Page is { Shut: true }).ToList()) total[leaf] = 0;
        return total;
    }

    private static IEnumerable<(DropNode Leaf, double Odds)> Hits(List<DropNode> top, Rates rates, int bonus)
    {
        if (rates.Map <= 0) yield break;
        foreach (var node in top)
        {
            if (node.Group == null) { yield return (node, 1.0 / rates.Denominator(node.Chance, bonus)); continue; }
            var result = Work(node, rates, bonus);
            foreach (var (leaf, here) in result.Leaves) yield return (leaf, result.Hit * here[One]);
        }
    }

    /// <summary>平均杀一只掉多少金币，取的范围和引擎一样。品级高的怪又容易中又给得多，所以按品级分开算。</summary>
    public static double GoldPerKill(IEnumerable<DropNode> nodes, Rates rates)
    {
        if (rates.Harvest) return 0;
        var top = nodes.ToList();
        double sum = 0;
        foreach (var (type, weight) in rates.Types())
        {
            var (item, bonus) = rates.Bonus(type);
            foreach (var (leaf, odds) in Hits(top, rates, item))
            {
                if (leaf.Gold == 0) continue;
                int low = (int)(leaf.Gold / 2), high = (int)(leaf.Gold + leaf.Gold / 2);
                if (bonus > 0) low += (int)((long)low * bonus / 100);
                if (low > high) low = high;
                sum += weight * odds * (low == high ? low : (low + (double)high - 1) / 2) * MonsterRarityData.GetProfile(type).GoldMultiplier;
            }
        }
        return sum;
    }

    private static Result Work(DropNode node, Rates rates, int bonus)
    {
        double hit = 1.0 / rates.Denominator(node.Chance, bonus);
        if (node.Item != null) return new(hit, Points, [(node, Points)]);
        var ones = Fill(_ => 1);
        if (node.Group == null) return new(hit, ones, [(node, ones)]);

        var children = node.Children.Select(c => Work(c, rates, bonus)).ToList();
        var leaves = new List<(DropNode, double[])>();
        if (node.Group == GroupMode.First)
        {
            var count = new double[Points.Length];
            double left = 1;
            foreach (var child in children)
            {
                double share = left * child.Hit;
                for (int i = 0; i < count.Length; i++) count[i] += share * child.Count[i];
                foreach (var (leaf, here) in child.Leaves) leaves.Add((leaf, Fill(i => share * here[i])));
                left *= 1 - child.Hit;
            }
            for (int i = 0; i < count.Length; i++) count[i] += left;
            return new(hit, count, leaves);
        }

        // 每个孩子“中或不中”合起来的母函数，前缀乘后缀就是“别的孩子一共几件”
        var each = children.Select(c => Fill(i => 1 - c.Hit + c.Hit * c.Count[i])).ToList();
        var after = new double[children.Count + 1][];
        after[^1] = ones;
        for (int c = children.Count - 1; c >= 0; c--) { var (own, next) = (each[c], after[c + 1]); after[c] = Fill(i => own[i] * next[i]); }
        var before = ones;
        for (int c = 0; c < children.Count; c++)
        {
            var (left, right, child) = (before, after[c + 1], children[c]);
            foreach (var (leaf, here) in child.Leaves) leaves.Add((leaf, Fill(i => child.Hit * here[i] * left[i] * right[i])));
            var own = each[c];
            before = Fill(i => left[i] * own[i]);
        }
        if (node.Group == GroupMode.All) return new(hit, before, leaves);

        double none = before[Zero];
        var picked = leaves.Select(l =>
        {
            if (l.Item1.Item == null) return l;
            double chosen = 0;
            for (int i = 2; i < Points.Length; i++) chosen += Weights[i] * l.Item2[i] / Points[i];
            return (l.Item1, Fill(i => chosen * Points[i]));
        }).ToList();
        return new(hit, Fill(i => none + (1 - none) * Points[i]), picked);
    }

    private static double[] Fill(Func<int, double> value)
    {
        var result = new double[Points.Length];
        for (int i = 0; i < result.Length; i++) result[i] = value(i);
        return result;
    }

    /// <summary>说人话：平均多少只出一件。</summary>
    public static string Plain(double perKill) => perKill switch
    {
        <= 0 => "不会掉",
        >= 0.995 => perKill < 1.05 ? "每只都掉" : $"每只 {perKill:0.0} 件",
        >= 0.1 => $"{1 / perKill:0.0} 只出 1 件",
        _ => $"{1 / perKill:N0} 只出 1 件",
    };

    /// <summary>抽很多次，每次平均中 rate 件，最多给 most 件：平均到手几件。</summary>
    public static double Capped(double rate, int kills, int most)
    {
        double each = Math.Max(1, Math.Ceiling(rate)), p = rate / each, n = kills * each, mean = n * p;
        if (p <= 0) return 0;
        if (p >= 1) return Math.Min(n, most);
        if (most > mean + 40 * Math.Sqrt(mean) + 40) return mean;
        double log = n * Math.Log(1 - p), odds = Math.Log(p) - Math.Log(1 - p), lack = 0;
        for (int k = 0; k < most && k <= n; k++)
        {
            lack += (most - k) * Math.Exp(log);
            log += Math.Log((n - k) / (k + 1)) + odds;
        }
        return most - lack;
    }

    /// <summary>有九成把握见到一件，要杀多少只。</summary>
    public static double KillsFor90(double perKill) => perKill >= 1 ? 1 : perKill <= 0 ? double.PositiveInfinity : Math.Ceiling(Math.Log(0.1) / Math.Log(1 - perKill));
}
