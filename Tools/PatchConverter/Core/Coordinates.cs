using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PatchConverter;

/// <summary>汇总文件里的一行：库名（可能没写）、编号、X、Y。</summary>
public sealed record CoordRow(string? Library, long Index, int X, int Y);

public sealed class CoordSheet
{
    public List<CoordRow> Rows { get; } = [];
    /// <summary>认不出来的行：行号 + 内容。</summary>
    public List<string> BadLines { get; } = [];
    /// <summary>整个文件都用不了的原因，空表示能用。</summary>
    public string Failure { get; set; } = "";
}

/// <summary>读坐标：单张图一个 txt，或者一个库一张汇总表。</summary>
public static class Coordinates
{
    private const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Num = @"[+-]?\d{1,9}(?:\.0+)?(?![\d.])";

    private static readonly Regex LabelX = new($@"(?<![a-z])(?:offset|off|pos|p|坐标|偏移)?[_\s]*x\s*[=:：]\s*(?<v>{Num})", Opt);
    private static readonly Regex LabelY = new($@"(?<![a-z])(?:offset|off|pos|p|坐标|偏移)?[_\s]*y\s*[=:：]\s*(?<v>{Num})", Opt);
    private static readonly Regex OnlyNumbers = new($@"^[\s\(\[\{{（【]*(?<v>{Num})(?:[\s,，;；|\(\)\[\]]+(?<v>{Num}))*[\s\)\]\}}）】;；,，]*$", Opt);
    private static readonly Regex Section = new(@"^\[(?<k>[^\]]+)\]$", Opt);
    private static readonly Regex FileKey = new(@"^""?(?<k>.+?)\.(?:png|bmp)""?[\s,，=:：;；|]+(?<rest>.*)$", Opt);
    private static readonly Regex FolderName = new(@"^(?:placements?|offsets?|positions?|pos|xy|coords?|坐标|坐标文件|偏移|偏移坐标)$", Opt);

    static Coordinates() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static bool IsCoordName(string name) => FolderName.IsMatch(name);

    /// <summary>国内工具写的 txt 有 UTF-8 也有 GBK，先按 UTF-8 试，不行再按 GBK。</summary>
    public static string ReadText(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        if (data.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE])) return Encoding.Unicode.GetString(data, 2, data.Length - 2);
        if (data.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF])) return Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2);
        try
        {
            return new UTF8Encoding(false, true).GetString(data).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException)
        {
            return Encoding.GetEncoding(936).GetString(data);
        }
    }

    /// <summary>单张图的坐标文件：两行数字、“X,Y”、“X=.. Y=..”。认不出返回 false。</summary>
    public static bool TryPair(string text, out int x, out int y)
    {
        x = y = 0;
        var labelX = LabelX.Matches(text);
        var labelY = LabelY.Matches(text);
        if (labelX.Count > 0 || labelY.Count > 0)
            return labelX.Count == 1 && labelY.Count == 1 && ToInt(labelX[0].Groups["v"].Value, out x) && ToInt(labelY[0].Groups["v"].Value, out y);

        var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        // 和 LibraryEditor 一样：每行一个数时，只看前两行
        if (lines.Length >= 2 && Regex.IsMatch(lines[0], $"^{Num}$") && Regex.IsMatch(lines[1], $"^{Num}$"))
            return ToInt(lines[0], out x) && ToInt(lines[1], out y);

        return lines.Length == 1 && Numbers(lines[0]) is { Count: 2 } two && Assign(two, out x, out y);

        static bool Assign(List<int> two, out int x, out int y)
        {
            (x, y) = (two[0], two[1]);
            return true;
        }
    }

    private static List<int>? Numbers(string text)
    {
        var match = OnlyNumbers.Match(text);
        if (!match.Success) return null;
        var list = new List<int>();
        foreach (Capture capture in match.Groups["v"].Captures)
        {
            if (!ToInt(capture.Value, out int value)) return null;
            list.Add(value);
        }
        return list;
    }

    private static bool ToInt(string text, out int value)
    {
        int dot = text.IndexOf('.');
        return int.TryParse(dot < 0 ? text : text[..dot], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// 读汇总文件。每行要有编号（或图片文件名）和坐标；带宽高的四个数，用图片真实宽高判断哪两个是坐标。
    /// </summary>
    public static CoordSheet ReadSheet(string text, string folderName, string nameTemplate, string coordTemplate, Func<string?, long, (int Width, int Height)?> sizeOf)
    {
        var sheet = new CoordSheet();
        var lines = text.Split('\n').Select((l, i) => (Text: l.Trim(), Number: i + 1))
            .Where(l => l.Text.Length > 0 && !l.Text.StartsWith(';') && !l.Text.StartsWith("//")).ToList();
        if (lines.Count == 0)
        {
            sheet.Failure = "文件是空的";
            return sheet;
        }

        if (!string.IsNullOrWhiteSpace(coordTemplate)) ReadByTemplate(sheet, lines, coordTemplate);
        else if (lines.Any(l => Section.IsMatch(l.Text))) ReadSections(sheet, lines, folderName, nameTemplate);
        else ReadTable(sheet, lines, folderName, nameTemplate, sizeOf);

        if (sheet.Failure.Length == 0 && sheet.Rows.Count == 0) sheet.Failure = "一行也认不出来";
        // 大半认不出，说明格式猜错了，宁可整份不用
        if (sheet.Failure.Length == 0 && sheet.BadLines.Count > sheet.Rows.Count) sheet.Failure = "大半行认不出来，怕读错，整份没有用";
        if (sheet.Failure.Length > 0) sheet.Rows.Clear();
        return sheet;
    }

    private static void ReadByTemplate(CoordSheet sheet, List<(string Text, int Number)> lines, string template)
    {
        var regex = NameRules.Template(template);
        foreach (var line in lines)
        {
            var match = regex.Match(line.Text);
            if (match.Success && long.TryParse(match.Groups["i"].Value, out long index)
                && int.TryParse(match.Groups["x"].Value, out int x) && int.TryParse(match.Groups["y"].Value, out int y))
                sheet.Rows.Add(new CoordRow(match.Groups["lib"].Success ? match.Groups["lib"].Value.Trim() : null, index, x, y));
            else Bad(sheet, line);
        }
    }

    // [123] 换行 X=5 换行 Y=6
    private static void ReadSections(CoordSheet sheet, List<(string Text, int Number)> lines, string folderName, string nameTemplate)
    {
        (string Text, int Number)? head = null;
        var body = new StringBuilder();

        void Flush()
        {
            if (head is not { } line) return;
            if (TryKey(line.Text[1..^1], folderName, nameTemplate, out string? library, out long index) && TryPair(body.ToString(), out int x, out int y))
                sheet.Rows.Add(new CoordRow(library, index, x, y));
            else Bad(sheet, line);
        }

        foreach (var line in lines)
        {
            if (Section.IsMatch(line.Text))
            {
                Flush();
                head = line;
                body.Clear();
            }
            else if (head == null) Bad(sheet, line);
            else body.AppendLine(line.Text);
        }
        Flush();
    }

    private static void ReadTable(CoordSheet sheet, List<(string Text, int Number)> lines, string folderName, string nameTemplate, Func<string?, long, (int Width, int Height)?> sizeOf)
    {
        // 第一行可能是表头
        var header = ParseHeader(lines[0].Text);
        if (header != null)
        {
            foreach (var line in lines.Skip(1))
            {
                var cells = Cells(line.Text);
                if (cells.Length > Math.Max(header.Value.Key, Math.Max(header.Value.X, header.Value.Y))
                    && TryKey(cells[header.Value.Key], folderName, nameTemplate, out string? library, out long index)
                    && ToInt(cells[header.Value.X], out int x) && ToInt(cells[header.Value.Y], out int y))
                    sheet.Rows.Add(new CoordRow(library, index, x, y));
                else Bad(sheet, line);
            }
            return;
        }

        var parsed = new List<(string? Library, long Index, List<int> Numbers, (string Text, int Number) Line)>();
        int pairsOnly = 0;
        foreach (var line in lines)
        {
            string key, rest;
            var file = FileKey.Match(line.Text);
            if (file.Success) (key, rest) = (file.Groups["k"].Value, file.Groups["rest"].Value);
            else
            {
                int cut = line.Text.IndexOfAny([' ', '\t', ',', '，', ';', '；', '|', '=', ':', '：']);
                if (cut <= 0)
                {
                    Bad(sheet, line);
                    continue;
                }
                (key, rest) = (line.Text[..cut], line.Text[(cut + 1)..].TrimStart(' ', '\t', '=', ':', '：', ',', '，', '|', ';', '；'));
            }

            if (Numbers(line.Text) is { Count: 2 }) pairsOnly++;
            if (!TryKey(key, folderName, nameTemplate, out string? library, out long index))
            {
                Bad(sheet, line);
                continue;
            }

            if (LabelX.IsMatch(rest) && TryPair(rest, out int x, out int y)) parsed.Add((library, index, [x, y], line));
            else if (Numbers(rest) is { Count: 2 or 4 } numbers) parsed.Add((library, index, numbers, line));
            else Bad(sheet, line);
        }

        if (pairsOnly * 2 > lines.Count)
        {
            sheet.Failure = "每行只有两个数，没有编号，不知道是哪张图的坐标";
            return;
        }

        // 四个数：宽 高 X Y，还是 X Y 宽 高？拿真实图片对一对
        int sizeFirst = 0, sizeLast = 0, four = 0;
        foreach (var row in parsed.Where(r => r.Numbers.Count == 4))
        {
            if (sizeOf(row.Library, row.Index) is not { } size) continue;
            four++;
            if (row.Numbers[0] == size.Width && row.Numbers[1] == size.Height) sizeFirst++;
            if (row.Numbers[2] == size.Width && row.Numbers[3] == size.Height) sizeLast++;
        }

        bool anyFour = parsed.Any(r => r.Numbers.Count == 4);
        bool first = four > 0 && sizeFirst >= four * 0.9 && sizeFirst > sizeLast;
        bool last = four > 0 && sizeLast >= four * 0.9 && sizeLast > sizeFirst;
        if (anyFour && !first && !last)
        {
            sheet.Failure = "每行有四个数，但和图片的宽高对不上，看不出哪两个是坐标";
            return;
        }

        foreach (var row in parsed)
        {
            int at = row.Numbers.Count == 4 && first ? 2 : 0;
            sheet.Rows.Add(new CoordRow(row.Library, row.Index, row.Numbers[at], row.Numbers[at + 1]));
        }
    }

    private static (int Key, int X, int Y)? ParseHeader(string line)
    {
        var cells = Cells(line);
        int key = -1, x = -1, y = -1;
        for (int i = 0; i < cells.Length; i++)
        {
            string cell = cells[i].ToLowerInvariant();
            if (key < 0 && Regex.IsMatch(cell, @"^(?:编号|序号|图号|索引|图片|文件|文件名|图片名|名称|index|idx|id|no|name|file|filename|image)$")) key = i;
            else if (x < 0 && Regex.IsMatch(cell, @"^(?:x|px|offsetx|offset_x|xoffset|posx|x坐标|坐标x|x偏移|偏移x|横坐标)$")) x = i;
            else if (y < 0 && Regex.IsMatch(cell, @"^(?:y|py|offsety|offset_y|yoffset|posy|y坐标|坐标y|y偏移|偏移y|纵坐标)$")) y = i;
        }
        return key >= 0 && x >= 0 && y >= 0 ? (key, x, y) : null;
    }

    private static readonly char[] CellSeparators = [',', '，', '\t', ';', '；', '|'];

    private static string[] Cells(string line)
    {
        var cells = line.IndexOfAny(CellSeparators) >= 0
            ? line.Split(CellSeparators, StringSplitOptions.TrimEntries)
            : line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return cells.Select(c => c.Trim('"', ' ')).ToArray();
    }

    // “123”“000123.png”“Hum\000123.png”“Hum_000123”
    private static bool TryKey(string key, string folderName, string nameTemplate, out string? library, out long index)
    {
        library = null;
        index = 0;
        key = key.Trim('"', ' ').Replace('\\', '/');
        string? folder = null;
        int slash = key.LastIndexOf('/');
        if (slash >= 0)
        {
            folder = key[..slash].TrimEnd('/');
            folder = folder[(folder.LastIndexOf('/') + 1)..];
            key = key[(slash + 1)..];
        }
        key = Regex.Replace(key, @"\.(?:png|bmp)$", "", Opt);
        if (key.Length > 0 && key.All(char.IsAsciiDigit) && long.TryParse(key, out index))
        {
            library = string.IsNullOrEmpty(folder) || NameRules.IsGenericFolder(folder) ? null : NameRules.StripLibraryExtension(folder);
            return true;
        }
        if (!NameRules.TryParse(key, folder ?? folderName, nameTemplate, out var info, out _)) return false;
        index = info.Index;
        library = info.Library ?? (string.IsNullOrEmpty(folder) ? null : NameRules.StripLibraryExtension(folder));
        return true;
    }

    private static void Bad(CoordSheet sheet, (string Text, int Number) line) =>
        sheet.BadLines.Add($"第 {line.Number} 行：{(line.Text.Length > 60 ? line.Text[..60] + "…" : line.Text)}");
}
