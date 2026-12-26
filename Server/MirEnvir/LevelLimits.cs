namespace Server.MirEnvir;

public sealed record LevelLimits(int LevelsPerAward = 0, int HighLevel = 0, int HighLevelGetExp = 1,
    bool LimitChangeExp = false, bool FullSolo = false, bool FullGroup = false)
{
    public static LevelLimits Current { get; private set; } = new();

    public static void Load()
    {
        var ini = new InIReader(Path.Combine(Settings.ConfigPath, "LevelLimits.ini"));
        int Number(string key, int fallback, int maximum) =>
            Math.Clamp(ini.ReadInt32("Control", key, fallback, false), 0, maximum);
        bool Flag(string key)
        {
            string raw = ini.ReadString("Control", key, "", false).Trim();
            return raw == "1" || bool.TryParse(raw, out bool value) && value;
        }
        Current = new LevelLimits(Number("LevelsPerAward", 0, 500),
            Number("HighLevel", 0, 500), Number("HighLevelGetExp", 1, int.MaxValue),
            Flag("LimitChangeExp"), Flag("FullSolo"), Flag("FullGroup"));
    }

    public bool AtLimit(ushort level) => HighLevel > 0 && level >= HighLevel;

    public int StopLevel(ushort current, bool script)
    {
        // 等级表最后一级没有下一档。旧角色高于新上限时绝不降级。
        int stop = Math.Min(Settings.ExperienceList.Count, ushort.MaxValue);
        if (!script || LimitChangeExp)
        {
            if (HighLevel > 0) stop = Math.Min(stop, HighLevel);
            if (LevelsPerAward > 0) stop = Math.Min(stop, current + LevelsPerAward);
        }
        return stop;
    }
}
