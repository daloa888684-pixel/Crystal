namespace Server.MirEnvir;

/// <summary>按物品原说明检查卷轴用途。内部名只用于确认旧库中的两条已知记录。</summary>
public static class RepairScrollChecks
{
    private const string OriginalTip = "Repairs equipped weapons durability to maximum.";
    private enum Repair { None, Weapon, Full }

    private static Repair Description(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Repair.None;
        text = text.Trim();
        if (text.Equals(OriginalTip, StringComparison.OrdinalIgnoreCase)) return Repair.Full;
        if (!text.Contains("武器")) return Repair.None;
        // 按分句认肯定说明，既跳过「不能修满武器」，也不漏掉「修满武器，不降低上限」。
        Repair result = Repair.None;
        foreach (string part in text.Split(new[] { '，', '。', '；', ',', ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!part.Contains("武器") || part.Contains('不') || part.Contains("无法") || part.Contains("禁止")) continue;
            string value = part.Replace("装备中的", "").Replace("当前装备的", "").Replace("武器的", "武器")
                .Replace("持久", "耐久").Replace("耐久度", "耐久");
            if (value.Contains("修满武器") || value.Contains("完全修复武器") || value.Contains("武器耐久修满") ||
                value.Contains("武器耐久修复到最大") || value.Contains("武器耐久恢复到最大")) return Repair.Full;
            if (value.Contains("修复武器") || value.Contains("修理武器")) result = Repair.Weapon;
        }
        return result;
    }

    public static bool DescribesRepair(string text) => Description(text) != Repair.None;

    public static string Conflict(ItemInfo item)
    {
        if (item.Type != ItemType.Scroll || item.Shape == 5) return "";
        return Description(item.ToolTip) switch
        {
            Repair.Full => $"说明是修满武器，当前用途 {item.Shape}，应核对用途 5。",
            Repair.Weapon when item.Shape != 4 => $"说明是修理武器，当前用途 {item.Shape}，请核对普通修理用途 4 或修满用途 5。",
            _ => ""
        };
    }

    public static void Check(IReadOnlyCollection<ItemInfo> items, Action<ItemInfo, string> report)
    {
        foreach (ItemInfo item in items)
        {
            string reason = Conflict(item);
            if (reason.Length == 0) continue;
            string where = $"数据检查｜Server.MirDB 物品编号 {item.Index} {item.Name}，";
            if (item.Index is 707 or 708 && item.Shape == 0 &&
                (item.Name == $"战神油[{item.Index}]" || item.Name == (item.Index == 707 ? "WarGodOil" : "[H]WarGodOil")) &&
                item.ToolTip == OriginalTip && items.Count(i => i.Index == item.Index) == 1 &&
                items.Count(i => string.Equals(i.Name?.Replace(" ", ""), item.Name, StringComparison.OrdinalIgnoreCase)) == 1)
            {
                item.Shape = 5;
                report(item, where + "旧库说明是修满武器，已在内存中将用途 0 改为用途 5。");
            }
            else report(item, where + reason + "保留原值，核对前不能使用。");
        }
    }

    internal static void Check(IReadOnlyCollection<ItemInfo> items) =>
        Check(items, (_, text) => MessageQueue.Instance.StartupWarning(text));
}
