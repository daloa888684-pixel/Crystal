using System.Globalization;
using Server.MirEnvir;

namespace GomImportCheck.Import;

public sealed partial class Importer
{
    private bool EquipmentSettings()
    {
        if (_result.ItemNameColors.Count > 0) Edit("Configs/ItemNameColors.txt", SetColors);
        var wanted = _result.Items.Select(i => i.Type).Where(t => t is ItemType.FashionArmour or ItemType.FashionWeapon)
            .Distinct().Order().ToList();
        if (wanted.Count == 0) return true;

        const string relative = "Configs/ExtraEquip.ini";
        string path = Path.Combine(_options.Server, relative);
        var lines = File.Exists(path) ? Lines(path, relative) : ExtraEquipConfig.DefaultIni().ReplaceLineEndings("\n").Split('\n');
        if (lines == null)
        {
            _result.Broken.Add($"{relative} 读不出来，无法确认时装穿戴位");
            return false;
        }
        var sections = ExtraEquipConfig.ReadSections(lines);
        string Get(string section, string key) => sections.GetValueOrDefault(section)?.GetValueOrDefault(key) ?? "";
        bool Open(string section) => Get(section, "Enabled").ToLowerInvariant() is "" or "true" or "1" or "是" or "开";
        if (!Open("ExtraEquip"))
        {
            _result.Broken.Add($"{relative} 的扩展装备已关闭，时装不能穿戴。请确认后再启用");
            return false;
        }

        var changes = new List<(string Section, string Key, string Value)>();
        var empty = new Queue<int>();
        var occupied = new HashSet<ItemType>();
        for (int i = 1; i <= ExtraEquipTable.MaxSlots; i++)
        {
            string section = "Slot" + i;
            string types = Get(section, "Types");
            if (types.Length == 0)
            {
                string name = Get(section, "Name");
                if (name.Length == 0 || name == "扩展" + i) empty.Enqueue(i);
                continue;
            }
            string[] names = types.Split([',', '，', '|', ' '], StringSplitOptions.RemoveEmptyEntries);
            foreach (var value in names)
            {
                if (!ExtraEquipTable.TryParseType(value, out var type) || !wanted.Contains(type)) continue;
                if (!occupied.Add(type) || !Open(section) || names.Length != 1)
                {
                    _result.Broken.Add($"{relative} [{section}] 的{value}位关闭、混用或重复，请保留一个独立穿戴位");
                    return false;
                }
            }
        }
        foreach (var type in wanted)
        {
            string label = ExtraEquipTable.TypeName(type);
            if (occupied.Contains(type)) continue;
            if (!empty.TryDequeue(out int number))
            {
                _result.Broken.Add($"{relative} 没有可分给{label}的空位，请先检查扩展装备");
                return false;
            }
            string section = "Slot" + number;
            changes.Add((section, "Name", label));
            changes.Add((section, "Types", label));
            changes.Add((section, "Enabled", "true"));
            changes.Add((section, "DeathDrop", "false"));
        }
        Edit(relative, previous => Ini.Set(previous.Length > 0 ? previous : ExtraEquipConfig.DefaultIni(), changes));
        return true;
    }

    private string SetColors(string previous)
    {
        var colors = _result.ItemNameColors;
        var lines = previous.ReplaceLineEndings("\n").Split('\n')
            .Where(l => !int.TryParse(l.Split('\t', 2)[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) ||
                !colors.ContainsKey(id)).ToList();
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        if (lines.Count == 0) lines.Add("; 物品编号\t物品名\t名字颜色（1 到 255）。单件标色优先。");
        foreach (var item in _result.Items)
            if (colors.GetValueOrDefault(item.Index) is > 0 and var color)
                lines.Add($"{item.Index}\t{item.Name}\t{color}");
        return string.Join("\r\n", lines) + "\r\n";
    }
}
