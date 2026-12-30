using System.Drawing;
using Server.MirObjects;

namespace Server.MirEnvir;

public static class WorldCoordinateRules
{
    private const string Section = "WorldCoordinates";
    public const string DefaultTuningLabel = "默认值待调";
    public const int MaxRadius = 50;

    public sealed record Options(int SafeRadius, int NewRoleRadius, string EmergencyMap, int EmergencyX, int EmergencyY);

    public static Options Saved { get; private set; } = new(0, 0, "", 0, 0);
    private static Options active = Saved;

    internal static void Load(InIReader reader)
    {
        Saved = new Options(
            Math.Clamp(reader.ReadInt32(Section, "SafeRadius", 0, false), 0, MaxRadius),
            Math.Clamp(reader.ReadInt32(Section, "NewRoleRadius", 0, false), 0, MaxRadius),
            reader.ReadString(Section, "EmergencyMap", "", false).Trim(),
            Math.Clamp(reader.ReadInt32(Section, "EmergencyX", 0, false), 0, ushort.MaxValue),
            Math.Clamp(reader.ReadInt32(Section, "EmergencyY", 0, false), 0, ushort.MaxValue));
        active = Saved;
    }

    internal static void Save(InIReader reader)
    {
        Options values = Saved;
        reader.Write(Section, "Tuning", DefaultTuningLabel);
        reader.Write(Section, "SafeRadius", values.SafeRadius);
        reader.Write(Section, "NewRoleRadius", values.NewRoleRadius);
        reader.Write(Section, "EmergencyMap", values.EmergencyMap);
        reader.Write(Section, "EmergencyX", values.EmergencyX);
        reader.Write(Section, "EmergencyY", values.EmergencyY);
    }

    public static void Update(Options options)
    {
        options = options with { EmergencyMap = options.EmergencyMap.Trim() };
        if (options.SafeRadius is < 0 or > MaxRadius || options.NewRoleRadius is < 0 or > MaxRadius ||
            options.EmergencyX is < 0 or > ushort.MaxValue || options.EmergencyY is < 0 or > ushort.MaxValue ||
            options.EmergencyMap.Length > 128 || options.EmergencyMap.Any(c => c is '=' or '/' or '\\' || char.IsControl(c)))
            throw new InvalidOperationException("请输入有效的安全区半径、新人半径或应急地图和坐标。");
        if (options.EmergencyMap.Length != 0 && Envir.Main.NetworkListening &&
            FindEmergencyMap(options) == null)
            throw new InvalidOperationException("应急回城点应位于能正常登录的公开地图和可走的坐标上。");

        Settings.ApplySetup(() => Saved = options);
    }

    internal static int SafeRadius(int original) => active.SafeRadius > 0 ? active.SafeRadius : original;

    internal static Point NewRoleLocation(Map map, Point centre)
    {
        int radius = active.NewRoleRadius;
        if (radius == 0 || map == null) return centre;

        var sites = new List<Point>();
        for (int y = Math.Max(0, centre.Y - radius); y <= Math.Min(map.Height - 1, centre.Y + radius); y++)
        for (int x = Math.Max(0, centre.X - radius); x <= Math.Min(map.Width - 1, centre.X + radius); x++)
        {
            var candidate = new Point(x, y);
            if (candidate != centre && map.ValidPoint(candidate) && map.GetLocalSafeZone(candidate) != null)
                sites.Add(candidate);
        }

        return sites.Count == 0 ? centre : sites[Envir.Main.Random.Next(sites.Count)];
    }

    internal static bool TryEmergency(PlayerObject player, out Map map, out Point location)
    {
        Options values = active;
        map = FindEmergencyMap(values);
        location = new Point(values.EmergencyX, values.EmergencyY);
        return MapParameters.CanUseSafeReturn(player, map, location);
    }

    private static Map FindEmergencyMap(Options options)
    {
        if (options.EmergencyMap.Length == 0) return null;

        var point = new Point(options.EmergencyX, options.EmergencyY);
        return Envir.Main.MapList.FirstOrDefault(map => !map.DungeonInstance && !map.Info.RequiredGroup &&
            !map.Info.NoReconnect && map.Info.ScriptMirrorAlias == null &&
            map.Info.FileName.Equals(options.EmergencyMap, StringComparison.OrdinalIgnoreCase) && map.ValidPoint(point));
    }
}
