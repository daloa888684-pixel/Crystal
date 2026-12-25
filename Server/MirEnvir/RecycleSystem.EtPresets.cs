using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class RecycleSystem
{
    private sealed record EtProfile(bool Allowed, int[] Presets);
    private static readonly Dictionary<int, EtProfile> EtProfiles = new();
    private static Dictionary<int, string[]> _etPresets = new();

    private static void LoadEtPresets()
    {
        var presets = new Dictionary<int, string[]>();
        string path = Path.Combine(Settings.ConfigPath, "RecyclePresets.ini");
        if (File.Exists(path))
        {
            var reader = new InIReader(path);
            for (int id = 0; id <= 99; id++)
            {
                string[] names = reader.ReadString("Presets", id.ToString(), string.Empty, false)
                    .Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (names.Length != 0) presets[id] = names;
            }
        }
        _etPresets = presets;
    }

    private static void ReadEtProfile(InIReader reader, int key)
    {
        string allowed = reader.ReadString("EtRecycle", "Allowed", string.Empty, false);
        if (!bool.TryParse(allowed, out bool granted)) return;

        string presetList = reader.ReadString("EtRecycle", "Presets", string.Empty, false);
        var active = new HashSet<int>();
        foreach (string entry in presetList.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(entry, out int preset) && preset is >= 0 and <= 99) active.Add(preset);
        EtProfiles[key] = new EtProfile(granted, active.OrderBy(id => id).ToArray());
    }

    private static bool CanAutoRecycle(PlayerObject player) =>
        Enabled && AutoAllowed && (!EtProfiles.TryGetValue(player.Info.Index, out var profile) || profile.Allowed);

    internal static void AllowEtRecycle(PlayerObject player, bool allowed)
    {
        var options = GetOptions(player);
        var old = EtProfiles.GetValueOrDefault(player.Info.Index);
        if (SaveOptions(player, options, new EtProfile(allowed, old?.Presets ?? [])))
            SendInfo(player, false);
    }

    internal static void SetEtRecyclePreset(PlayerObject player, int preset, bool enabled)
    {
        var options = GetOptions(player);
        var old = EtProfiles.GetValueOrDefault(player.Info.Index);
        var active = (old?.Presets ?? []).ToHashSet();
        if (enabled) active.Add(preset);
        else active.Remove(preset);

        if (SaveOptions(player, options, new EtProfile(old?.Allowed ?? false, active.OrderBy(id => id).ToArray())))
            SendInfo(player, false);
    }

    internal static void RunEtRecycle(PlayerObject player)
    {
        var options = GetOptions(player);
        if (options.Auto && CanAutoRecycle(player) && EtProfiles.ContainsKey(player.Info.Index))
            ApplyAutoPresets(player, options);
    }

    private static void ApplyAutoPresets(PlayerObject player, RecycleOptions options)
    {
        HashSet<string> names = null;
        if (EtProfiles.TryGetValue(player.Info.Index, out var profile))
        {
            names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (int id in profile.Presets)
                if (_etPresets.TryGetValue(id, out string[] selected)) names.UnionWith(selected);
            if (names.Count == 0) return;
        }

        RecycleInventory(player, options, null, auto: true, presetItems: names);
    }
}
