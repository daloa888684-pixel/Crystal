
using System.Globalization;
using System.Text.RegularExpressions;

namespace GomImportCheck;

internal sealed record VersionScale(int? Level, int? Rebirths, bool? Heroes, string Kind, string Evidence)
{
    private static readonly string[] ConfigNames = ["!Setup.txt", "Setup.ini", "Server.ini", "RebirthTitle.ini",
        "Configs/RebirthTitle.ini", "ETcfg.ini"];
    private static readonly Regex SettingLine = new(@"^\s*([A-Za-z][A-Za-z0-9_]*)\s*=\s*(.*?)\s*$");
    private static readonly Regex ExpRow = new(@"^Level([0-9]+)$", RegexOptions.IgnoreCase);
    private static readonly Regex HeroAct = new(@"^(?:H\.|CALLHERO\b|SUMMONHERO\b|OPENHERO\b|HEROATTACK\b|UNIONHIT\b)",
        RegexOptions.IgnoreCase);

    public static VersionScale Read(ScanResult result)
    {
        GameVersion version = result.Version;
        var folders = new[] { Path.GetDirectoryName(version.Envir)!, version.Root, version.Envir }
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var settings = ReadSettings(folders, ConfigNames);
        int? level = SingleInt(settings, ["HumanMaxLevel", "MaxHumLevel", "MaxPlayerLevel", "LevelLimit"], 1, ushort.MaxValue);
        level ??= SingleInt(settings, ["MaxLevel"], 20, ushort.MaxValue);
        int? rebirths = SingleInt(settings, ["MaxRebirth", "MaxReLevel", "MaxRenewLevel", "RebirthLevels"], 0, 9999);
        var experience = ReadSettings(folders, ["Exps.ini", "Exp.ini"]);
        var expRows = experience.Select(p => (Level: ExpRow.Match(p.Key), Exp: PositiveNumber(p.Value)))
            .Where(p => p.Level.Success && p.Exp.HasValue).ToArray();
        int? lastExp = expRows.Select(p => ParseInt(p.Level.Groups[1].Value)).Max();
        long? peak = expRows.Select(p => p.Exp).Max();
        long? attack = Peak(result.Database.ItemTables, "DC2", "MC2", "SC2", "AC2", "MAC2", "MaxDC", "MaxMC", "MaxSC");
        long? health = Peak(result.Database.MonsterTables, "HP", "MaxHP");
        bool? heroes = HeroPresence(result, settings);
        var evidence = new List<string>();
        var bands = new List<int>();
        if (level.HasValue) Add("配置等级上限", level, 100, 300);
        if (lastExp.HasValue) evidence.Add($"经验表到 {lastExp.Value} 级");
        if (!level.HasValue && lastExp.HasValue) evidence.Add("最高等级看不出");
        Add("单级经验峰值", peak, 100_000_000, 100_000_000_000);
        Add("装备攻防上限样本", attack, 1_000, 100_000);
        Add("怪物生命峰值", health, 1_000_000, 100_000_000);
        string kind = "看不出";
        if (bands.Count >= 2)
        {
            var majority = bands.GroupBy(b => b).SingleOrDefault(g => g.Count() > bands.Count / 2);
            if (majority != null && bands.Max() - bands.Min() <= 1)
                kind = majority.Key switch { 0 => "像轻变", 1 => "像中变", _ => "像超变" };
        }
        if (kind == "看不出") evidence.Add(bands.Count < 2 ? "可比数值不足" : "数值落在不同档");
        return new(level, rebirths, heroes, kind, string.Join("，", evidence));

        void Add(string label, long? value, long light, long medium)
        {
            if (!value.HasValue) return;
            long n = value.Value;
            evidence.Add($"{label} {n.ToString("N0", CultureInfo.InvariantCulture)}");
            bands.Add(n <= light ? 0 : n <= medium ? 1 : 2);
        }
    }

    private static List<(string Key, string Value)> ReadSettings(string[] folders, string[] names)
    {
        var settings = new List<(string, string)>();
        foreach (string path in folders.SelectMany(folder => names.Select(name => Path.Combine(folder, name))))
        {
            if (!File.Exists(path) || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) continue;
            TextFile file = TextFile.Read(path, Path.GetFileName(path));
            if (file.State != FileState.Normal) continue;
            foreach (string line in file.Lines)
            {
                Match setting = SettingLine.Match(TextFile.StripComment(line));
                if (setting.Success)
                    settings.Add((setting.Groups[1].Value, setting.Groups[2].Value));
            }
        }
        return settings;
    }

    private static int? ParseInt(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : null;

    private static long? PositiveNumber(string text)
    {
        text = text.Trim();
        return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long n) && n > 0 ? n : null;
    }

    private static int? SingleInt(List<(string Key, string Value)> settings, string[] keys, int min, int max)
    {
        var found = settings.Where(p => keys.Contains(p.Key, StringComparer.OrdinalIgnoreCase)).Select(p => ParseInt(p.Value))
            .Where(n => n >= min && n <= max).Distinct().ToArray();
        return found is [int number] ? number : null;
    }

    private static long? Peak(List<Table> tables, params string[] names) =>
        tables.SelectMany(t => t.Columns.Select((name, index) => (name, index))
            .Where(c => names.Contains(c.name.Trim(), StringComparer.OrdinalIgnoreCase))
            .SelectMany(c => t.Rows.Where(row => row.Length > c.index).Select(row => PositiveNumber(row[c.index])))).Max();

    private static bool? HeroPresence(ScanResult result, List<(string Key, string Value)> settings)
    {
        string[] keys = ["HeroEnabled", "EnableHero", "AllowHero", "UseHero", "EnableUnionHit", "AllowUnionHit"];
        var flags = settings.Where(p => keys.Contains(p.Key, StringComparer.OrdinalIgnoreCase))
            .Select(p => p.Value.ToUpperInvariant()).ToHashSet();
        if (flags.Overlaps(["1", "TRUE"]) || result.Findings.Any(f => HeroAct.IsMatch(f.Before.TrimStart()))) return true;
        return flags.Overlaps(["0", "FALSE"]) ? false : null;
    }
}
