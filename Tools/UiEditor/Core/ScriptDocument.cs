// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using PatchConverter;

namespace UiEditor;

/// <summary>
/// 一份脚本，按行存放。工具只改界面那几行里要改的那几段，其他行、空格、注释、换行方式一个字都不动。
/// </summary>
public sealed class ScriptDocument
{
    private readonly Stack<string[]> _undo = new(), _redo = new();
    private string[] _saved = [];
    private byte[] _diskBytes = [];

    public List<string> Lines { get; private set; } = [];
    public string? Path { get; private set; }
    public string NewLine { get; private set; } = "\r\n";
    public bool HasBom { get; private set; } = true;
    private bool _endsWithNewLine = true;

    /// <summary>打开的是老编码（GBK）文件。引擎按 UTF-8 读，会读成乱码；保存时转成 UTF-8。</summary>
    public bool WasGbk { get; private set; }

    public bool IsDirty => WasGbk || MixedLines.Count > 0 || !Lines.SequenceEqual(_saved);
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public static ScriptDocument FromText(string text)
    {
        var document = new ScriptDocument();
        document.SetText(text);
        return document;
    }

    public static ScriptDocument Open(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length > 16 * 1024 * 1024) throw new UserException("这个文件太大，不像脚本");
        var document = new ScriptDocument { Path = System.IO.Path.GetFullPath(path), _diskBytes = bytes };
        document.SetText(document.Decode(bytes));
        document._saved = document.Lines.ToArray();
        return document;
    }

    /// <summary>UTF-8 里混进来的老编码行，从 0 数。只有这几行按老编码读，别的不动。</summary>
    public List<int> MixedLines { get; private set; } = [];
    /// <summary>两种编码都读不出来的行。保存会丢内容，所以不让存。</summary>
    public List<int> BrokenLines { get; private set; } = [];

    private string Decode(byte[] bytes)
    {
        HasBom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        if (!HasBom && bytes.Length >= 2 && (bytes[0], bytes[1]) is (0xFF, 0xFE) or (0xFE, 0xFF))
        {
            // 引擎读 UTF-16 没问题，保存时统一成带标记的 UTF-8
            HasBom = true;
            return (bytes[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(bytes, 2, bytes.Length - 2);
        }
        if (HasBom) bytes = bytes[3..];
        var strict = new UTF8Encoding(false, true);
        try { return strict.GetString(bytes); }
        catch (DecoderFallbackException) { }

        // 一行一行看是哪种编码。老编码的一两个字偶尔也凑得成 UTF-8，但凑不出汉字，所以有汉字才算真的 UTF-8
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var old = Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        var rows = new List<byte[]>();
        for (int start = 0, i = 0; i <= bytes.Length; i++)
            if (i == bytes.Length || bytes[i] == '\n') { rows.Add(bytes[start..i]); start = i + 1; }
        string? Try(Encoding encoding, byte[] row) { try { return encoding.GetString(row); } catch (DecoderFallbackException) { return null; } }
        var modern = rows.Select(r => Try(strict, r)).ToList();
        bool mixed = modern.Any(t => t != null && t.Any(c => c >= 0x0800));
        var text = new string[rows.Count];
        for (int i = 0; i < rows.Count; i++)
        {
            bool plain = rows[i].All(b => b < 0x80);
            if (plain || mixed && modern[i] != null) { text[i] = modern[i]!; continue; }
            if (Try(old, rows[i]) is { } read && !read.Any(c => c is >= (char)0xE000 and <= (char)0xF8FF)) { text[i] = read; if (mixed) MixedLines.Add(i); continue; }
            text[i] = Encoding.UTF8.GetString(rows[i]);
            BrokenLines.Add(i);
        }
        WasGbk = !mixed;
        if (WasGbk) HasBom = true;
        return string.Join('\n', text);
    }

    /// <summary>行号写给人看：第 3、8、12 行。</summary>
    public static string Rows(IReadOnlyList<int> rows) => $"第 {string.Join("、", rows.Take(8).Select(r => r + 1))}{(rows.Count > 8 ? $" 等 {rows.Count}" : "")} 行";

    private void SetText(string text)
    {
        NewLine = text.Contains("\r\n") || !text.Contains('\n') ? "\r\n" : "\n";
        _endsWithNewLine = text.EndsWith('\n');
        Lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        if (_endsWithNewLine) Lines.RemoveAt(Lines.Count - 1);
    }

    public string Text => string.Join(NewLine, Lines) + (_endsWithNewLine ? NewLine : "");

    /// <summary>磁盘上的文件在打开以后被别的程序改过。</summary>
    public bool ChangedOnDisk => Path != null && File.Exists(Path) && !File.ReadAllBytes(Path).AsSpan().SequenceEqual(_diskBytes);

    public void Save(string path, string backupFolder)
    {
        if (BrokenLines.Count > 0) throw new UserException($"{Rows(BrokenLines)}原来就是乱码，两种编码都读不出来，存了会丢内容。先用记事本把这几行改好，再重新打开");
        path = System.IO.Path.GetFullPath(path);
        byte[] bytes = [.. HasBom ? Encoding.UTF8.Preamble : [], .. Encoding.UTF8.GetBytes(Text)];
        if (File.Exists(path))
        {
            Directory.CreateDirectory(backupFolder);
            string name = $"{System.IO.Path.GetFileNameWithoutExtension(path)}_{DateTime.Now:yyyyMMdd_HHmmss_fff}.txt";
            File.Copy(path, System.IO.Path.Combine(backupFolder, name), true);
        }
        string temporary = path + ".正在保存";
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, path, true);
        Path = path;
        _diskBytes = bytes;
        _saved = Lines.ToArray();
        WasGbk = false;
        MixedLines = [];
    }

    // ---------------- 撤销 ----------------

    /// <summary>改之前叫一次。连着拖动算一步，由界面决定什么时候叫。</summary>
    public void Checkpoint()
    {
        if (_undo.Count > 0 && _undo.Peek().SequenceEqual(Lines)) return;
        _undo.Push(Lines.ToArray());
        _redo.Clear();
    }

    public void Undo() => Step(_undo, _redo);
    public void Redo() => Step(_redo, _undo);

    private void Step(Stack<string[]> from, Stack<string[]> to)
    {
        while (from.TryPop(out var state))
        {
            if (state.SequenceEqual(Lines)) continue; // 记了一步，后来其实没有改
            to.Push(Lines.ToArray());
            Lines = state.ToList();
            return;
        }
    }

    // ---------------- 行里的段 ----------------

    /// <summary>按引擎的断法切段：引号外的空白才断开。同时给出每段的位置，方便只换其中一段。</summary>
    public static List<(int Start, int Length)> Split(string line)
    {
        var result = new List<(int, int)>();
        bool quote = false;
        int start = -1;
        for (int i = 0; i <= line.Length; i++)
        {
            bool end = i == line.Length || (!quote && char.IsWhiteSpace(line[i]));
            if (!end)
            {
                if (start < 0) start = i;
                if (line[i] == '"') quote = !quote;
            }
            else if (start >= 0)
            {
                result.Add((start, i - start));
                start = -1;
            }
        }
        return result;
    }

    public static string[] Tokens(string line) => Split(line).Select(p => line.Substring(p.Start, p.Length)).ToArray();

    public void SetToken(int line, int index, string value)
    {
        string text = Lines[line];
        var (start, length) = Split(text)[index];
        Lines[line] = text[..start] + value + text[(start + length)..];
    }

    /// <summary>把用户打的文字变成脚本里带引号的一段。脚本里引号和换行放不进去，换成最接近的写法。</summary>
    public static string Quote(string text)
    {
        var result = new StringBuilder("\"");
        bool open = true;
        foreach (char c in text.Replace("\r\n", "\n"))
        {
            if (c == '"') { result.Append(open ? '“' : '”'); open = !open; }
            else result.Append(char.IsControl(c) ? ' ' : c);
        }
        return result.Append('"').ToString();
    }

    public static string Unquote(string token) =>
        token.Length >= 2 && token[0] == '"' && token[^1] == '"' ? token[1..^1] : token;

    /// <summary>物品名、页名这类平时不带引号的段，有空格时才加引号。</summary>
    public static string QuoteIfNeeded(string text)
    {
        text = text.Trim().Replace("\"", "");
        return text.Length == 0 || text.Any(char.IsWhiteSpace) ? "\"" + text + "\"" : text;
    }

    public static bool IsHeader(string line) => line.StartsWith("[") && line.EndsWith("]");
}
