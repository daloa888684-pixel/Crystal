namespace Server.MirEnvir;

public static class MonsterLevelDisplayRules
{
    private const string Section = "MonsterLevelDisplay";
    public const string DefaultTuningLabel = "默认值待调";
    public const string DefaultFormat = "{name}（{level}级）";
    public const int MaxFormatLength = 80;

    public sealed record Options(bool Enabled, string Format);

    public static Options Saved { get; private set; } = new(false, DefaultFormat);
    internal static string ActiveFormat { get; private set; } = string.Empty;

    internal static void Load(InIReader reader)
    {
        string format = reader.ReadString(Section, "Format", DefaultFormat, false).Trim();
        Saved = new Options(reader.ReadBoolean(Section, "Enabled", false), IsValidFormat(format) ? format : DefaultFormat);
        ActiveFormat = Saved.Enabled ? Saved.Format : string.Empty;
    }

    internal static void Save(InIReader reader)
    {
        reader.Write(Section, "Tuning", DefaultTuningLabel);
        reader.Write(Section, "Enabled", Saved.Enabled);
        reader.Write(Section, "Format", Saved.Format);
    }

    public static void Update(Options options)
    {
        string format = options.Format.Trim();
        if (!IsValidFormat(format))
            throw new InvalidOperationException("请输入包含 {name} 和 {level} 的格式，最多 80 字。");
        Settings.ApplySetup(() => Saved = options with { Format = format });
    }

    private static bool IsValidFormat(string format) =>
        format.Length <= MaxFormatLength &&
        format.Contains("{name}", StringComparison.Ordinal) &&
        format.Contains("{level}", StringComparison.Ordinal) &&
        !format.Any(ch => ch is '=' or ';' or '#' || char.IsControl(ch));
}
