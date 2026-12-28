using System.Drawing;

namespace Server.MirEnvir;

public static class ExtraMapSafeZones
{
    private sealed record Entry(int Row, string MapKey, Point Centre, ushort Radius);
    public static string FileName => Path.Combine(Settings.EnvirPath, "ExtraSafeZones.txt");

    public static string ReadText() => File.Exists(FileName) ? File.ReadAllText(FileName) :
        "; 地图资源键|X|Y|半径（格）\n; 0|291|616|3\n";

    public static void Save(string text, EditorFile original = null)
    {
        Entry[] entries = Parse(text);
        var world = Envir.Main;
        if (world.NetworkListening)
        {
            foreach (var entry in entries)
                if (FindMap(world, entry) == null)
                    throw new FormatException($"第 {entry.Row} 行的地图不存在，或中心坐标不可走。");
        }

        else
        {
            foreach (var entry in entries)
            {
                if (Envir.Edit.MapInfoList.Any(map => map.ScriptMirrorAlias == null &&
                    string.Equals(map.FileName, entry.MapKey, StringComparison.OrdinalIgnoreCase))) continue;
                string reason = $"第 {entry.Row} 行找不到地图“{entry.MapKey}”，请核对地图资源键。";
                MessageQueue.Instance.Enqueue($"配置报错｜{FileName}｜{reason}");
                throw new FormatException(reason);
            }
        }

        (original ?? new EditorFile(FileName)).Write(FileName, text);
    }

    internal static void Apply(Envir world)
    {
        try
        {
            foreach (var entry in Parse(ReadText()))
            {
                var map = FindMap(world, entry);
                if (map == null)
                {
                    MessageQueue.Instance.Enqueue($"ExtraSafeZones.txt 第 {entry.Row} 行的地图不存在，或中心坐标不可走。");
                    continue;
                }

                map.AddExtraSafeZone(entry.Centre, entry.Radius);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
        {
            MessageQueue.Instance.Enqueue($"读取额外地图安全区失败：{error.Message}");
        }
    }

    private static Map FindMap(Envir world, Entry entry) =>
        world.MapList.FirstOrDefault(map => !map.DungeonInstance && map.Info.ScriptMirrorAlias == null &&
            map.Info.FileName.Equals(entry.MapKey, StringComparison.OrdinalIgnoreCase) && map.ValidPoint(entry.Centre));

    private static Entry[] Parse(string text)
    {
        var entries = new List<Entry>();
        using var reader = new StringReader(text);
        int row = 0;
        while (reader.ReadLine() is string raw)
        {
            row++;
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith(';')) continue;
            string[] parts = line.Split('|', StringSplitOptions.TrimEntries);
            if (parts.Length != 4 || parts[0].Length == 0 || parts[0].Any(ch => ch is '/' or '\\' || char.IsControl(ch)) ||
                !ushort.TryParse(parts[1], out ushort x) || !ushort.TryParse(parts[2], out ushort y) ||
                !ushort.TryParse(parts[3], out ushort radius) || radius > WorldCoordinateRules.MaxRadius)
                throw new FormatException($"第 {row} 行应为 地图资源键|X|Y|半径，坐标为 0–65535，半径为 0–50。");
            entries.Add(new Entry(row, parts[0], new Point(x, y), radius));
        }

        return entries.ToArray();
    }
}
