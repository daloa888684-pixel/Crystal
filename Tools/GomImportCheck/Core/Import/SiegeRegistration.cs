// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;
using Server.MirDatabase;

namespace GomImportCheck.Import;

public sealed partial class Importer
{
    // 目录号和库编号是两套数。未搬成的城也留在表里，以免错误地把别城的申请交给唯一成功的一座。
    private readonly List<(int? Source, ConquestInfo? Castle)> _siegeIds = [];

    private ConquestInfo? ImportedCastle(int? id)
    {
        if (id == null) return _siegeIds.Count == 1 ? _siegeIds[0].Castle : null;
        var matches = _siegeIds.Where(c => c.Source == id).ToList();
        if (matches.Count == 1) return matches[0].Castle;
        return id == 0 && _siegeIds is [{ Source: null }] ? _siegeIds[0].Castle : null;
    }

    private static readonly Regex Registration = new(
        @"^(ADDATTACKSABUKALL|ADDTOCASTLEWARLIST)(?:\s+(\S+))?(.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private void SiegeRegistration()
    {
        // 只处理这次搬来的动作行，在与底板的定时页合并前完成。对话、注释和名单照旧。
        var calls = _scan.Findings.Where(f => f.Category == "命令" && f.Outcome != Outcome.No &&
            f.Name is "ADDATTACKSABUKALL" or "ADDTOCASTLEWARLIST").ToList();
        foreach (var group in calls.Where(f => _scan.ScriptPaths.ContainsKey(f.File))
            .GroupBy(f => _scan.ScriptPaths[f.File], StringComparer.OrdinalIgnoreCase))
        {
            string path = group.Key;
            if (!_scan.Output.TryGetValue(path, out var text)) continue;
            string[] lines = text.ReplaceLineEndings("\n").Split('\n');
            int block = -1;
            bool changed = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string row = lines[i].Trim();
                if (row.StartsWith('#') || row.StartsWith('[') || row == "}")
                    block = row.ToUpperInvariant() is "#ACT" or "#ELSEACT" ? i : -1;
                if (block < 0 || Registration.Match(row) is not { Success: true } match) continue;
                string token = match.Groups[2].Value;
                var source = group.FirstOrDefault(f => (f.After.Length == 0 ? f.Before : f.After)
                    .Trim().Equals(row, StringComparison.OrdinalIgnoreCase));
                string where = source == null ? $"{path} 第 {i + 1} 行" : $"{source.File} 第 {source.Line} 行";
                if (token.Length > 0 && !int.TryParse(token, out _))
                {
                    Note("沙城", row, $"{where}，报名用的是城名或变量，沿用原值，请核对", true);
                    continue;
                }
                var city = ImportedCastle(int.TryParse(token, out int id) ? id : null);
                changed = true;
                if (city == null)
                {
                    Note("沙城", row, $"{where}，原城号「{token}」没有唯一对应的城，停用本段报名", true);
                    lines[block] = lines[block].TrimEnd() + "\nBREAK";
                    lines[i] = "; 未匹配城号：" + row;
                    continue;
                }
                lines[i] = $"{match.Groups[1].Value} {city.Index}{match.Groups[3].Value}";
                Note("沙城", city.Name, $"{where}，{row} → {lines[i]}");
            }
            if (changed) _scan.Output[path] = string.Join('\n', lines).ReplaceLineEndings("\r\n");
        }

        CompleteSiegeLinks();
    }

    // 版本已经写好的受理、资格和收费页优先。缺页时只补明确指向交头像报名的按钮。
    private void CompleteSiegeLinks()
    {
        foreach (var group in _scan.Missing.Where(IsSiegeLink).GroupBy(m => (m.File, Label: m.Name.ToUpperInvariant())).ToList())
        {
            var link = group.First();
            string path = ScriptConverter.NpcPath(link.File);
            if (!_scan.ScriptPaths.TryGetValue(link.File, out string? written) || written != path) continue;
            if (!_scan.Output.TryGetValue(path, out string? text)) continue;
            string where = $"{link.File} 第 {link.Line} 行";
            if (ImportedCastle(null) is not { } castle)
            {
                Note("沙城", link.Name, $"{where}，报名按钮没有唯一的目标城，请指定城号", true);
                continue;
            }
            int days = 2;
            const string setting = "StartCastleWarDays";
            if (_setup.TryGetValue(setting, out string? delay) && (!int.TryParse(delay, out days) || days is < 0 or > 365))
            {
                Note("沙城", link.Name, $"{_setupLocations[setting]}，{setting} 应为 0 到 365 天，未补报名入口", true);
                continue;
            }
            string[] names = ["祖玛头像", "ZumaRelic"];
            if (names.Any(AmbiguousConfigItem) || names.Select(ItemNamed).OfType<ItemInfo>().Distinct().ToArray() is not [var relic] ||
                !Regex.IsMatch(relic.Name, @"^[\p{L}\p{N}_]+$"))
            {
                Note("沙城", link.Name, $"{where}，找不到唯一的祖玛头像，请核对物品表", true);
                continue;
            }
            string next = $"@确认攻城{castle.Index}";
            for (int i = 1; text.Contains(next, StringComparison.OrdinalIgnoreCase); i++)
                next = $"@确认攻城{castle.Index}_{i}";
            string action = $"SUBMITCASTLEWAR {castle.Index} {days} {relic.Name}";
            string page = $"{link.Name}\r\n#SAY\r\n行会会长提交一个祖玛头像申请攻城。已有报名按首次日期开战。\r\n" +
                $"<提交一个祖玛头像/{next}>  <取消/@exit>\r\n\r\n[{next}]\r\n#ACT\r\n{action}\r\n";
            _scan.Output[path] = text.TrimEnd() + "\r\n\r\n" + page;
            foreach (var entry in group) _scan.Missing.Remove(entry);
            Note("沙城", link.Name, $"{where}，补齐确认页，{castle.Name}（编号 {castle.Index}）收一个 {relic.Name}，首次报名 {days} 天后开战");
        }

        static bool IsSiegeLink(Missing m)
        {
            if (m.Kind != "脚本页面" || !Regex.IsMatch(m.Name, @"^\[@[\p{L}\p{N}_]{1,27}\]$")) return false;
            string label = Regex.Escape(m.Name[1..^1]);
            return Regex.IsMatch(m.Detail, @"<[^<>/]*(?:提交|上交|交纳|递交|交出)[^<>/]*祖玛头像[^<>/]*/" + label + @">", RegexOptions.IgnoreCase) ||
                m.Name.ToUpperInvariant() is "[@REQUESTCASTLEWAR]" or "[@REQUESTCASTLEWARNOW]" &&
                Regex.IsMatch(m.Detail, @"/" + label + @">", RegexOptions.IgnoreCase);
        }
    }
}
