// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;

namespace ScriptCheckup;

public static partial class SpawnCheck
{
    /// <summary>读取已转换的世界库与地形。只查刷怪时不需要脚本或账号库。</summary>
    public static SpawnSummary Scan(string path, SpawnLimits? limits = null, string? mapsFolder = null,
        Action<string>? progress = null, CancellationToken token = default)
    {
        limits ??= new();
        limits.Validate();
        lock (Scanner.Gate)
        {
            token.ThrowIfCancellationRequested();
            string root = Path.GetFullPath(path.Trim().Trim('"'));
            if (File.Exists(root)) root = Path.GetDirectoryName(root)!;
            if (!File.Exists(Path.Combine(root, "Server.MirDB")) && Loader.Locate(root) is { } pair) root = pair.Item1;
            string db = Path.Combine(root, "Server.MirDB");
            if (!File.Exists(db)) throw new UserException("没有找到 Server.MirDB。请选择含有世界库的服务端文件夹。");
            if ((File.GetAttributes(db) & FileAttributes.ReparsePoint) != 0) throw new UserException("世界库不能是链接。");
            var folder = Path.GetFullPath(string.IsNullOrWhiteSpace(mapsFolder) ? Path.Combine(root, "Maps") : mapsFolder);
            progress?.Invoke("读取世界库里的地图、刷点和落点…");
            List<SpawnZone> zones;
            int unknown;
            using (var engine = new EngineHost())
            {
                if (engine.LoadDatabase(db) is { } why) throw new UserException($"世界库没读成。{why}");
                engine.LoadSettings(root);
                zones = Collect(Envir.Main.MapInfoList, Envir.Main.MonsterInfoList, out unknown);
            }
            return Inspect(zones, folder, limits, progress, token, unknown);
        }
    }

    internal static List<SpawnZone> Collect(IEnumerable<MapInfo> mapRows, IEnumerable<MonsterInfo> monsters, out int unknown)
    {
        var maps = mapRows.ToList();
        var mobById = monsters.GroupBy(m => m.Index).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First());
        var arrivals = new Dictionary<int, Dictionary<Point, SpawnLanding>>();
        foreach (var m in maps)
            if (!arrivals.TryAdd(m.Index, [])) throw new UserException($"地图编号 {m.Index} 重复，落点不能唯一定位。");
        unknown = 0;
        foreach (var map in maps)
        {
            var here = arrivals[map.Index];
            foreach (var z in map.SafeZones.Where(z => z.StartPoint))
                here[z.Location] = new(z.Location, "复活点", true, here.GetValueOrDefault(z.Location)?.Destination == true);
            foreach (var move in map.Movements)
            {
                here.TryAdd(move.Source, new(move.Source, "门口"));
                if (!arrivals.TryGetValue(move.MapIndex, out var target)) { unknown++; continue; }
                if (!target.TryGetValue(move.Destination, out var point) || !point.Start)
                    target[move.Destination] = new(move.Destination, "传送落点", Destination: true);
                else target[move.Destination] = point with { Destination = true };
            }
        }
        List<SpawnZone> result = [];
        foreach (var map in maps)
        {
            List<SpawnGroup> groups = [];
            foreach (var r in map.Respawns.Where(r => r.Count > 0))
            {
                mobById.TryGetValue(r.MonsterIndex, out var monster);
                // 普通白名玩家。被动动物、树、陪练和城镇守卫不按主动怪估算。
                bool hostile = monster is not null && monster.AI is not (1 or 2 or 3 or 6 or 56 or 57 or 58 or 113);
                groups.Add(new(r.RespawnIndex, r.MonsterIndex, monster?.GameName ?? $"怪物编号 {r.MonsterIndex}",
                    monster?.Level ?? 0, monster?.ViewRange ?? 0, hostile, monster?.IsBoss == true,
                    r.Location, r.Spread, r.Count, monster is not null));
            }
            result.Add(new(map.GameTitle, map.FileName, groups, [.. arrivals[map.Index].Values]));
        }
        return result;
    }

    internal static SpawnSummary Inspect(List<SpawnZone> zones, string folder, SpawnLimits limits, Action<string>? progress,
        CancellationToken token, int unknown = 0)
    {
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(folder) && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0)
        {
            var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint,
                MatchCasing = MatchCasing.CaseInsensitive };
            foreach (string file in Directory.EnumerateFiles(folder, "*.map", options))
                files.TryAdd(Path.GetFileNameWithoutExtension(file), file);
        }
        int i = 0;
        var summary = Analyze(zones, limits, zone =>
        {
            token.ThrowIfCancellationRequested();
            if (++i == 1 || i % 10 == 0 || i == zones.Count) progress?.Invoke($"读取地形 {i}/{zones.Count}　{zone.Title}");
            if (!files.TryGetValue(zone.File, out string? file)) throw new FileNotFoundException("缺少地图文件");
            return SpawnGrid.Read(file);
        }, token);
        if (unknown > 0) summary.Notes.Add($"有 {unknown} 条传送的目标图没登记，无法核对落点。");
        return summary;
    }
}