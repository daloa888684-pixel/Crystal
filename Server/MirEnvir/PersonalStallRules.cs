namespace Server.MirEnvir;

public static class PersonalStallRules
{
    public const string Filename = "PersonalStall.ini";
    public const int DefaultCommission = 5;
    public const int DefaultMaximumListings = 20;

    public static int CommissionPercent { get; private set; } = DefaultCommission;
    public static int MaximumListings { get; private set; } = DefaultMaximumListings;

    internal static void Load()
    {
        var ini = new InIReader(Path.Combine(Settings.ConfigPath, Filename));
        CommissionPercent = Math.Clamp(ini.ReadInt32("Gold", "SellerCommissionPercent", DefaultCommission, false), 0, 100);
        MaximumListings = Math.Clamp(ini.ReadInt32("Stall", "MaximumListings", DefaultMaximumListings, false), 1, 200);
    }
}
