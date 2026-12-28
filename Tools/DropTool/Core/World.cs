// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Text.RegularExpressions;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Server.MirObjects.Monsters;

namespace DropTool;

/// <summary>显示用的名字：有中文就写「中文（内部名）」。</summary>
public static class Names
{
    public static string Item(ItemInfo info) => Both(info.FriendlyName, info.Name);
    public static string Monster(MonsterInfo info) => Both(DisplayNames.Monster(info.Name, info.GameName), info.Name);
    public static string Map(MapInfo info) => Both(DisplayNames.Map(info.FileName, info.Title), info.FileName);
    private static string Both(string shown, string inner) => string.IsNullOrWhiteSpace(shown) || shown == inner ? inner : $"{shown}（{inner}）";

    public static string Type(ItemType type) => type switch
    {
        ItemType.Weapon => "武器", ItemType.Armour => "衣服", ItemType.Helmet => "头盔", ItemType.Necklace => "项链", ItemType.Bracelet => "手镯",
        ItemType.Ring => "戒指", ItemType.Amulet => "护身符", ItemType.Belt => "腰带", ItemType.Boots => "鞋子", ItemType.Stone => "守护石", ItemType.Torch => "火把",
        ItemType.Potion => "药水", ItemType.Ore => "矿石", ItemType.Meat => "肉", ItemType.CraftingMaterial => "材料", ItemType.Scroll => "卷轴", ItemType.Gem => "宝石",
        ItemType.Mount => "坐骑", ItemType.Book => "技能书", ItemType.Script => "脚本物品", ItemType.Reins => "缰绳", ItemType.Bells => "铃铛", ItemType.Saddle => "马鞍",
        ItemType.Ribbon => "丝带", ItemType.Mask => "面具", ItemType.Food => "食物", ItemType.Hook => "鱼钩", ItemType.Float => "鱼漂", ItemType.Bait => "鱼饵",
        ItemType.Finder => "探鱼器", ItemType.Reel => "渔线轮", ItemType.Fish => "鱼", ItemType.Quest => "任务物品", ItemType.Awakening => "觉醒材料", ItemType.Pets => "宠物",
        ItemType.Transform => "变身", ItemType.Deco => "装饰", ItemType.Socket => "镶嵌", ItemType.MonsterSpawn => "召唤物", ItemType.SiegeAmmo => "攻城弹药", ItemType.SealedHero => "封印英雄",
        ItemType.Hat => "斗笠", ItemType.Veil => "面巾", ItemType.Shield => "盾牌", ItemType.SoulOrb => "魂珠", ItemType.BloodStone => "血石", ItemType.Medal => "勋章",
        ItemType.Nothing => "其他", _ => type.ToString(),
    };

    public static string Grade(ItemGrade grade) => grade switch
    {
        ItemGrade.Common => "普通", ItemGrade.Rare => "稀有", ItemGrade.Legendary => "传说", ItemGrade.Mythical => "神话", ItemGrade.Heroic => "英雄", _ => "没分",
    };

    public static bool IsEquipment(ItemType type) => type is ItemType.Weapon or ItemType.Armour or ItemType.Helmet or ItemType.Necklace or ItemType.Bracelet or ItemType.Ring
        or ItemType.Belt or ItemType.Boots or ItemType.Stone or ItemType.Hat or ItemType.Veil or ItemType.Shield or ItemType.SoulOrb or ItemType.BloodStone or ItemType.Medal;
}

/// <summary>一只怪在一张地图上一共刷几只。</summary>
public sealed record Spawn(MapInfo Map, int Count);

/// <summary>一个服务端的物品、怪物、刷怪和全部爆率。</summary>
public sealed class World
{
    public string Server { get; }
    internal HashSet<string> Skipped { get; } = new(StringComparer.OrdinalIgnoreCase);

    // 同一文件可能在查脚本、接入页面和查变量时各读一次。只提示一次，不把没读全的脚本当成完整内容。
    internal static T? ReadInput<T>(string file, Func<string, T> read, ISet<string> skipped) where T : class
    {
        if (skipped.Contains(file)) return null;
        try { return read(file); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            skipped.Add(file);
            return null;
        }
    }

    public float DropRate { get; private set; }
    public IReadOnlyList<ItemInfo> Items { get; private set; } = [];
    public IReadOnlyList<MonsterInfo> Monsters { get; private set; } = [];
    public IReadOnlyList<MapInfo> Maps { get; private set; } = [];
    public IReadOnlyDictionary<string, int> Limits { get; private set; } = new Dictionary<string, int>();
    public Dictionary<string, TextFile> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<DropTable> Tables { get; private set; } = [];
    /// <summary>00Default.txt 里的爆率页（物品|@页面）。</summary>
    public DropPages Pages { get; private set; } = new();
    /// <summary>怪物的爆率文件名。名字指到 Drops 外面去的是 null。</summary>
    public Dictionary<MonsterInfo, string?> FileOf { get; } = [];
    public Dictionary<MonsterInfo, List<Spawn>> Spawns { get; } = [];
    public Dictionary<string, MapParameterRule> MapRules { get; private set; } = [];
    /// <summary>脚本和配置里出现过的词，用来判断一只怪是不是脚本刷的。</summary>
    private readonly HashSet<string> _mentioned = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _scriptFiles = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, ItemInfo> _names = [];
    /// <summary>显示名对应哪些内部名。同名的可能有好几件。</summary>
    private Dictionary<string, List<string>> _shown = [];
    private LineReader _reader;

    public string DropsFolder => Path.Combine(Server, "Envir", "Drops");

    private World(string server) { Server = server; _reader = new LineReader(this); }

    /// <summary>选的可以是服务端文件夹，也可以是里面的 Envir 或 Drops。</summary>
    public static string FindServer(string path)
    {
        path = path.Trim().Trim('"');
        if (path.Length == 0 || !Directory.Exists(path)) throw new UserException("找不到这个文件夹：" + path);
        path = Path.GetFullPath(path);
        for (string? up = path; up != null; up = Path.GetDirectoryName(up))
            if (File.Exists(Path.Combine(up, "Server.MirDB"))) return up;
        var inside = Directory.EnumerateDirectories(path).Where(d => File.Exists(Path.Combine(d, "Server.MirDB"))).Take(2).ToList();
        if (inside.Count == 1) return inside[0];
        throw new UserException("这个文件夹里没有 Server.MirDB。请选服务端程序所在的文件夹（里面有 Envir、Configs 和 Server.MirDB）。");
    }

    /// <summary>选的文件夹在别的服务端里面时，说清楚实际打开的是哪一个。选的就是它，或者它的 Envir，返回空。</summary>
    public static string Elsewhere(string picked, string server)
    {
        string inside = Path.GetRelativePath(server, Path.GetFullPath(picked.Trim().Trim('"'))).Replace('\\', '/');
        if (inside.Equals(".") || inside.Split('/')[0].Equals("Envir", StringComparison.OrdinalIgnoreCase)) return "";
        return $"你选的文件夹里没有 Server.MirDB，打开的是{(inside.StartsWith("..") ? "它里面" : "它外面")}的这个服务端：\n{server}\n\n看清楚是不是你要改的那个。";
    }

    public static World Load(string folder, Action<string>? progress = null)
    {
        var world = new World(FindServer(folder));
        if (!Directory.Exists(world.DropsFolder)) throw new UserException("服务端里没有 Envir\\Drops 文件夹。");
        progress?.Invoke("读数据库…");
        EngineHost.Load(world.Server, world.Skipped);
        world.DropRate = Settings.DropRate;
        world.Limits = EngineHost.DailyLimits();
        world.Items = Envir.Main.ItemInfoList.ToArray();
        world.Monsters = Envir.Main.MonsterInfoList.ToArray();
        world.Maps = Envir.Main.MapInfoList.ToArray();
        world._names = world.Items.GroupBy(i => i.Name.Replace(" ", ""), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        world._shown = world.Items.GroupBy(i => i.FriendlyName, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Select(i => i.Name.Replace(" ", "")).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), StringComparer.OrdinalIgnoreCase);
        try { world.MapRules = MapParameters.ReadConfig(); }
        catch (Exception error) when (error is IOException or System.Text.Json.JsonException) { }

        progress?.Invoke("读刷怪和脚本…");
        var byIndex = world.Monsters.GroupBy(m => m.Index).ToDictionary(g => g.Key, g => g.First());
        foreach (var map in world.Maps)
            foreach (var group in map.Respawns.GroupBy(r => r.MonsterIndex))
                if (byIndex.TryGetValue(group.Key, out var monster))
                {
                    if (!world.Spawns.TryGetValue(monster, out var list)) world.Spawns[monster] = list = [];
                    list.Add(new Spawn(map, group.Sum(r => r.Count)));
                }
        foreach (var monster in world.Monsters) world.FileOf[monster] = Normal((string.IsNullOrEmpty(monster.DropPath) ? monster.Name : monster.DropPath) + ".txt");
        world.ReadScripts();
        world.Pages = new DropPages(Path.Combine(world.Server, "Envir"), world.Skipped);

        progress?.Invoke("读爆率…");
        foreach (string path in Directory.EnumerateFiles(EngineHost.Drops, "*", SearchOption.AllDirectories))
        {
            string name = Path.GetRelativePath(EngineHost.Drops, path).Replace('\\', '/');
            if (Path.GetFileName(name).StartsWith('~')) continue;
            world.Files[name] = new TextFile(name, File.ReadAllBytes(path));
        }
        world.Tables = world.Parse(name => world.Files.GetValueOrDefault(name), null);
        return world;
    }

    /// <summary>写在脚本、配置里的相对位置，换成统一的写法。指到 Drops 外面的返回 null。</summary>
    public static string? Normal(string path)
    {
        var parts = new List<string>();
        foreach (string part in path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".") continue;
            if (part != "..") { parts.Add(part.TrimEnd(' ')); continue; }
            if (parts.Count == 0) return null;
            parts.RemoveAt(parts.Count - 1);
        }
        return parts.Count == 0 || parts[0].Contains(':') ? null : string.Join('/', parts);
    }

    /// <summary>照引擎的规矩把爆率读一遍。only 不空时只读用到这些文件的表。</summary>
    public List<DropTable> Parse(Func<string, TextFile?> open, IReadOnlySet<string>? only)
    {
        var tables = new Dictionary<string, DropTable>(StringComparer.OrdinalIgnoreCase);
        foreach (var (monster, file) in FileOf)
        {
            if (file == null || open(file) == null) continue;
            if (!tables.TryGetValue(file, out var table)) tables[file] = table = new DropTable { File = file, Kind = TableKind.Monster };
            table.Monsters.Add(monster);
        }
        void Other(string file, string label, TableKind kind = TableKind.Special, bool noPages = false) { if (open(file) != null) tables.TryAdd(file, new DropTable { File = file, Label = label, Kind = kind, NoPages = noPages }); }
        for (int i = 0; i < 19; i++) Other(Settings.FishingDropFilename.Replace("00", i.ToString("D2")) + ".txt", $"钓鱼 {i:00}");
        Other(Settings.AwakeningDropFilename + ".txt", "觉醒材料", noPages: true);
        Other(Settings.StrongboxDropFilename + ".txt", "宝箱", noPages: true);
        Other(Settings.BlackstoneDropFilename + ".txt", "黑石", noPages: true);
        Other("DragonItem.txt", "火龙", TableKind.Dragon);
        foreach (string file in _scriptFiles) Other(file, "脚本给的：" + file, TableKind.Script);

        var result = tables.Values.AsEnumerable();
        if (only != null)
        {
            var known = Tables.Where(t => t.Files.Any(only.Contains)).Select(t => t.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
            result = result.Where(t => known.Contains(t.File) || only.Contains(t.File));
        }
        var list = result.ToList();
        foreach (var table in list) table.Read(open, _reader);
        return list;
    }

    private static readonly Regex DropCommand = new("^\\s*DROP\\s+(?:\"([^\"]+)\"|(\\S+))", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private void ReadScripts()
    {
        char[] marks = " \t,;=|\"'()[]<>{}:/".ToCharArray();
        var files = new[] { "NPCs", "SystemScripts", "Events", "Quests" }.Select(d => Path.Combine(Server, "Envir", d)).Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.txt", SearchOption.AllDirectories));
        string configs = Path.Combine(Server, "Configs");
        if (Directory.Exists(configs)) files = files.Concat(Directory.EnumerateFiles(configs));
        foreach (string file in files)
            foreach (string line in ReadInput(file, File.ReadAllLines, Skipped) ?? [])
            {
                if (line.StartsWith(';')) continue;
                foreach (string word in line.Split(marks, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) _mentioned.Add(word);
                var match = DropCommand.Match(line);
                if (match.Success && Normal(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value) is { } name) _scriptFiles.Add(name);
            }
    }

    public bool InScripts(MonsterInfo monster) => _mentioned.Contains(monster.Name) || _mentioned.Contains(monster.Name.Replace(" ", ""));
    public bool HasItem(string name) => _names.ContainsKey(name);
    public ItemInfo? FindItem(string name) => _names.GetValueOrDefault(name.Replace(" ", ""));
    public DropTable? TableOf(MonsterInfo monster) => FileOf.GetValueOrDefault(monster) is { } file ? Tables.FirstOrDefault(t => t.File.Equals(file, StringComparison.OrdinalIgnoreCase)) : null;
    public DropInfo? ReadLine(string text) => _reader.Read(text);

    public string? FixLine(string text) => _reader.Fix(text);
    /// <summary>只有一件叫这个名字才给，好几件同名的不替用户挑。</summary>
    public string? InnerName(string shown) => _shown.GetValueOrDefault(shown) is [var only] ? only : null;

    /// <summary>名字对不上时，看看是不是写成了中文名，或者后面粘了注释。</summary>
    public string Suggest(string name)
    {
        if (_shown.TryGetValue(name, out var inner))
            return inner.Count == 1 ? $"。这是显示名，爆率里要写内部名「{inner[0]}」" : $"。这是显示名，有 {inner.Count} 件都叫这个，要自己挑一个内部名：{string.Join("、", inner.Take(6))}";
        int comment = name.IndexOfAny([';', '；', '\t']);
        if (comment > 0 && HasItem(name[..comment])) return $"。物品名后面粘了别的字，「{name[..comment]}」后面要空一格";
        return "";
    }

    /// <summary>这只怪死了掉一地，还是要挖尸体。</summary>
    public static bool IsHarvest(MonsterInfo monster)
    {
        try { return MonsterObject.GetMonster(monster) is HarvestMonster; }
        catch (Exception error) when (error is NullReferenceException or IndexOutOfRangeException or ArgumentException) { return false; }
    }

    /// <summary>这个文件夹里的服务端程序正开着没有。看不到的进程当作没有。</summary>
    public bool IsRunning()
    {
        foreach (var process in Process.GetProcesses())
            using (process)
                try
                {
                    if (process.Id != Environment.ProcessId && Path.GetDirectoryName(process.MainModule?.FileName) is { } folder &&
                        folder.TrimEnd('\\', '/').Equals(Server.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { }
        return false;
    }

    /// <summary>写完文件以后，换上新内容，只重读受影响的表。</summary>
    public void Update(IReadOnlyDictionary<string, TextFile?> changed)
    {
        foreach (var (name, file) in changed)
        {
            if (file == null) Files.Remove(name); else Files[name] = file;
            EngineHost.Refresh(name, file?.ToBytes());
        }
        var names = changed.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stale = Tables.Where(t => t.Files.Any(names.Contains) || names.Contains(t.File)).Select(t => t.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fresh = Parse(name => Files.GetValueOrDefault(name), names);
        Tables = Tables.Where(t => !stale.Contains(t.File)).Concat(fresh).ToList();
    }
}
