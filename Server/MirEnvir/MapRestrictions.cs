namespace Server.MirEnvir;

/// <summary>随地图搬入的附加限制，在数据库就绪后按地图文件名加载，不改地图和角色存档。</summary>
internal sealed class MapRestrictions
{
    internal bool Safe { get; private set; }
    internal bool KeepEquipment { get; private set; }
    internal HashSet<int> Items { get; } = new();
    internal HashSet<Spell> Spells { get; } = new();

    private static volatile Dictionary<string, MapRestrictions> rules = new(StringComparer.OrdinalIgnoreCase);
    internal static MapRestrictions For(Map map) =>
        map?.Info?.FileName is string name && rules.TryGetValue(name, out var rule) ? rule : null;

    internal static void Load(Envir world)
    {
        string path = Path.Combine(Settings.ConfigPath, "MapRestrictions.txt");
        var next = new Dictionary<string, MapRestrictions>(StringComparer.OrdinalIgnoreCase);
        int line = 0;
        void Warn(string reason) => MessageQueue.Instance.Enqueue($"{path} 第 {line} 行，{reason}，未应用该行。");
        try
        {
            var maps = world.MapInfoList.Select(m => m.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (string row in File.ReadLines(path, new System.Text.UTF8Encoding(false, true)))
            {
                line++;
                if (string.IsNullOrWhiteSpace(row) || row.TrimStart().StartsWith('#')) continue;
                string[] parts = row.Split('\t', StringSplitOptions.TrimEntries);
                string map = parts[0];
                if (map.Length == 0 || !maps.Contains(map)) { Warn($"找不到地图“{map}”"); continue; }
                if (!next.TryGetValue(map, out var rule)) next[map] = rule = new MapRestrictions();
                switch (parts)
                {
                    case [_, "整图安全"]:
                        rule.Safe = true;
                        break;
                    case [_, "死亡保装备"]:
                        rule.KeepEquipment = true;
                        break;
                    case [_, "禁物品", var name]:
                        var item = world.GetItemInfo(name, out int matches);
                        if (item == null) Warn(matches > 1 ? $"物品“{name}”重名" : $"找不到物品“{name}”");
                        else rule.Items.Add(item.Index);
                        break;
                    case [_, "禁技能", var code]:
                        if (!Enum.TryParse(code, true, out Spell spell) || spell == Spell.None ||
                            !spell.ToString().Equals(code, StringComparison.OrdinalIgnoreCase) ||
                            !world.MagicInfoList.Any(m => m.Spell == spell))
                            Warn($"技能名“{code}”无效或未登记");
                        else rule.Spells.Add(spell);
                        break;
                    default:
                        Warn("地图限制的类型或列数有误，各列请用制表符分隔");
                        break;
                }
            }
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
        {
            MessageQueue.Instance.Enqueue($"{path} 第 {line + 1} 行附近读取失败，地图限制未加载。{error.Message}");
            next.Clear();
        }
        rules = next;
    }
}
