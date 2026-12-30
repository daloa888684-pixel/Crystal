using System.Text.RegularExpressions;
using Server;
using Server.MirDatabase;

namespace GomImportCheck.Import;

public sealed partial class Importer
{
    private HashSet<string>? _unmappedNames;

    private bool AmbiguousConfigItem(string name)
    {
        _unmappedNames ??= _scan.Database.ItemTables.SelectMany(SourceRows).Where(r => _unmapped.Contains(r.Cells))
            .Select(r => FirstText(r, "Name", "ItemName", "名称", "物品名称", "名字").Replace(" ", ""))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return _duplicateBaseItems.Contains(name) || _unmappedNames.Contains(name);
    }

    // 只换引擎默认项。先认数据库原名，找不到再核对引擎和底板两份中文名。
    private void ConfigItems()
    {
        const string horn = "WoomaHorn";
        var mines = new List<MineSet> { new(1), new(2) };
        var defaults = mines.SelectMany(m => m.Drops).Select(d => d.ItemName).Append(horn).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var labels = new[] { Engine.Source("Items.txt").Split('\n'),
            Lines(Path.Combine(_options.Server, "Localization", "Chinese", "Items.txt"), "Localization/Chinese/Items.txt") ?? [] }
            .SelectMany(lines => lines).Where(l => !l.StartsWith('#')).Select(l => l.Trim().Split('\t'))
            .Where(c => c.Length == 2).ToLookup(c => c[0], c => c[1], StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string code in defaults)
        {
            if (ItemNamed(code) != null || _duplicateBaseItems.Contains(code)) continue;
            // 有些默认矿名带 Ore 后缀，中文表用的是不带后缀的内部名。
            var candidates = labels[code];
            if (code.EndsWith("Ore", StringComparison.Ordinal) && !candidates.Any())
                candidates = labels[code[..^3]].Where(n => n.EndsWith('矿'));
            var keys = candidates.Select(n => n.Replace(" ", "")).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (keys.Any(AmbiguousConfigItem)) continue;
            var matches = keys.Select(ItemNamed).OfType<ItemInfo>().Distinct().ToArray();
            if (matches is [var match]) names[code] = match.Name;
        }

        Configure("GuildSettings.ini", false);
        Configure("Mines.ini", true);

        void Configure(string file, bool mining)
        {
            string relative = "Configs/" + file;
            string path = Path.Combine(_options.Server, "Configs", file);
            bool existing = File.Exists(path);
            var lines = Lines(path, relative);
            if (existing && lines == null) return;
            string actual = string.Join("\r\n", lines ?? []);
            foreach (var edit in _result.Edits.Where(e => e.Path == relative)) actual = edit.Change(actual);
            string fallback = "";
            if (!existing && actual.Length == 0)
            {
                if (!names.Keys.Any(k => (k != horn) == mining)) return;
                fallback = mining ? DefaultMines() : GuildFile("");
            }
            if (Replace(actual, true) != actual) Edit(relative, old => Replace(old, false));

            string Replace(string original, bool report)
            {
                string text = original.Length > 0 ? original : fallback;
                string[] rows = text.Replace("\r\n", "\n").Split('\n');
                string section = "";
                bool changed = false;
                for (int i = 0; i < rows.Length; i++)
                {
                    string line = rows[i].Trim();
                    if (line.StartsWith('[')) { section = line; continue; }
                    int at = rows[i].IndexOf('=');
                    if (at <= 0) continue;
                    string key = rows[i][..at].Trim(), code = rows[i][(at + 1)..].Trim();
                    if (mining ? !Regex.IsMatch(section, @"^\[Mine\d+\]$") || !Regex.IsMatch(key, @"^D\d+-ItemName$")
                        : !Regex.IsMatch(section, @"^\[Required-\d+\]$") || key != "ItemName") continue;
                    if (!defaults.Contains(code) || mining == code.Equals(horn, StringComparison.OrdinalIgnoreCase) || ItemNamed(code) != null) continue;
                    string where = $"{relative} 第 {i + 1} 行，{section} {key}";
                    if (!names.TryGetValue(code, out var found))
                    {
                        if (report) Note("配置", code, $"{where}，找不到唯一对应物品，请核对，保留原名。");
                        continue;
                    }
                    rows[i] = rows[i][..(at + 1)] + found;
                    if (report) Note("配置", code, $"{where}，按物品表改为“{found}”。");
                    changed = true;
                }
                return changed ? string.Join("\r\n", rows) : original;
            }
        }

        // 当前目录是 Engine 的临时目录。用引擎自己的保存方法写一份完整默认值，恢复全局列表。
        string DefaultMines()
        {
            var previous = Settings.MineSetList;
            try
            {
                Settings.MineSetList = mines;
                Settings.SaveMines();
                return File.ReadAllText(Path.Combine(Settings.ConfigPath, "Mines.ini"));
            }
            finally { Settings.MineSetList = previous; }
        }
    }
}
