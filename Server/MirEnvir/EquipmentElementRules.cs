using System.Globalization;

namespace Server.MirEnvir;

/// <summary>只在首次生成装备时抽取一次，不参与克隆、拆分、买回或存档重载。</summary>
public sealed class EquipmentElementRules
{
    public static string PathName => Path.Combine(Settings.ConfigPath, "EquipmentElements.ini");
    public static EquipmentElementRules Current { get; private set; } = new();
    public enum Source { Monster, Command, Script }

    public static IReadOnlyDictionary<ItemType, string> Types { get; } = new Dictionary<ItemType, string>
    {
        [ItemType.Weapon] = "武器", [ItemType.Armour] = "衣服", [ItemType.Helmet] = "头盔",
        [ItemType.Necklace] = "项链", [ItemType.Bracelet] = "手镯", [ItemType.Ring] = "戒指",
        [ItemType.Belt] = "腰带", [ItemType.Boots] = "鞋子", [ItemType.Amulet] = "护身符",
        [ItemType.Stone] = "宝石", [ItemType.Torch] = "照明", [ItemType.Mount] = "坐骑",
        [ItemType.Hat] = "斗笠", [ItemType.Veil] = "面巾", [ItemType.Shield] = "盾牌",
        [ItemType.SoulOrb] = "魂珠", [ItemType.BloodStone] = "血石", [ItemType.Medal] = "勋章",
        [ItemType.Exclusive] = "专属物品"
    };

    public sealed record Selection(int Mask = 0, bool PickOne = false, int MaxPoints = 10,
        int PointChance = 100, int AttributeChance = 100);

    public bool LegacyCombat { get; set; }
    public bool Enabled { get; set; }
    public int MonsterChance { get; set; }
    public int CommandChance { get; set; }
    public int ScriptChance { get; set; }
    public int CriticalPower { get; set; } = 100;
    public int FatalPower { get; set; } = 50;
    public int ReflectPower { get; set; } = 100;
    public Selection All { get; set; } = new();
    public Dictionary<ItemType, Selection> Overrides { get; } = new();

    public static void Load()
    {
        var ini = new InIReader(PathName);
        Current = Read((section, key, fallback) => ini.ReadString(section, key, fallback, false));
    }

    public static EquipmentElementRules Read(Func<string, string, string, string> read)
    {
        bool Flag(string section, string key)
        {
            string value = read(section, key, "").Trim();
            return value == "1" || bool.TryParse(value, out bool enabled) && enabled;
        }
        int Number(string section, string key, int fallback = 0, int min = 0, int max = 100)
        {
            string raw = read(section, key, "");
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) &&
                value >= min && value <= max ? value : fallback;
        }
        Selection Group(string section)
        {
            int mask = 0;
            for (int i = 0; i < 9; ++i)
                if (Flag(section, $"Element{i}")) mask |= 1 << i;
            return new Selection(mask, Flag(section, "PickOne"), Number(section, "MaxPoints", 10, 1),
                Number(section, "PointChance", 100), Number(section, "AttributeChance", 100));
        }
        var rules = new EquipmentElementRules
        {
            Enabled = Flag("General", "Enabled"),
            LegacyCombat = Flag("General", "LegacyCombat"),
            MonsterChance = Number("General", "MonsterChance"),
            CommandChance = Number("General", "CommandChance"),
            ScriptChance = Number("General", "ScriptChance"),
            CriticalPower = Number("General", "CriticalPower", 100, 100, 1000),
            FatalPower = Number("General", "FatalPower", 50, 0, 1000),
            ReflectPower = Number("General", "ReflectPower", 100, 0, 1000),
            All = Group("All")
        };
        foreach (var type in Types.Keys)
            if (Flag(type.ToString(), "Override")) rules.Overrides[type] = Group(type.ToString());
        return rules;
    }

    internal void Apply(UserItem item, Source source)
    {
        if (!Enabled || item?.Info == null || item.Count != 1 || item.Info.StackSize != 1 ||
            !Types.ContainsKey(item.Info.Type)) return;
        Selection group = Overrides.GetValueOrDefault(item.Info.Type, All);
        if (group.Mask == 0 || !Hit(source switch
        {
            Source.Monster => MonsterChance,
            Source.Command => CommandChance,
            Source.Script => ScriptChance,
            _ => 0
        })) return;

        Span<Stat> candidates = stackalloc Stat[9];
        int count = 0;
        for (int id = 0; id < 9; id++)
        {
            if ((group.Mask & (1 << id)) == 0) continue;
            Stat stat = EtElementCatalog.Resolve(id);
            if (stat == Stat.Unknown || item.AddedStats[stat] != 0) continue;
            candidates[count++] = stat;
        }
        if (count == 0) return;
        if (group.PickOne)
        {
            candidates[0] = candidates[Envir.Main.Random.Next(count)];
            count = 1;
        }
        for (int i = 0; i < count; i++)
        {
            if (!Hit(group.AttributeChance)) continue;
            int points = 1;
            while (points < group.MaxPoints && Hit(group.PointChance)) ++points;
            item.AddedStats[candidates[i]] = points;
        }
    }

    private static bool Hit(int chance) => chance >= 100 || chance > 0 && Envir.Main.Random.Next(100) < chance;
}
