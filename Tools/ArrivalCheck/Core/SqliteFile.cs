using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using GomImportCheck;

namespace ArrivalCheck;

/// <summary>SQLite 数据库。按公开的文件格式只读地翻一遍，不用装别的东西，不支持加密的。</summary>
public sealed class SqliteFile
{
    private readonly byte[] _data;
    private readonly int _page, _usable;
    private readonly Encoding _text;
    public sealed record Table(string Name, string[] Columns, int Root);
    public List<Table> Tables { get; } = [];

    public static bool Is(ReadOnlySpan<byte> head) => head.StartsWith("SQLite format 3\0"u8);

    public SqliteFile(string path)
    {
        if (new FileInfo(path).Length > 512L * 1024 * 1024) throw new UserException("文件太大，没有读");
        _data = File.ReadAllBytes(path);
        if (_data.Length < 100 || !Is(_data)) throw new UserException("不是 SQLite 数据库，或者整个加密了");
        _page = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(16)) is 1 ? 65536 : BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(16));
        _usable = _page - _data[20];
        if (_page < 512 || _usable < 480) throw new UserException("数据库头不对，文件可能坏了");
        _text = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(56)) switch { 2 => Encoding.Unicode, 3 => Encoding.BigEndianUnicode, _ => Encoding.UTF8 };
        foreach (string[] row in Rows(1))
            if (row.Length >= 5 && row[0] == "table" && !row[1].StartsWith("sqlite_") && int.TryParse(row[3], out int root)) Tables.Add(new(row[1], Columns(row[4]), root));
    }

    /// <summary>从建表语句里取列名。</summary>
    private static string[] Columns(string sql)
    {
        int open = sql.IndexOf('(');
        if (open < 0) return [];
        var parts = new List<string>();
        var part = new StringBuilder();
        int depth = 0;
        char quote = '\0';
        foreach (char c in sql[(open + 1)..])
        {
            if (quote != '\0') { part.Append(c); if (c == quote) quote = '\0'; continue; }
            if (c is '"' or '\'' or '`') quote = c;
            else if (c == '[') quote = ']';
            else if (c == '(') depth++;
            else if (c == ')' && depth-- == 0) break;
            else if (c == ',' && depth == 0) { parts.Add(part.ToString()); part.Clear(); continue; }
            part.Append(c);
        }
        parts.Add(part.ToString());
        return parts.Select(p => p.Trim()).Where(p => p.Length > 0).Select(p => p[0] switch
        {
            '"' or '\'' or '`' => p[1..Math.Max(1, p.IndexOf(p[0], 1))],
            '[' => p[1..Math.Max(1, p.IndexOf(']'))],
            _ => p.Split([' ', '\t', '\r', '\n'], 2)[0],
        }).Where(n => n.ToUpperInvariant() is not ("PRIMARY" or "UNIQUE" or "CHECK" or "FOREIGN" or "CONSTRAINT")).ToArray();
    }

    public IEnumerable<string[]> Rows(Table table) => Rows(table.Root);

    private IEnumerable<string[]> Rows(int root)
    {
        var queue = new Stack<int>([root]);
        var seen = new HashSet<int>();
        while (queue.Count > 0)
        {
            int number = queue.Pop();
            long start = (long)(number - 1) * _page;
            if (number < 1 || start + _page > _data.Length) throw new UserException("数据库文件不完整");
            if (!seen.Add(number)) throw new UserException("数据库的页互相绕圈，文件可能坏了");
            int page = (int)start, head = page + (number == 1 ? 100 : 0), type = _data[head], cells = U16(head + 3);
            if (type is not (5 or 13)) throw new UserException("数据库的页类型不对，文件可能坏了或者加密了");
            int list = head + (type == 5 ? 12 : 8);
            if (type == 5) queue.Push(I32(head + 8));
            for (int i = cells - 1; i >= 0 && type == 5; i--) queue.Push(I32(page + U16(list + i * 2)));
            for (int i = 0; i < cells && type == 13; i++) yield return Record(page + U16(list + i * 2));
        }
    }

    private int U16(int at) => BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(at));
    private int I32(int at) => BinaryPrimitives.ReadInt32BigEndian(_data.AsSpan(at));

    private static long Varint(ReadOnlySpan<byte> data, ref int at)
    {
        long value = 0;
        for (int i = 0; i < 9; i++)
        {
            byte b = data[at++];
            if (i == 8) return value << 8 | b;
            value = value << 7 | (long)(b & 0x7F);
            if (b < 0x80) break;
        }
        return value;
    }

    private string[] Record(int at)
    {
        long size = Varint(_data, ref at), id = Varint(_data, ref at);
        if (size is < 0 or > 64 * 1024 * 1024) throw new UserException("数据库里有一行长度不对，文件可能坏了");
        // 一行太长时，后半截放在别的页
        int most = _usable - 35, least = (_usable - 12) * 32 / 255 - 23, here = (int)size;
        if (size > most) { here = least + (int)((size - least) % (_usable - 4)); if (here > most) here = least; }
        byte[] body = new byte[size];
        _data.AsSpan(at, here).CopyTo(body);
        for (int done = here, next = size > here ? I32(at + here) : 0; done < size;)
        {
            long start = (long)(next - 1) * _page;
            if (next < 1 || start + _page > _data.Length) throw new UserException("数据库文件不完整");
            int take = (int)Math.Min(size - done, _usable - 4);
            _data.AsSpan((int)start + 4, take).CopyTo(body.AsSpan(done));
            done += take;
            next = I32((int)start);
        }
        int cursor = 0, end = (int)Varint(body, ref cursor), value = end;
        var row = new List<string>();
        while (cursor < end)
        {
            long type = Varint(body, ref cursor);
            int length = type switch { 0 or 8 or 9 => 0, >= 1 and <= 4 => (int)type, 5 => 6, 6 or 7 => 8, >= 12 => (int)((type - 12) / 2), _ => throw new UserException("数据库里有认不得的数据") };
            var raw = body.AsSpan(value, length);
            row.Add(type switch
            {
                0 => "", 8 => "0", 9 => "1",
                7 => BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64BigEndian(raw)).ToString(CultureInfo.InvariantCulture),
                <= 6 => Integer(raw).ToString(CultureInfo.InvariantCulture),
                _ when type % 2 == 1 => Text(raw),
                _ => "",
            });
            value += length;
        }
        // 自增编号那一列存的是空，值就是行号
        if (row.Count > 0 && row[0].Length == 0) row[0] = id.ToString(CultureInfo.InvariantCulture);
        return row.ToArray();
    }

    /// <summary>有些老工具把 GBK 直接塞进 UTF-8 的库里。</summary>
    private string Text(ReadOnlySpan<byte> raw)
    {
        string text = _text.GetString(raw);
        return text.Contains('\uFFFD') ? Gbk.GetString(raw) : text;
    }

    private static readonly Encoding Gbk = MakeGbk();
    private static Encoding MakeGbk() { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); return Encoding.GetEncoding("GB18030"); }

    private static long Integer(ReadOnlySpan<byte> raw)
    {
        long value = (sbyte)raw[0];
        foreach (byte b in raw[1..]) value = value << 8 | b;
        return value;
    }
}
