namespace Server.MirEnvir;

public sealed record CastleLevel(bool Enabled = false, ushort Level = 0)
{
    private static readonly object Gate = new();
    private static readonly Dictionary<int, CastleLevel> Cached = new();
    private static string FileName => Path.Combine(Settings.ConfigPath, "CastleLevels.ini");
    public ushort ActiveLevel => Enabled ? Level : (ushort)0;

    internal static void Reset()
    {
        lock (Gate) Cached.Clear();
    }

    public static CastleLevel Read(int index)
    {
        lock (Gate)
        {
            if (Cached.TryGetValue(index, out var value)) return value;
            return Cached[index] = FromDisk(index);
        }
    }

    private static CastleLevel FromDisk(int index)
    {
        if (!File.Exists(FileName)) return new();
        var ini = new InIReader(FileName);
        string key = $"Castle{index}";
        bool enabled = ini.ReadBoolean(key, "Enabled", false, false);
        string text = ini.ReadString(key, "Level", null, false);
        if (ushort.TryParse(text, out var level)) return new(enabled, level);
        ini.ReportInvalid(key, "Level", "城堡等级须为 0 至 65535 的整数，已停用该项");
        return new();
    }

    public static void Save(int index, CastleLevel before, CastleLevel next)
    {
        lock (Gate)
        {
            if (index < 0 || next == null || before == null) throw new InvalidOperationException("城堡参数无效。");
            var latest = FromDisk(index);
            if (Read(index) != before || latest != before)
            {
                Cached[index] = latest;
                throw new InvalidOperationException("城堡参数已变，未覆盖其他设置。请刷新后核对。");
            }
            var ini = new InIReader(FileName);
            string key = $"Castle{index}";
            ini.WriteBatch(() =>
            {
                ini.Write(key, "Enabled", next.Enabled);
                ini.Write(key, "Level", (int)next.Level);
                ini.Write(key, "Tuning", "默认值待调");
            });
            Cached[index] = next;
        }
    }
}
