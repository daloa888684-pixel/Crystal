// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;

namespace DropTool;

/// <summary>给用户看的错误，直接显示原话。</summary>
public sealed class UserException(string message) : Exception(message);

/// <summary>
/// 一个爆率文件。每一行连同它自己的换行符一起记着，没改的行写回去一个字节都不变。
/// 分行和认编码的规则跟引擎用的 File.ReadAllLines 一样。
/// </summary>
public sealed class TextFile
{
    private static readonly UTF8Encoding Strict = new(false, true);
    private readonly bool _bom;

    /// <summary>相对 Envir\Drops 的位置，统一用 / 分隔。</summary>
    public string Name { get; }
    public string[] Lines { get; }
    private readonly string[] _ends;
    /// <summary>编码有问题时说明原因。这种文件只查不改。</summary>
    public string Trouble { get; } = "";
    public string Hash { get; }

    public TextFile(string name, byte[] bytes)
    {
        Name = name;
        Hash = HashOf(bytes);
        string text;
        if (bytes is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..])
        {
            Trouble = "文件是 UTF-16 编码，要用记事本另存为 UTF-8";
            text = (bytes[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(bytes, 2, bytes.Length - 2);
        }
        else
        {
            _bom = bytes is [0xEF, 0xBB, 0xBF, ..];
            var body = bytes.AsSpan(_bom ? 3 : 0);
            try { text = Strict.GetString(body); }
            catch (DecoderFallbackException)
            {
                Trouble = "文件不是 UTF-8 编码（多半是 GBK），引擎读不出里面的中文，要用记事本另存为 UTF-8";
                text = Encoding.UTF8.GetString(body);
            }
        }
        (Lines, _ends) = Split(text);
    }

    private TextFile(TextFile from, string[] lines, string[] ends)
    {
        (Name, Lines, _ends, _bom) = (from.Name, lines, ends, from._bom);
        Hash = HashOf(ToBytes());
    }

    private static (string[], string[]) Split(string text)
    {
        var lines = new List<string>();
        var ends = new List<string>();
        for (int start = 0; start < text.Length;)
        {
            int at = text.AsSpan(start).IndexOfAny('\r', '\n');
            if (at < 0) { lines.Add(text[start..]); ends.Add(""); break; }
            at += start;
            int length = text[at] == '\r' && at + 1 < text.Length && text[at + 1] == '\n' ? 2 : 1;
            lines.Add(text[start..at]);
            ends.Add(text.Substring(at, length));
            start = at + length;
        }
        return (lines.ToArray(), ends.ToArray());
    }

    public static string HashOf(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    public byte[] ToBytes()
    {
        var text = new StringBuilder();
        for (int i = 0; i < Lines.Length; i++) text.Append(Lines[i]).Append(_ends[i]);
        byte[] body = Strict.GetBytes(text.ToString());
        return _bom ? [0xEF, 0xBB, 0xBF, .. body] : body;
    }

    /// <summary>换掉几行，在末尾加几行。别的行原样。</summary>
    public TextFile With(IReadOnlyDictionary<int, string> replaced, IReadOnlyList<string> added)
    {
        if (Trouble.Length > 0) throw new UserException($"{Name}：{Trouble}，改好编码再来。");
        var lines = Lines.ToList();
        var ends = _ends.ToList();
        foreach (var (line, text) in replaced) lines[line] = text;
        if (added.Count > 0)
        {
            string end = _ends.FirstOrDefault(e => e.Length > 0) ?? "\r\n";
            if (ends.Count > 0 && ends[^1].Length == 0) ends[^1] = end;
            foreach (string text in added) { lines.Add(text); ends.Add(end); }
        }
        return new TextFile(this, lines.ToArray(), ends.ToArray());
    }
}
