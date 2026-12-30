// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;
using PageKey = (string File, string Label);

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    private readonly Dictionary<(PageKey Page, int At, bool Other), RankPart> _rankParts = [];

    private sealed class RankPart
    {
        public int Cost, Rank;
        public bool Invalid;
    }

    private void RecordRankPart(PageKey page, int at, bool other, int line, Rewrite rewrite, bool cost)
    {
        bool rank = rewrite.Name == "SKILLLEVEL" && rewrite.Lines is [var command] &&
            TextFile.Columns(command) is [_, _, _, _, "1"];
        if (!rank && !cost) return;
        var key = (page, at, other);
        if (!_rankParts.TryGetValue(key, out var part)) _rankParts[key] = part = new();
        if (part.Rank != 0) part.Invalid = true; // 升重后收款，或同一支升两次
        if (cost) part.Cost = line;
        if (rank) part.Rank = line;
    }

    // 引擎只在同一支中预查材料和重数。分支、跳页或调用拆开时，不能先执行其中一半。
    private void ProtectSkillRanks()
    {
        if (!_rankParts.Values.Any(part => part.Rank != 0)) return;
        var costs = new Dictionary<PageKey, int>();
        var ranks = new Dictionary<PageKey, int>();
        var free = new Dictionary<PageKey, int>();
        foreach (var ((page, _, _), part) in _rankParts)
        {
            if (part.Invalid) StopPage(page, part.Rank);
            if (part.Rank == 0) costs.TryAdd(page, part.Cost);
            else
            {
                ranks.TryAdd(page, part.Rank);
                if (part.Cost == 0) free.TryAdd(page, part.Rank);
            }
        }
        foreach (var key in _firstCosts.Keys)
            if (PageAt(key) is { } page && IsUse(page)) costs.TryAdd(key, page.Lines.FirstOrDefault().Line);

        var parents = _callSites.SelectMany(pair => pair.Value.Select(s => (From: pair.Key, s.Target, s.Line)))
            .ToLookup(s => s.Target);
        Trace(costs);
        Trace(ranks);
        var split = new Queue<PageKey>();
        foreach (var (key, line) in costs)
        {
            if (ranks.ContainsKey(key))
            {
                StopPage(key, line);
                split.Enqueue(key);
            }
            // 付了费还得点一次菜单的交易也不安全。普通菜单不把各选项的费用合到一起。
            if (PageAt(key) is not { } page) continue;
            foreach (var (_, raw) in page.Lines)
            {
                if (!raw.Contains('/') || TextFile.Skip(raw)) continue;
                foreach (Match choice in Regex.Matches(Constant(raw), @"/(~?@[^\s<>/|:;\\,()]+)"))
                    if (Sibling(key.File, choice.Groups[1].Value) is { } target && ranks.ContainsKey(target))
                    {
                        StopPage(key, line);
                        split.Enqueue(target);
                    }
            }
        }
        // 拆开的无偿写重数页不能通过别的入口单独调用。自带收取的完整分支仍能独立使用。
        var visited = new HashSet<PageKey>();
        while (split.TryDequeue(out var target))
        {
            if (!visited.Add(target)) continue;
            if (free.TryGetValue(target, out int line)) StopPage(target, line);
            if (_callSites.TryGetValue(target, out var links))
                foreach (var link in links)
                    if (ranks.ContainsKey(link.Target)) split.Enqueue(link.Target);
        }

        void Trace(Dictionary<PageKey, int> marks)
        {
            var queue = new Queue<PageKey>(marks.Keys);
            while (queue.TryDequeue(out var to))
                foreach (var site in parents[to])
                    if (marks.TryAdd(site.From, site.Line)) queue.Enqueue(site.From);
        }

        void StopPage(PageKey key, int line)
        {
            if (PageAt(key) is not { } page) return;
            if (!_stops.TryGetValue(key, out var stops)) _stops[key] = stops = [];
            if (stops.Any(s => s.Whole)) return;
            string text = page.Lines.FirstOrDefault(l => l.Line == line).Text ?? page.Label;
            stops.Add(new(line, text, "技能重数和费用无法一起核对。请在同一支先收取，再写一次重数", true, 0));
        }
    }
}
