using System.Globalization;
using Server.MirObjects;

namespace Server.MirEnvir;

/// <summary>武器专属规则。没有勾选独立机率时，材料公式与原有暴击继续生效。</summary>
public sealed record WeaponUpgradeRules(int MaxPoints, int ExpireDays,
    WeaponUpgradeRules.Rate DC, WeaponUpgradeRules.Rate SC, WeaponUpgradeRules.Rate MC)
{
    public sealed record Rate(bool Enabled = false, int Success = 0, int Two = 0, int Three = 0)
    {
        public int Points(int roll) => roll < Three ? 3 : roll < Three + Two ? 2 : 1;
    }

    public static WeaponUpgradeRules Default { get; } = new(0, 0, new(), new(), new());
    public static WeaponUpgradeRules Current { get; private set; } = Default;

    internal static readonly object Sync = new();
    public static void Use(WeaponUpgradeRules rules)
    {
        Validate(rules);
        Current = rules;
    }

    public static void Validate(WeaponUpgradeRules rules)
    {
        if (rules.MaxPoints is < 0 or > 65535 || rules.ExpireDays is < 0 or > 3650)
            throw new ArgumentException("最高点数须为 0 至 65535，过期天数须为 0 至 3650。");
        foreach (var (name, rate) in rules.Entries())
        {
            if (rate.Success is < 0 or > 100 || rate.Two is < 0 or > 100 || rate.Three is < 0 or > 100 ||
                rate.Two + rate.Three > 100)
                throw new ArgumentException($"{name} 的机率须在 0 至 100 之间，二点和三点机率合计不能超过 100%。");
        }
    }

    private IEnumerable<(string Name, Rate Value)> Entries()
    {
        yield return ("UpgradeDC", DC);
        yield return ("UpgradeSC", SC);
        yield return ("UpgradeMC", MC);
    }

    private static InIReader source;
    private static bool countValid = true;

    internal static void Load(InIReader ini, bool protectionCountValid)
    {
        countValid = protectionCountValid;
        source = ini;
        int before = ini.ErrorCount;
        int Value(string group, string key, int max) => ini.ReadBoundedInt(group, key, 0, 0, max, false);
        Rate Read(string group)
        {
            int oldErrors = ini.ErrorCount;
            var rate = new Rate(ini.ReadBoolean(group, "Enabled", false, false),
                Value(group, "Success", 100), Value(group, "Two", 100), Value(group, "Three", 100));
            if (ini.ErrorCount == oldErrors && rate.Two + rate.Three > 100)
                ini.ReportInvalid(group, "Three", "二点和三点机率合计不能超过 100%，武器升级沿用上一次有效规则");
            return rate;
        }
        var rule = new WeaponUpgradeRules(Value("Weapon", "MaxPoints", 65535), Value("Weapon", "ExpireDays", 3650),
            Read("UpgradeDC"), Read("UpgradeSC"), Read("UpgradeMC"));
        if (ini.ErrorCount == before) Use(rule);
    }

    public static void ValidateName(Envir world, string name, string title)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException($"{title}名称不能为空。");
        if (world?.ItemInfoList is not { Count: > 0 }) return; // 未开服无库时由开服检查
        if (world.GetItemInfo(name, out int matches) == null)
            throw new ArgumentException(matches > 1 ? $"{title}「{name}」重名，请用唯一内部名。" : $"未找到{title}「{name}」。");
    }

    internal static ItemInfo Material(Envir world, bool protection)
    {
        string name = protection ? Settings.RefineProtectionItem : Settings.RefineOreName;
        if (protection && string.IsNullOrWhiteSpace(name)) return null;
        var info = world.GetItemInfo(name, out int matches);
        if (info == null)
            source?.ReportInvalid(protection ? "Config" : "Ore", protection ? "ProtectionItem" : "OreName",
                matches > 1 ? $"物品「{name}」重名，请填写唯一内部名" : $"找不到物品「{name}」");
        return info;
    }

    internal static bool TryProtection(Envir world, out ItemInfo item)
    {
        item = null;
        if (!Settings.RefineFailureBreakWeapon) return true;
        if (!countValid) return false;
        if (string.IsNullOrWhiteSpace(Settings.RefineProtectionItem)) return true;
        item = Material(world, true);
        return item != null;
    }

    public IEnumerable<(string Section, string Key, string Value)> Fields()
    {
        yield return ("Weapon", "Tuning", "默认值待调");
        yield return ("Weapon", "MaxPoints", MaxPoints.ToString(CultureInfo.InvariantCulture));
        yield return ("Weapon", "ExpireDays", ExpireDays.ToString(CultureInfo.InvariantCulture));
        foreach (var (group, rate) in Entries())
        {
            yield return (group, "Enabled", rate.Enabled.ToString());
            yield return (group, "Success", rate.Success.ToString(CultureInfo.InvariantCulture));
            yield return (group, "Two", rate.Two.ToString(CultureInfo.InvariantCulture));
            yield return (group, "Three", rate.Three.ToString(CultureInfo.InvariantCulture));
        }
    }

    internal void Write(InIReader ini)
    {
        foreach (var (group, key, value) in Fields()) ini.Write(group, key, value);
    }

    // 一次付费只生成一份规则记录，试炼前重新开服或调整机率不重抽旧单。
    internal sealed record Pending(int Stamp, int OldChance, int MaxPoints, DateTime? ReadyUtc, DateTime? DeadlineUtc, Rate Roll);
    // 旧公式整数只在正常百分比附近。带附加规则的订单在物品原字段留关联号，防止错配旧账号档时退回普通公式。
    private const int StampLimit = -1_000_000_000;
    internal static int Room(UserItem item, int max)
    {
        if (max == 0) return int.MaxValue;
        long applied = Math.Max(0L, item.AddedStats[Stat.MaxDC]) +
            Math.Max(0L, item.AddedStats[Stat.MaxSC]) + Math.Max(0L, item.AddedStats[Stat.MaxMC]);
        return (int)Math.Max(0L, max - applied);
    }

    internal void Submit(UserItem item, DateTime utc)
    {
        if (item.Info.Type != ItemType.Weapon) return;
        Rate rate = item.RefinedValue switch
        {
            RefinedValue.DC => DC,
            RefinedValue.SC => SC,
            RefinedValue.MC => MC,
            _ => null
        };
        if (rate?.Enabled != true) rate = null;
        if (rate == null && MaxPoints == 0 && ExpireDays == 0) return;
        if (rate != null) item.RefineAdded = 1;
        DateTime? ready = ExpireDays == 0 ? null : utc.AddMinutes(Settings.RefineTime);
        var pending = new Pending(Random.Shared.Next(int.MinValue, StampLimit), item.RefineSuccessChance, MaxPoints,
            ready, ready?.AddDays(ExpireDays), rate);
        item.RefineSuccessChance = pending.Stamp;
        ItemInstanceStore.Set(item, ItemInstanceStore.Read(item) with { Upgrade = pending });
    }

    internal static bool TryRead(UserItem item, out Pending pending)
    {
        pending = null;
        if (item.Info.Type != ItemType.Weapon || item.RefineSuccessChance >= StampLimit) return true;
        var record = ItemInstanceStore.Read(item).Upgrade;
        if (record != null && record.Stamp == item.RefineSuccessChance && record.MaxPoints is >= 0 and <= 65535 &&
            record.ReadyUtc.HasValue == record.DeadlineUtc.HasValue &&
            (!record.ReadyUtc.HasValue || record.ReadyUtc < record.DeadlineUtc) &&
            (record.Roll == null || record.Roll is { Enabled: true, Success: >= 0 and <= 100, Two: >= 0 and <= 100, Three: >= 0 and <= 100 }
                && record.Roll.Two + record.Roll.Three <= 100))
        {
            pending = record;
            return true;
        }
        MessageQueue.Instance.Enqueue($"武器升级存档不匹配｜Server.MirItemDetails.json｜物品编号 {item.UniqueID}，请核对同批账号存档与物品详情。原武器与升级状态保留。");
        return false;
    }

    internal static void Clear(UserItem item)
    {
        ItemInstanceStore.Set(item, ItemInstanceStore.Read(item) with { Upgrade = null });
    }
}