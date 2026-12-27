using System.Text;
using System.Text.RegularExpressions;

namespace GomImportCheck;

public enum FileState { Normal, Encrypted, Unreadable }

/// <summary>读进来的一个文本文件。只读不改；GBK 和 UTF-8 自动分辨。</summary>
public sealed class TextFile
{
    public const int MaxBytes = 32 * 1024 * 1024;

    public required string FullPath { get; init; }
    /// <summary>相对版本文件夹的位置，报告里用。</summary>
    public required string Name { get; init; }
    public FileState State { get; private set; }
    public string Reason { get; private set; } = "";
    public string Encoding { get; private set; } = "";
    /// <summary>有些字按 GBK 也读不出来。</summary>
    public int BadCharacters { get; private set; }
    public string[] Lines { get; private set; } = [];

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly Encoding Gbk;

    static TextFile()
    {
        System.Text.Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Gbk = System.Text.Encoding.GetEncoding("GB18030");
    }

    /// <param name="script">true：按脚本检查加密（脚本一定有页面标签、# 段落或者看得懂的字）。</param>
    public static TextFile Read(string path, string name, bool script = false)
    {
        var file = new TextFile { FullPath = path, Name = name };
        try
        {
            var info = new FileInfo(path);
            if (info.Length > MaxBytes) return file.Fail(FileState.Unreadable, $"文件太大（{info.Length / 1024 / 1024} MB），没有读");
            file.Decode(File.ReadAllBytes(path), script);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            file.Fail(FileState.Unreadable, "打不开：" + error.Message);
        }
        return file;
    }

    private TextFile Fail(FileState state, string reason)
    {
        State = state;
        Reason = reason;
        Lines = [];
        return this;
    }

    private void Decode(byte[] data, bool script)
    {
        string text;
        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
            (Encoding, text) = ("UTF-8", System.Text.Encoding.UTF8.GetString(data, 3, data.Length - 3));
        else if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
            (Encoding, text) = ("UTF-16", System.Text.Encoding.Unicode.GetString(data, 2, data.Length - 2));
        else if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF)
            (Encoding, text) = ("UTF-16", System.Text.Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2));
        else
        {
            if (Garbled(data) is { } reason) { Fail(FileState.Encrypted, reason); return; }
            if (data.All(b => b < 0x80)) (Encoding, text) = ("纯英文", System.Text.Encoding.ASCII.GetString(data));
            else
                try { (Encoding, text) = ("UTF-8", StrictUtf8.GetString(data)); }
                catch (DecoderFallbackException) { (Encoding, text) = ("GBK", Gbk.GetString(data)); }
        }

        BadCharacters = text.Count(c => c == '\uFFFD');
        Lines = text.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\u001A', '\0').Split('\n');
        if (script && LooksCiphered(Lines)) Fail(FileState.Encrypted, "内容是一串串看不懂的字符，没有脚本该有的页面和命令，应该是加密脚本");
    }

    /// <summary>字节层面看是不是二进制或者加密后的乱码。</summary>
    private static string? Garbled(byte[] data)
    {
        if (data.Length < 8) return null;
        int control = 0, pairs = 0, rare = 0, broken = 0;
        for (int i = 0; i < data.Length; i++)
        {
            byte b = data[i];
            if (b < 0x20 && b is not (9 or 10 or 13 or 12 or 0x1A)) control++;
            if (b < 0x81) { if (b is 0x80 or 0x7F) broken++; continue; }
            if (b == 0xFF || i + 1 >= data.Length || data[i + 1] < 0x40 && data[i + 1] is < 0x30 or > 0x39) { broken++; continue; }
            pairs++;
            // 日常中文都在 GB2312 区；乱码会均匀散在整个 GBK 里
            if (b < 0xA1 || b > 0xF7 || data[i + 1] < 0xA1) rare++;
            i++;
        }
        if (control > Math.Max(2, data.Length / 200)) return "里面是二进制内容，应该是加密过的";
        bool utf8 = true;
        try { StrictUtf8.GetCharCount(data); } catch (DecoderFallbackException) { utf8 = false; }
        if (utf8) return null;
        if (broken > 8 && broken * 20 > pairs) return "按 GBK 和 UTF-8 都读不通，应该是加密过的";
        if (pairs >= 20 && rare * 3 > pairs) return "读出来全是生僻字乱码，应该是加密过的";
        return null;
    }

    private static readonly Regex Cipher = new(@"^[!-~]{24,}$", RegexOptions.Compiled);

    private static bool LooksCiphered(string[] lines)
    {
        int content = 0, cipher = 0, script = 0;
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] is ';') continue;
            content++;
            // 整行都是标签的也看得懂：<&Img:…>，窗口多的脚本大半都是这种
            if (line.StartsWith("[@") || line[0] is '#' or '{' or '}' or '(' || Regex.IsMatch(line, @"^<&?[A-Za-z]+:.*>")) script++;
            else if (Cipher.IsMatch(line) && !line.Contains("/@") && !line.Contains(".txt", StringComparison.OrdinalIgnoreCase)) cipher++;
        }
        return content > 0 && cipher * 2 > content && script * 10 < content;
    }

    /// <summary>;注释、//注释、空行。</summary>
    public static bool Skip(string line)
    {
        line = line.TrimStart();
        return line.Length == 0 || line[0] == ';' || line.StartsWith("//");
    }

    public static string[] Columns(string line) => line.Split([' ', '\t', '\u3000'], StringSplitOptions.RemoveEmptyEntries);

    /// <summary>命令后面紧贴着写的注释也去掉，引号里的不动。提示文字、网址不要用这个。</summary>
    public static string StripTight(string line)
    {
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
            if (line[i] == '"') quoted = !quoted;
            else if (!quoted && i > 0 && (line[i] == ';' || line[i] == '/' && line[i - 1] != ':' && i + 1 < line.Length && line[i + 1] == '/')) return line[..i].Trim();
        return line;
    }

    /// <summary>去掉行尾的 ;注释（前面要有空白，免得误伤内容里的分号）。</summary>
    public static string StripComment(string line)
    {
        var match = Regex.Match(line, @"\s+(;|//)");
        return (match.Success ? line[..match.Index] : line).Trim();
    }
}
