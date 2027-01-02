using Server.MirDatabase;

namespace GomImportCheck.Import;

public sealed partial class Importer
{
    private void ImportMapRestrictions(List<MapInfo> fresh)
    {
        const string path = "Configs/MapRestrictions.txt";
        // 只处理实际采用的地图。保留底板地图时也保留它原来那一份规则。
        var replaced = fresh.Select(map => map.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var lines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var bad in _scan.BadLines.Where(b => b.Title == "地图限制"))
            Note("地图限制", bad.Text, $"{bad.File} 第 {bad.Line} 行，{bad.Reason}", true);

        foreach (var (map, line, rule, name) in _scan.Sources.MapRestrictions)
        {
            if (!replaced.TryGetValue(map, out var actual)) continue;
            void Skip(string reason) => Note("地图限制", map, $"MapInfo.txt 第 {line} 行，{rule}“{name}”{reason}，未加入此项", true);
            string row = $"{actual}\t{rule}";
            if (rule == "禁物品")
            {
                var item = ItemNamed(name);
                if (item == null || item.Name.Any(char.IsControl)) { Skip("未找到、重名或名称无效"); continue; }
                row += "\t" + item.Name;
            }
            else if (rule == "禁技能")
            {
                var spell = _names.SkillReference(name, out string issue, _options.EtItemAttributes);
                if (spell == Spell.None) { Skip(issue); continue; }
                row += "\t" + spell;
            }
            lines.Add(row);
        }

        if (lines.Count == 0 && !File.Exists(Path.Combine(_options.Server, path))) return;
        if (lines.Count > 0)
            Note("地图限制", path, $"按实际搬入的地图写入 {lines.Count} 条限制，原地图参数另行保留");
        Edit(path, old =>
        {
            var keep = old.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries)
                .Where(row => row.StartsWith('#') || _options.KeepWorld && !replaced.Contains(row.Split('\t')[0].Trim()));
            return string.Join("\r\n", keep.Concat(lines)) + "\r\n";
        });
    }
}
