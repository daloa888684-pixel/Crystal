using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirEnvir;

namespace GomImportCheck.Import;

public sealed partial class Importer
{
    // 兼容带标题的属性列、明确写出属性名的条目。没有依据的连续数字仍只列为草稿。
    private static string[] SetColumns(string line)
    {
        line = line.Trim();
        if (line.Contains('\t')) return line.Split('\t', StringSplitOptions.TrimEntries);
        if (line.Contains(',') && !line.Contains(' ')) return line.Split(',', StringSplitOptions.TrimEntries);
        return Regex.Split(line, @"\s+");
    }

    private static bool SetHeader(string raw, out string[] columns)
    {
        columns = SetColumns(raw.TrimStart(' ', '\t', ';', '/', '#'));
        return columns.Length >= 5 && columns[0].ToUpperInvariant() is "编号" or "套装编号" or "ID" or "INDEX" &&
            columns[1] is "名称" or "套装" or "套装名" or "套装名称" or "名字" &&
            columns[2] is "件数" or "需要几件" or "数量" or "装备数量" or "需要件数" &&
            columns[3] is "装备" or "物品" or "装备名" or "物品名" or "物品列表" or "装备列表";
    }

    private string? ReadSet(string raw, int line, string[]? header, Dictionary<(int, int), int> seen,
        out string ready, out List<string> names)
    {
        ready = "";
        names = [];
        string[] fields = SetColumns(raw);
        if (fields.Length < 5 || header != null && header.Length != fields.Length)
            return "请核对编号、套装名、件数、物品和属性列数";
        if (!int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out int id) ||
            id > CustomEquipmentSets.MaxId || !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out int need)
            || need is < 1 or > ExtraEquipTable.TotalSlots || fields[1].Length == 0)
            return "套装编号、名称或件数有误";
        if (seen.TryGetValue((id, need), out int prior))
            return prior == 0 ? "底板已有相同编号和件数" : $"与第 {prior} 行的编号和件数重复";

        var types = new HashSet<ItemType>();
        foreach (string word in fields[3].Split(['|', '｜', '、'], StringSplitOptions.TrimEntries))
        {
            if (word.Length == 0 || _firstRows.ContainsKey(ReferenceKey("物品", word)) || ItemNamed(word) is not { } item)
                return $"物品「{word}」未找到或重名";
            if (item.Type is not (ItemType.Weapon or ItemType.Armour or ItemType.Helmet or ItemType.Necklace or
                ItemType.Bracelet or ItemType.Ring or ItemType.Amulet or ItemType.Belt or ItemType.Boots or ItemType.Stone or
                ItemType.Torch) && !ExtraEquipTable.IsNewType(item.Type))
                return $"物品「{word}」没有穿戴位";
            types.Add(item.Type);
            if (!names.Contains(item.Name)) names.Add(item.Name);
        }
        if (need > types.Sum(t => t is ItemType.Ring or ItemType.Bracelet ? 2 : 1))
            return $"按装备位凑不齐 {need} 件";

        var bonus = new List<string>();
        var used = new HashSet<Stat>();
        for (int i = 4; i < fields.Length; i++)
        {
            if (header != null && header[i] is not ("属性" or "加成" or "属性加成"))
            {
                if (Add(header[i], fields[i]) is { } why) return why;
                continue;
            }
            if (fields[i] == "无" && fields.Length == 5) continue;
            foreach (string part in fields[i].Split(['|', '｜', ',', '，', ';', '；'], StringSplitOptions.TrimEntries))
            {
                int split = part.IndexOfAny([':', '：', '=']);
                if (split <= 0) return $"属性「{part}」缺少列名或单位";
                if (Add(part[..split].Trim(), part[(split + 1)..].Trim()) is { } why) return why;
            }
        }
        ready = $"{id}\t{fields[1]}\t{need}\t{string.Join('|', names)}\t{(bonus.Count == 0 ? "无" : string.Join('|', bonus))}";
        if (CustomEquipmentSets.Parse(ready, line, out string error) == null) return error;
        seen[(id, need)] = line;
        return null;

        string? Add(string key, string value)
        {
            if (value == "0") return null;
            if (key.Length == 0 || char.IsDigit(key[0]) || value.Length == 0) return "属性名称或数值为空或无效";
            if (value.EndsWith('%') || value.EndsWith('％'))
            {
                value = value[..^1];
                if (!key.EndsWith('%') && !key.EndsWith('％') && !key.EndsWith("百分比")) key += "%";
            }
            string name = key.Replace('％', '%').ToUpperInvariant() switch
            {
                "HP%" or "生命%" or "体力%" or "体力百分比" or "生命值%" => "生命百分比",
                "MP%" or "魔力%" or "魔法%" or "魔法百分比" or "魔法值%" => "魔力百分比",
                "体力" or "生命值" => "生命", "魔法值" => "魔力",
                "攻击%" or "DC%" => "MaxDCRatePercent", "魔攻%" or "MC%" => "MaxMCRatePercent",
                "道术%" or "SC%" => "MaxSCRatePercent", "防御%" or "AC%" => "MaxACRatePercent",
                "魔御%" or "MAC%" => "MaxMACRatePercent",
                _ => key
            };
            if (name.IndexOfAny(['|', '｜', ',', '，', ';', '；', ':', '：', '=']) >= 0 ||
                !Regex.IsMatch(value, @"^[+-]?\d{1,10}(-[+-]?\d{1,10})?$")) return $"属性「{key}」的数值有误";
            string part = $"{name}:{value}";
            var stats = PlayerAttrSystem.ParseStats(part, $"套装原表第 {line} 行");
            if (stats.Values.Count == 0 || stats.Values.Values.Any(v => v is < -CustomEquipmentSets.MaxValue or > CustomEquipmentSets.MaxValue))
                return $"属性「{part}」不支持或越界";
            if (stats.Values.Keys.Any(s => !used.Add(s))) return $"属性「{key}」重复";
            bonus.Add(part);
            return null;
        }
    }
}
