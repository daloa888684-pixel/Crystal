namespace Server.MirEnvir;

public static class EquipmentSetRules
{
    public const int DefaultPrayerSeconds = 300;
    public const int MaxPrayerSeconds = 86400;

    public static readonly IReadOnlyList<ItemSet> SupportedSets = Enum.GetValues<ItemSet>()
        .Where(set => set is not (ItemSet.None or ItemSet.Paeok or ItemSet.Sulgwan))
        .ToArray();

    private static Dictionary<ItemSet, int> _thresholds = new();

    public static bool HighestBonusOnly { get; private set; } = true;
    public static int PrayerSeconds { get; private set; } = DefaultPrayerSeconds;

    public static int Threshold(ItemSet set) => _thresholds.GetValueOrDefault(set);

    internal static void Load()
    {
        var reader = new InIReader(Path.Combine(Settings.ConfigPath, "EquipmentSets.ini"));
        HighestBonusOnly = reader.ReadBoolean("General", "HighestBonusOnly", true, false);
        PrayerSeconds = Math.Clamp(reader.ReadInt32("General", "PrayerSeconds", DefaultPrayerSeconds, false), 0, MaxPrayerSeconds);

        var thresholds = new Dictionary<ItemSet, int>();
        foreach (var set in SupportedSets)
        {
            int count = reader.ReadInt32("Thresholds", set.ToString(), 0, false);
            if (count > 0)
                thresholds[set] = Math.Min(count, ExtraEquipTable.TotalSlots);
        }
        _thresholds = thresholds;
    }
}
