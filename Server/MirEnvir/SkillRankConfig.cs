using System.Globalization;
using System.Text;
using Server.MirDatabase;
using Server.MirObjects;
using Field = SkillRankSettings.Field;

namespace Server.MirEnvir;

/// <summary>技能表没有填写的项保留世界库和原有技能代码的计算方式。</summary>
public static class SkillRankConfig
{
    [Flags]
    private enum Options { None = 0, Damage = 1, Cooldown = 2, Distance = 4, Radius = 8, Length = 16 }

    private static Options Supported(Spell spell) => spell switch
    {
        Spell.Slaying or Spell.Thrusting or Spell.HalfMoon or Spell.CrossHalfMoon => Options.Damage,
        Spell.FlamingSword => Options.Damage | Options.Cooldown,
        Spell.LionRoar => Options.Cooldown | Options.Radius,
        Spell.FireBall or Spell.GreatFireBall or Spell.FrostCrunch or Spell.ThunderBolt or Spell.SoulFireBall
            => Options.Damage | Options.Cooldown | Options.Distance,
        Spell.FireBang or Spell.IceStorm => Options.Damage | Options.Cooldown | Options.Distance | Options.Radius,
        Spell.ThunderStorm or Spell.FlameField => Options.Damage | Options.Cooldown | Options.Radius,
        Spell.HellFire or Spell.Lightning => Options.Damage | Options.Cooldown | Options.Length,
        Spell.MassHealing => Options.Cooldown | Options.Distance | Options.Radius,
        _ => Options.None
    };

    private static readonly Dictionary<string, (Field Field, Options Allow, int Minimum, int Maximum)> Keys = new()
    {
        ["额外伤害"] = (Field.Damage, Options.Damage, 0, 10000),
        ["冷却毫秒"] = (Field.Cooldown, Options.Cooldown, 0, 600000),
        ["施法距离"] = (Field.Distance, Options.Distance, 1, 10),
        ["作用半径"] = (Field.Radius, Options.Radius, 0, 3),
        ["直线长度"] = (Field.Length, Options.Length, 1, 10)
    };

    public static IReadOnlyDictionary<Spell, SkillRankSettings> Skills { get; private set; }
        = new Dictionary<Spell, SkillRankSettings>();

    public static void Load(Action<string> report = null)
    {
        string file = Path.Combine(Settings.ConfigPath, "技能分重.ini");
        var result = new Dictionary<Spell, SkillRankSettings>();
        int line = 0;
        void Bad(string reason)
        {
            string message = $"配置报错｜{file}｜第 {Math.Max(1, line)} 行｜{reason}";
            if (report == null) MessageQueue.Instance.Enqueue(message);
            else report(message);
        }

        try
        {
            if (File.Exists(file))
            {
                if (new FileInfo(file).Length > 128 * 1024) Bad("超过 128 KB，整份沿用原设置");
                else Parse(File.ReadLines(file, new UTF8Encoding(false, true)));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            result.Clear();
            Bad(ex is DecoderFallbackException ? "编码不正确，请用 UTF-8，整份沿用原设置" : "文件读不出，整份沿用原设置");
        }
        Skills = result;

        void Parse(IEnumerable<string> lines)
        {
            var sections = new HashSet<Spell>();
            Spell current = Spell.None;
            bool skip = false;
            foreach (string raw in lines)
            {
                line++;
                string text = raw.Trim();
                if (text.Length == 0 || text[0] is ';' or '#') continue;
                if (text[0] == '[')
                {
                    skip = true;
                    if (!text.EndsWith(']') ||
                        !byte.TryParse(text.AsSpan(1, text.Length - 2).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out byte code))
                    {
                        Bad("段名请写 [技能号]，这一段跳过");
                        continue;
                    }
                    current = (Spell)code;
                    if (Supported(current) == Options.None) { Bad($"技能 {code} 不支持分重设置，这一段跳过"); continue; }
                    if (!sections.Add(current)) { Bad($"技能 {code} 重复，保留前一段"); continue; }
                    skip = false;
                    continue;
                }
                if (skip) continue;
                if (current == Spell.None) { Bad("请先写 [技能号]，本行跳过"); continue; }
                int split = text.IndexOf('=');
                if (split < 1) { Bad("请写 项目=初学,一重,二重,三重，本行跳过"); continue; }
                string key = text[..split].Trim();
                if (!Keys.TryGetValue(key, out var spec) || (Supported(current) & spec.Allow) == 0)
                {
                    Bad($"技能 {(byte)current} 不支持「{key}」，本行跳过");
                    continue;
                }
                string[] parts = text[(split + 1)..].Split([',', '，'], StringSplitOptions.TrimEntries);
                int[] values = new int[SkillRankSettings.Ranks];
                bool valid = parts.Length == values.Length;
                for (int i = 0; valid && i < values.Length; i++)
                    valid = int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out values[i]) &&
                        values[i] >= spec.Minimum && values[i] <= spec.Maximum;
                if (!valid)
                {
                    Bad($"{key} 要填 4 个 {spec.Minimum} 到 {spec.Maximum} 的整数，用逗号隔开，本行跳过");
                    continue;
                }
                if (!result.TryGetValue(current, out var rule)) result.Add(current, rule = new SkillRankSettings());
                if (!rule.TryAdd(spec.Field, values)) Bad($"{key} 重复，保留前一项");
            }
        }
    }

    internal static int? Value(UserMagic magic, Field field) =>
        !magic.IsScriptCast && Skills.TryGetValue(magic.Spell, out var rule) ? rule.At(field, magic.Level) : null;

    internal static int? Value(HumanObject actor, UserMagic magic, Field field) =>
        actor is PlayerObject ? Value(magic, field) : null;
}
