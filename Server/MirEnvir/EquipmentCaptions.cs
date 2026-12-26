using Server.MirObjects;

namespace Server.MirEnvir;

/// <summary>只在下发时生成显示名。保存、脚本查询和属性计算始终使用原始装备。</summary>
public sealed class EquipmentCaptions
{
    public static EquipmentCaptions Current { get; private set; } = new();
    public int Mode { get; private init; }
    private readonly string[] _names = new string[17];
    private static readonly string[] Keys = { "MaxAC", "MaxMAC", "MaxDC", "MaxMC", "MaxSC", "HP", "MP", "Free1", "Free2", "Free3", "Free4", "Free5", "Free6", "Free7", "Free8", "Free9", "Free10" };

    public static bool IsValid(string text) => text != null && text.Length <= 16 &&
        !text.Any(c => char.IsControl(c) || c is ';' or '=' or '[' or ']');

    internal static void Load(Func<string, string> read)
    {
        int.TryParse(read("DisplayMode"), out int mode);
        var updated = new EquipmentCaptions { Mode = mode is 1 or 2 ? mode : 0 };
        for (int i = 0; i < Keys.Length; ++i)
        {
            string name = read(Keys[i])?.Trim();
            if (IsValid(name)) updated._names[i] = name;
        }
        Current = updated;
    }

    public CustomItemTooltip Display(CustomItemTooltip raw)
    {
        if (Mode == 0 || raw == null || raw.Lines.Count == 0) return raw;
        List<CustomEquipmentLine> changed = null;
        for (int i = 0; i < raw.Lines.Count; ++i)
        {
            var line = raw.Lines[i];
            if (Mode == 1 && !string.IsNullOrWhiteSpace(line.Name)) continue;
            int index = line.Binding switch
            {
                Stat.MaxAC => 0, Stat.MaxMAC => 1, Stat.MaxDC => 2, Stat.MaxMC => 3, Stat.MaxSC => 4,
                Stat.HP => 5, Stat.MP => 6,
                null when line.UnboundCode is >= 8 and <= 17 => line.UnboundCode - 1,
                null when line.Slot is >= 0 and < 10 => line.Slot + 7,
                _ => -1
            };
            if (index < 0 || string.IsNullOrEmpty(_names[index]) || line.Name == _names[index]) continue;
            changed ??= new List<CustomEquipmentLine>(raw.Lines);
            changed[i] = line with { Name = _names[index] };
        }
        return changed == null ? raw : raw with { Lines = changed };
    }

    internal void Refresh(PlayerObject player, EquipmentCaptions previous)
    {
        if (Mode == previous.Mode && _names.SequenceEqual(previous._names)) return;
        foreach (var item in player.Info.Equipment.Concat(player.Info.Inventory))
            if (ItemTooltipStore.Find(item)?.Lines.Count > 0)
                ItemTooltipStore.Send(player, item);
    }
}
