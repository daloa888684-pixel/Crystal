/// <summary>只在配置过的技能上使用。各组依次是初学、一重、二重、三重。</summary>
public sealed class SkillRankSettings
{
    public const int Ranks = 4;
    public enum Field : byte { Damage, Cooldown, Distance, Radius, Length }

    private readonly int[][] _values = new int[5][];

    public int? At(Field field, byte level) => _values[(int)field]?[Math.Min((int)level, Ranks - 1)];

    public bool TryAdd(Field field, int[] values)
    {
        if (values.Length != Ranks || _values[(int)field] != null) return false;
        _values[(int)field] = values;
        return true;
    }

    // 放在角色信息的可选尾部，不改变连续的 ClientMagic 记录和旧客户端读取的字段。
    public static void Write(BinaryWriter writer, IReadOnlyDictionary<Spell, SkillRankSettings> skills)
    {
        writer.Write(checked((byte)(skills?.Count ?? 0)));
        if (skills == null) return;
        foreach (var (spell, rule) in skills)
        {
            writer.Write((byte)spell);
            int mask = 0;
            for (int i = 0; i < rule._values.Length; i++)
                if (rule._values[i] != null) mask |= 1 << i;
            writer.Write((byte)mask);
            foreach (int[] values in rule._values)
                if (values != null)
                    foreach (int value in values) writer.Write(value);
        }
    }

    public static IReadOnlyDictionary<Spell, SkillRankSettings> Read(BinaryReader reader)
    {
        if (reader.BaseStream.Position >= reader.BaseStream.Length) return null;
        int count = reader.ReadByte();
        if (count == 0) return null;
        var skills = new Dictionary<Spell, SkillRankSettings>(count);
        for (int n = 0; n < count; n++)
        {
            var spell = (Spell)reader.ReadByte();
            var rule = new SkillRankSettings();
            int mask = reader.ReadByte();
            if (mask >= 1 << rule._values.Length) throw new InvalidDataException("未知技能分重字段");
            for (int i = 0; i < rule._values.Length; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                int[] values = rule._values[i] = new int[Ranks];
                for (int j = 0; j < Ranks; j++) values[j] = reader.ReadInt32();
            }
            skills.Add(spell, rule);
        }
        return skills;
    }
}
