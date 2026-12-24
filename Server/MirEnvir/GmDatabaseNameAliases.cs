using System.Text.Json;
using Server.MirDatabase;

namespace Server.MirEnvir;

internal static class GmDatabaseNameAliases
{
    private sealed record Alias(int Index, string OriginalName, string CurrentName);
    private sealed record FileContents(Alias[] Items, Alias[] Monsters);
    private sealed record Lookups(Dictionary<string, Alias> Items, Dictionary<string, Alias> Monsters);

    private static Lookups _lookups = new(NewLookup(), NewLookup());

    private static Dictionary<string, Alias> NewLookup() => new(StringComparer.OrdinalIgnoreCase);

    internal static void Load(string configPath)
    {
        string path = Path.Combine(configPath, "GmDatabaseNameAliases.json");
        if (!File.Exists(path))
        {
            _lookups = new Lookups(NewLookup(), NewLookup());
            return;
        }

        try
        {
            FileContents config = JsonSerializer.Deserialize<FileContents>(File.ReadAllText(path))
                ?? throw new InvalidDataException("别名配置需要包含 Items 或 Monsters 列表。");

            _lookups = new Lookups(IndexAliases(config.Items, stripSpaces: true), IndexAliases(config.Monsters, stripSpaces: true));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            MessageQueue.Instance.Enqueue($"GM 数据库原名配置读取失败：{ex.Message}");
        }
    }

    private static Dictionary<string, Alias> IndexAliases(Alias[] aliases, bool stripSpaces = false)
    {
        var lookup = NewLookup();
        foreach (Alias alias in aliases ?? [])
        {
            if (alias == null || alias.Index < 0 ||
                string.IsNullOrWhiteSpace(alias.OriginalName) || string.IsNullOrWhiteSpace(alias.CurrentName))
                throw new InvalidDataException("每条原名记录需要有效的 Index、OriginalName 和 CurrentName。");

            if (!lookup.TryAdd(stripSpaces ? NameKey(alias.OriginalName) : alias.OriginalName, alias))
                throw new InvalidDataException($"原名「{alias.OriginalName}」重复。");
        }

        return lookup;
    }

    internal static ItemInfo Item(Envir envir, string name)
    {
        if (!_lookups.Items.TryGetValue(NameKey(name), out Alias alias)) return null;
        ItemInfo item = envir.GetItemInfo(alias.Index);
        return MatchesCurrentName(item?.Name, alias) ? item : null;
    }

    internal static MonsterInfo Monster(Envir envir, string name)
    {
        if (!_lookups.Monsters.TryGetValue(NameKey(name), out Alias alias)) return null;
        MonsterInfo monster = envir.GetMonsterInfo(alias.Index, false);
        return MatchesCurrentName(monster?.Name, alias) ? monster : null;
    }

    private static string NameKey(string name) => name.Replace(" ", string.Empty);

    private static bool MatchesCurrentName(string current, Alias alias) =>
        string.Equals(current, alias.CurrentName, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(current, alias.OriginalName, StringComparison.OrdinalIgnoreCase);
}
