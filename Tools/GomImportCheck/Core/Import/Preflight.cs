using System.Drawing;
using System.Globalization;
using System.Net;
using System.Text;
using Server.MirDatabase;
using Server.MirEnvir;

namespace GomImportCheck.Import;

public sealed record StartChoice(string Map, int X, int Y, int Size, string Source, bool Exact = false)
{
    public override string ToString() => $"{Map}（{X},{Y}）　{Source}";
}

public sealed class Locations
{
    public int Count { get; private set; }
    public List<string> Examples { get; } = [];
    internal void Add(string text)
    {
        Count++;
        if (Examples.Count < 20) Examples.Add(text);
    }
}

/// <summary>第一页按版本原件检查。试搬和搬入按最终选用的地图、坐标和价格检查。</summary>
public sealed partial class ImportChecks
{
    public Locations Maps { get; } = new();
    public Locations Scripts { get; private set; } = new();
    public Locations Buttons { get; private set; } = new();
    public Locations Prices { get; } = new();
    public Locations InvalidStarts { get; } = new();
    public List<StartChoice> Choices { get; } = [];
    public StartChoice? Applied { get; private set; }
    public bool CanStart { get; private set; }
    public string Title => NeedsStartChoice ? "未通过，请先确定新角色出生点" : "未通过，未找到有效出生点，无法开服";
    public string Advice => NeedsStartChoice
        ? "StartPoint.txt 有多处安全区，不能唯一确定开局位置，或原来的选择已经失效。选好新角色出生点再试搬，其余安全区会保留。这次未写出服务端。"
        : (InvalidStarts.Examples.FirstOrDefault() ?? "没有标为出生点的安全区。") +
        " 在 MapInfo.txt 登记地图、在 Map 补齐 .map，在 StartPoint.txt 补地图号、可站的坐标和范围，或在 M2 地图的安全区勾选出生点。" +
        (Choices.Count == 0 ? "" : " 可在试搬后选用建议的出生点再试搬。");

    internal void Inspect(ScanResult scan, ImportResult? moved = null)
    {
        var source = scan.Sources;
        if (moved == null) PrepareNames(scan, []);
        Scripts = source.Scripts;
        Buttons = source.Buttons;
        var paths = ResolveMaps(scan, moved);
        CheckStarts(scan, paths, moved);
        CheckPrices(scan, moved);
    }

    private Dictionary<string, string> ResolveMaps(ScanResult scan, ImportResult? moved)
    {
        var source = scan.Sources;
        var names = StringComparer.OrdinalIgnoreCase;
        var result = new Dictionary<string, string>(names);
        string root = scan.Version.Root, envir = scan.Version.Envir;
        string mir = Path.GetDirectoryName(envir)!;
        var files = new Dictionary<string, string>(names);
        var engine = new Dictionary<string, string>(names);
        var kept = moved?.SameNames.Where(n => n.Kind == "地图" && !n.UseGom).Select(n => n.Name).ToHashSet(names);
        foreach (string home in new[] { mir, envir, root, Path.Combine(root, "Mir200") }.Distinct(names))
            if (Beside(home, "Map") is { } path) Read(files, path, 3);
        if (moved != null) Read(engine, Path.Combine(moved.Options.Server, "Maps"), 0);

        // 同名跳过沿用底板图。别名可指向另一张别名，逐层查找，遇到循环就停。
        IEnumerable<string> maps = source.Maps.Keys;
        if (moved != null) maps = maps.Concat(Envir.Main.MapInfoList.Select(m => m.FileName)).Distinct(names);
        var entrances = source.Entrances.ToLookup(e => e.To, names);
        foreach (string map in maps)
        {
            var visited = new HashSet<string>(names);
            string? path = null, id = map;
            while (!string.IsNullOrEmpty(id) && visited.Add(id))
            {
                if (kept?.Contains(id) == true && engine.TryGetValue(id, out path)) break;
                if (source.Maps.ContainsKey(map) && files.TryGetValue(id, out path)) break;
                // 新编号在底板目录里可能还留着旧图。先沿原表的别名回查，再取最终编号的底板图。
                if (source.Maps.GetValueOrDefault(id)?.Alias is { Length: > 0 } alias)
                {
                    id = alias;
                    continue;
                }
                engine.TryGetValue(id, out path);
                break;
            }
            if (path != null)
            {
                result[map] = path;
                // 保留两边同名的源图供写出阶段逐字节比较和登记跳过原因，站位则按实际留下的图核对。
                if (moved != null && source.Maps.ContainsKey(map))
                {
                    if (files.TryGetValue(map, out var original)) moved.MapFiles[map] = original;
                    else if (path != engine.GetValueOrDefault(map)) moved.MapFiles[map] = path;
                }
                continue;
            }
            moved?.MissingMaps.Add(map);
            string where = source.Maps.TryGetValue(map, out var row) ? $"MapInfo.txt 第 {row.Line} 行" : "底板地图表";
            string aliases = string.Join("、", visited.Skip(1).Select(v => v + ".map"));
            string links = string.Join("、", entrances[map].Take(20).Select(e => $"第 {e.Line} 行 {e.From}（{e.X},{e.Y}）"));
            Maps.Add($"{where}，{map}.map 没有文件，{map} 不能进。" +
                (aliases.Length > 0 ? $"别名引用的 {aliases} 也不可用。" : "") +
                (links.Length > 0 ? $"受影响的入口有 {links}。" : ""));
        }
        return result;

        static void Read(Dictionary<string, string> output, string path, int depth)
        {
            if (!Directory.Exists(path)) return;
            var options = new EnumerationOptions { IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive,
                RecurseSubdirectories = depth > 0, MaxRecursionDepth = depth, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (string file in Directory.EnumerateFiles(path, "*.map", options))
                if (new FileInfo(file).Length > 0) output.TryAdd(Path.GetFileNameWithoutExtension(file), file);
        }
    }

    private static string? Beside(string dir, string name) => Directory.Exists(dir)
        ? Directory.EnumerateFileSystemEntries(dir, name, new EnumerationOptions
        { IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive, AttributesToSkip = FileAttributes.ReparsePoint }).FirstOrDefault() : null;

    private void CheckStarts(ScanResult scan, Dictionary<string, string> files, ImportResult? moved)
    {
        var source = scan.Sources;
        foreach (var bad in scan.BadLines.Where(b => b.File == "StartPoint.txt"))
            InvalidStarts.Add($"{bad.File} 第 {bad.Line} 行，{bad.Reason}。");
        var active = new List<StartChoice>();
        var backups = new List<StartChoice>();
        var names = StringComparer.OrdinalIgnoreCase;
        if (moved == null) active.AddRange(source.Starts);
        else
        {
            var lines = source.Starts.ToLookup(p => (p.Map.ToUpperInvariant(), p.X, p.Y));
            foreach (var map in Envir.Main.MapInfoList)
                foreach (var zone in map.SafeZones)
                {
                    var at = zone.Location;
                    string from = lines[(map.FileName.ToUpperInvariant(), at.X, at.Y)].FirstOrDefault()?.Source ?? "地图安全区";
                    (zone.StartPoint ? active : backups).Add(new(map.FileName, at.X, at.Y, zone.Size, from));
                }
        }
        ReadReturns(scan, backups);
        var missing = new List<string>();
        var valid = new List<StartChoice>();
        var spots = Spots(source, moved == null).ToLookup(p => p.Map, names);
        const string npcTable = "导入用/NPC.csv", spawnTable = "导入用/MonGen.txt";
        string[] npcs = scan.Output.GetValueOrDefault(npcTable, "").Split("\r\n");
        string[] spawns = scan.Output.GetValueOrDefault(spawnTable, "").Split("\r\n");
        var seen = new HashSet<(string Map, int X, int Y)>();
        var defined = active.ToLookup(p => p.Map, names);
        var suggested = backups.ToLookup(p => p.Map, names);

        // 同图只读一次。只给空的 MapInfo 读地形，不挂 NPC、脚本或刷怪。
        foreach (string map in active.Select(p => p.Map).Concat(backups.Select(p => p.Map)).Concat(source.SafeMaps).Concat(spots.Select(g => g.Key)).Concat(_defences.Keys).Distinct(names))
        {
            bool checkStart = valid.Count == 0 || defined.Contains(map);
            if (!checkStart && !spots.Contains(map) && !_defences.ContainsKey(map)) continue;
            bool registered = moved == null ? source.Maps.ContainsKey(map) :
                Envir.Main.MapInfoList.Exists(m => names.Equals(m.FileName, map));
            if (!registered || !files.TryGetValue(map, out var file))
            {
                UncheckedSpots(spots[map], moved);
                CheckDefences(map, null, moved);
                if (defined.Contains(map)) missing.Add(map + ".map");
                foreach (var point in suggested[map]) InvalidStarts.Add($"{point} 的地图未登记或缺文件。");
                foreach (var start in defined[map])
                    InvalidStarts.Add($"{start.Source}，出生地图 {map}.map " + (registered ? "缺文件。" : "没有登记。"));
                continue;
            }
            var land = new Map(new MapInfo { FileName = file[..^4], Title = map });
            if (!land.Load())
            {
                UncheckedSpots(spots[map], moved);
                CheckDefences(map, null, moved);
                foreach (var start in defined[map].Concat(suggested[map])) InvalidStarts.Add($"{start.Source}，出生地图 {map}.map 读取失败。");
                continue;
            }

            if (spots.Contains(map)) CheckSpots(scan, moved, land, map, spots[map], npcs, spawns);
            CheckDefences(map, land, moved);
            if (!checkStart) continue;
            foreach (var start in defined[map])
            {
                if (land.ValidPoint(start.X, start.Y))
                    valid.Add(start);
                else
                {
                    InvalidStarts.Add($"{start} 站不住。");
                    Suggest(start with { Source = start.Source + " 安全区内" }, inside: true);
                }
            }
            foreach (var point in suggested[map]) Suggest(point);
            if (source.SafeMaps.Contains(map))
            {
                var center = new StartChoice(map, land.Width / 2, land.Height / 2, 5, $"MapInfo.txt 第 {source.Maps[map].Line} 行整图安全");
                if (land.ValidPoint(center.X, center.Y)) Suggest(center);
                else
                {
                    var point = land.WalkableCells.FirstOrDefault();
                    if (land.ValidPoint(point)) Suggest(center with { X = point.X, Y = point.Y });
                }
            }

            void Suggest(StartChoice point, bool inside = false)
            {
                int range = point.Exact ? 0 : Math.Min(point.Size, 50);
                if (point.X < 0 || point.Y < 0 || point.X >= land.Width || point.Y >= land.Height)
                {
                    if (!inside) InvalidStarts.Add($"{point} 坐标越界。");
                    return;
                }
                for (int radius = 0; radius <= range; radius++)
                    for (int x = point.X - radius; x <= point.X + radius; x++)
                        for (int y = point.Y - radius; y <= point.Y + radius; y++)
                        {
                            if (Math.Max(Math.Abs(x - point.X), Math.Abs(y - point.Y)) != radius || !land.ValidPoint(x, y)) continue;
                            if (seen.Add((map.ToUpperInvariant(), x, y))) Choices.Add(point with { Map = map, X = x, Y = y });
                            return;
                        }
                if (!inside) InvalidStarts.Add($"{point} 范围内没有可站的格子。");
            }
        }
        if (moved != null)
        {
            if (scan.Output.ContainsKey(npcTable)) scan.Output[npcTable] = string.Join("\r\n", npcs);
            if (scan.Output.ContainsKey(spawnTable)) scan.Output[spawnTable] = string.Join("\r\n", spawns);
            NpcTargets.Clear();
            SpawnTargets.Clear();
        }
        CanStart = valid.Count > 0;
        if (CanStart)
        {
            if (moved?.Options.KeepWorld != true && source.Starts.Count > 1)
                ChooseStart(scan, moved, valid);
            else
            {
                if (valid.Count == 1) _startMap = valid[0].Map;
                Choices.Clear();
            }
            return;
        }
        if (moved?.Options.SelectedStart is not { } pick || !Choices.Contains(pick))
        {
            if (missing.Count > 0) moved?.Broken.Add($"出生点的地图没有文件，开不了服，先补这张图：{string.Join("、", missing.Take(20))}");
            return;
        }
        var target = Envir.Main.MapInfoList.First(m => names.Equals(m.FileName, pick.Map));
        foreach (var map in Envir.Main.MapInfoList)
            foreach (var zone in map.SafeZones) zone.StartPoint = false;
        var slot = target.SafeZones.Find(s => s.Location == new Point(pick.X, pick.Y));
        if (slot == null)
        {
            slot = new SafeZoneInfo { Info = target, Location = new(pick.X, pick.Y), Size = checked((ushort)pick.Size) };
            target.SafeZones.Add(slot);
        }
        slot.StartPoint = true;
        Applied = pick;
        _startMap = pick.Map;
        CanStart = true;
        moved.Warnings.Add($"已按选择把 {pick} 标为出生点，原来无效的出生点只保留安全区。");
    }

    private void ReadReturns(ScanResult scan, List<StartChoice> backups)
    {
        var version = scan.Version;
        if (Beside(Path.GetDirectoryName(version.Envir)!, "!Setup.txt") is { } file &&
            TextFile.Read(file, "!Setup.txt") is { State: FileState.Normal } setup)
        {
            var fields = new Dictionary<string, (string Text, int Line)>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < setup.Lines.Length; i++)
                if (TextFile.StripComment(setup.Lines[i]).Split('=', 2, StringSplitOptions.TrimEntries) is [var key, var value])
                    fields.TryAdd(key, (value, i + 1));
            if (fields.TryGetValue("HomeMap", out var map) && (fields.ContainsKey("HomeX") || fields.ContainsKey("HomeY")))
            {
                if (Coordinate("HomeX", out int x) && Coordinate("HomeY", out int y))
                    backups.Add(new(map.Text, x, y, 10, $"!Setup.txt 第 {map.Line} 行回城点", Exact: true));

                bool Coordinate(string name, out int n)
                {
                    var field = fields.GetValueOrDefault(name);
                    if (int.TryParse(field.Text, out n)) return true;
                    InvalidStarts.Add($"!Setup.txt 第 {(field.Line == 0 ? map.Line : field.Line)} 行，{name} 缺失或不是整数。");
                    return false;
                }
            }
        }
        foreach (string name in new[] { "SafeZone.txt", "SafePoint.txt" })
        {
            if (version.Find(name) is not { } path || TextFile.Read(path, name) is not { State: FileState.Normal } safe) continue;
            for (int i = 0; i < safe.Lines.Length; i++)
            {
                string line = TextFile.StripComment(safe.Lines[i]);
                if (TextFile.Skip(line)) continue;
                string[] fields = TextFile.Columns(line.Replace(',', ' ').Replace('|', ' '));
                if (fields.Length == 4 && int.TryParse(fields[1], out int x) && int.TryParse(fields[2], out int y) &&
                    ushort.TryParse(fields[3], out ushort radius) && radius <= 50)
                    backups.Add(new(fields[0], x, y, radius, $"{name} 第 {i + 1} 行安全区"));
                else InvalidStarts.Add($"{name} 第 {i + 1} 行，安全区应为地图号、X、Y、半径（0 到 50）。");
            }
        }
    }

    private void CheckPrices(ScanResult scan, ImportResult? moved)
    {
        var shops = scan.Sources.Npcs.ToLookup(n => n.Script, StringComparer.OrdinalIgnoreCase);
        var prices = new Dictionary<string, (string At, string Why)>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in scan.Database.ItemTables)
        {
            int name = table.Column("Name", "ItemName", "名称", "物品名称", "名字"), price = table.Column("Price");
            if (name < 0) continue;
            for (int i = 0; i < table.Rows.Count; i++)
            {
                string[] row = table.Rows[i];
                string item = row.ElementAtOrDefault(name)?.Trim() ?? "";
                string raw = row.ElementAtOrDefault(price)?.Trim() ?? "";
                string why = price < 0 ? "缺 Price 列，价格待核" : raw == "" ? "Price 为空，价格待核" :
                    !decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var value) || value < 0 ? "Price 无效，价格待核" :
                    value == 0 ? "Price 明确填了 0，请确认是否免费" : "";
                string at = table.SourceLines is { } lines ? $"{table.Source} 第 {lines[i]} 行" : $"{table.Source} 第 {i + 1} 条";
                prices.TryAdd(item, (at, why));
            }
        }
        var actual = new Dictionary<string, ItemInfo?>(StringComparer.OrdinalIgnoreCase);
        var medicine = scan.Database.Items.Where(i => i.StdMode == 0).Select(i => i.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var good in scan.Findings.Where(f => f.Category == "NPC 商店" && f.Name == "[goods] 出售物品"))
        {
            string item = good.After;
            if (!prices.TryGetValue(item, out var entry)) continue;
            string why = entry.Why;
            bool potion = medicine.Contains(item);
            if (moved != null)
            {
                if (!actual.TryGetValue(item, out var info)) actual[item] = info = Envir.Main.GetItemInfo(item);
                if (info == null) continue;
                potion = info.Type == ItemType.Potion && (info.Stats[Stat.HP] > 0 || info.Stats[Stat.MP] > 0);
                if (info.Price > 0) why = "";
                else if (why.Length == 0) why = "搬入后价格为 0，请查字段换算";
            }
            if (why.Length == 0)
            {
                if (potion)
                    foreach (var shop in shops[good.File])
                        if (shop.Map.Equals(_startMap, StringComparison.OrdinalIgnoreCase) && _shopsOnLand.Contains((shop.Table, shop.Line)))
                            Pharmacies.Add($"{shop.Name}（{shop.X},{shop.Y}），{shop.Table} 第 {shop.Line} 行，{item}，{good.File} 第 {good.Line} 行。");
                continue;
            }
            foreach (var shop in shops[good.File])
                Prices.Add($"{shop.Name}（{shop.Table} 第 {shop.Line} 行）出售 {item}，{good.File} 第 {good.Line} 行。{entry.At} {why}。");
        }
    }

    internal void WriteHtml(StringBuilder h)
    {
        static string E(string value) => WebUtility.HtmlEncode(value);
        h.Append("<h2>开服和进游戏前核对</h2><div class=\"card\">");
        if (Applied != null) h.Append($"<p>这次选用 {E(Applied.ToString())} 作出生点。</p>");
        else if (CanStart) h.Append("<p>已找到地图文件和可以站立的出生点。</p>");
        if (InvalidStarts.Count > 0) Group(Applied != null ? "原出生点需要核对" : "无效出生点", InvalidStarts);
        if (Choices.Count > 0 && Applied == null)
        {
            h.Append("<p>建议的出生点，试搬后可选用</p><ol>");
            foreach (var point in Choices.Take(20)) h.Append($"<li>{E(point.ToString())}</li>");
            h.Append("</ol>");
        }
        WriteOpening(h);
        Group("NPC 名称待核", NamesToCheck);
        Group("按脚本名补出的 NPC 名称", NamesFilled);
        Group("购药入口和药品", Pharmacies);
        Group("地图缺文件", Maps);
        Group("NPC、守卫和刷怪位置调整", Positions);
        if (Unplaced.Count > 0) h.Append("<p class=\"red\">有位置不能自动修正，请查地图。</p>");
        Group("没有可站位置", Unplaced);
        Group("NPC 缺脚本或入口", Scripts);
        Group("按钮找不到页面", Buttons);
        Group("商店零价或缺价", Prices);
        h.Append("</div>");

        void Group(string name, Locations list)
        {
            h.Append($"<h3>{name}　{list.Count:N0} 处{(list.Count > 20 ? "（只列前 20 处）" : "")}</h3>");
            if (list.Count == 0) return;
            h.Append("<ol>");
            foreach (string text in list.Examples) h.Append($"<li>{E(text)}</li>");
            h.Append("</ol>");
        }
    }
}