using Microsoft.VisualBasic.FileIO;
using System.Text;

namespace Server.MirDatabase;

public static class EditorCsv
{
    public static string ReadText(string file)
    {
        byte[] bytes = File.ReadAllBytes(file);
        try
        {
            using var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false, true), true);
            return reader.ReadToEnd();
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(bytes);
        }
    }

    public static string[] ReadLines(string file)
    {
        try
        {
            using var reader = new StringReader(ReadText(file));
            var rows = new List<string>();
            while (reader.ReadLine() is { } row) rows.Add(row);
            return rows.ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            MessageQueue.Instance.Enqueue($"表格导入 {file} 读取失败，{ex.Message}");
            return [];
        }
    }

    public static string Format(params object[] fields) =>
        string.Join(",", fields.Select(value => "\"" + (value?.ToString() ?? "").Replace("\"", "\"\"") + "\""));

    private static TextFieldParser Open(string text)
    {
        var parser = new TextFieldParser(new StringReader(text)) { TrimWhiteSpace = false, HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(",");
        return parser;
    }

    internal static string Parse(string text, Func<string[], string> accept)
    {
        using var parser = Open(text);
        try
        {
            var cells = parser.ReadFields();
            return cells != null && parser.EndOfData ? accept(cells) : "应为一行数据";
        }
        catch (MalformedLineException) { return "引号格式不正确"; }
    }

    public static string Import(string file, string header, Func<string[], string> accept)
    {
        int count = 0;
        var errors = new List<string>();
        void Reject(long line, string reason)
        {
            string error = $"第 {line} 行未导入，{reason}";
            errors.Add(error);
            MessageQueue.Instance.Enqueue($"表格导入 {file} {error}");
        }
        try
        {
            string text = ReadText(file);
            using var parser = Open(text);
            // ReadFields 会自动越过空白行，LineNumber 此时仍指向前一个记录后的第一行。
            using var source = new StringReader(text);
            long physical = 0;
            if (parser.EndOfData) Reject(1, "缺少表头");
            bool first = true;
            while (!parser.EndOfData)
            {
                long next = parser.LineNumber;
                while (source.ReadLine() is { } raw)
                {
                    physical++;
                    if (physical >= next && !string.IsNullOrWhiteSpace(raw)) break;
                }
                long line = physical;
                try
                {
                    string[] fields = parser.ReadFields();
                    if (first)
                    {
                        if (!fields.SequenceEqual(header.Split(','), StringComparer.OrdinalIgnoreCase))
                        {
                            Reject(line, "表头与导出格式不一致，请核对文件和列顺序");
                            break;
                        }
                        first = false;
                        continue;
                    }
                    string reason = accept(fields);
                    if (reason == null) count++;
                    else Reject(line, reason);
                }
                catch (MalformedLineException ex)
                {
                    Reject(ex.LineNumber, "引号格式不正确");
                    if (first) break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            Reject(1, $"文件读取失败，请检查文件和编码。{ex.Message}");
        }
        return $"已导入 {count} 行，未导入 {errors.Count} 行。" + string.Concat(errors.Select(s => Environment.NewLine + s));
    }
}
