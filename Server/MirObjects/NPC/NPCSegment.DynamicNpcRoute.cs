using System.Globalization;
using Server.MirEnvir;
using static Server.MirEnvir.DynamicNpcRoutes;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private bool ParseDynamicNpcRoute(List<NPCActions> acts, string[] parts, string line)
    {
        string command = parts[0].ToUpperInvariant();
        bool? valid = command switch
        {
            "ADDNPC" => parts.Length is >= 8 and <= 10,
            "DELNPC" or "DELMAPROUTE" => parts.Length == 2,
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
            "DELNPC" => world.DeleteNpc(parts[1]),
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
            !Number(parts[index + 1], out int x) || !Number(parts[index + 2], out int y) || !map.ValidPoint(x, y))
            return false;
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
