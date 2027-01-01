
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace GomImportCheck;

public sealed record VersionComparison(
    string Folder, string Name, int? Scripts, int? Ready, int? MissingItems, int? Encrypted,
    int? Maps, int? Monsters, int? MaxLevel, int? Rebirths, bool? Heroes, string Kind,
    string Evidence, decimal Seconds, string Status);

public static class BatchScanner
{
    public static IReadOnlyList<(string Header, Func<VersionComparison, object?> Value)> Columns { get; } =
    [
        ("版本", r => r.Name), ("脚本", r => r.Scripts), ("可自动搬 (%)", r => r.Ready),
        ("缺物品", r => r.MissingItems), ("跳过加密", r => r.Encrypted), ("地图", r => r.Maps),
        ("怪物", r => r.Monsters), ("最高等级", r => r.MaxLevel), ("转生档数", r => r.Rebirths),
        ("合击英雄", r => r.Heroes switch { true => "有", false => "无", _ => "看不出" }),
        ("判断", r => r.Kind), ("依据", r => r.Evidence), ("用时 (秒)", r => r.Seconds), ("扫描状态", r => r.Status)
    ];

    public static IReadOnlyList<string> ChildFolders(string parent)
    {
        if (!Directory.Exists(parent)) throw new UserException("找不到选择的上级文件夹。");
        return Directory.EnumerateDirectories(parent, "*", new EnumerationOptions
            {
                AttributesToSkip = FileAttributes.ReparsePoint,
                IgnoreInaccessible = false
            })
            .Where(p => !File.Exists(Path.Combine(p, GameVersion.ResultMark)))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static IReadOnlyList<VersionComparison> Scan(IEnumerable<string> folders, Action<string>? status = null)
    {
        string[] roots = folders.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var rows = new List<VersionComparison>(roots.Length);
        foreach (string root in roots)
        {
            string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(root));
            var time = Stopwatch.StartNew();
            status?.Invoke($"正在扫描 {rows.Count + 1}/{roots.Length}  {name}");
            decimal Seconds() => Math.Round((decimal)time.Elapsed.TotalSeconds, 2);
            try
            {
                ScanResult result = Scanner.Scan(root);
                var scale = VersionScale.Read(result);
                int encrypted = result.Encrypted.Select(f => f.FullPath).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                string summary = encrypted > 0 ? $"跳过 {encrypted} 个加密文件" : "扫描完成";
                int unreadable = result.Unreadable.Select(f => f.FullPath).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                if (unreadable > 0) summary += $"，{unreadable} 个文件打不开";
                rows.Add(new(root, name, result.ScriptFiles, result.Findings.Count == 0 ? null : result.Score,
                    result.Database.ItemTables.Count == 0 ? null : result.Missing.Where(m => m.Kind == "物品")
                        .Select(m => m.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                    encrypted, result.MapCount, result.Database.MonsterTables.Count == 0 ? null : result.Database.Monsters.Count,
                    scale.Level, scale.Rebirths, scale.Heroes, scale.Kind, scale.Evidence, Seconds(), summary));
            }
            catch (Exception e) when (e is UserException or IOException or UnauthorizedAccessException or FormatException or ArgumentException)
            {
                rows.Add(new(root, name, null, null, null, null, null, null, null, null, null, "看不出", "", Seconds(), e.Message));
            }
        }

        return rows.OrderBy(r => r.Scripts == null).ThenBy(r => r.Heroes == true)
            .ThenByDescending(r => r.Ready).ThenBy(r => r.MissingItems ?? int.MaxValue)
            .ThenBy(r => r.Encrypted ?? int.MaxValue).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static void SaveCsv(string path, IReadOnlyList<VersionComparison> rows)
    {
        string file = Path.GetFullPath(path);
        foreach (var row in rows)
        {
            string relative = Path.GetRelativePath(row.Folder, file);
            if (!Path.IsPathRooted(relative) && relative != ".." &&
                !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new UserException("请把对比表另存到版本文件夹外面。");
        }

        using var writer = new StreamWriter(file, false, new UTF8Encoding(true));
        writer.WriteLine(string.Join(',', Columns.Select(c => CsvCell(c.Header))));
        foreach (var row in rows)
            writer.WriteLine(string.Join(',', Columns.Select(c => CsvCell(c.Value(row)))));
    }

    private static string CsvCell(object? value)
    {
        string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        if (value is string && text.TrimStart() is [('=' or '+' or '-' or '@'), ..]) text = "'" + text;
        return '"' + text.Replace("\"", "\"\"") + '"';
    }
}
