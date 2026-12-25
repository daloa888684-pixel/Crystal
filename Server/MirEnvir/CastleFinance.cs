namespace Server.MirEnvir;

public static class CastleFinance
{
    public const string Filename = "CastleFinance.ini";
    public static uint TreasuryLimit { get; private set; }
    public static uint DailyTaxLimit { get; private set; }
    public static uint DailyEnergy { get; private set; }
    public static uint EnergyPerRepair { get; private set; } = 1;

    internal static int Today => DateOnly.FromDateTime(DateTime.Today).DayNumber;

    internal static void Load()
    {
        var ini = new InIReader(Path.Combine(Settings.ConfigPath, Filename));
        TreasuryLimit = ini.ReadUInt32("Gold", "TreasuryLimit", 0, false);
        DailyTaxLimit = ini.ReadUInt32("Gold", "DailyTaxLimit", 0, false);
        DailyEnergy = ini.ReadUInt32("Energy", "DailyCapacity", 0, false);
        EnergyPerRepair = Math.Max(1u, ini.ReadUInt32("Energy", "PerRepair", 1, false));
    }
}
