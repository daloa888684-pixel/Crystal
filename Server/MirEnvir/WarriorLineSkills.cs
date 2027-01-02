namespace Server.MirEnvir;

internal static class WarriorLineSkills
{
    private static InIReader _options;

    internal static void Load()
    {
        string path = Path.Combine(Settings.ConfigPath, "WarriorLineSkills.ini");
        _options = File.Exists(path) ? new InIReader(path) : null;
    }

    internal static (int Targets, int FollowPercent) Read(string section, int targets, int followPercent) =>
        (Math.Clamp(_options?.ReadInt32(section, "Targets", targets, false) ?? targets, 1, 8),
         Math.Clamp(_options?.ReadInt32(section, "FollowPercent", followPercent, false) ?? followPercent, 1, 100));
}
