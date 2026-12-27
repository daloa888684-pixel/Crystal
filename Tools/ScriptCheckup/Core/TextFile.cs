// SPDX-License-Identifier: GPL-3.0-only
using System.Text;

namespace ScriptCheckup;

/// <summary>一个文本文件是用什么编码存的。</summary>
public enum Coding
{
    /// <summary>引擎读得对。</summary>
    Fine,
    /// <summary>整个文件都是老编码（ANSI / GBK），认得准。</summary>
    Old,
    /// <summary>一个文件里两种编码混着，多半是从别处粘过来几行。</summary>
    Mixed,
    /// <summary>认不准：可能是繁体的 BIG5、韩文，也可能原来就坏了。</summary>
    Unsure,
}

/// <summary>按编码读出来的文件。OldLines 是混进来的老编码行，从 1 数。</summary>
public sealed record TextFile(string Text, Coding Coding, bool Bom, IReadOnlyList<int> OldLines)
{
    internal static readonly UTF8Encoding StrictUtf8 = new(false, true);
    internal static readonly Encoding Gbk;

    static TextFile()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Gbk = Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    }

    public static TextFile Read(byte[] bytes)
    {
        if (bytes is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..]) return new(new StreamReader(new MemoryStream(bytes), true).ReadToEnd(), Coding.Fine, true, []);
        bool bom = bytes is [0xEF, 0xBB, 0xBF, ..];
        if (bom) bytes = bytes[3..];
        if (Try(StrictUtf8, bytes) is { } modern) return new(modern, Coding.Fine, bom, []);

        // 一行一行看。老编码的字偶尔也凑得成 UTF-8，但是凑不出汉字，所以读得出汉字的才算真的 UTF-8
        var rows = new List<byte[]>();
        for (int start = 0, i = 0; i <= bytes.Length; i++)
            if (i == bytes.Length || bytes[i] == '\n') { rows.Add(bytes[start..i]); start = i + 1; }
        var read = rows.ConvertAll(r => Try(StrictUtf8, r));
        if (!bom && !read.Any(t => t != null && t.Any(c => c >= 0x0800)))
            return Try(Gbk, bytes) is { } old ? new(old, Certain(bytes, old) ? Coding.Old : Coding.Unsure, false, []) : new(Encoding.GetEncoding(936).GetString(bytes), Coding.Unsure, false, []);

        var odd = Enumerable.Range(0, rows.Count).Where(i => read[i] == null).ToList();
        foreach (int i in odd) read[i] = Encoding.GetEncoding(936).GetString(rows[i]);
        return new(string.Join('\n', read), Coding.Mixed, bom, odd.ConvertAll(i => i + 1));
    }

    private static string? Try(Encoding encoding, byte[] bytes) { try { return encoding.GetString(bytes); } catch (DecoderFallbackException) { return null; } }

    /// <summary>
    /// 敢不敢说它就是简体的老编码。转错了好好的中文会变成乱码，所以宁可说拿不准：
    /// 常用字都落在 GB2312 里；繁体、日文按 GBK 读出来有一大半落在外面。韩文和很短的繁体能全落在里面，
    /// 但是都挤在前面几区，简体的中文只要有几个字就不会这样。
    /// </summary>
    private static bool Certain(byte[] bytes, string text)
    {
        int hanzi = 0, odd = 0;
        bool late = false;
        for (int i = 0; i < bytes.Length; i++)
        {
            int lead = bytes[i];
            if (lead < 0x80) continue;
            if (++i >= bytes.Length) return false;
            int trail = bytes[i];
            if (lead is >= 0xB0 and <= 0xF7 && trail >= 0xA1) { hanzi++; late |= lead > 0xC8; }
            else if (!(lead is >= 0xA1 and <= 0xA3 && trail >= 0xA1 || lead == 0xA9 && trail is >= 0xA4 and <= 0xEF)) odd++;
        }
        return late && odd * 50 <= hanzi && !text.Any(c => c is >= '\uE000' and <= '\uF8FF') && Gbk.GetBytes(text).AsSpan().SequenceEqual(bytes);
    }

    /// <summary>第 3、8、12 行。</summary>
    public static string Rows(IReadOnlyList<int> rows) => $"第 {string.Join("、", rows.Take(8))}{(rows.Count > 8 ? $" 等 {rows.Count}" : "")} 行";

    /// <summary>服务端开着的时候，它正在写的文件也读得出来。读不了的返回空。</summary>
    internal static byte[]? Bytes(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var bytes = new byte[stream.Length];
            int got = 0;
            while (got < bytes.Length && stream.Read(bytes, got, bytes.Length - got) is > 0 and var n) got += n;
            return got == bytes.Length ? bytes : bytes[..got];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }
}
