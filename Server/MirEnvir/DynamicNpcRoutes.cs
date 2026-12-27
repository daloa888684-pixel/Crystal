using System.Drawing;
using System.Text.Json;
using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir;

internal sealed class DynamicNpcRoutes
{
    private const int MaxEntries = 1000;
    private static string StatePath => Path.Combine(Settings.ConfigPath, "DynamicNpcRoutes.json");

    private readonly Dictionary<string, (NpcEntry Entry, NPCObject Actor)> npcs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, RouteEntry> routes = new();
    private readonly Dictionary<(Map Map, Point Point), RouteEntry> entrances = new();
    private readonly Dictionary<int, MapPoint> pending = new();
    private int nextNpcIndex = -1;
    private long nextExpirationCheck;
    private bool stateWritable;

    public sealed record MapPoint(string Map, int X, int Y)
    {
        internal Point Location => new(X, Y);
    }

    public sealed record NpcEntry(string Key, string Name, MapPoint At, ushort Appearance, string Script,
        bool Persist, DateTimeOffset? Expires);

    public sealed record RouteEntry(int Id, MapPoint Source, MapPoint Destination, bool Persist, DateTimeOffset? Expires);

    public sealed record SavedState(NpcEntry[] Npcs, RouteEntry[] Routes);

    public static Map FindMap(string name)
    {
        return Envir.Main.GetMapByNameAndInstance(name) ?? Envir.Main.GetMap(name);
    }

    public void Start()
    {
        stateWritable = true;
        nextExpirationCheck = 0;
        if (!File.Exists(StatePath)) return;

        try
        {
            var state = JsonSerializer.Deserialize<SavedState>(File.ReadAllText(StatePath));
            if (state?.Npcs == null || state.Routes == null || state.Npcs.Length > MaxEntries || state.Routes.Length > MaxEntries)
                throw new JsonException("动态记录列表缺失或超过上限。");

            foreach (NpcEntry entry in state.Npcs)
            {
                if (entry == null || !entry.Persist || (!Expired(entry.Expires) && !AddNpc(entry, false)))
                    Log($"无法恢复动态 NPC {entry?.Key}");
            }
            foreach (RouteEntry entry in state.Routes)
            {
                if (entry == null || !entry.Persist || (!Expired(entry.Expires) && !AddRoute(entry, false)))
                    Log($"无法恢复动态连接点 {entry?.Id}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            stateWritable = false;
            Log($"读取失败，已保留原文件：{ex.Message}");
        }
    }

    public void Stop()
    {
        foreach (var npc in npcs.Values) RemoveActor(npc.Actor);
        npcs.Clear();
        entrances.Clear();
        routes.Clear();
        pending.Clear();
    }

    public bool AddNpc(NpcEntry entry, bool save = true)
    {
        if (npcs.Count >= MaxEntries || string.IsNullOrWhiteSpace(entry.Key) || entry.Key.Length > 64 ||
            string.IsNullOrWhiteSpace(entry.Name) || entry.Name.Length > 64 || npcs.ContainsKey(entry.Key) ||
            entry.At == null || !TryResolve(entry.At, out Map map) ||
            map.NPCs.Any(npc => npc.CurrentLocation == entry.At.Location) || !ValidScript(entry.Script))
            return false;

        NPCObject actor;
        try
        {
            actor = new NPCObject(new NPCInfo
            {
                Index = nextNpcIndex--,
                Name = entry.Name,
                MapIndex = map.Info.Index,
                Location = entry.At.Location,
                Image = entry.Appearance,
                FileName = entry.Script
            }, map);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            Log($"建立 NPC {entry.Key} 失败：{ex.Message}");
            return false;
        }

        npcs.Add(entry.Key, (entry, actor));
        if (!save || !entry.Persist || Save()) return true;

        npcs.Remove(entry.Key);
        RemoveActor(actor);
        return false;
    }

    public bool HasNpcKey(string key) => npcs.ContainsKey(key);

    public bool DeleteNpcsByName(string name, string map)
    {
        string[] keys = npcs.Values.Where(npc =>
            string.Equals(npc.Entry.Name, name, StringComparison.OrdinalIgnoreCase) &&
            (map == null || string.Equals(npc.Entry.At.Map, map, StringComparison.OrdinalIgnoreCase)))
            .Select(npc => npc.Entry.Key).ToArray();

        bool success = keys.Length > 0;
        foreach (string key in keys) success &= DeleteNpc(key);
        return success;
    }

    public bool DeleteNpc(string key)
    {
        if (!npcs.Remove(key, out var npc)) return false;
        if (npc.Entry.Persist && !Save())
        {
            npcs.Add(key, npc);
            return false;
        }

        RemoveActor(npc.Actor);
        return true;
    }

    public bool StageRoute(int id, MapPoint destination)
    {
        if (!ValidId(id) || pending.Count >= MaxEntries || routes.ContainsKey(id) || !TryResolve(destination, out _))
            return false;

        return pending.TryAdd(id, destination);
    }

    public bool ConnectRoute(int id, MapPoint source, bool persist, DateTimeOffset? expires)
    {
        return pending.TryGetValue(id, out MapPoint destination) &&
            AddRoute(new RouteEntry(id, source, destination, persist, expires));
    }

    public bool AddRoute(RouteEntry entry, bool save = true)
    {
        if (!ValidId(entry.Id) || routes.Count >= MaxEntries || routes.ContainsKey(entry.Id) ||
            !TryResolve(entry.Source, out Map source) || !TryResolve(entry.Destination, out Map destination))
            return false;

        var entrance = (source, entry.Source.Location);
        if ((source == destination && entry.Source.Location == entry.Destination.Location) ||
            entrances.ContainsKey(entrance) || source.Info.Movements.Any(move => move.Source == entry.Source.Location))
            return false;

        routes.Add(entry.Id, entry);
        entrances.Add(entrance, entry);
        if (!save || !entry.Persist || Save())
        {
            pending.Remove(entry.Id);
            return true;
        }

        routes.Remove(entry.Id);
        entrances.Remove(entrance);
        return false;
    }

    public bool DeleteRoute(int id)
    {
        if (!routes.Remove(id, out RouteEntry route)) return pending.Remove(id);
        if (route.Persist && !Save())
        {
            routes.Add(id, route);
            return false;
        }

        RemoveEntrance(route);
        return true;
    }

    /// <summary>这个编号是不是从这张图通到那里。到期还没清掉的也算（claude/gom-cmd3-places）。</summary>
    internal bool LeadsTo(int id, string map, MapPoint destination) =>
        routes.TryGetValue(id, out RouteEntry route) && route.Source.Map == map && route.Destination == destination;

    public MapPoint GetPoint(int id, bool source)
    {
        if (routes.TryGetValue(id, out RouteEntry route) && !Expired(route.Expires))
            return source ? route.Source : route.Destination;
        return source ? null : pending.GetValueOrDefault(id);
    }

    public bool TryMove(PlayerObject player, Point location)
    {
        return entrances.TryGetValue((player.CurrentMap, location), out RouteEntry route) &&
            !Expired(route.Expires) && TryResolve(route.Destination, out Map map) &&
            player.Teleport(map, route.Destination.Location);
    }

    public void Process()
    {
        if (Envir.Main.Time < nextExpirationCheck) return;
        nextExpirationCheck = Envir.Main.Time + 1000;

        bool save = false;
        foreach (var npc in npcs.Values.Where(npc => Expired(npc.Entry.Expires)).ToArray())
        {
            npcs.Remove(npc.Entry.Key);
            RemoveActor(npc.Actor);
            save |= npc.Entry.Persist;
        }
        foreach (RouteEntry route in routes.Values.Where(route => Expired(route.Expires)).ToArray())
        {
            routes.Remove(route.Id);
            RemoveEntrance(route);
            save |= route.Persist;
        }
        if (save) Save();
    }

    private static bool ValidId(int id) => id is > 0 and <= ushort.MaxValue;

    private static bool Expired(DateTimeOffset? expires) => expires.HasValue && expires.Value <= DateTimeOffset.UtcNow;

    private static bool TryResolve(MapPoint point, out Map map)
    {
        map = string.IsNullOrWhiteSpace(point?.Map) ? null : FindMap(point.Map);
        return map != null && map.ValidPoint(point.Location);
    }

    private static bool ValidScript(string name)
    {
        return !string.IsNullOrWhiteSpace(name) && name.Length <= 100 &&
            name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !name.Contains('/') && !name.Contains('\\') &&
            name != "." && name != ".." && File.Exists(Path.Combine(Settings.NPCPath, name + ".txt"));
    }

    private void RemoveEntrance(RouteEntry route)
    {
        if (TryResolve(route.Source, out Map map)) entrances.Remove((map, route.Source.Location));
    }

    private static void RemoveActor(NPCObject npc)
    {
        // 已因运行异常撤下的动态 NPC 仍按原规则到期，不能重复退出或改动持久设置。
        if (npc.Node != null)
        {
            npc.Despawn();
            npc.CurrentMap.RemoveObject(npc);
        }
        Envir.Main.NPCs.Remove(npc);
        Envir.Main.Scripts.Remove(npc.ScriptID);
    }

    private bool Save()
    {
        if (!stateWritable) return false;

        string staging = StatePath + ".tmp";
        try
        {
            var state = new SavedState(npcs.Values.Select(npc => npc.Entry).Where(npc => npc.Persist).ToArray(),
                routes.Values.Where(route => route.Persist).ToArray());
            File.WriteAllText(staging, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(staging, StatePath, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log($"保存失败：{ex.Message}");
            return false;
        }
    }

    internal static void Log(string message) => MessageQueue.Instance.Enqueue($"动态 NPC 与地图连接：{message}");
}
