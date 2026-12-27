// SPDX-License-Identifier: GPL-3.0-only
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace StatTool;

/// <summary>某个职业在某一级的样子：穿什么、打什么最划算、升一级多久。</summary>
public sealed class LevelRow
{
    public required MirClass Job { get; init; }
    public required int Level { get; init; }
    public required string Gear { get; init; }
    public required string Stats { get; init; }
    public required int Health { get; init; }
    public string Style { get; set; } = "";
    public MonsterInfo? Monster { get; set; }
    public double Hits { get; set; }
    public double Seconds { get; set; }
    public double HitsToDie { get; set; }
    public double PerHour { get; set; }
    /// <summary>升到下一级要几小时。打什么都升不动时是无穷大。</summary>
    public double Hours { get; set; } = double.PositiveInfinity;
}

/// <summary>某个职业和一只怪单挑的结果，人物等级和怪一样。</summary>
public sealed record Duel(MirClass Job, double Damage, double Hits, double Seconds, double Hit, double Taken, double HitsToDie, double LandedToDie, bool Stuck);

public sealed class MonsterRow
{
    public required MonsterInfo Info { get; init; }
    public required Spawns Spawns { get; init; }
    public required int Level { get; init; }
    public required int Health { get; init; }
    public required long Experience { get; init; }
    public List<Duel> Duels { get; } = [];
    /// <summary>打得最快的那个职业要几秒。</summary>
    public double Seconds => Duels.Where(d => !d.Stuck).Select(d => d.Seconds).DefaultIfEmpty(double.PositiveInfinity).Min();
    /// <summary>算上走路找怪，平均每秒多少经验。</summary>
    public double PerSecond => double.IsInfinity(Seconds) ? 0 : Experience / (Seconds + Checkup.Walk);
}

/// <summary>挑出来的一个问题：是谁、哪里不对、建议改成多少。</summary>
public sealed record Finding(string Kind, string Table, int Index, string Who, string Say, string Field, string Now, string Suggest)
{
    /// <summary>越大越要紧，同一类里排前面。</summary>
    public double Weight { get; init; }
}

public sealed class CheckupResult
{
    public required string Server { get; init; }
    public required int Top { get; init; }
    public required float ExpRate { get; init; }
    /// <summary>常见装备到几级就到头了，再往上没有更好的常见装备可换。</summary>
    public int CommonTop { get; set; }
    public List<LevelRow> Common { get; } = [];
    public List<LevelRow> Best { get; } = [];
    public List<MonsterRow> Monsters { get; } = [];
    public List<Finding> Findings { get; } = [];
    public List<string> Notes { get; } = [];
    public Stock Stock { get; init; } = new();
}

/// <summary>数值体检：每个等级、每个职业，让引擎里真的人和真的怪打一轮，再从结果里挑毛病。只看不改。</summary>
public static class Checkup
{
    /// <summary>打完一只到打下一只，走路、找怪、捡东西平均要几秒。</summary>
    public const double Walk = 4;
    /// <summary>练级只算等级不比自己高太多的怪。低级号溜进高级图偷怪不算正常练级。</summary>
    public const int Above = 8;
    /// <summary>超过这么久才打死，就算打不动。</summary>
    public const double TooLong = 120;
    public static readonly MirClass[] Jobs = [MirClass.Warrior, MirClass.Wizard, MirClass.Taoist, MirClass.Assassin, MirClass.Archer];
    public const string Stuck = "打不动的怪", Free = "白送的怪", Jump = "跳档太大的装备", Price = "价格倒挂", Fierce = "太凶的怪", Slow = "卡级的地方", Loop = "能刷钱的商店", Swapped = "上下限填反的";
    private static readonly (string Name, Stat Low, Stat High)[] Power = [("攻击", Stat.MinDC, Stat.MaxDC), ("魔法", Stat.MinMC, Stat.MaxMC), ("道术", Stat.MinSC, Stat.MaxSC), ("防御", Stat.MinAC, Stat.MaxAC), ("魔御", Stat.MinMAC, Stat.MaxMAC)];

    public static CheckupResult Run(string server, Action<string>? progress = null)
    {
        progress?.Invoke("读数据库、刷怪、爆率和商店…");
        EngineHost.Start(server);
        NewStatSystem.ApplyDatabaseStats(); // 开服时引擎也会这样把 NewStats.ini 里的属性加上去
        var stock = Stock.Read(server);
        var equipment = Envir.Main.ItemInfoList.Where(i => stock.PerDay.ContainsKey(i) && Outfit.IsGear(i.Type)).ToList();
        var common = equipment.Where(stock.IsCommon).ToList();
        // 算到多少级：看怪和装备到多少级。个别写成 255 级的不算数，不然后面一大截都是空的
        int top = Math.Max(High(stock.Spawns.Keys.Where(m => !m.IsBoss).Select(m => (int)m.Level)), High(equipment.Where(i => i.RequiredType == RequiredType.Level).Select(i => (int)i.RequiredAmount)));
        top = Math.Clamp(top, 10, Math.Min(255, Settings.ExperienceList.Count - 1));
        var result = new CheckupResult { Server = server, Top = top, ExpRate = Settings.ExpRate, Stock = stock };
        result.Notes.AddRange(stock.Notes);
        if (stock.Spawns.Count == 0) result.Notes.Add("地图上一只会刷的怪都没有，只能查装备和价格。");
        if (equipment.Count == 0) result.Notes.Add("爆率、商店、任务里都找不到装备，所以人物是光着身子算的。");

        var dressed = new Dictionary<(MirClass, int), Arena.Fighter>();
        Arena.Fighter Dressed(MirClass job, int level) => dressed.TryGetValue((job, level), out var fighter) ? fighter : dressed[(job, level)] = Outfit.Dress(job, (ushort)level, common);

        var rich = new Dictionary<(MirClass, int), Arena.Fighter>();
        Arena.Fighter Rich(MirClass job, int level) => rich.TryGetValue((job, level), out var fighter) ? fighter : rich[(job, level)] = Outfit.Dress(job, (ushort)level, equipment);

        // 常见装备到头再往上十级，怪就是给穿好装备的人打的，拿好装备去比
        result.CommonTop = High(common.Where(i => i.RequiredType == RequiredType.Level).Select(i => (int)i.RequiredAmount), 1);
        Arena.Fighter Fair(MirClass job, int level) => level > result.CommonTop + 10 ? Rich(job, level) : Dressed(job, level);

        int done = 0, all = stock.Spawns.Count;
        foreach (var (monster, spawns) in stock.Spawns)
        {
            if (done++ % 20 == 0) progress?.Invoke($"让每只怪和同级的人单挑：{done} / {all}");
            try { result.Monsters.Add(Judge(monster, spawns, Math.Clamp((int)monster.Level, 1, top), Fair)); }
            catch (Exception error) when (error is not UserException) { result.Notes.Add($"{Names.Monster(monster)}（编号 {monster.Index}）在引擎里打不起来，没算它：{error.Message}"); }
        }
        result.Monsters.RemoveAll(m => m.Health <= 0);

        foreach (var job in Jobs)
            for (int level = 1; level <= top; level++)
            {
                if (level % 5 == 1) progress?.Invoke($"算升级：{Names.Class(job)} {level} / {top} 级");
                result.Common.Add(Grow(result, Dressed(job, level), level));
                result.Best.Add(Describe(Rich(job, level), level));
            }

        progress?.Invoke("挑毛病，试建议值…");
        Monsters(result, Fair, Rich);
        Gear(result);
        Prices(result);
        Swaps(result);
        Levels(result);
        EngineHost.Drain();
        return result;
    }

    private static MonsterRow Judge(MonsterInfo monster, Spawns spawns, int level, Func<MirClass, int, Arena.Fighter> dressed, int times = 60)
    {
        MonsterRow? row = null;
        foreach (var job in Jobs)
        {
            var fighter = dressed(job, level);
            var (_, blow) = Best(fighter, monster, times);
            row ??= new MonsterRow { Info = monster, Spawns = spawns, Level = level, Health = blow.Health, Experience = Arena.Experience(fighter, monster) };
            var taken = Arena.Struck(fighter, monster, times / 2);
            if (taken.Hit < 0.2) taken = Arena.Struck(fighter, monster, times * 4); // 难得打中一下的多试一会儿，免得漏掉一下就能打死人的
            row.Duels.Add(new Duel(job, blow.Damage, blow.Hits, blow.Kill, blow.Hit, taken.Damage, taken.Damage > 0 ? Math.Ceiling(fighter.RealHealth / taken.Damage) : double.PositiveInfinity, taken.Damage > 0 ? Math.Ceiling(fighter.RealHealth / (taken.Damage / taken.Hit)) : double.PositiveInfinity, !(blow.Kill <= TooLong)));
        }
        return row!;
    }

    /// <summary>几种打法各试几下，留最快的那种，再多打一些。</summary>
    private static (Outfit.Style Style, Blow Blow) Best(Arena.Fighter fighter, MonsterInfo monster, int times)
    {
        var styles = Outfit.Styles(fighter);
        var best = styles.Count == 1 ? styles[0] : styles.MaxBy(s => Arena.Hit(fighter, monster, s.Use, 16, s.Steps).PerSecond)!;
        return (best, Arena.Hit(fighter, monster, best.Use, times, best.Steps));
    }

    private static LevelRow Describe(Arena.Fighter fighter, int level)
    {
        var (low, high) = Outfit.MainStat(fighter.Class);
        string main = low == Stat.MinMC ? "魔法" : low == Stat.MinSC ? "道术" : "攻击";
        return new LevelRow
        {
            Job = fighter.Class, Level = level, Health = fighter.RealHealth,
            Stats = $"{main} {fighter.Stats[low]}-{fighter.Stats[high]}，防御 {fighter.Stats[Stat.MinAC]}-{fighter.Stats[Stat.MaxAC]}，魔御 {fighter.Stats[Stat.MinMAC]}-{fighter.Stats[Stat.MaxMAC]}，准确 {fighter.Stats[Stat.Accuracy]}",
            Gear = string.Join("、", fighter.Info.Equipment.Where(i => i != null && i.Info.Type != ItemType.Amulet).Select(i => Names.Item(i.Info))),
        };
    }

    /// <summary>这一级打什么升得最快。粗挑一遍，再把靠前的几只细打。</summary>
    private static LevelRow Grow(CheckupResult result, Arena.Fighter fighter, int level)
    {
        var row = Describe(fighter, level);
        // 远处就能打的职业可以边打边退，允许多挨一点
        double bear = fighter.Class is MirClass.Wizard or MirClass.Taoist or MirClass.Archer ? 1.0 : 0.6;
        var rough = new List<(MonsterRow Monster, double PerHour)>();
        Outfit.Style? style = null;
        foreach (var monster in result.Monsters.Where(m => !m.Info.IsBoss && m.Info.Experience > 0 && m.Info.Level > 0 && m.Level <= level + Above && m.Duels.Any(d => d.Damage > 0)).OrderBy(m => Math.Abs(m.Level - level)))
        {
            // 常用打法拿同级的怪试一次就够了，不用每只都试
            style ??= Best(fighter, monster.Info, 8).Style;
            var blow = Arena.Hit(fighter, monster.Info, style.Use, 10, style.Steps);
            if (blow.Kill <= TooLong) rough.Add((monster, Rate(monster, Arena.Experience(fighter, monster.Info), blow.Kill)));
        }
        foreach (var (monster, _) in rough.OrderByDescending(r => r.PerHour).Take(12))
        {
            var (used, blow) = Best(fighter, monster.Info, 50);
            var taken = Arena.Struck(fighter, monster.Info, 30);
            if (blow.Kill > TooLong || taken.PerSecond * blow.Kill > fighter.RealHealth * bear) continue;
            double perHour = Rate(monster, Arena.Experience(fighter, monster.Info), blow.Kill);
            if (perHour <= row.PerHour) continue;
            (row.Monster, row.Style, row.Hits, row.Seconds, row.PerHour) = (monster.Info, used.Name, blow.Hits, blow.Kill, perHour);
            row.HitsToDie = taken.Damage > 0 ? Math.Ceiling(fighter.RealHealth / taken.Damage) : double.PositiveInfinity;
        }
        if (row.PerHour > 0) row.Hours = Settings.ExperienceList[level - 1] / row.PerHour;
        return row;
    }

    /// <summary>一小时经验：打得再快，也不能比怪刷得快。</summary>
    private static double Rate(MonsterRow monster, long experience, double kill) => experience * Math.Min(3600 / (kill + Walk), monster.Spawns.BestPerHour);

    private static int High(IEnumerable<int> levels, double part = 0.97)
    {
        var sorted = levels.Order().ToList();
        return sorted.Count == 0 ? 1 : sorted[(int)((sorted.Count - 1) * part)];
    }

    private static double Middle(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? 0 : sorted[sorted.Count / 2];
    }

    private static double Nice(double value)
    {
        if (value < 20) return Math.Max(1, Math.Round(value));
        double step = Math.Pow(10, Math.Floor(Math.Log10(value)) - 1);
        return Math.Round(value / step) * step;
    }

    private static string Seconds(double seconds) => double.IsInfinity(seconds) ? "永远打不死" : seconds < 90 ? $"{seconds:0} 秒" : $"{seconds / 60:0.#} 分钟";

    private static void Monsters(CheckupResult result, Func<MirClass, int, Arena.Fighter> dressed, Func<MirClass, int, Arena.Fighter> rich)
    {
        var normal = result.Monsters.Where(m => !m.Info.IsBoss && m.Info.Level > 0).ToList();
        foreach (var monster in result.Monsters)
        {
            string who = Names.Monster(monster.Info), level = $"{monster.Info.Level} 级";
            var stuck = monster.Duels.Where(d => d.Stuck).ToList();
            var near = normal.Where(m => m != monster && Math.Abs(m.Level - monster.Level) <= 4).ToList();
            var fair = near.Where(m => !double.IsInfinity(m.Seconds) && m.Seconds <= TooLong).ToList();

            if (stuck.Count > 0 && !monster.Info.IsBoss && monster.Info.Level > 0)
            {
                string wear = monster.Level > result.CommonTop + 10 ? "拿得到的最好装备" : "常见装备";
                bool nobody = stuck.Count == monster.Duels.Count;
                // 只有一两个职业慢，别的职业没事，多半是抗性不同，正常；全都打不动才给建议
                if (nobody || stuck.Count >= 3)
                {
                    double usual = Middle(fair.Select(m => m.Seconds)), goal = usual > 0 ? Math.Max(10, usual * 1.5) : 60;
                    double geared = Jobs.Min(job => Best(rich(job, monster.Level), monster.Info, 24).Blow.Kill is var kill && double.IsNaN(kill) ? double.PositiveInfinity : kill);
                    var (field, now, suggest) = Soften(monster, goal, dressed);
                    result.Findings.Add(new Finding(Stuck, "怪物", monster.Info.Index, $"{who}（{level}）",
                        (nobody ? $"同级的五个职业穿{wear}都" : $"同级的{string.Join("、", stuck.Select(d => Names.Class(d.Job)))}穿{wear}") + $"要打 {TooLong / 60:0} 分钟以上，或者根本打不死"
                        + (wear != "常见装备" ? "" : geared <= TooLong ? $"；换上拿得到的最好装备，最快 {Seconds(geared)}一只" : "；换上拿得到的最好装备也一样") + (usual > 0 ? $"；差不多等级的怪一般 {Seconds(usual)}一只" : ""), field, now, suggest)
                    { Weight = (field.Length > 0 ? 100000 : 0) + (geared <= TooLong ? 0 : 50000) + stuck.Count * 1000 + monster.Spawns.PerHour });
                }
            }
            else if (monster.Info.IsBoss && monster.Duels.All(d => d.Damage < 0.5))
                result.Findings.Add(new Finding(Stuck, "怪物", monster.Info.Index, $"{who}（{level} BOSS）", "同级的人穿常见装备，一下都掉不了血，人再多也没用。要是就想留给顶级装备打，可以不管",
                    "防御上限", monster.Info.Stats[Stat.MaxAC].ToString(), Power2(Math.Max(monster.Info.Stats[Stat.MaxAC] * 0.6, 0))) { Weight = 500 });

            if (!monster.Info.IsBoss && monster.Info.Level > 0 && monster.PerSecond > 0 && fair.Count >= 5)
            {
                double usual = Middle(fair.Select(m => m.PerSecond));
                double times = usual > 0 ? monster.PerSecond / usual : 0;
                if (times >= 4 && monster.Info.Experience >= 20)
                    result.Findings.Add(new Finding(Free, "怪物", monster.Info.Index, $"{who}（{level}）", $"{Seconds(monster.Seconds)}就能打死，给 {monster.Experience:N0} 经验，比差不多等级的怪划算 {times:0.#} 倍，大家都会只刷它（{monster.Spawns.BestMap}）",
                        "经验", monster.Info.Experience.ToString(), Nice(monster.Info.Experience / times * 1.5).ToString("0")) { Weight = times });
            }

            // 有的怪一下就能打死人。躲开的不算，看真打中一下掉多少
            if (!monster.Info.IsBoss && monster.Info.Level > 0)
            {
                var fragile = monster.Duels.Where(d => d.LandedToDie <= 2).ToList();
                if (fragile.Count >= 3)
                {
                    var (field, now, suggest) = Tame(monster, dressed);
                    result.Findings.Add(new Finding(Fierce, "怪物", monster.Info.Index, $"{who}（{level}）", $"普通怪，但是 {fragile.Max(d => d.LandedToDie):0} 下就能打死同级的{string.Join("、", fragile.Select(d => Names.Class(d.Job)))}",
                        field, now, suggest) { Weight = 10 / fragile.Average(d => d.LandedToDie) });
                }
            }
        }
        int zero = result.Monsters.Count(m => m.Info.Level == 0 && m.Info.Experience > 0);
        if (zero > 0) result.Notes.Add($"有 {zero} 只会刷的怪没填等级（是 0 级），等级差、升级这些没法给它们比，只放在明细表里。");

        static string Power2(double value) => Math.Floor(value).ToString("0");
    }

    /// <summary>让引擎一档一档试：先降防御，再降血，直到打得动。只在内存里试，试完就还原。</summary>
    private static (string Field, string Now, string Suggest) Soften(MonsterRow monster, double goal, Func<MirClass, int, Arena.Fighter> dressed)
    {
        var info = monster.Info;
        var keep = new Stats(info.Stats);
        double Time() => Middle(Jobs.Select(job => Best(dressed(job, monster.Level), info, 24).Blow.Kill is var kill && double.IsNaN(kill) ? double.PositiveInfinity : kill));
        try
        {
            Stat[] guard = [Stat.MinAC, Stat.MaxAC, Stat.MinMAC, Stat.MaxMAC, Stat.Agility];
            void Keep(double part) { foreach (var stat in guard) info.Stats[stat] = (int)(keep[stat] * part); }
            foreach (double part in new[] { 0.8, 0.65, 0.5, 0.35, 0.2, 0.1, 0.05, 0.02, 0 })
            {
                Keep(part);
                double time = Time();
                if (time <= goal * 1.3)
                {
                    var changed = guard.Where(s => info.Stats[s] != keep[s]).ToList();
                    if (changed.Count == 0) break;
                    return (string.Join(" / ", changed.Select(Names.Of)), string.Join(" / ", changed.Select(s => keep[s])), string.Join(" / ", changed.Select(s => info.Stats[s])));
                }
                // 防御降到这么低还慢，就是血太厚，剩下的从血上减
                if (part <= 0.5 && !double.IsInfinity(time))
                {
                    string how = part >= 0.5 ? "都减半" : part >= 0.35 ? "都降到三成五" : part >= 0.2 ? "都降到两成" : part >= 0.1 ? "都降到一成" : part > 0 ? $"都降到 {part * 100:0}%" : "都改成 0";
                    double left = keep[Stat.HP] * goal / time;
                    if (left < keep[Stat.HP] * 0.1) return ("", "", "差得太远，改这几个数救不了：当 BOSS 用（「是 BOSS」填是），或者别放在普通图里");
                    return ("防御、魔御、敏捷 / 生命", $"原样 / {keep[Stat.HP]}", $"{how} / {Nice(left):0}");
                }
            }
            return ("", "", "只改防御和血不管用，多半是这种怪的打法特殊，请到游戏里看看");
        }
        finally { info.Stats.Clear(); info.Stats.Add(keep); }
    }

    /// <summary>太凶的怪，把攻击一档一档往下降，让引擎试到同级的人大约能扛 8 下。只在内存里试，试完就还原。</summary>
    private static (string Field, string Now, string Suggest) Tame(MonsterRow monster, Func<MirClass, int, Arena.Fighter> dressed)
    {
        var info = monster.Info;
        var keep = new Stats(info.Stats);
        Stat[] power = [Stat.MinDC, Stat.MaxDC, Stat.MinMC, Stat.MaxMC, Stat.MinSC, Stat.MaxSC];
        try
        {
            for (double part = 0.8; part > 0.0005; part *= 0.8)
            {
                foreach (var stat in power) info.Stats[stat] = keep[stat] == 0 ? 0 : Math.Max(1, (int)Nice(keep[stat] * part));
                double stands = Middle(Jobs.Select(job =>
                {
                    var fighter = dressed(job, monster.Level);
                    var blow = Arena.Struck(fighter, info, 200);
                    return blow.Damage > 0 ? fighter.RealHealth / (blow.Damage / blow.Hit) : 999;
                }));
                if (stands < 8) continue;
                var changed = power.Where(s => info.Stats[s] != keep[s]).ToList();
                return (string.Join(" / ", changed.Select(Names.Of)), string.Join(" / ", changed.Select(s => keep[s])), string.Join(" / ", changed.Select(s => info.Stats[s])));
            }
            return ("", "", "降攻击不管用，多半是这种怪的打法特殊，请到游戏里看看");
        }
        finally { info.Stats.Clear(); info.Stats.Add(keep); }
    }

    private static void Gear(CheckupResult result)
    {
        // 拿不到的也查（多半在 GM 商店里），但是只和拿得到的比
        var all = Envir.Main.ItemInfoList.Where(i => Outfit.IsGear(i.Type) && i.RequiredType == RequiredType.Level && !i.IsFishingRod).ToList();
        foreach (var kind in all.GroupBy(i => i.Type))
            foreach (var (name, low, high) in Power)
                foreach (var item in kind)
                {
                    int now = item.Stats[low] + item.Stats[high];
                    if (item.Stats[high] < 6) continue;
                    var under = kind.Where(i => result.Stock.PerDay.ContainsKey(i) && i.RequiredAmount < item.RequiredAmount && (i.RequiredClass & item.RequiredClass) != 0 && i.Stats[low] + i.Stats[high] > 0).ToList();
                    if (under.Count == 0) continue;
                    var before = under.MaxBy(i => i.Stats[low] + i.Stats[high])!;
                    int was = before.Stats[low] + before.Stats[high], gap = item.RequiredAmount - under.Max(i => i.RequiredAmount);
                    double times = (double)now / was;
                    // 等级隔得越远，允许涨得越多：每 10 级多放宽三成
                    if (times < 1.7 + gap * 0.03 || now - was < 10 ) continue;
                    // 这个部位别的装备几乎不加这一样，没有东西好比，太离谱的才说
                    if (was < 5 && (now - was < 20 || !result.Stock.PerDay.ContainsKey(item))) continue;
                    double fit = was * (1.35 + gap * 0.02);
                    // 后面还有更高一档的，建议值取两档中间，不超过后一档
                    var after = kind.Where(i => result.Stock.PerDay.ContainsKey(i) && i.RequiredAmount > item.RequiredAmount && (i.RequiredClass & item.RequiredClass) != 0).Select(i => i.Stats[low] + i.Stats[high]).Where(v => v > was).DefaultIfEmpty(int.MaxValue).Min();
                    if (after < now) fit = Math.Min(fit, (was + after) / 2.0);
                    if (was < 5) fit = now / 2.0;
                    double scale = fit / now;
                    result.Findings.Add(new Finding(Jump, "物品", item.Index, $"{Names.Item(item)}（{item.RequiredAmount} 级{Names.Types.GetValueOrDefault(item.Type)}）",
                        $"{name} {item.Stats[low]}-{item.Stats[high]}，比它低一档最好的「{Names.Item(before)}」（{before.RequiredAmount} 级，{before.Stats[low]}-{before.Stats[high]}）强 {times:0.#} 倍，一穿上前面的怪全变白送" + (result.Stock.PerDay.ContainsKey(item) ? "" : "。现在玩家还拿不到，放出去之前先改"),
                        $"{name}下限 / {name}上限", $"{item.Stats[low]} / {item.Stats[high]}", $"{Math.Round(item.Stats[low] * scale)} / {Math.Round(item.Stats[high] * scale)}")
                    { Weight = times + (result.Stock.IsCommon(item) ? 200 : result.Stock.PerDay.ContainsKey(item) ? 100 : 0) });
                }
        // 一件装备好几样都跳，只留最厉害的一样
        var extra = result.Findings.Where(f => f.Kind == Jump).GroupBy(f => f.Index).SelectMany(g => g.OrderByDescending(f => f.Weight).Skip(1)).ToHashSet();
        result.Findings.RemoveAll(extra.Contains);
    }

    /// <summary>下限比上限还大。装备上的，引擎会把人物的下限压到和上限一样；怪物的，有的放技能时会让服务端停掉。</summary>
    private static void Swaps(CheckupResult result)
    {
        foreach (var (table, index, who, stats, near) in Envir.Main.ItemInfoList.Where(i => Outfit.IsGear(i.Type)).Select(i => ("物品", i.Index, Names.Item(i), i.Stats, result.Stock.PerDay.ContainsKey(i)))
            .Concat(Envir.Main.MonsterInfoList.Select(m => ("怪物", m.Index, Names.Monster(m), m.Stats, result.Stock.Spawns.ContainsKey(m)))))
            foreach (var (name, low, high) in Power)
                // 只加下限、上限是 0 的，有的版本是故意这样写的，不算
                if (stats[low] > stats[high] && stats[high] > 0)
                    result.Findings.Add(new Finding(Swapped, table, index, who, $"{name} {stats[low]}-{stats[high]}，下限比上限还大，多半是填反了{(table == "怪物" ? "。有的怪放技能时会让服务端停掉，要先改" : "")}", $"{name}下限 / {name}上限", $"{stats[low]} / {stats[high]}", $"{stats[high]} / {stats[low]}") { Weight = stats[low] - stats[high] + (near ? 1000 : 0) });
    }

    private static void Prices(CheckupResult result)
    {
        var gear = Envir.Main.ItemInfoList.Where(i => Outfit.IsGear(i.Type) && i.RequiredType == RequiredType.Level && result.Stock.PerDay.ContainsKey(i)).ToList();
        foreach (var kind in gear.Where(i => i.Price > 0).GroupBy(i => i.Type))
        {
            // 同类里等级差不多的一般卖多少，拿它看一对里到底是谁离谱
            double Usual(ItemInfo item) => Middle(kind.Where(i => i != item && Math.Abs(i.RequiredAmount - item.RequiredAmount) <= 5).Select(i => (double)i.Price)) is > 0 and var usual ? usual : item.Price;
            // 等级更低、哪一样都不比它强、却贵得多
            var odd = (from high in kind from low in kind where low.RequiredAmount < high.RequiredAmount && (low.RequiredClass & high.RequiredClass) != 0 && low.Price > high.Price * 1.5 && Weaker(low, high) select (Low: low, High: high)).ToList();
            var dear = odd.Where(p => p.Low.Price / Usual(p.Low) >= Usual(p.High) / p.High.Price).GroupBy(p => p.Low).ToList();
            foreach (var group in dear)
            {
                var item = group.Key;
                var than = group.OrderBy(p => p.High.Price).First().High;
                double fair = Math.Min(Usual(item), group.Min(p => (double)p.High.Price));
                result.Findings.Add(new Finding(Price, "物品", item.Index, $"{Names.Item(item)}（{item.RequiredAmount} 级{Names.Types.GetValueOrDefault(item.Type)}）",
                    $"卖 {item.Price:N0} 金币太贵，更高级、更强的「{Names.Item(than)}」（{than.RequiredAmount} 级）才 {than.Price:N0}" + (group.Count() > 1 ? $"，比它好还便宜的一共 {group.Count()} 件" : ""),
                    "价格", item.Price.ToString(), Nice(fair).ToString("0")) { Weight = item.Price / fair });
            }
            foreach (var group in odd.Where(p => dear.All(d => d.Key != p.Low)).GroupBy(p => p.High))
            {
                var item = group.Key;
                var than = group.OrderByDescending(p => p.Low.Price).First().Low;
                double fair = Math.Max(Usual(item), than.Price * 1.1);
                result.Findings.Add(new Finding(Price, "物品", item.Index, $"{Names.Item(item)}（{item.RequiredAmount} 级{Names.Types.GetValueOrDefault(item.Type)}）",
                    $"才卖 {item.Price:N0} 金币，更低级、更弱的「{Names.Item(than)}」（{than.RequiredAmount} 级）要 {than.Price:N0}" + (group.Count() > 1 ? $"，这样的一共 {group.Count()} 件" : ""),
                    "价格", item.Price.ToString(), Nice(fair).ToString("0")) { Weight = fair / item.Price });
            }
        }
        int free = gear.Count(i => i.Price == 0);
        if (free > 0) result.Notes.Add($"有 {free} 件拿得到的装备没标价（价格是 0），卖给商店一分钱不值。");

        // 商店卖得比回收还便宜，就能一直买来卖
        foreach (var npc in Envir.Main.NPCInfoList.Where(n => n.Rate > 0))
        {
            double buy = npc.Rate / 100.0 * Settings.GoodsBuyPercent / 100.0, sell = 0.5 * Settings.GoodsSellPercent / 100.0;
            if (buy < sell) result.Findings.Add(new Finding(Loop, "NPC", npc.Index, npc.Name.Replace('_', ' '), $"买东西打 {buy * 10:0.#} 折，卖回去却给 {sell * 10:0.#} 折，要是这个商店真卖东西，买来就卖能一直赚", "价格倍率（在 M2 的 NPC 里改）", npc.Rate.ToString(), Math.Ceiling(sell * 100 / (Settings.GoodsBuyPercent / 100.0) + 1).ToString("0")) { Weight = sell / buy });
        }

        static bool Weaker(ItemInfo a, ItemInfo b) => a.Stats.Values.All(p => p.Value <= b.Stats[p.Key]) && b.Stats.Values.Any(p => p.Value > a.Stats[p.Key]) && a.Slots <= b.Slots && a.Unique == b.Unique && (!a.CanMine || b.CanMine)
            && (a.Set == ItemSet.None || a.Set == b.Set) && a.Grade <= b.Grade; // 有套装、特殊功能、品质更高的，贵一点有道理
    }

    /// <summary>升级时间突然变长的地方。连着几级都慢，合成一条说。</summary>
    private static void Levels(CheckupResult result)
    {
        var rows = Enumerable.Range(1, result.Top).Select(l => result.Common.Where(r => r.Level == l).OrderBy(r => r.Hours).ElementAt(Jobs.Length / 2)).ToList();
        double Of(int level) => rows[level - 1].Hours;
        int lost = Enumerable.Range(1, result.Top).FirstOrDefault(l => Enumerable.Range(l, result.Top - l + 1).All(k => double.IsInfinity(Of(k))));
        if (lost > 0) result.Findings.Add(new Finding(Slow, "升级经验", lost, $"{lost} 级往后", "穿常见装备，大多数职业找不到一只打得过又给经验的怪，只能靠好装备、组队或者任务", "", "", "加几只这个等级的怪，或者让好装备容易拿一点") { Weight = 1000 });
        for (int level = 8; level <= result.Top; level++)
        {
            double before = Middle(Enumerable.Range(level - 4, 4).Select(Of));
            if (!Steep(level, before)) continue;
            int end = level;
            while (end < result.Top && Of(end + 1) > Of(end) * 1.35 && !double.IsInfinity(Of(end + 1))) end++;
            // 从慢下来之前那一级起，每级多花两成五的时间，算出每级该要多少经验
            var fixes = Enumerable.Range(level, end - level + 1).Select(l => (Level: l, Exp: Nice(rows[l - 1].PerHour * Of(level - 1) * Math.Pow(1.25, l - level + 1)))).ToList();
            string who = level == end ? $"{level} 级" : $"{level} 到 {end} 级", say = $"{level - 1} 级升一级大约 {Hours(Of(level - 1))}，到 {end} 级要 {Hours(Of(end))}，突然慢了 {Of(end) / Of(level - 1):0.#} 倍";
            if (rows[end - 1].PerHour < rows[level - 2].PerHour * 0.7)
            {
                // 不是要的经验多，是没有合适的怪打了
                result.Findings.Add(new Finding(Slow, "升级经验", level, who, say + "，因为到这里没有划算的怪可打了", "", "", $"加几只 {end} 级上下的怪，30 秒能打死一只的话，经验给 {Nice(rows[level - 2].PerHour * 1.2 * (30 + Walk) / 3600):0} 左右") { Weight = Of(end) / Of(level - 1) });
                level = end;
                continue;
            }
            for (int i = 1; i < fixes.Count; i++) if (fixes[i].Exp < fixes[i - 1].Exp) fixes[i] = (fixes[i].Level, fixes[i - 1].Exp);
            result.Findings.Add(new Finding(Slow, "升级经验", level, who, say, "升到下一级要多少经验",
                string.Join("；", fixes.Select(f => Settings.ExperienceList[f.Level - 1].ToString("N0"))), string.Join("；", fixes.Select(f => f.Exp.ToString("N0")))) { Weight = Of(end) / Of(level - 1) });
            level = end;
        }

        bool Steep(int level, double before) => Of(level) > 1 && before > 0 && !double.IsInfinity(Of(level)) && Of(level) >= Of(level - 1) * 1.6 && Of(level) >= before * 2;
    }

    public static string Hours(double hours) => double.IsInfinity(hours) ? "升不动" : hours < 1.0 / 60 ? "不到 1 分钟" : hours < 1 ? $"{hours * 60:0} 分钟" : hours < 100 ? $"{hours:0.#} 小时" : hours < 24 * 3650 ? $"{hours / 24:N0} 天" : "十年以上";
}
