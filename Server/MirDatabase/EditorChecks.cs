using System.Data;
using Server.MirEnvir;

namespace Server.MirDatabase;

public static class EditorChecks
{
    public static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name);

    public static bool Available(Envir world, string name, bool item) => ValidName(name) &&
        (item ? world.GetItemInfo(name.Replace(" ", "")) == null : world.GetMonsterInfo(name) == null);

    public static bool DragonName(Envir world, string name, bool body) =>
        (body && (string.IsNullOrWhiteSpace(name) || name == "00")) ||
        (ValidName(name) && world.GetMonsterInfo(name) != null);

    public static bool ReplaceStats(List<BaseStat> current, List<BaseStat> next)
    {
        if (next.Select(stat => stat.Type).Distinct().Count() != next.Count) return false;
        current.Clear();
        current.AddRange(next);
        return true;
    }

    public static bool NegativeStat(string column, bool item, string value) =>
        column.StartsWith("Stat", StringComparison.Ordinal) && !(item && column == "StatAttackSpeed") &&
        int.TryParse(value, out int number) && number < 0;

    // 先在不绑定到窗口的行上逐列转换。只有整行有效，才同步引用并提交。
    public static string Import(string file, DataTable table, string prefix, Action<DataRow, string, string> rename)
    {
        string index = prefix + "Index", name = prefix + "Name";
        string[] columns = [];
        var byId = table.AsEnumerable().Where(r => !r.IsNull(index)).ToLookup(r => r.Field<int>(index));
        bool Header(string[] fields)
        {
            columns = fields;
            var keys = fields.Where(k => k.Length > 0).ToArray();
            return fields.Length > 1 && fields[0] == index && keys.Length > 1 &&
                keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() == keys.Length &&
                keys.All(key => table.Columns.Contains(key) && table.Columns[key].ColumnName == key
                    && key != "Modified" && key != "EditorPageVisible");
        }
        string Apply(string[] cells)
        {
            if (cells.Length != columns.Length) return $"应有 {columns.Length} 列，实际 {cells.Length} 列";
            if (!int.TryParse(cells[0], out int id)) return "编号不是有效数字";
            if (byId[id].Skip(1).Any()) return "库中编号重复";
            var original = byId[id].FirstOrDefault();
            DataRow next = table.NewRow();
            if (original != null) next.ItemArray = original.ItemArray;
            for (int j = 1; j < cells.Length; j++)
            {
                string key = columns[j], text = cells[j];
                if (key.Length == 0) continue; // 旧表末尾保留的空列
                Type type = table.Columns[key].DataType;
                if (NegativeStat(key, prefix == "Item", text)) return $"{key} 不能为负数";
                try
                {
                    if (type.IsEnum) next[key] = Enum.Parse(type, text);
                    else if (key == "ItemToolTip") next[key] = text.Replace("\\r\\n", "\r\n");
                    else next[key] = text;
                }
                catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException or InvalidCastException)
                {
                    return $"{key} 的值无效或超出范围";
                }
            }
            string newName = next[name].ToString();
            if (!ValidName(newName)) return "名字不能为空";
            string oldName = original?[name].ToString();
            if (newName != oldName && table.AsEnumerable().Any(r => r != original &&
                string.Equals(r[name].ToString().Replace(" ", ""), newName.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)))
                return $"名字“{newName}”已存在";
            next["Modified"] = true;
            if (original == null)
            {
                foreach (DataColumn column in table.Columns)
                    if (column.ColumnName != index && column.DataType != typeof(string) && next.IsNull(column))
                        return $"新记录缺少 {column.ColumnName}";
                if (table.Columns.Contains("EditorPageVisible")) next["EditorPageVisible"] = false;
                table.Rows.Add(next);
            }
            else
            {
                if (newName != oldName) rename(next, oldName, newName);
                original.ItemArray = next.ItemArray;
            }
            return null;
        }
        return EditorCsv.Import(file, Header, Apply);
    }
}
