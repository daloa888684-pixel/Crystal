using System.Globalization;
using Source = Server.MirEnvir.EquipmentElementRules.Source;

namespace Server.MirEnvir;

/// <summary>生成装备时才执行。未启用、来源为零或未配置的部位继续走原模板。</summary>
public sealed class EquipmentQualityTables
{
    public static string PathName => Path.Combine(Settings.ConfigPath, "EquipmentQualityTables.ini");
    public static EquipmentQualityTables Current { get; private set; } = new();

    public sealed record Part(string Key, string Label, ItemType[] Types, bool ByIndex = false);
    public sealed record Column(string Key, string Label, Stat Attribute);
    public sealed record Chance(int MaxPoints = 1, int PointChance = 0, int AttributeChance = 0);
    public sealed class Table
    {
        public bool Enabled;
        public HashSet<int> Items = new();
        public Dictionary<string, Chance> Rows = new();
    }

    public static readonly Part[] Parts =
    [
        new("Weapon", "武器类", [ItemType.Weapon]),
        new("Armour", "衣服类", [ItemType.Armour]),
        new("Necklace", "项链类", [ItemType.Necklace]),
        new("Jewellery", "项链手镯", [ItemType.Necklace, ItemType.Bracelet], true),
        new("Bracelet", "手镯类", [ItemType.Bracelet]),
        new("Ring", "戒指类", [ItemType.Ring]),
        new("OtherRing", "指定戒指", [ItemType.Ring], true),
        new("Helmet", "头盔类", [ItemType.Helmet]),
        new("BootsBelt", "鞋子、腰带类", [ItemType.Boots, ItemType.Belt]),
        new("Shield", "盾牌类", [ItemType.Shield]),
        new("Mount", "马牌类", [ItemType.Mount]),
        new("MysteryRing", "神秘戒指", [ItemType.Ring], true),
        new("MysteryBracelet", "神秘手镯", [ItemType.Bracelet], true),
        new("MysteryHelmet", "神秘头盔", [ItemType.Helmet], true)
    ];

    private static readonly Column[] All =
    [
        new("DC", "攻击", Stat.MaxDC), new("SC", "道术", Stat.MaxSC),
        new("MC", "魔法", Stat.MaxMC), new("AC", "防御", Stat.MaxAC),
        new("MAC", "魔御", Stat.MaxMAC), new("Speed", "攻击速度", Stat.AttackSpeed),
        new("Luck", "幸运", Stat.Luck), new("Durability", "持久", Stat.Unknown)
    ];

    public static IEnumerable<Column> Columns(Part part) => All.Where(c => c.Key switch
    {
        "Speed" => part.Key == "Weapon",
        "Luck" => part.Key == "Necklace",
        "AC" => part.Key != "Weapon",
        "MAC" => part.Key is not ("Weapon" or "Necklace"),
        _ => true
    });

    public bool Enabled;
    public int MonsterChance, CommandChance, ScriptChance;
    public Dictionary<string, Table> Tables { get; } = new();

    public static void Load()
    {
        try
        {
            var ini = new InIReader(PathName);
            Current = Read((section, key, fallback) => ini.ReadString(section, key, fallback, false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or FormatException)
        {
            MessageQueue.Instance.Enqueue($"极品机率表读取失败，沿用之前的规则。{ex.Message}");
        }
    }

    public static EquipmentQualityTables Read(Func<string, string, string, string> read)
    {
        int Number(string section, string key, int min = 0, int max = 100)
        {
            string raw = read(section, key, min.ToString(CultureInfo.InvariantCulture)).Trim();
            return int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                && value >= min && value <= max ? value :
                throw new FormatException($"[{section}] {key} 要求 {min} 至 {max} 的整数。");
        }
        bool On(string section) => read(section, "Enabled", "0").Trim().ToUpperInvariant() switch
        {
            "1" or "TRUE" => true, "0" or "FALSE" => false,
            _ => throw new FormatException($"[{section}] Enabled 只能填 0 或 1。")
        };
        var config = new EquipmentQualityTables
        {
            Enabled = On("General"), MonsterChance = Number("General", "MonsterChance"),
            CommandChance = Number("General", "CommandChance"), ScriptChance = Number("General", "ScriptChance")
        };
        HashSet<int> assigned = new();
        foreach (var part in Parts)
        {
            string k = part.Key;
            var table = new Table { Enabled = On(k) };
            if (part.ByIndex)
            {
                string names = read(k, "Items", "").Trim();
                if (names.Length != 0)
                    foreach (var item in names.Split(new[] { ',', '，' }, StringSplitOptions.TrimEntries))
                    {
                        if (!int.TryParse(item, NumberStyles.None, CultureInfo.InvariantCulture, out int id) ||
                            id <= 0 || !table.Items.Add(id) || table.Enabled && !assigned.Add(id))
                            throw new FormatException($"[{k}] 物品编号必须为正整数，同一编号不能重复启用。");
                    }
                if (table.Enabled && table.Items.Count == 0)
                    throw new FormatException($"[{k}] 启用前请填物品编号。");
            }
            foreach (var column in Columns(part))
            {
                string prefix = column.Key;
                table.Rows.Add(prefix, new Chance(Number(k, prefix + "Max", 1, 100),
                    Number(k, prefix + "PointChance"), Number(k, prefix + "Chance")));
            }
            config.Tables.Add(k, table);
        }
        return config;
    }

    // 返回 true 表示本次已按独立表结算，包括未抽中，禁止再抽一次旧模板。
    internal bool Apply(UserItem item, Source source, bool keepCurrentDurability = false, HashSet<Stat> specified = null)
    {
        if (!Enabled || item.Info.StackSize != 1) return false;
        int chance = source switch
        {
            Source.Monster => MonsterChance, Source.Command => CommandChance,
            Source.Script => ScriptChance, _ => 0
        };
        if (chance == 0) return false;
        Part selected = null;
        foreach (var part in Parts)
        {
            var rule = Tables[part.Key];
            if (!rule.Enabled || !part.Types.Contains(item.Info.Type)) continue;
            if (part.ByIndex)
            {
                if (!rule.Items.Contains(item.ItemIndex)) continue;
                selected = part;
                break;
            }
            selected = part;
        }
        if (selected == null) return false;
        if (!Hit(chance)) return true;
        foreach (var column in Columns(selected))
        {
            var rule = Tables[selected.Key].Rows[column.Key];
            if (!Hit(rule.AttributeChance)) continue;
            int points = 1;
            while (points < rule.MaxPoints && Hit(rule.PointChance)) points++;
            if (column.Attribute == Stat.Unknown)
            {
                if (item.MaxDura == 0) continue;
                int gain = Math.Min(points * 1000, ushort.MaxValue - item.MaxDura);
                item.MaxDura += (ushort)gain;
                if (!keepCurrentDurability)
                    item.CurrentDura = (ushort)Math.Min(item.MaxDura, item.CurrentDura + gain);
            }
            else if (specified?.Contains(column.Attribute) != true && item.AddedStats[column.Attribute] == 0)
                item.AddedStats[column.Attribute] = points;
        }
        return true;
    }

    private static bool Hit(int chance) => chance >= 100 || chance > 0 && Envir.Main.Random.Next(100) < chance;
}
