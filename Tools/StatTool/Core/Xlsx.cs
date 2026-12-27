// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace StatTool;

/// <summary>要写进表格的一页。单元格里 long、double 写成数字，别的写成文字，null 是空格子。</summary>
public sealed class Sheet(string name)
{
    public string Name { get; } = name;
    public List<object?[]> Rows { get; } = [];
    public List<double> Widths { get; } = [];
    /// <summary>先藏起来的列，从 0 数。</summary>
    public HashSet<int> HiddenColumns { get; } = [];
    /// <summary>灰底的列：只给人看，改了不算。</summary>
    public HashSet<int> Grey { get; } = [];
    /// <summary>第几列的下拉选项，值是引用的格子范围。</summary>
    public Dictionary<int, string> Choices { get; } = [];
    public bool Hidden { get; init; }
    /// <summary>第一行是表头：加粗、冻结、带筛选。</summary>
    public bool Header { get; init; } = true;
    public int FrozenColumns { get; init; }
    public bool Wrap { get; init; }
}

/// <summary>
/// 自己写的 .xlsx 读写，不用第三方库。写出来的 Excel、WPS 都能开；读的时候认 Excel、WPS 另存过的文件。
/// </summary>
public static class Xlsx
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main", Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", Package = "http://schemas.openxmlformats.org/package/2006/";
    private const int MaxText = 32767;

    public static string Column(int index)
    {
        string text = "";
        for (index++; index > 0; index = (index - 1) / 26) text = (char)('A' + (index - 1) % 26) + text;
        return text;
    }

    public static void Write(string path, IReadOnlyList<Sheet> sheets)
    {
        string pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(pending, ZipArchiveMode.Create))
            {
                Part(zip, "[Content_Types].xml", w =>
                {
                    w.WriteStartElement("Types", Package + "content-types");
                    void Default(string extension, string type) { w.WriteStartElement("Default"); w.WriteAttributeString("Extension", extension); w.WriteAttributeString("ContentType", type); w.WriteEndElement(); }
                    void Override(string part, string type) { w.WriteStartElement("Override"); w.WriteAttributeString("PartName", part); w.WriteAttributeString("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml." + type + "+xml"); w.WriteEndElement(); }
                    Default("rels", "application/vnd.openxmlformats-package.relationships+xml");
                    Default("xml", "application/xml");
                    Override("/xl/workbook.xml", "sheet.main");
                    Override("/xl/styles.xml", "styles");
                    for (int i = 1; i <= sheets.Count; i++) Override($"/xl/worksheets/sheet{i}.xml", "worksheet");
                    w.WriteEndElement();
                });
                Part(zip, "_rels/.rels", w => Relations(w, [("rId1", Rel + "/officeDocument", "xl/workbook.xml")]));
                Part(zip, "xl/_rels/workbook.xml.rels", w => Relations(w, [.. sheets.Select((_, i) => ($"rId{i + 1}", Rel + "/worksheet", $"worksheets/sheet{i + 1}.xml")), ($"rId{sheets.Count + 1}", Rel + "/styles", "styles.xml")]));
                Part(zip, "xl/styles.xml", Styles);
                Part(zip, "xl/workbook.xml", w =>
                {
                    w.WriteStartElement("workbook", Main);
                    w.WriteAttributeString("xmlns", "r", null, Rel);
                    w.WriteStartElement("sheets");
                    for (int i = 0; i < sheets.Count; i++)
                    {
                        w.WriteStartElement("sheet");
                        w.WriteAttributeString("name", sheets[i].Name);
                        w.WriteAttributeString("sheetId", (i + 1).ToString());
                        if (sheets[i].Hidden) w.WriteAttributeString("state", "hidden");
                        w.WriteAttributeString("id", Rel, $"rId{i + 1}");
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                    var filtered = sheets.Select((s, i) => (s, i)).Where(p => p.s.Header && !p.s.Hidden && p.s.Rows.Count > 1).ToList();
                    if (filtered.Count > 0)
                    {
                        w.WriteStartElement("definedNames");
                        foreach (var (sheet, i) in filtered)
                        {
                            w.WriteStartElement("definedName");
                            w.WriteAttributeString("name", "_xlnm._FilterDatabase");
                            w.WriteAttributeString("localSheetId", i.ToString());
                            w.WriteAttributeString("hidden", "1");
                            w.WriteString($"'{sheet.Name}'!$A$1:${Column(sheet.Rows[0].Length - 1)}${sheet.Rows.Count}");
                            w.WriteEndElement();
                        }
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                });
                for (int i = 0; i < sheets.Count; i++) { var sheet = sheets[i]; Part(zip, $"xl/worksheets/sheet{i + 1}.xml", w => Body(w, sheet)); }
            }
            File.Move(pending, path, true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new UserException($"写不了 {Path.GetFileName(path)}：{error.Message}　如果正用 Excel 开着它，先关掉再试。"); }
        finally { if (File.Exists(pending)) File.Delete(pending); }
    }

    private static void Part(ZipArchive zip, string name, Action<XmlWriter> write)
    {
        using var stream = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.None });
        writer.WriteStartDocument(true);
        write(writer);
    }

    private static void Relations(XmlWriter w, IEnumerable<(string Id, string Type, string Target)> all)
    {
        w.WriteStartElement("Relationships", Package + "relationships");
        foreach (var (id, type, target) in all)
        {
            w.WriteStartElement("Relationship");
            w.WriteAttributeString("Id", id);
            w.WriteAttributeString("Type", type);
            w.WriteAttributeString("Target", target);
            w.WriteEndElement();
        }
        w.WriteEndElement();
    }

    // 样式：0 普通，1 表头，2 灰底，3 自动换行
    private static void Styles(XmlWriter w) => w.WriteRaw($"""
        <styleSheet xmlns="{Main}"><fonts count="3"><font><sz val="10"/><name val="微软雅黑"/></font><font><b/><sz val="10"/><color rgb="FFFFFFFF"/><name val="微软雅黑"/></font><font><sz val="10"/><color rgb="FF606060"/><name val="微软雅黑"/></font></fonts>
        <fills count="4"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF2F5D50"/></patternFill></fill><fill><patternFill patternType="solid"><fgColor rgb="FFECECEC"/></patternFill></fill></fills>
        <borders count="1"><border/></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
        <cellXfs count="4"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyFont="1"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1" applyAlignment="1"><alignment vertical="center" wrapText="1"/></xf><xf numFmtId="0" fontId="2" fillId="3" borderId="0" xfId="0" applyFont="1" applyFill="1"/><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment vertical="top" wrapText="1"/></xf></cellXfs>
        <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>
        """);

    private static void Body(XmlWriter w, Sheet sheet)
    {
        int columns = sheet.Rows.Count == 0 ? 0 : sheet.Rows.Max(r => r.Length);
        w.WriteStartElement("worksheet", Main);
        w.WriteStartElement("sheetViews");
        w.WriteStartElement("sheetView");
        w.WriteAttributeString("workbookViewId", "0");
        if (sheet.Header)
        {
            w.WriteStartElement("pane");
            if (sheet.FrozenColumns > 0) w.WriteAttributeString("xSplit", sheet.FrozenColumns.ToString());
            w.WriteAttributeString("ySplit", "1");
            w.WriteAttributeString("topLeftCell", Column(sheet.FrozenColumns) + "2");
            w.WriteAttributeString("activePane", sheet.FrozenColumns > 0 ? "bottomRight" : "bottomLeft");
            w.WriteAttributeString("state", "frozen");
            w.WriteEndElement();
        }
        w.WriteEndElement();
        w.WriteEndElement();
        if (columns > 0)
        {
            w.WriteStartElement("cols");
            for (int c = 0; c < columns; c++)
            {
                w.WriteStartElement("col");
                w.WriteAttributeString("min", (c + 1).ToString());
                w.WriteAttributeString("max", (c + 1).ToString());
                w.WriteAttributeString("width", (c < sheet.Widths.Count ? sheet.Widths[c] : 12).ToString(CultureInfo.InvariantCulture));
                w.WriteAttributeString("customWidth", "1");
                if (sheet.HiddenColumns.Contains(c)) w.WriteAttributeString("hidden", "1");
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }
        w.WriteStartElement("sheetData");
        for (int r = 0; r < sheet.Rows.Count; r++)
        {
            w.WriteStartElement("row");
            w.WriteAttributeString("r", (r + 1).ToString());
            for (int c = 0; c < sheet.Rows[r].Length; c++)
            {
                object? value = sheet.Rows[r][c];
                int style = sheet.Header && r == 0 ? 1 : sheet.Grey.Contains(c) ? 2 : sheet.Wrap ? 3 : 0;
                if (value is null or "" && style != 2) continue;
                w.WriteStartElement("c");
                w.WriteAttributeString("r", Column(c) + (r + 1));
                if (style > 0) w.WriteAttributeString("s", style.ToString());
                if (value is long or int or double) w.WriteElementString("v", ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture));
                else if (value is string { Length: > 0 } text)
                {
                    if (text.Length > MaxText) throw new UserException($"「{sheet.Name}」第 {r + 1} 行有一格超过 {MaxText} 个字，表格放不下。");
                    w.WriteAttributeString("t", "inlineStr");
                    w.WriteStartElement("is");
                    w.WriteStartElement("t");
                    w.WriteAttributeString("xml", "space", null, "preserve");
                    w.WriteString(Clean(text));
                    w.WriteEndElement();
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }
        w.WriteEndElement();
        if (sheet.Header && !sheet.Hidden && sheet.Rows.Count > 1)
        {
            w.WriteStartElement("autoFilter");
            w.WriteAttributeString("ref", $"A1:{Column(sheet.Rows[0].Length - 1)}{sheet.Rows.Count}");
            w.WriteEndElement();
        }
        if (sheet.Choices.Count > 0)
        {
            w.WriteStartElement("dataValidations");
            w.WriteAttributeString("count", sheet.Choices.Count.ToString());
            foreach (var (column, source) in sheet.Choices)
            {
                w.WriteStartElement("dataValidation");
                w.WriteAttributeString("type", "list");
                w.WriteAttributeString("allowBlank", "1");
                w.WriteAttributeString("sqref", $"{Column(column)}2:{Column(column)}{Math.Max(2, sheet.Rows.Count + 500)}");
                w.WriteElementString("formula1", source);
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }
        w.WriteEndElement();
    }

    // 有些字符 XML 里放不了，写成 Excel 自己的 _x0001_ 写法
    private static string Clean(string text) => text.All(XmlConvert.IsXmlChar) && !text.Contains("_x") ? text
        : string.Concat(text.Select((ch, i) => XmlConvert.IsXmlChar(ch) || char.IsSurrogate(ch) ? ch == '_' && i + 1 < text.Length && text[i + 1] == 'x' ? "_x005F_" : ch.ToString() : $"_x{(int)ch:X4}_"));

    /// <summary>读出每一页。格子的位置按从 0 数的行列给，内容都是文字；算式取它最后算出来的结果。</summary>
    public static Dictionary<string, List<Dictionary<int, string>>> Read(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            var shared = new List<string>();
            if (zip.GetEntry("xl/sharedStrings.xml") is { } strings)
                using (var reader = Open(strings))
                    while (reader.Read())
                        if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "si") shared.Add(Text(reader));
            var targets = new Dictionary<string, string>();
            using (var reader = Open(zip.GetEntry("xl/_rels/workbook.xml.rels") ?? throw new InvalidDataException("缺 workbook.xml.rels")))
                while (reader.Read())
                    if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "Relationship") targets[reader.GetAttribute("Id") ?? ""] = reader.GetAttribute("Target") ?? "";
            var result = new Dictionary<string, List<Dictionary<int, string>>>();
            using (var reader = Open(zip.GetEntry("xl/workbook.xml") ?? throw new InvalidDataException("缺 workbook.xml")))
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "sheet") continue;
                    string id = reader.GetAttribute("id", Rel) ?? reader.GetAttribute("id", "http://purl.oclc.org/ooxml/officeDocument/relationships") ?? "";
                    string target = targets.GetValueOrDefault(id) ?? "";
                    if (zip.GetEntry(target.StartsWith('/') ? target[1..] : "xl/" + target) is { } part) result[reader.GetAttribute("name") ?? ""] = Cells(part, shared);
                }
            return result;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new UserException($"{Path.GetFileName(path)} 打不开：{error.Message}"); }
        catch (Exception error) when (error is InvalidDataException or XmlException or FormatException) { throw new UserException($"{Path.GetFileName(path)} 不是 .xlsx 表格，或者文件坏了。请在 Excel 里另存为「Excel 工作簿 (*.xlsx)」。"); }
    }

    private static XmlReader Open(ZipArchiveEntry entry) => XmlReader.Create(entry.Open(), new XmlReaderSettings { CloseInput = true, DtdProcessing = DtdProcessing.Prohibit });

    /// <summary>一段文字，可能分成几截不同字体；拼音注音不算。</summary>
    private static string Text(XmlReader reader)
    {
        var text = new StringBuilder();
        if (reader.IsEmptyElement) return "";
        int depth = reader.Depth;
        bool inside = false, phonetic = false;
        while (reader.Read() && reader.Depth > depth)
        {
            if (reader.LocalName == "rPh") phonetic = reader.NodeType == XmlNodeType.Element && !reader.IsEmptyElement;
            else if (reader.LocalName == "t") inside = reader.NodeType == XmlNodeType.Element && !reader.IsEmptyElement;
            else if (inside && !phonetic && reader.NodeType is XmlNodeType.Text or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace or XmlNodeType.CDATA) text.Append(reader.Value);
        }
        return Unescape(text.ToString());
    }

    private static string Unescape(string text) => text.Contains("_x")
        ? System.Text.RegularExpressions.Regex.Replace(text, "_x([0-9A-Fa-f]{4})_", m => ((char)int.Parse(m.Groups[1].Value, NumberStyles.HexNumber)).ToString()) : text;

    /// <summary>这一格是算式，可是文件里没有存算好的结果（有的软件存表时不算）。</summary>
    public const string Unsolved = "\u0001算式没有结果";

    private static List<Dictionary<int, string>> Cells(ZipArchiveEntry part, List<string> shared)
    {
        var rows = new List<Dictionary<int, string>>();
        using var reader = Open(part);
        int column = -1;
        string type = "";
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element) continue;
            switch (reader.LocalName)
            {
                case "row":
                    int number = int.TryParse(reader.GetAttribute("r"), out int given) ? given : rows.Count + 1;
                    if (number is < 1 or > 1_048_576) throw new InvalidDataException("行号不对");
                    while (rows.Count < number) rows.Add([]);
                    column = -1;
                    break;
                case "c":
                    column = reader.GetAttribute("r") is { } place ? Index(place) : column + 1;
                    type = reader.GetAttribute("t") ?? "";
                    break;
                case "f":
                    rows[^1][column] = Unsolved; // 后面有结果就换成结果
                    break;
                case "is":
                    rows[^1][column] = Text(reader);
                    break;
                case "v":
                    string value = reader.IsEmptyElement ? "" : reader.ReadElementContentAsString();
                    if (value.Length == 0 && type != "str" && rows[^1].GetValueOrDefault(column) == Unsolved) break;
                    if (type == "s") value = int.TryParse(value, out int at) && at >= 0 && at < shared.Count ? shared[at] : throw new InvalidDataException("文字编号不对");
                    else if (type == "b") value = value == "1" ? "是" : "否";
                    else if (type == "str") value = Unescape(value);
                    rows[^1][column] = value;
                    break;
            }
        }
        return rows;
    }

    private static int Index(string place)
    {
        int index = 0;
        foreach (char ch in place.TakeWhile(char.IsAsciiLetter)) index = index * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
        return index is > 0 and <= 16384 ? index - 1 : throw new InvalidDataException("列号不对");
    }
}
