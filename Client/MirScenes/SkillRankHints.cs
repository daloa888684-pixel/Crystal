using Field = SkillRankSettings.Field;

namespace Client.MirScenes;

internal static class SkillRankHints
{
    public static void Apply(ClientMagic magic, IReadOnlyDictionary<Spell, SkillRankSettings> skills)
    {
        magic.RankSettings = skills?.GetValueOrDefault(magic.Spell);
        if (magic.RankSettings?.At(Field.Distance, magic.Level) is int distance)
            magic.Range = (byte)distance;
    }

    public static string Cooldown(ClientMagic magic) =>
        magic.RankSettings?.At(Field.Cooldown, magic.Level) != null
            ? $"{magic.Delay} 毫秒"
            : Functions.PrintTimeSpanFromMilliSeconds(magic.Delay);

    // 两个窗口共用同一组数字。技能条已经单列冷却，不要再重复一行。
    public static string Details(ClientMagic magic, bool showCooldown)
    {
        if (magic.RankSettings is not { } rule) return "";
        string hint = "";
        if (rule.At(Field.Damage, magic.Level) is int damage) hint += $"\n本重额外伤害 +{damage}";
        if (showCooldown && rule.At(Field.Cooldown, magic.Level) != null) hint += $"\n技能冷却 {Cooldown(magic)}";
        if (rule.At(Field.Distance, magic.Level) != null) hint += $"\n施法距离 {magic.Range} 格";
        if (rule.At(Field.Radius, magic.Level) is int radius)
        {
            int width = 2 * radius + 1;
            hint += $"\n作用范围 {width}×{width} 格";
        }
        if (rule.At(Field.Length, magic.Level) is int length) hint += $"\n直线长度 {length} 格";
        return hint;
    }
}
