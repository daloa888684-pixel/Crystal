// SPDX-License-Identifier: GPL-3.0-only
namespace GomImportCheck.Import;

// 学招、删招、技能书、脚本和技能表共用。只有名字能落到唯一技能上时才返回编号。
internal sealed class SkillNames
{
    private readonly Dictionary<string, Spell> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<Spell> _available;

    // 客户端中文说明的首行与服务端 Magics.txt 叫法不同，依据同一 Spell 对照。
    private static readonly (Spell Spell, string Name)[] ClientNames =
    [
        (Spell.Rage, "狂暴"),
        (Spell.CrossHalfMoon, "狂风斩"),
        (Spell.Entrapment, "捕蝇剑"),
        (Spell.ImmortalSkin, "不灭护体"),
        (Spell.Fury, "嗜血"),
        (Spell.BladeAvalanche, "空破闪"),
        (Spell.MagicShield, "魔法护盾"),
        (Spell.FlameDisruptor, "灭天火"),
        (Spell.Vampirism, "噬血术"),
        (Spell.MeteorStrike, "流星打击"),
        (Spell.IceThrust, "冰刺术"),
        (Spell.MagicBooster, "魔力强化"),
        (Spell.StormEscape, "风暴逃脱"),
        (Spell.SoulShield, "灵魂护盾"),
        (Spell.BlessedArmour, "祝福铠甲"),
        (Spell.MassHiding, "群体隐身术"),
        (Spell.UltimateEnhancer, "终极强化"),
        (Spell.SummonHolyDeva, "召唤圣灵"),
        (Spell.PoisonCloud, "毒雾"),
        (Spell.EnergyShield, "能量护盾"),
        (Spell.Plague, "瘟疫术"),
        (Spell.HealingCircle, "阴阳五行阵"),
        (Spell.PetEnhancer, "宠物强化"),
    ];

    public SkillNames(IEnumerable<Spell>? available = null)
    {
        _available = available?.ToHashSet() ?? [];
        foreach (string line in Engine.Source("Magics.txt").Split('\n'))
        {
            if (line.StartsWith('#') || line.Trim().Split('\t') is not [var code, var name]) continue;
            // 底板数据库沿用旧拼法，但 GIVESKILL / REMOVESKILL 只认枚举。
            string id = code == "UltimateEnchancer" ? nameof(Spell.UltimateEnhancer) : code;
            if (!Enum.TryParse(id, true, out Spell spell) || !Enum.IsDefined(spell) || spell == Spell.None) continue;
            if (available == null) _available.Add(spell);
            Register(code, spell);
            Register(spell.ToString(), spell);
            Register(name, spell);
        }
        foreach (var (spell, name) in ClientNames) Register(name, spell);
    }

    public void Register(string name, Spell spell)
    {
        if (spell == Spell.None || !Enum.IsDefined(spell) || !_available.Contains(spell)) return;
        string key = ReferenceNames.Key(name);
        if (key.Length == 0 || key.All(char.IsDigit)) return;
        if (!_names.TryAdd(key, spell) && _names[key] != spell) _names[key] = Spell.None;
    }

    public void ReadServer(string? server)
    {
        if (string.IsNullOrEmpty(server)) return;
        string path = Path.Combine(server, "Localization", "Chinese", "Magics.txt");
        if (!File.Exists(path)) return;
        foreach (string line in File.ReadLines(path))
            if (!line.StartsWith('#') && line.Trim().Split('\t') is [var code, var name] &&
                Resolve(code, out _) is var spell && spell != Spell.None)
                Register(name, spell);
    }

    internal const string Unmatched = "底板没有能按名字确认的技能";

    internal static Spell EtReferenceAlias(string name) => ReferenceNames.Key(name.Trim('"')) switch
    {
        "解毒术" => Spell.Purification,
        "擒龙手" => Spell.Entrapment,
        _ => Spell.None,
    };

    public Spell Resolve(string name, out string issue, bool conversionAliases = false)
    {
        if (name.Length >= 2 && name[0] == '"' && name[^1] == '"') name = name[1..^1];
        string key = ReferenceNames.Key(name);
        bool found = _names.TryGetValue(key, out var spell);
        if (!found && conversionAliases)
        {
            var alias = EtReferenceAlias(key);
            if (alias != Spell.None && _available.Contains(alias))
            {
                found = true;
                spell = alias;
            }
        }
        issue = found ? spell == Spell.None ? "名字对应多个技能，请核对底板" : "" :
            key.Length > 0 && key.All(char.IsDigit) ? "只有编号，不能按名字确认技能" : Unmatched;
        return found ? spell : Spell.None;
    }
}
