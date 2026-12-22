using System.Text.Json;

namespace Server.MirEnvir;

public static class EquipmentQualityRates
{
    public static IReadOnlyList<(ItemType Type, string Label)> Types { get; } = Array.AsReadOnly(new[]
    {
        (ItemType.Weapon, "武器"), (ItemType.Armour, "衣服"), (ItemType.Helmet, "头盔"),
        (ItemType.Necklace, "项链"), (ItemType.Bracelet, "手镯"), (ItemType.Ring, "戒指"),
        (ItemType.Belt, "腰带"), (ItemType.Boots, "鞋子"), (ItemType.Amulet, "护身符"),
        (ItemType.Mount, "坐骑"), (ItemType.Shield, "盾牌"), (ItemType.Hat, "斗笠"),
        (ItemType.Veil, "面巾"), (ItemType.SoulOrb, "魂珠"), (ItemType.BloodStone, "血石"),
        (ItemType.Medal, "勋章")
    });

    private static readonly object fileLock = new();
    private static volatile Dictionary<ItemType, int> rates = new();
    private static string ConfigFile => Path.Combine(Settings.ConfigPath, "EquipmentQuality.json");

    public static IReadOnlyDictionary<ItemType, int> Read() => new Dictionary<ItemType, int>(rates);

    public static void Load()
    {
        lock (fileLock)
        {
            try
            {
                var loaded = File.Exists(ConfigFile)
                    ? JsonSerializer.Deserialize<Dictionary<ItemType, int>>(File.ReadAllText(ConfigFile)) : new();
                Validate(loaded);
                rates = loaded;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            {
                MessageQueue.Instance.Enqueue($"极品概率读取失败，沿用当前设置：{ex.Message}");
            }
        }
    }

    public static void Save(Dictionary<ItemType, int> update)
    {
        Validate(update);
        lock (fileLock)
        {
            Directory.CreateDirectory(Settings.ConfigPath);
            string staging = ConfigFile + ".tmp";
            var snapshot = new Dictionary<ItemType, int>(update);
            File.WriteAllText(staging, JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(staging, ConfigFile, true);
            rates = snapshot;
        }
    }

    private static void Validate(Dictionary<ItemType, int> snapshot)
    {
        if (snapshot == null || snapshot.Any(pair => pair.Value is < 0 or > 100 || !Types.Any(entry => entry.Type == pair.Key)))
            throw new ArgumentException("装备类型必须来自概率表，概率为 0 到 100 的整数。");
    }

    internal static bool ApplyOverride(Envir world, UserItem item, RandomItemStat stats)
    {
        if (!rates.TryGetValue(item.Info.Type, out int chance)) return false;
        if (chance == 0 || world.Random.Next(100) >= chance) return true;

        var options = new (Stat Stat, byte Chance, byte Maximum, byte Tail)[]
        {
            (Stat.MaxAC, stats.MaxAcChance, stats.MaxAcMaxStat, stats.MaxAcStatChance),
            (Stat.MaxMAC, stats.MaxMacChance, stats.MaxMacMaxStat, stats.MaxMacStatChance),
            (Stat.MaxDC, stats.MaxDcChance, stats.MaxDcMaxStat, stats.MaxDcStatChance),
            (Stat.MaxMC, stats.MaxMcChance, stats.MaxMcMaxStat, stats.MaxMcStatChance),
            (Stat.MaxSC, stats.MaxScChance, stats.MaxScMaxStat, stats.MaxScStatChance),
            (Stat.Accuracy, stats.AccuracyChance, stats.AccuracyMaxStat, stats.AccuracyStatChance),
            (Stat.Agility, stats.AgilityChance, stats.AgilityMaxStat, stats.AgilityStatChance),
            (Stat.HP, stats.HpChance, stats.HpMaxStat, stats.HpStatChance),
            (Stat.MP, stats.MpChance, stats.MpMaxStat, stats.MpStatChance),
            (Stat.Strong, stats.StrongChance, stats.StrongMaxStat, stats.StrongStatChance),
            (Stat.MagicResist, stats.MagicResistChance, stats.MagicResistMaxStat, stats.MagicResistStatChance),
            (Stat.PoisonResist, stats.PoisonResistChance, stats.PoisonResistMaxStat, stats.PoisonResistStatChance),
            (Stat.HealthRecovery, stats.HpRecovChance, stats.HpRecovMaxStat, stats.HpRecovStatChance),
            (Stat.SpellRecovery, stats.MpRecovChance, stats.MpRecovMaxStat, stats.MpRecovStatChance),
            (Stat.PoisonRecovery, stats.PoisonRecovChance, stats.PoisonRecovMaxStat, stats.PoisonRecovStatChance),
            (Stat.CriticalRate, stats.CriticalRateChance, stats.CriticalRateMaxStat, stats.CriticalRateStatChance),
            (Stat.CriticalDamage, stats.CriticalDamageChance, stats.CriticalDamageMaxStat, stats.CriticalDamageStatChance),
            (Stat.Freezing, stats.FreezeChance, stats.FreezeMaxStat, stats.FreezeStatChance),
            (Stat.PoisonAttack, stats.PoisonAttackChance, stats.PoisonAttackMaxStat, stats.PoisonAttackStatChance),
            (Stat.AttackSpeed, stats.AttackSpeedChance, stats.AttackSpeedMaxStat, stats.AttackSpeedStatChance),
            (Stat.Luck, stats.LuckChance, stats.LuckMaxStat, stats.LuckStatChance),
        };

        var eligible = options.Where(option => option.Chance > 0 && option.Maximum > 0).ToArray();
        if (eligible.Length == 0) return true;
        var picked = eligible[world.Random.Next(eligible.Length)];
        int value = world.RandomomRange(picked.Maximum - 1, Math.Max(1, (int)picked.Tail)) + 1;
        item.AddedStats[picked.Stat] = value;
        return true;
    }
}
