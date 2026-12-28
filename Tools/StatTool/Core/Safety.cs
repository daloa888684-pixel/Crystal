// SPDX-License-Identifier: GPL-3.0-only
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace StatTool;

/// <summary>
/// 写得进数据库、可是服务端会开不起来或者中途停掉的填法。只管这次改过的格子和新加的行，原来就那样的不拦。
/// </summary>
public static class Safety
{
    private const long TooBig = 2_000_000_000, Big = 100_000_000;

    /// <summary>一格里的数有没有危险。拦下来的抛出来，只提醒的返回原因。</summary>
    public static string Risk(Table table, Field field, string text)
    {
        if (!field.BlankIsZero || !long.TryParse(text, out long value)) return ""; // 只看属性列
        if (Math.Abs(value) >= TooBig) throw new UserException($"{text} 太大了，引擎一加就超出能存的数，会让服务端停掉。请填到 1 亿以内");
        if (Math.Abs(value) > Big) return "超过 1 亿，几样加起来可能超出引擎能存的数，让服务端停掉";
        if (value < 0 && (field.Title is "敏捷" or "准确")) return "是负数，被打或者打人时可能让服务端停掉";
        return "";
    }

    /// <summary>NewStats.ini 里也写了的属性：开服时引擎用那份盖掉数据库里的。</summary>
    public static Dictionary<(string Table, string Key, string Field), int> Covered()
    {
        var result = new Dictionary<(string, string, string), int>();
        var type = typeof(NewStatSystem);
        List<KeyValuePair<string, Stats>> Rules(string name) => (List<KeyValuePair<string, Stats>>)EngineHost.Member(type.GetField(name, EngineHost.Any), "NewStatSystem." + name).GetValue(null)!;
        var matches = EngineHost.Member(type.GetMethod("NameMatches", EngineHost.Any), "NewStatSystem.NameMatches").CreateDelegate<Func<string, int, string, string, bool>>();
        foreach (var (key, stats) in Rules("ItemRules"))
            foreach (var item in Envir.Main.ItemInfoList.Where(i => matches(key, i.Index, i.Name, i.FriendlyName)))
                foreach (var (stat, value) in stats.Values) result[("物品", item.Index.ToString(), Names.Of(stat))] = value;
        foreach (var (key, stats) in Rules("MonsterRules"))
            foreach (var monster in Envir.Main.MonsterInfoList.Where(m => matches(key, m.Index, m.Name, m.GameName) ||
                         m.LegacyGameName is { } old && matches(key, m.Index, m.Name, old)))
                foreach (var (stat, value) in stats.Values) result[("怪物", monster.Index.ToString(), Names.Of(stat))] = value;
        return result;
    }

    /// <summary>一行里几格合起来看才看得出的。</summary>
    public static void Rows(List<Table> tables, List<Change> changes, List<string> errors, List<string> notes, string server)
    {
        foreach (var table in tables.Where(t => t.Name is "物品" or "怪物"))
        {
            var rows = table.ByKey();
            bool monsters = table.Name == "怪物";
            foreach (var row in changes.Where(c => c.Table == table.Name).GroupBy(c => c.Key))
            {
                object target = rows[row.Key];
                bool made = row.Any(c => c.IsNew);
                var touched = row.Select(c => c.Field).ToHashSet();
                string where = $"「{table.Name}」页第 {row.First().Row} 行 {(made ? row.First().Who : table.Call(target))}";
                long Now(string title) => long.Parse(table.Find(title)!.Get(target));

                foreach (string kind in touched.Where(f => f.EndsWith("上限") || f.EndsWith("下限")).Select(f => f[..^2]).Distinct())
                {
                    if (table.Find(kind + "下限") == null || table.Find(kind + "上限") == null || Now(kind + "下限") <= Now(kind + "上限")) continue;
                    string pair = $"{where}：{kind}下限 {Now(kind + "下限")} 比上限 {Now(kind + "上限")} 还大";
                    if (monsters) errors.Add(pair + "，有的怪放技能时会让服务端停掉。两个数是不是填反了");
                    else notes.Add(pair + "，请看看是不是填反了");
                }
                if (monsters)
                {
                    if ((made || touched.Contains("生命")) && Now("生命") <= 0) errors.Add($"{where}：怪物的生命要大于 0，不然有的怪一算血量就让服务端停掉");
                    var monster = (MonsterInfo)target;
                    if (!made && !touched.Contains("爆率文件")) continue;
                    if (DropTrouble(monster, Path.Combine(server, "Envir", "Drops"), out string? hint) is { Length: > 0 } wrong) errors.Add($"{where}：{wrong}");
                    else if (hint != null) notes.Add($"{where}：{hint}");
                }
                else if ((made || touched.Contains("叠加数量")) && Now("叠加数量") <= 0) errors.Add($"{where}：叠加数量至少是 1，填 0 的话当奖励发出去时会把服务端卡死");
            }
        }
    }

    /// <summary>
    /// 这只怪的爆率文件会不会让服务端开不起来。引擎开服时给没有爆率文件的怪新建一个，文件夹不存在或者名字不能做文件名就会出错停下。
    /// </summary>
    public static string DropTrouble(MonsterInfo monster, string drops, out string? hint)
    {
        hint = null;
        bool given = !string.IsNullOrEmpty(monster.DropPath);
        string name = given ? monster.DropPath : monster.Name, what = given ? $"爆率文件「{name}」" : $"内部名「{name}」要拿来做爆率文件的名字，";
        if (name.IndexOfAny([':', '*', '?', '<', '>', '|', '"']) >= 0 || name.Any(char.IsControl)) return what + "里有不能做文件名的字符，服务端会开不起来";
        var parts = name.Split('\\', '/');
        if (parts.Any(p => p.Trim() == "..")) return what + "不能用「..」指到别的文件夹";
        if (parts[0].Length == 0) return what + "不能用斜杠开头";
        string file = Path.Combine([drops, .. parts[..^1], parts[^1] + ".txt"]), folder = Path.GetDirectoryName(file)!;
        if (File.Exists(file)) return "";
        if (parts.Length > 1 && !Directory.Exists(folder)) return what + $"指的文件夹「{string.Join('\\', parts[..^1])}」在 Envir\\Drops 里没有，服务端会开不起来。先建好这个文件夹，或者改成已经有的";
        if (name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) hint = what + "后面不用写 .txt，引擎自己会加";
        else if (given) hint = what + "现在还没有，开服时引擎会新建一个空的，也就是不掉东西";
        return "";
    }
}
