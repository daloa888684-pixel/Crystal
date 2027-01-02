using System.Globalization;
using System.Text.RegularExpressions;

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    // 只把能独立执行的入口接到默认 NPC。每行单独核对角色标记，不主动改标记。
    private void MapQuests(Dictionary<ScriptDoc, List<(ScriptPage Page, string Label, List<string> Lines)>> bodies,
        IEnumerable<string> labels, Action<string, List<string>, bool> add)
    {
        const string table = "MapQuest.txt", title = "MapQuest.txt 地图任务";
        if (_version.Find(table) is not { } path || Open(table, path, false) is not { } file) return;

        var names = labels.Select(Bare).Concat(_callNames.Values).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var entries = new Dictionary<ScriptDoc, string>();
        var events = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<(string Map, string Monster, int Flag, string State, ScriptDoc Doc)>();
        var bad = _result.Findings.Where(f => f.Outcome == Outcome.No).Select(f => (f.File, f.Line))
            .Concat(_result.Missing.Select(m => (m.File, m.Line))).ToHashSet();
        int next = 0;

        for (int i = 0; i < file.Lines.Length; i++)
        {
            string row = file.Lines[i].Trim();
            if (TextFile.Skip(row)) continue;
            void Reject(string note) => Report("触发点", title, Outcome.No, table, i + 1, row, "", note);
            if (TextFile.Columns(TextFile.StripComment(row)) is not [var id, var bit, var state, var mob, var item, var script])
            {
                Reject("只认六列，依次是地图号、[标记号]、标记值、怪物、物品、任务文件。额外条件请手工核对");
                continue;
            }
            if (item != "*") { Reject("带物品条件的任务暂不转，不能把它当成进图或杀怪"); continue; }
            if (bit is not ['[', .., ']'] || !int.TryParse(bit.AsSpan(1, bit.Length - 2), NumberStyles.None,
                    CultureInfo.InvariantCulture, out int flag) || flag >= Globals.FlagIndexCount || state is not ("0" or "1"))
            {
                Reject($"标记号要写成 [0] 到 [{Globals.FlagIndexCount - 1}]，标记值只能是 0 或 1");
                continue;
            }

            string stem = script.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ? script[..^4] : script;
            if (!Simple(id) || mob != "*" && !MonsterName(mob) || !TaskFileName(stem))
            {
                Reject("地图号只能用文字、数字、下划线或短横线。怪物名与任务文件可用【】和间隔号，文件名可有单个分隔点，不能带路径");
                continue;
            }
            if (!_maps.TryGetValue(id, out string? map))
            {
                Miss("地图", id, table, i + 1, row);
                Reject("地图表里查不到 " + id);
                continue;
            }
            string monster = "*";
            if (mob != "*")
            {
                if (!_result.Database.Monsters.TryGetValue(mob, out var known))
                {
                    Miss("怪物", mob, table, i + 1, row);
                    Reject("怪物表里查不到 " + mob);
                    continue;
                }
                monster = known;
            }
            string source = "MapQuest_def/" + stem + ".txt";
            if (!_docs.TryGetValue(source, out var doc))
            {
                Miss("脚本文件", source, table, i + 1, row);
                Reject("找不到或无法读取 " + source);
                continue;
            }
            if (doc.Kind != ScriptKind.Npc) { Reject(source + " 是公共触发文件，不能当作独立任务"); continue; }
            if (!entries.TryGetValue(doc, out var call))
            {
                var mains = bodies[doc].Where(p => p.Page.Label.Equals("[@main]", StringComparison.OrdinalIgnoreCase)).ToList();
                if (mains.Count != 1) { Reject(source + " 需要有且只有一个 [@main] 入口"); continue; }
                var (page, _, lines) = mains[0];
                var key = Key(doc, page);
                if (_stops.ContainsKey(key) || _undone.Contains(key) || page.Lines.Any(l => bad.Contains((doc.Name, l.Line))) ||
                    !lines.Any(l => !TextFile.Skip(l) && !l.StartsWith('#')))
                {
                    Reject(source + " 的 [@main] 为空、被停用或有没转好的内容，请核对原页");
                    continue;
                }
                if (_calls.ContainsKey(key) || _callSites.ContainsKey(key) ||
                    lines.Any(l => !TextFile.Skip(l) && (l.Contains('@') || AutoJump.IsMatch(l))))
                {
                    Reject(source + " 的 [@main] 还依赖其他页面或按钮，不能搬到公共触发页单独执行");
                    continue;
                }
                if (_rewriter.UsesEtItemAttributes && lines.Any(TimedEtGroundDrop))
                {
                    Reject(source + " 的 [@main] 有带计时或限制立即拾取的 THROWITEM。未核准地面留存和拾取规则，先停用");
                    continue;
                }
                do { call = "@GomMapQuest_" + ++next; } while (!names.Add(call));
                entries.Add(doc, call);
                add($"[{call}]", lines, false);
            }

            bool enter = monster == "*";
            string trigger = enter ? $"[@_MapEnter({map})]" : $"[@_KillMob({monster})]";
            bool fresh = used.Add((map, monster, flag, state, doc));
            if (fresh)
            {
                if (!events.TryGetValue(trigger, out var lines)) events[trigger] = lines = [];
                lines.Add("#IF");
                // 击杀触发隔帧执行，按怪物死亡时的地图判断，不能再用玩家此刻站的地图。
                if (!enter) lines.Add($"CHECKSTR \"<$MONMAP>\" 忽略大小写等于 \"{map}\"");
                lines.Add($"CHECK [{flag}] {state}");
                lines.Add("#ACT");
                lines.Add($"LOOPGOTO {call} 1");
            }
            Report("触发点", title, Outcome.Auto, table, i + 1, row, $"{trigger} → [{call}]",
                fresh ? $"按地图 {map} 和标记 [{flag}] {state} 执行 {doc.Name} 的 [@main]，标记由原脚本改" : "重复行，只接一次");
        }
        // 原触发页可能有 BREAK。先按表中顺序跑各任务，任务里的 BREAK 只结束自己的那一页。
        foreach (var (label, lines) in events) add(label, lines, true);

        static bool TimedEtGroundDrop(string line)
        {
            if (TextFile.Skip(line)) return false;
            var columns = TextFile.Columns(TextFile.StripComment(line));
            if (columns.Length < 7 || !columns[0].Equals("THROWITEM", StringComparison.OrdinalIgnoreCase)) return false;
            var count = columns[6].Split('|', 2);
            return count.Length == 2 && count[1] != "0" || columns.Length > 8 && columns[8] != "1";
        }

        static bool Simple(string name) => Regex.IsMatch(name, @"^[\p{L}\p{Nd}_-]+$");
        static bool MonsterName(string name) => Regex.IsMatch(name, @"^[\p{L}\p{Nd}_【】·-]+$");
        static bool TaskFileName(string name) => Regex.IsMatch(name, @"^[\p{L}\p{Nd}_【】·-]+(?:\.[\p{L}\p{Nd}_【】·-]+)*$");
    }
}