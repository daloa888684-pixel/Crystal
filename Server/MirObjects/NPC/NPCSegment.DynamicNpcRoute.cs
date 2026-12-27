using System.Globalization;
using Server.MirEnvir;
using static Server.MirEnvir.DynamicNpcRoutes;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private bool ParseDynamicNpcRoute(List<NPCActions> acts, string[] parts, string line)
    {
        string command = parts[0].ToUpperInvariant();
        if (command is "CREATENPC" or "DELNPC")
            parts = ParseArguments(ScriptLangTokens(line).ToArray());
        bool? valid = command switch
        {
            "ADDNPC" => parts.Length is >= 8 and <= 10,
            "CREATENPC" => parts.Length == 8,
            "DELNPC" => parts.Length is 2 or 3,
            "DELMAPROUTE" => parts.Length == 2,
            "ADDMAPROUTE" => parts.Length == 5 || parts.Length is >= 8 and <= 10,
            "SETMAPROUTE" => parts.Length is >= 5 and <= 7,
            "GETMAPROUTEINFO" => parts.Length == 6,
            _ => null
        };
        if (valid == null) return false;
        if (valid.Value) acts.Add(new NPCActions(ActionType.DynamicNpcRoute, parts));
        else Log($"页面 {Key} 的参数无效：{line}");
        return true;
    }

    private void RunDynamicNpcRoute(PlayerObject player, List<string> parts)
    {
        DynamicNpcRoutes world = Envir.DynamicNpcRoutes;
        bool success = parts[0].ToUpperInvariant() switch
        {
            "ADDNPC" => PointAt(player, parts, 3, out MapPoint npcPoint) &&
                ushort.TryParse(parts[6], NumberStyles.None, CultureInfo.InvariantCulture, out ushort appearance) &&
                Lifetime(parts, 8, out bool saveNpc, out DateTimeOffset? npcExpiry) &&
                SafeScriptArgument(parts[7]) &&
                world.AddNpc(new NpcEntry(parts[1], parts[2].Trim('"'), npcPoint, appearance,
                    ScriptName(parts[7]), saveNpc, npcExpiry)),
            "CREATENPC" => CreateEtNpc(player, world, parts),
            "DELNPC" => DeleteEtNpc(player, world, parts),
            "ADDMAPROUTE" => Number(parts[1], out int addId) && PointAt(player, parts, 2, out MapPoint firstPoint) &&
                (parts.Count == 5
                    ? world.StageRoute(addId, firstPoint)
                    : PointAt(player, parts, 5, out MapPoint destination) &&
                        Lifetime(parts, 8, out bool saveRoute, out DateTimeOffset? routeExpiry) &&
                        world.AddRoute(new RouteEntry(addId, firstPoint, destination, saveRoute, routeExpiry))),
            "SETMAPROUTE" => Number(parts[1], out int setId) && PointAt(player, parts, 2, out MapPoint source) &&
                Lifetime(parts, 5, out bool saveLink, out DateTimeOffset? linkExpiry) &&
                world.ConnectRoute(setId, source, saveLink, linkExpiry),
            "DELMAPROUTE" => Number(parts[1], out int deleteId) && world.DeleteRoute(deleteId),
            "GETMAPROUTEINFO" => QueryRoute(player, world, parts),
            _ => false
        };
        if (!success) Log($"页面 {Key} 的 {parts[0]} 执行失败（标识 {parts[1]}）。");
    }

    private bool CreateEtNpc(PlayerObject player, DynamicNpcRoutes world, List<string> parts)
    {
        string name = parts[1].Trim('"');
        Map map = EtNpcMap(player, parts[2]);
        if (map == null || !Number(parts[3], out int x) || !Number(parts[4], out int y) ||
            x < -1 || y < -1 || !ushort.TryParse(parts[5], NumberStyles.None, CultureInfo.InvariantCulture, out ushort appearance) ||
            !SafeScriptArgument(parts[6]) || parts[7] is not ("0" or "1")) return false;

        string file = ScriptName(parts[6]);
        string mapKey = map.Info.FileName;
        if (parts[7] == "0" && !file.EndsWith("-" + mapKey, StringComparison.OrdinalIgnoreCase))
            file += "-" + mapKey;

        int attempts = x == -1 || y == -1 ? 128 : 1;
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            int px = x == -1 ? Envir.Random.Next(map.Width) : x;
            int py = y == -1 ? Envir.Random.Next(map.Height) : y;
            if (!map.ValidPoint(px, py) || map.NPCs.Any(npc => npc.CurrentLocation.X == px && npc.CurrentLocation.Y == py))
                continue;

            return world.AddNpc(new NpcEntry($"ET:{mapKey}:{name}", name,
                new MapPoint(mapKey, px, py), appearance, file, false, null));
        }
        return false;
    }

    private static Map EtNpcMap(PlayerObject player, string value)
    {
        value = value.Trim('"');
        Map map = value.Equals("self", StringComparison.OrdinalIgnoreCase) ? player.CurrentMap : FindMap(value);
        return map != null && map == FindMap(map.Info.FileName) ? map : null;
    }

    private static bool DeleteEtNpc(PlayerObject player, DynamicNpcRoutes world, List<string> parts)
    {
        string name = parts[1].Trim('"');
        if (parts.Count == 2)
            return world.HasNpcKey(name) ? world.DeleteNpc(name) : world.DeleteNpcsByName(name, null);

        Map map = EtNpcMap(player, parts[2]);
        return map != null && world.DeleteNpcsByName(name, map.Info.FileName);
    }

    private bool QueryRoute(PlayerObject player, DynamicNpcRoutes world, List<string> parts)
    {
        if (!Number(parts[1], out int id) || parts[2] is not ("0" or "1")) return false;
        MapPoint point = world.GetPoint(id, parts[2] == "1");
        ScriptVars.Act(player, new[] { "=", parts[3], point?.Map ?? string.Empty }, Key);
        ScriptVars.Act(player, new[] { "=", parts[4], (point?.X ?? -1).ToString(CultureInfo.InvariantCulture) }, Key);
        ScriptVars.Act(player, new[] { "=", parts[5], (point?.Y ?? -1).ToString(CultureInfo.InvariantCulture) }, Key);
        return true;
    }

    private static bool PointAt(PlayerObject player, List<string> parts, int index, out MapPoint point)
    {
        point = null;
        string mapName = parts[index].Trim('"');
        Map map = mapName.Equals("self", StringComparison.OrdinalIgnoreCase) ? player.CurrentMap : FindMap(mapName);
        if (map == null || map != FindMap(map.Info.FileName) ||
            !Number(parts[index + 1], out int x) || !Number(parts[index + 2], out int y))
            return false;
        ScriptPoint.TellWall(map, x, y, "没有加上");
        if (!map.ValidPoint(x, y)) return false;
        point = new MapPoint(map.Info.FileName, x, y);
        return true;
    }

    private static bool Lifetime(List<string> parts, int index, out bool persist, out DateTimeOffset? expires)
    {
        expires = null;
        persist = false;
        if (parts.Count <= index) return true;
        if (!Number(parts[index], out int seconds) || seconds is < 0 or > 31_536_000) return false;
        if (parts.Count > index + 1 && parts[index + 1] is not ("0" or "1")) return false;
        persist = parts.Count > index + 1 && parts[index + 1] == "1";
        if (seconds > 0) expires = DateTimeOffset.UtcNow.AddSeconds(seconds);
        return true;
    }

    private static bool SafeScriptArgument(string value)
    {
        return value.IndexOfAny(new[] { '/', '\\', ':' }) < 0;
    }

    private static string ScriptName(string value)
    {
        value = value.Trim('"');
        return value.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ? value[..^4] : value;
    }

    private static bool Number(string value, out int number)
    {
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number);
    }
}
