// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using System.Text.RegularExpressions;

namespace StatTool;

/// <summary>Configs\ExpList.ini。只动改过的那几行，注释、空行、编码都原样留着。</summary>
public static partial class ExpFile
{
    public const string Name = "ExpList.ini";

    // 引擎只认顶格写的 LevelN=
    [GeneratedRegex(@"^Level(\d+)=([^\r\n]*)")] private static partial Regex Line();

    /// <summary>before 是引擎读出来的每一级，changed 是要改成多少（等级从 1 数）。</summary>
    public static byte[] With(byte[] bytes, IReadOnlyList<long> before, IReadOnlyDictionary<int, long> changed)
    {
        if (bytes is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..]) throw new UserException($"{Name} 是 UTF-16 编码，引擎读不好，先用记事本另存为 UTF-8。");
        // 一个字节当一个字符，中文注释不管什么编码都不会动到
        string text = Encoding.Latin1.GetString(bytes), bom = text.StartsWith("\u00EF\u00BB\u00BF") ? text[..3] : "";
        var lines = Regex.Matches(text[bom.Length..], @"[^\r\n]*(\r\n|\r|\n|$)").Select(m => m.Value).Where(l => l.Length > 0).ToList();
        string end = lines.Select(l => l[l.TrimEnd('\r', '\n').Length..]).FirstOrDefault(e => e.Length > 0) ?? "\r\n";

        int start = lines.FindIndex(l => l.TrimEnd('\r', '\n') == "[Exp]");
        if (start < 0)
        {
            if (lines.Count > 0 && !lines[^1].EndsWith('\n') && !lines[^1].EndsWith('\r')) lines[^1] += end;
            start = lines.Count;
            lines.Add("[Exp]" + end);
        }
        int stop = lines.FindIndex(start + 1, l => l.StartsWith('['));
        if (stop < 0) stop = lines.Count;
        var at = new Dictionary<int, int>();
        int last = start;
        for (int i = start + 1; i < stop; i++)
            if (Line().Match(lines[i]) is { Success: true } match && int.TryParse(match.Groups[1].Value, out int level)) { at.TryAdd(level, i); last = i; }

        var wanted = new SortedDictionary<int, long>(changed.ToDictionary(c => c.Key, c => c.Value));
        // 没写的等级，引擎会沿用上一级的数。改了上一级，后面没写的那一级要补上，免得跟着变
        foreach (int level in changed.Keys)
            if (level < before.Count && !changed.ContainsKey(level + 1) && !at.ContainsKey(level + 1)) wanted[level + 1] = before[level];

        var added = new List<string>();
        foreach (var (level, value) in wanted)
            if (at.TryGetValue(level, out int line)) lines[line] = $"Level{level}={value}" + lines[line][lines[line].TrimEnd('\r', '\n').Length..];
            else added.Add($"Level{level}={value}{end}");
        if (added.Count > 0)
        {
            if (!lines[last].EndsWith('\n') && !lines[last].EndsWith('\r')) lines[last] += end;
            lines.InsertRange(last + 1, added);
        }
        return Encoding.Latin1.GetBytes(bom + string.Concat(lines));
    }
}
