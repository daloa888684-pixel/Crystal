using System.Text;

namespace Server.Database;

internal sealed class RecipeDocument
{
    private readonly Encoding encoding;
    private readonly string lineBreak;
    private byte[] original;
    private List<string> lines;

    public RecipeDocument(string path)
    {
        original = File.ReadAllBytes(path);
        using var reader = new StreamReader(new MemoryStream(original), new UTF8Encoding(false, true), true);
        string text = reader.ReadToEnd();
        encoding = reader.CurrentEncoding;
        lineBreak = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        lines = text.ReplaceLineEndings("\n").Split('\n').ToList();
    }

    public string ReadSetting(string name)
    {
        var (first, end) = Section("Recipe");
        for (int i = end - 1; i >= first && first >= 0; i--)
        {
            string row = lines[i];
            if (SettingName(row).Equals(name, StringComparison.OrdinalIgnoreCase))
                return Content(row).TrimStart(' ', '\t')[name.Length..].Trim();
        }
        return "";
    }

    public string[] ReadEntries(string section, int maximum) =>
        EntryRows(section).Take(maximum).Select(index =>
            string.Join(' ', Content(lines[index]).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))).ToArray();

    public void Save(string path, (string Name, string Value)[] settings, string[] tools, string[] materials)
    {
        if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(original))
            throw new IOException("配方文件已被外部修改。请重开后再保存。");

        var edited = new List<string>(lines);
        try
        {
            if (settings.Any(field => ReadSetting(field.Name) != field.Value))
            {
                EnsureSection("Recipe");
                foreach (var (name, value) in settings)
                {
                    string previous = ReadSetting(name);
                    if (previous == value) continue;
                    var (first, end) = Section("Recipe");
                    int row = lines.FindLastIndex(end - 1, end - first, line =>
                        SettingName(line).Equals(name, StringComparison.OrdinalIgnoreCase));
                    if (row < 0) lines.Insert(end, $"{name} {value}");
                    else
                    {
                        string content = Content(lines[row]);
                        string prefix = previous.Length == 0 ? name + " " : content[..^previous.Length];
                        string tail = lines[row][content.Length..];
                        // 留空表示使用默认值，不能让行尾的备注变成第一个参数。
                        if (value.Length == 0 && !string.IsNullOrWhiteSpace(tail))
                        {
                            lines.Insert(row + 1, tail.TrimStart());
                            tail = "";
                        }
                        lines[row] = prefix + value + tail;
                    }
                }
            }
            ReplaceEntries("Tools", 3, tools);
            ReplaceEntries("Ingredients", 6, materials);
            if (lines.SequenceEqual(edited)) return;
            string text = string.Join(lineBreak, lines);
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, text, encoding);
                if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(original))
                    throw new IOException("保存期间配方文件已被外部修改。");
                File.Move(temporary, path, true);
                original = encoding.GetPreamble().Concat(encoding.GetBytes(text)).ToArray();
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
        catch
        {
            lines = edited;
            throw;
        }
    }

    private void ReplaceEntries(string name, int maximum, string[] desired)
    {
        string[] previous = ReadEntries(name, maximum);
        if (previous.SequenceEqual(desired)) return;
        EnsureSection(name);
        int[] current = EntryRows(name).Take(maximum).ToArray();
        int common = Math.Min(current.Length, desired.Length);
        for (int i = 0; i < common; i++)
        {
            if (previous[i] == desired[i]) continue;
            string row = lines[current[i]];
            lines[current[i]] = desired[i] + row[Content(row).Length..];
        }
        for (int i = current.Length - 1; i >= desired.Length; i--)
            lines.RemoveAt(current[i]);
        if (desired.Length > current.Length)
        {
            var (first, _) = Section(name);
            int insert = current.Length != 0 ? current[^1] + 1 : first;
            lines.InsertRange(insert, desired.Skip(current.Length));
        }
    }

    private IEnumerable<int> EntryRows(string name)
    {
        var (first, end) = Section(name);
        if (first < 0) yield break;
        for (int i = first; i < end; i++)
        {
            string row = lines[i].TrimStart();
            if (row.Length > 0 && !row.StartsWith(';') && !row.StartsWith('#') && !row.StartsWith("//"))
                yield return i;
        }
    }

    private void EnsureSection(string name)
    {
        if (Section(name).First >= 0) return;
        if (lines.Count > 0 && lines[^1].Length != 0) lines.Add("");
        lines.Add("[" + name + "]");
        lines.Add("");
    }

    private (int First, int End) Section(string name)
    {
        var headers = Enumerable.Range(0, lines.Count).Where(i => TryHeader(lines[i], out _)).ToArray();
        int[] matches = headers.Where(i => TryHeader(lines[i], out string header) &&
            header.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length > 1) throw new IOException($"配方存在重复的 [{name}] 段。");
        if (matches.Length == 0)
        {
            int leading = headers.Length == 0 ? lines.Count : headers[0];
            if (name == "Ingredients" && Enumerable.Range(0, leading).Any(i => lines[i].Trim().Length > 0))
                return (0, leading);
            return (-1, -1);
        }
        int match = matches[0];
        int index = Array.IndexOf(headers, match);
        int end = index + 1 == headers.Length ? lines.Count : headers[index + 1];
        return (match + 1, end);
    }

    private static bool TryHeader(string row, out string name)
    {
        name = row.Trim();
        if (name.Length < 2 || name[0] != '[' || name[^1] != ']') return false;
        name = name[1..^1].Trim();
        return true;
    }

    // 显示和比较时只看字段，保存时保留原行尾部的空白和注释。
    private static string Content(string row)
    {
        for (int i = 1; i < row.Length; i++)
            if (row[i - 1] is ' ' or '\t' && (row[i] is ';' or '#' || row.AsSpan(i).StartsWith("//")))
                return row[..i].TrimEnd(' ', '\t');
        return row.TrimEnd(' ', '\t');
    }

    private static string SettingName(string row)
    {
        row = row.TrimStart(' ', '\t');
        int separator = row.IndexOfAny([' ', '\t']);
        return separator < 0 ? "" : row[..separator];
    }
}
