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

    public static void Use(WeaponUpgradeRules rules)
    {
        if (rules.MaxPoints is < 0 or > 65535 || rules.ExpireDays is < 0 or > 3650)
            throw new ArgumentException("最高点数须为 0 至 65535，过期天数须为 0 至 3650。");
        foreach (var (name, rate) in rules.Entries())
        {
            if (rate.Success is < 0 or > 100 || rate.Two is < 0 or > 100 || rate.Three is < 0 or > 100 ||
                rate.Two + rate.Three > 100)
                throw new ArgumentException($"{name} 的机率须在 0 至 100 之间，二点和三点机率合计不能超过 100%。");
        }
        Current = rules;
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
            var rate = new Rate(ini.ReadBoolean(group, "Enabled", false, false),
                Value(group, "Success", 100), Value(group, "Two", 100), Value(group, "Three", 100));
            if (rate.Two + rate.Three > 100)
                ini.ReportInvalid(group, "Three", "二点和三点机率合计不能超过 100%，武器升级沿用上一次有效规则");
            return rate;
        }
        var rule = new WeaponUpgradeRules(Value("Weapon", "MaxPoints", 65535), Value("Weapon", "ExpireDays", 3650),
            Read("UpgradeDC"), Read("UpgradeSC"), Read("UpgradeMC"));
        if (ini.ErrorCount == before) Use(rule);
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
        if (!Settings.RefineFailureBreakWeapon || string.IsNullOrWhiteSpace(Settings.RefineProtectionItem)) return true;
        if (!countValid) return false;
        item = Material(world, true);
        return item != null;
    }

    internal void Write(InIReader ini)
    {
        ini.Write("Weapon", "Tuning", "默认值待调");
        ini.Write("Weapon", "MaxPoints", MaxPoints);
        ini.Write("Weapon", "ExpireDays", ExpireDays);
        foreach (var (group, rate) in Entries())
        {
            ini.Write(group, "Enabled", rate.Enabled);
            ini.Write(group, "Success", rate.Success);
            ini.Write(group, "Two", rate.Two);
            ini.Write(group, "Three", rate.Three);
        }
    }

    // 一次付费只生成一份规则记录，试炼前重新开服或调整机率不重抽旧单。
    internal sealed record Pending(int MaxPoints, DateTime? DeadlineUtc, Rate Roll);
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
        DateTime? deadline = ExpireDays == 0 ? null :
            utc.AddMinutes(Math.Max(0, Settings.RefineTime)).AddDays(ExpireDays);
        var pending = new Pending(MaxPoints, deadline, rate);
        ItemInstanceStore.Set(item, ItemInstanceStore.Read(item) with { Upgrade = pending });
    }

    internal static Pending Read(UserItem item) =>
        item.Info.Type == ItemType.Weapon ? ItemInstanceStore.Read(item).Upgrade : null;

    internal static void Clear(UserItem item)
    {
        ItemInstanceStore.Set(item, ItemInstanceStore.Read(item) with { Upgrade = null });
    }
}