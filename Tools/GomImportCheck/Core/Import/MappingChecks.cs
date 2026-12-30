using System.Globalization;
using Server.MirDatabase;

namespace GomImportCheck.Import;

public sealed partial class Importer
{
    private static IEnumerable<Row> SourceRows(Table table)
    {
        for (int i = 0; i < table.Rows.Count; i++)
            yield return new Row(table, table.Rows[i], i);
    }

    // 物品表中跳过的行不能改绑首件。技能触发页另按原编号和实际技能核对。
    private readonly HashSet<string[]> _unmapped = [];

    private bool Repeated<TKey>(Dictionary<TKey, string> seen, TKey key, string kind, string name, Row row) where TKey : notnull
    {
        string id = FirstText(row, "Idx", "Index", "MagID", "编号", "ID");
        string at = row.Where + (id.Length == 0 ? "" : $"（原编号 {id}）");
        if (seen.TryAdd(key, at)) return false;

        if (kind is "物品" or "怪物") _firstRows.TryAdd(ReferenceKey(kind, name), seen[key]);
        _unmapped.Add(row.Cells);
        Count(kind)[3]++;
        Note(kind, name, $"{at} 与 {seen[key]} {(kind == "技能" ? "是同一技能" : "重名")}，只处理第一条。请按原编号核对脚本、配方和爆率。", true);
        return true;
    }

    private void EquipmentStats(Row row, string name, ItemType? type, Dictionary<string, double> values,
        Dictionary<string, List<(string Field, string Text)>> fields)
    {
        foreach (var (target, entries) in fields)
        {
            var parsed = new HashSet<int>();
            string? issue = null;
            bool color = target == Import.Tables.NameColor;
            if (!color && type is not (ItemType.Armour or ItemType.Weapon or ItemType.FashionArmour or ItemType.FashionWeapon or ItemType.Shield or ItemType.Helmet or ItemType.Hat or
                ItemType.Necklace or ItemType.Ring or ItemType.Bracelet or ItemType.Belt or ItemType.Boots or ItemType.Stone or ItemType.Medal))
                issue = "这类物品不按穿戴装备处理";
            else if (values.ContainsKey(target)) issue = $"另有字段已指定 {target}，不叠加";
            else
            {
                foreach (var (_, text) in entries)
                {
                    if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ||
                        color && (n < 0 || n > 255))
                    {
                        issue = color ? "名字颜色须为 0 到 255 的整数" : "装备属性须为引擎可保存的整数";
                        break;
                    }
                    parsed.Add(n);
                }
                if (parsed.Count > 1) issue = $"同一项 {target} 的数值不一致，不叠加";
            }
            if (issue == null) values[target] = parsed.Single();
            else foreach (var (field, text) in entries) Lose("物品", field, name, text, $"{row.Where}，{issue}");
        }
    }
}
