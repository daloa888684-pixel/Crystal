// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;

namespace ScriptCheckup;

public static partial class SpawnCheck
{
    private sealed record Area(SpawnGroup Group, SpawnBox Bounds, long Cells);
    private static long Cells(SpawnGrid? grid, SpawnBox b) => grid?.Count(b) ?? b.Area;

    internal static SpawnSummary Analyze(IEnumerable<SpawnZone> zones, SpawnLimits limits, Func<SpawnZone, SpawnGrid> read,
        CancellationToken token = default)
    {
        limits.Validate();
        var summary = new SpawnSummary { Limits = limits };
        var issues = new List<SpawnIssue>();
        foreach (var zone in zones)
        {
            token.ThrowIfCancellationRequested();
            summary.Maps++;
            summary.Groups += zone.Groups.Count;
            summary.Landings += zone.Landings.Count;
            summary.Destinations += zone.Landings.Count(l => l.Destination);
            if (zone.Groups.Count > 0) summary.WithSpawns += zone.Landings.Count;
            if (zone.Groups.Count == 0 && zone.Landings.Count == 0) continue;
            SpawnGrid? grid;
            try { grid = read(zone); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                grid = null;
                if (++summary.SkippedMaps <= 5) summary.Notes.Add($"{zone.File}.map 地形未核验。{error.Message}");
            }
            Examine(zone, grid, limits, summary, issues, token);
        }
        if (summary.SkippedMaps > 0)
            summary.Notes.Add($"共 {summary.SkippedMaps} 张图没读到地形。只按表查重合、空图和等级，不估算这些图的入口。");
        var sorted = issues.OrderByDescending(i => i.Priority).ThenByDescending(i => i.Count)
            .ThenBy(i => i.File, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Position.X).ThenBy(i => i.Position.Y);
        summary.Total = issues.Count;
        summary.Issues = sorted.Take(limits.MaxResults).ToArray();
        summary.WorstCrowd = sorted.FirstOrDefault(i => i.Kind is SpawnRisk.落点被围 or SpawnRisk.刷怪成堆);
        return summary;
    }

    private static void Examine(SpawnZone zone, SpawnGrid? grid, SpawnLimits opt, SpawnSummary summary,
        List<SpawnIssue> issues, CancellationToken token)
    {
        void Add(SpawnRisk kind, Point point, long count, string detail, string advice, double priority) =>
            issues.Add(new(kind, zone.Title, zone.File, point, count, detail, advice, priority));
        List<Area> groups = [];
        foreach (var group in zone.Groups)
        {
            var box = SpawnBox.Around(group.Center, group.Radius);
            long size = Cells(grid, box);
            string name = $"{group.Name}，刷点 {group.Id}，范围 {group.Radius} 格";
            if (!group.Known)
            {
                Add(SpawnRisk.怪物缺失, group.Center, group.Count, name + "，怪物编号缺失或重复。",
                    "先核对怪物表，匹配到 1 条记录后再开刷。", 4);
                continue;
            }
            if (grid != null && grid.Count(SpawnBox.Around(group.Center, 0)) == 0)
            {
                var kind = !grid.Contains(group.Center) ? SpawnRisk.图外 : size == 0 ? SpawnRisk.无可刷格 : SpawnRisk.墙内;
                string problem = size == 0 ? "范围内没有可走格，刷不出来。" : $"中心站不住，周围仍有 {size} 个可走格。";
                Add(kind, group.Center, group.Count, name + "。" + problem, size == 0
                    ? $"暂设 0 只，移到可走格后恢复 {group.Count} 只。"
                    : $"移到范围内可走格，保留 {group.Count} 只。", size == 0 ? 5 + Math.Log2(1 + group.Count) / 4 : 1);
            }
            if (size > 0) groups.Add(new(group, box, size));
        }
        if (zone.Groups.Count == 0 && zone.Landings.FirstOrDefault(l => l.Destination || l.Start) is { } entry)
        {
            Add(SpawnRisk.有路无怪, entry.At, 0, $"有 {zone.Landings.Count} 个出入口或复活点，没配常驻刷怪。",
                "城镇或剧情图可保留 0 只。若是练级图，先在远离入口处配 1 组试刷。", 0.5);
        }
        if (grid != null)
        {
            foreach (var landing in zone.Landings)
            {
                token.ThrowIfCancellationRequested();
                if (!grid.Contains(landing.At)) continue;
                if (landing.Destination)
                {
                    summary.InBoundsDestinations++;
                    var view = SpawnBox.Around(landing.At, opt.ScreenRadius);
                    if (groups.Any(g => g.Group.Hostile && grid.Count(g.Bounds.Intersect(view)) > 0))
                        summary.NearbyDestinations++;
                }
                if (grid.Count(SpawnBox.Around(landing.At, 0)) == 0) continue;
                summary.CheckedLandings++;
                if (landing.Destination) summary.WalkableDestinations++;
                CheckEntry(zone, landing, groups, grid, opt, summary, issues);
            }
        }
        if (groups.Count == 0) return;
        var weakest = groups.MinBy(g => g.Group.Level)!.Group;
        var strongest = groups.MaxBy(g => g.Group.Level)!.Group;
        int difference = strongest.Level - weakest.Level;
        if (difference >= opt.LevelGap)
            Add(SpawnRisk.等级悬殊, strongest.Center, strongest.Count,
                $"{weakest.Name} {weakest.Level} 级，{strongest.Name} {strongest.Level} 级，相差 {difference} 级。",
                $"把高等级组移走或换成 {weakest.Level + opt.LevelGap - 1} 级以内，保留 {strongest.Count} 只。", 2 + Math.Min(2d, (double)difference / opt.LevelGap));
        if (zone.Landings.Any(s => s.Start) || weakest.Level <= opt.BeginnerLevel)
            foreach (var boss in groups.Select(g => g.Group).Where(g => g.Boss))
                Add(SpawnRisk.新手图首领, boss.Center, boss.Count, $"{boss.Name} {boss.Level} 级，刷点 {boss.Id}。有复活点或有低等级怪。",
                    $"新手区建议 0 只，另找地图放这 {boss.Count} 只。", 5 + Math.Log2(boss.Count + 1) / 2);

        CheckOverlap(zone, groups, grid, opt, weakest.Level, issues, token);
    }

    private static void CheckEntry(SpawnZone zone, SpawnLanding landing, List<Area> groups, SpawnGrid grid,
        SpawnLimits limits, SpawnSummary summary, List<SpawnIssue> issues)
    {
        double alerted = 0, screen = 0, worst = 0;
        long total = 0;
        SpawnGroup? main = null;
        var view = SpawnBox.Around(landing.At, limits.ScreenRadius);
        foreach (var area in groups)
        {
            var g = area.Group;
            if (!g.Hostile) continue;
            var sight = SpawnBox.Around(landing.At, g.Sight);
            double near = g.Count * (double)grid.Count(area.Bounds.Intersect(sight)) / area.Cells;
            double visible = g.Count * (double)grid.Count(area.Bounds.Intersect(view)) / area.Cells;
            if (near == 0 && visible == 0) continue;
            alerted += near;
            screen += visible;
            total += g.Count;
            double weight = Math.Max(near / limits.NoticeLimit, visible / limits.ScreenLimit);
            if (weight > worst) { worst = weight; main = g; }
        }
        summary.MaxAlerted = Math.Max(summary.MaxAlerted, alerted);
        if (main == null || (alerted < limits.NoticeLimit && screen < limits.ScreenLimit)) return;
        summary.RiskyLandings++;
        if (landing.Destination) summary.RiskyDestinations++;
        double ratio = Math.Max(alerted / limits.NoticeLimit, screen / limits.ScreenLimit);
        long target = Math.Clamp((long)Math.Ceiling(total / ratio) - 1, 0, total - 1);
        string description = $"{landing.Source}预计 {alerted:0.##} 只会发现玩家，一屏 {screen:0.##} 只。主要是 {main.Name}（刷点 {main.Id}）。";
        int distance = Math.Max(limits.ScreenRadius, main.Sight) + main.Radius;
        string move = grid.Count(SpawnBox.Around(landing.At, distance)) < grid.Count(new(0, 0, grid.Width, grid.Height))
            ? $"优先把刷点 {main.Id} 中心移至距落点超过 {distance} 格。"
            : $"刷点 {main.Id} 只移中心避不开，先缩小范围再移。";
        string fix = move + $"若按比例减量，相关组合计试调至 {target} 只以内再查。";
        issues.Add(new(SpawnRisk.落点被围, zone.Title, zone.File, landing.At, total, description, fix,
            8 + Math.Log2(ratio) + (landing.Start ? 1 : 0), Alerted: alerted, InView: screen));
    }

    private static void CheckOverlap(SpawnZone zone, List<Area> groups, SpawnGrid? grid, SpawnLimits limits,
        int lowestLevel, List<SpawnIssue> issues, CancellationToken token)
    {
        bool Overlaps(Area a, Area b)
        {
            if (a.Group.Center == b.Group.Center) return true;
            var shared = a.Bounds.Intersect(b.Bounds);
            return shared.Area > 0 && Cells(grid, shared) * 100 >= limits.OverlapPercent * Math.Min(a.Cells, b.Cells);
        }

        // 先找同种怪堆叠，再看夹杂多种怪的区域。每组要与簇内每一组重合，避免链式误报。
        void Check(IEnumerable<Area> selected, bool mixed)
        {
            var clusters = new List<List<Area>>();
            foreach (var area in selected.OrderBy(a => a.Group.Center.X).ThenBy(a => a.Group.Center.Y).ThenBy(a => a.Group.Id))
            {
                token.ThrowIfCancellationRequested();
                var cluster = clusters.FirstOrDefault(c => c.All(a => Overlaps(area, a)));
                if (cluster == null) clusters.Add([area]);
                else cluster.Add(area);
            }
            foreach (var cluster in clusters.Where(c => c.Count > 1))
            {
                var leader = cluster[0].Group;
                if (mixed && cluster.All(a => a.Group.Monster == leader.Monster)) continue;
                long count = cluster.Sum(a => (long)a.Group.Count);
                if (count < limits.MinimumCount) continue;
                long cells = UnionCells(cluster.Select(a => a.Bounds).Distinct().ToArray(), grid);
                double density = (double)cells / count;
                bool same = cluster.All(a => a.Group.Center == leader.Center);
                // 普通怪也可能对低级玩家致命。至少两组同种强敌的刷区直接覆盖同一可走落点，单列为高危。
                int gap = leader.Level - lowestLevel;
                bool strong = !mixed && leader.Hostile && (leader.Boss || gap >= limits.LevelGap);
                var door = !strong || grid == null ? null : zone.Landings.FirstOrDefault(l =>
                {
                    var cell = SpawnBox.Around(l.At, 0);
                    return grid.Count(cell) > 0 && cluster.Count(a => a.Bounds.Intersect(cell).Area > 0) >= 2;
                });
                long target = Math.Min(count, cells / limits.CellsPerMonster);
                string kinds = mixed ? "不同怪物" : leader.Name;
                string numbers = string.Join("、", cluster.Take(8).Select(a => a.Group.Id)) + (cluster.Count > 8 ? "…" : "");
                string area = grid == null ? "按方形估算，未核验地形" : "按可走格";
                string detail = $"{kinds} {cluster.Count} 组{(same ? "同中心" : "范围大半重合")}，共 {count} 只，{area}平均 {density:0.##} 格一只。刷点 {numbers}。";
                string advice = target < count
                    ? $"先分散中心。若仍挤在原地，每只留 {limits.CellsPerMonster} 格，建议合计不超过 {target} 只。"
                    : $"保留 {count} 只，分成 {cluster.Count} 处，重合降到 {limits.OverlapPercent}% 以下并避开落点。";
                if (door != null)
                {
                    detail += $"{(leader.Boss ? "首领" : $"比本图最低高 {gap} 级")}，刷区叠在{door.Source}（{door.At.X},{door.At.Y}）。";
                    advice = $"入口附近改为 0 只，保留 {count} 只分 {cluster.Count} 处。最近可刷格尽量离落点超过 {2 * limits.ScreenRadius} 格。";
                }
                // 风险相近时，再按组数、数量排序。不能仅凭组数把整张图分布的普通怪排在守门强敌前面。
                double urgency = door != null ? 10 : density < limits.CellsPerMonster ? 7 : strong ? 5 : same ? 3 : 2;
                double priority = urgency + Math.Log2(cluster.Count * (1d + count / (double)limits.MinimumCount)) / 4;
                issues.Add(new(SpawnRisk.刷怪成堆, zone.Title, zone.File, leader.Center, count, detail, advice,
                    priority, density));
            }
        }
        foreach (var byId in groups.GroupBy(a => a.Group.Monster)) Check(byId, false);
        if (groups.Any(g => g.Group.Monster != groups[0].Group.Monster)) Check(groups, true);
    }

    // 按竖条合并纵向区间。同一格即使被四个刷点覆盖，也只计一次。
    private static long UnionCells(SpawnBox[] boxes, SpawnGrid? grid)
    {
        if (boxes.Length == 1) return Cells(grid, boxes[0]);
        var edges = boxes.SelectMany(b => new[] { b.Left, b.Right }).Distinct().Order().ToArray();
        long total = 0;
        for (int i = 1; i < edges.Length; i++)
        {
            long left = edges[i - 1], right = edges[i], bottom = long.MinValue;
            foreach (var box in boxes.Where(b => b.Left <= left && b.Right >= right).OrderBy(b => b.Top))
            {
                long top = Math.Max(bottom, box.Top);
                if (top >= box.Bottom) continue;
                total += Cells(grid, new(left, top, right, box.Bottom));
                bottom = box.Bottom;
            }
        }
        return total;
    }
}