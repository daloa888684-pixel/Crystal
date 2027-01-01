using System.Text.RegularExpressions;
using PageKey = (string File, string Label);

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    // 只略过能单独认定为奖品的行。条件、计算、扣除、跳转和未知用途的命令仍按原来的规则检查。
    private static bool IsGrant(string name) => name is "GIVE" or "GIVEITEM" or "GIVEEX" or "GIVESTATEITEM"
        or "GIVEGOLD" or "GIVECREDIT" or "GIVEEXP" or "ADDSKILL" or "GIVESKILL" or "CONFERTITLE";

    private static bool EquipmentSkill(string name, ScriptPage page) =>
        name is "DELSKILL" or "REMOVESKILL" &&
        Regex.IsMatch(page.Label, @"^\[@(?:TakeOnEx|TakeOffEx|_Equip|_Unequip)\]$", RegexOptions.IgnoreCase);

    private static bool IsUse(ScriptPage page) =>
        Regex.IsMatch(page.Label, @"^\[@(?:StdModeFunc\d+|_UseItem\(\d+\))\]$", RegexOptions.IgnoreCase);

    private readonly Dictionary<PageKey, int> _firstCosts = [];
    private readonly Dictionary<PageKey, int> _costsWithMissingSteps = [];
    private readonly Dictionary<PageKey, Stop> _missingGrants = [];
    private readonly Dictionary<PageKey, int> _firstGrantLine = [];

    private void RecordCost(PageKey key, int at) =>
        _firstCosts[key] = Math.Min(at, _firstCosts.GetValueOrDefault(key, int.MaxValue));

    // 交易可以分散在多个文件。先把缺奖和扣费各自传回调用者，再查两边在哪一页相遇。
    // 共用领奖页仍可从免费入口使用，不能因为有人付费调用它就把所有入口一起关掉。
    private void ProtectGrants()
    {
        if (_firstCosts.Count == 0 || _missingGrants.Count == 0 && _stops.Count == 0 && _undone.Count == 0) return;

        var parents = _callSites.SelectMany(pair => pair.Value.Select(s => (From: pair.Key, s.Target, s.At, s.Line)))
            .ToLookup(s => s.Target);
        var costs = new Queue<PageKey>(_firstCosts.Keys);
        while (costs.TryDequeue(out var current))
            foreach (var site in parents[current])
                if (_firstCosts.TryAdd(site.From, site.At)) costs.Enqueue(site.From);
                else RecordCost(site.From, site.At);

        // 点菜单不会同时买下所有选项。只把问题沿选择入口传回，费用不从选项传回菜单。
        var choices = new Dictionary<PageKey, List<(PageKey From, int Line)>>();
        foreach (var doc in _docs.Values)
        foreach (var page in doc.Pages)
        foreach (var (line, raw) in page.Lines)
        {
            if (!raw.Contains('@') || TextFile.Skip(raw)) continue;
            foreach (Match link in Regex.Matches(Constant(raw), @"/(~?@[^\s<>/|:;\\,()]+)"))
                if (Sibling(doc.Name, link.Groups[1].Value) is { } target)
                {
                    var from = Key(doc, page);
                    // 已经发完货，返回只说话的首页不再属于这一笔。还没发货的先收后选要继续查。
                    if (target.Label == "@main" && _firstGrantLine.GetValueOrDefault(from, int.MaxValue) < line &&
                        PageAt(target) is { } home && OnlyTalks(home)) continue;
                    if (!choices.TryGetValue(target, out var clicks)) choices[target] = clicks = [];
                    clicks.Add((from, line));
                }
        }

        var lost = new Dictionary<PageKey, Stop>(_missingGrants);
        foreach (var (key, stops) in _stops)
            if (stops.Count > 0) lost.TryAdd(key, stops.MinBy(s => s.At)!);
        foreach (var key in _undone)
            if (PageAt(key) is { } page && page.Lines.Count > 0)
                lost.TryAdd(key, new(page.Lines[0].Line, page.Label, "有动作无法执行", false, 0));

        var pending = new Queue<PageKey>(lost.Keys);
        while (pending.TryDequeue(out var key))
        {
            foreach (var site in parents[key]) Follow(site.From, site.Line, site.At);
            if (choices.TryGetValue(key, out var clicks))
                foreach (var (from, line) in clicks) Follow(from, line, int.MaxValue);

            void Follow(PageKey from, int line, int at)
            {
                var issue = new Stop(line, key.Label, $"转到 {key.File} 的 [{key.Label}] 后有步骤不能执行", false, at);
                if (lost.TryAdd(from, issue)) pending.Enqueue(from);
                else if (at < lost[from].At) lost[from] = issue;
            }
        }

        foreach (var (key, cost) in _firstCosts)
        {
            if (!lost.TryGetValue(key, out var stop)) continue;
            _costsWithMissingSteps[key] = cost;
            int at = Math.Min(cost, stop.At);
            if (!_stops.TryGetValue(key, out var stops)) _stops[key] = stops = [];
            if (stops.Any(s => s.Whole || s.At <= at)) continue;
            stops.Add(stop with { At = at, Why = stop.Why + "。涉及扣费或消耗，从收取前停用" });
        }
    }
}
