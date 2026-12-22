using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.VisualBasic.FileIO;
using Server.MirObjects;

namespace Server.MirEnvir;

internal static partial class ScriptExternalData
{
    private const int MaxTableBytes = 1024 * 1024;
    private const int MaxColumns = 128;
    private const int MaxCellChars = 4096;

    internal static bool ParseJson(PlayerObject player, string json, string[] destinations)
    {
        if (json.Length > MaxBodyBytes || destinations.Length % 2 != 0) return false;
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            if (destinations.Length == 0)
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object) return false;
                var keys = document.RootElement.EnumerateObject().Take(MaxColumns).ToArray();
                foreach (JsonProperty item in keys)
                {
                    if (item.Name.Length is > 0 and <= 64 && item.Name.All(ch => char.IsLetterOrDigit(ch) || ch == '_'))
                        SetNamed(player, "Json_" + item.Name, TrimCell(JsonValue(item.Value)));
                }
                return true;
            }

            for (int i = 0; i < destinations.Length; i += 2)
            {
                if (!ValidOutput(destinations[i + 1])) return false;
            }
            for (int i = 0; i < destinations.Length; i += 2)
            {
                string value = FindJsonValue(document.RootElement, destinations[i]);
                SetOutput(player, destinations[i + 1], TrimCell(value));
            }
            return true;
        }
        catch (JsonException) { return false; }
    }

    private static string FindJsonValue(JsonElement node, string path)
    {
        foreach (string segment in path.Split('.'))
        {
            if (node.ValueKind == JsonValueKind.Object && node.TryGetProperty(segment, out JsonElement child))
                node = child;
            else if (node.ValueKind == JsonValueKind.Array && int.TryParse(segment, out int index) &&
                index >= 0 && index < node.GetArrayLength())
                node = node[index];
            else
                return string.Empty;
        }
        return JsonValue(node);
    }

    private static string JsonValue(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
            _ => value.GetRawText()
        };
    }

    internal static bool ReadTable(PlayerObject player, string path, int row)
    {
        string[] cells = null;
        try
        {
            if (row is >= 1 and <= 10_000 && OpenTable(path) is { } file)
            {
                using (file)
                {
                    cells = Path.GetExtension(path).ToLowerInvariant() switch
                    {
                        ".csv" => ReadDelimited(file, row, ","),
                        ".tsv" => ReadDelimited(file, row, "\t"),
                        ".xlsx" => ReadWorkbook(file, row),
                        _ => null
                    };
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or FormatException or MalformedLineException or XmlException)
        {
            MessageQueue.Instance.Enqueue($"脚本表格：读取失败（{ex.GetType().Name}）。");
        }

        int count = cells?.Length ?? 0;
        var countVariable = ScriptVars.Named(player, ScriptVars.VarScope.Global, "ExcelCount", false);
        int priorColumns = (int)Math.Clamp(ScriptVars.GetInt(player, countVariable), 0, MaxColumns);
        for (int i = 0; i < Math.Max(priorColumns, count); i++)
        {
            var variable = ScriptVars.Named(player, ScriptVars.VarScope.Global, "Excel" + i.ToString(CultureInfo.InvariantCulture), true);
            ScriptVars.SetString(player, variable, i < count ? TrimCell(cells[i]) : string.Empty);
        }
        ScriptVars.SetInt(player, countVariable, count);
        return cells != null;
    }

    private static FileStream OpenTable(string input)
    {
        string root = Path.GetFullPath(Path.Combine(Settings.EnvirPath, "QuestDiary"));
        string path = Path.GetFullPath(input, root);
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, comparison))
            return null;

        for (string current = path; ; current = Path.GetDirectoryName(current))
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return null;
            if (current.Equals(root, comparison)) break;
            if (Path.GetDirectoryName(current) == null) return null;
        }
        if (new FileInfo(path).Length > MaxTableBytes) return null;
        return File.OpenRead(path);
    }

    private static string[] ReadDelimited(Stream input, int row, string separator)
    {
        using var parser = new TextFieldParser(input, Utf8, detectEncoding: true);
        parser.SetDelimiters(separator);
        parser.HasFieldsEnclosedInQuotes = true;
        parser.TrimWhiteSpace = false;
        for (int i = 1; !parser.EndOfData; i++)
        {
            string[] fields = parser.ReadFields();
            if (i == row && fields.Length <= MaxColumns) return fields;
        }
        return null;
    }

    private static XDocument ReadXml(ZipArchive archive, string path)
    {
        ZipArchiveEntry entry = archive.GetEntry(path);
        if (entry == null || entry.Length > 2L * MaxTableBytes) return null;
        using Stream stream = entry.Open();
        using XmlReader parser = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            MaxCharactersInDocument = 2L * MaxTableBytes,
            XmlResolver = null
        });
        return XDocument.Load(parser);
    }

    private static string[] ReadWorkbook(Stream input, int rowNumber)
    {
        using var archive = new ZipArchive(input, ZipArchiveMode.Read);
        XNamespace main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace docRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XNamespace pkgRel = "http://schemas.openxmlformats.org/package/2006/relationships";
        string firstId = ReadXml(archive, "xl/workbook.xml")?.Descendants(main + "sheet").FirstOrDefault()?.Attribute(docRel + "id")?.Value;
        if (firstId == null) return null;

        XElement relationship = ReadXml(archive, "xl/_rels/workbook.xml.rels")?.Descendants(pkgRel + "Relationship")
            .FirstOrDefault(element => (string)element.Attribute("Id") == firstId);
        string target = (string)relationship?.Attribute("Target");
        if (string.IsNullOrEmpty(target) || (string)relationship.Attribute("TargetMode") == "External") return null;
        string sheetPath = target.StartsWith('/') ? target.TrimStart('/') : "xl/" + target;
        if (!sheetPath.StartsWith("xl/worksheets/", StringComparison.Ordinal) || sheetPath.Contains("..", StringComparison.Ordinal)) return null;

        XElement row = ReadXml(archive, sheetPath)?.Descendants(main + "row")
            .FirstOrDefault(element => (int?)element.Attribute("r") == rowNumber);
        if (row == null) return null;

        XElement[] sharedStrings = ReadXml(archive, "xl/sharedStrings.xml")?.Descendants(main + "si").ToArray() ?? Array.Empty<XElement>();
        var values = new List<string>();
        foreach (XElement cell in row.Elements(main + "c"))
        {
            int column = ColumnNumber((string)cell.Attribute("r"));
            if (column is < 1 or > MaxColumns) return null;
            while (values.Count < column) values.Add(string.Empty);
            string value = (string)cell.Element(main + "v") ?? string.Empty;
            switch ((string)cell.Attribute("t"))
            {
                case "s":
                    value = int.TryParse(value, out int index) && index >= 0 && index < sharedStrings.Length
                        ? string.Concat(sharedStrings[index].Descendants(main + "t").Select(text => text.Value))
                        : string.Empty;
                    break;
                case "inlineStr":
                    value = string.Concat(cell.Descendants(main + "t").Select(text => text.Value));
                    break;
            }
            values[column - 1] = value;
        }
        return values.ToArray();
    }

    private static int ColumnNumber(string reference)
    {
        int column = 0;
        foreach (char ch in reference ?? string.Empty)
        {
            if (ch is < 'A' or > 'Z') break;
            column = column * 26 + ch - 'A' + 1;
            if (column > MaxColumns) return column;
        }
        return column;
    }

    private static string TrimCell(string value) => value.Length > MaxCellChars ? value[..MaxCellChars] : value;
}
