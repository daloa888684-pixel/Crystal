using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace GomImportCheck;

/// <summary>一张数据表：列名 + 每行文字。</summary>
public sealed record Table(string Name, string[] Columns, List<string[]> Rows)
{
    internal string Source { get; set; } = Name;
    internal int[]? SourceLines { get; init; }
    public int Column(params string[] names)
    {
        foreach (string name in names)
            for (int i = 0; i < Columns.Length; i++)
                if (Columns[i].Trim().Equals(name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
}

internal static class Gbk
{
    private static readonly Encoding Page;
    static Gbk()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Page = Encoding.GetEncoding("GB18030");
    }
    public static string Get(ReadOnlySpan<byte> data) => Page.GetString(data);
}

/// <summary>Paradox 表（DBC2000 / BDE 的 StdItems.DB、Monster.DB、Magic.DB）。只读，按公开的文件格式直接读，不用装 BDE。</summary>
public static class ParadoxFile
{
    public static Table Read(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        if (data.Length < 0x78) throw new UserException("文件太短，不是完整的数据库");
        int U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at));
        int recordSize = U16(0), headerSize = U16(2), type = data[4], blockSize = data[5] * 1024, records = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(6));
        int fields = U16(0x21), version = data[0x39];
        if (type is not (0 or 2) || recordSize == 0 || headerSize < 0x58 || headerSize > data.Length || blockSize is 0 or > 32768 || fields is 0 or > 255 || records < 0)
            throw new UserException("不是 DBC2000（Paradox）格式的数据库");
        // 新一点的表，这里固定写 FF00FF00，真正的密码标记在 0x5C
        uint secret = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0x25));
        if (secret == 0xFF00FF00) secret = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0x5C));
        if (secret != 0) throw new UserException("这个数据库设了密码");

        int info = version >= 5 ? 0x78 : 0x58, names = info + fields * 2 + 4 + fields * 4 + (version >= 0x0C ? 261 : 79);
        var types = new (int Type, int Size)[fields];
        for (int i = 0; i < fields; i++)
        {
            types[i] = (data[info + i * 2], data[info + i * 2 + 1]);
            if (types[i].Type == 0x17) types[i].Size = 17;
        }
        if (types.Sum(t => t.Size) != recordSize) throw new UserException("字段长度对不上，文件可能坏了");
        var columns = new string[fields];
        for (int i = 0; i < fields; i++)
        {
            int end = Array.IndexOf(data, (byte)0, names);
            if (end < 0 || end >= headerSize) throw new UserException("字段名读不出来，文件可能坏了");
            columns[i] = Gbk.Get(data.AsSpan(names, end - names));
            names = end + 1;
        }

        var rows = new List<string[]>(Math.Min(records, 100000));
        var seen = new HashSet<int>();
        for (int block = U16(0x0E); block != 0 && seen.Add(block);)
        {
            int at = headerSize + (block - 1) * blockSize;
            if (at + 6 > data.Length) break;
            int next = U16(at), last = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(at + 4));
            for (int offset = 0; offset <= last; offset += recordSize)
            {
                int start = at + 6 + offset;
                if (start + recordSize > data.Length) break;
                var row = new string[fields];
                for (int i = 0; i < fields; start += types[i].Size, i++) row[i] = Value(types[i].Type, data.AsSpan(start, types[i].Size));
                rows.Add(row);
            }
            block = next;
        }
        if (rows.Count != records) throw new UserException($"表头写着 {records} 行，只读到 {rows.Count} 行，文件可能坏了");
        return new(Path.GetFileNameWithoutExtension(path), columns, rows);
    }

    private static string Value(int type, ReadOnlySpan<byte> raw)
    {
        if (type == 1)
        {
            int end = raw.IndexOf((byte)0);
            return Gbk.Get(end < 0 ? raw : raw[..end]).Trim();
        }
        if (raw.IndexOfAnyExcept((byte)0) < 0) return "";
        switch (type)
        {
            case 3: return ((short)(BinaryPrimitives.ReadUInt16BigEndian(raw) ^ 0x8000)).ToString(CultureInfo.InvariantCulture);
            case 4 or 0x16: return ((int)(BinaryPrimitives.ReadUInt32BigEndian(raw) ^ 0x80000000)).ToString(CultureInfo.InvariantCulture);
            case 5 or 6:
                ulong bits = BinaryPrimitives.ReadUInt64BigEndian(raw);
                bits = (bits & 0x8000000000000000) != 0 ? bits ^ 0x8000000000000000 : ~bits;
                return BitConverter.UInt64BitsToDouble(bits).ToString(CultureInfo.InvariantCulture);
            case 9: return raw[0] == 0x81 ? "1" : "0";
            default: return "";
        }
    }
}

/// <summary>Access 数据库（.mdb，Access 97 到 2003）。只读，按公开的文件格式直接读，不用装 Access。</summary>
public sealed class AccessFile
{
    private readonly byte[] _data;
    private readonly bool _jet4;
    private readonly int _page;

    private sealed record Column(string Name, int Type, int Number, int Variable, int Fixed, bool IsFixed, int Size);

    public AccessFile(string path)
    {
        _data = File.ReadAllBytes(path);
        if (_data.Length < 4096 || Encoding.ASCII.GetString(_data, 4, 12) is not ("Standard Jet" or "Standard ACE"))
            throw new UserException("不是 Access 数据库");
        int version = _data[0x14];
        _jet4 = version != 0;
        _page = _jet4 ? 4096 : 2048;
        if (version > 3) throw new UserException("Access 版本太新（2010 以后的 .accdb），在 Access 里另存为 2002-2003 格式的 .mdb");

        // 文件头用公开的固定密钥盖过一层；这里只看有没有设密码、有没有整库加密，设了就停下让用户自己去掉
        byte[] header = Rc4([0xC7, 0xDA, 0x39, 0x6B], _data.AsSpan(0x18, _jet4 ? 128 : 126));
        if (BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(0x3E - 0x18)) != 0) throw new UserException("这个数据库整个加密了");
        byte[] password = header.AsSpan(0x42 - 0x18, _jet4 ? 40 : 20).ToArray();
        if (_jet4)
        {
            double date = BitConverter.ToDouble(header, 0x72 - 0x18);
            byte[] mask = BitConverter.GetBytes((int)date);
            for (int i = 0; i < password.Length; i++) password[i] ^= mask[i % 4];
        }
        if (password.Any(b => b != 0) && !password.SequenceEqual(EmptyJet3)) throw new UserException("这个数据库设了密码");
    }

    private static readonly byte[] EmptyJet3 = [0x86, 0xFB, 0xEC, 0x37, 0x5D, 0x44, 0x9C, 0xFA, 0xC6, 0x5E, 0x28, 0xE6, 0x13, 0xB6, 0x8A, 0x60, 0x54, 0x94, 0x7B, 0x36];

    private static byte[] Rc4(byte[] key, ReadOnlySpan<byte> input)
    {
        var s = new byte[256];
        for (int i = 0; i < 256; i++) s[i] = (byte)i;
        for (int i = 0, j = 0; i < 256; i++) { j = (j + s[i] + key[i % key.Length]) & 255; (s[i], s[j]) = (s[j], s[i]); }
        byte[] output = input.ToArray();
        for (int n = 0, i = 0, j = 0; n < output.Length; n++)
        {
            i = (i + 1) & 255; j = (j + s[i]) & 255; (s[i], s[j]) = (s[j], s[i]);
            output[n] ^= s[(s[i] + s[j]) & 255];
        }
        return output;
    }

    public List<Table> ReadTables(Func<string, bool> wanted)
    {
        var catalog = ReadTable("MSysObjects", 2);
        int id = catalog.Column("Id"), name = catalog.Column("Name"), type = catalog.Column("Type");
        if (id < 0 || name < 0 || type < 0) throw new UserException("读不出数据库里有哪些表");
        return catalog.Rows.Where(r => r[type] == "1" && wanted(r[name])).Select(r => ReadTable(r[name], int.Parse(r[id], CultureInfo.InvariantCulture) & 0xFFFFFF)).ToList();
    }

    private int U16(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadUInt16LittleEndian(data[at..]);
    private int I32(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadInt32LittleEndian(data[at..]);
    private ReadOnlySpan<byte> PageAt(int number) => (long)(number + 1) * _page <= _data.Length && number >= 0
        ? _data.AsSpan(number * _page, _page) : throw new UserException("数据库文件不完整");

    private Table ReadTable(string name, int definition)
    {
        // 表结构可能跨好几页，先接起来
        var bytes = new List<byte>(PageAt(definition).ToArray());
        if (bytes[0] != 2) throw new UserException($"表 {name} 的结构读不出来");
        for (int next = I32(PageAt(definition), 4), guard = 0; next != 0 && guard < 64; guard++)
        {
            bytes.AddRange(PageAt(next)[8..].ToArray());
            next = I32(PageAt(next), 4);
        }
        byte[] tdef = bytes.ToArray();
        int count = U16(tdef, _jet4 ? 45 : 25), indexes = I32(tdef, _jet4 ? 51 : 31), entry = _jet4 ? 25 : 18;
        int at = (_jet4 ? 63 : 43) + indexes * (_jet4 ? 12 : 8), names = at + count * entry;
        var columns = new Column[count];
        for (int i = 0; i < count; i++, at += entry)
        {
            string text;
            if (_jet4) { int length = U16(tdef, names); text = Encoding.Unicode.GetString(tdef, names + 2, length); names += 2 + length; }
            else { int length = tdef[names]; text = Gbk.Get(tdef.AsSpan(names + 1, length)); names += 1 + length; }
            columns[i] = _jet4
                ? new(text, tdef[at], U16(tdef, at + 5), U16(tdef, at + 7), U16(tdef, at + 21), (tdef[at + 15] & 1) != 0, U16(tdef, at + 23))
                : new(text, tdef[at], tdef[at + 1], U16(tdef, at + 3), U16(tdef, at + 14), (tdef[at + 13] & 1) != 0, U16(tdef, at + 16));
        }

        var rows = new List<string[]>();
        for (int number = 1; (long)(number + 1) * _page <= _data.Length; number++)
        {
            var page = PageAt(number);
            if (page[0] != 1 || I32(page, 4) != definition) continue;
            for (int i = 0; i < U16(page, _jet4 ? 12 : 8); i++)
            {
                if (Row(number, i, out bool deleted, out bool moved) is not { } row || deleted) continue;
                if (moved)
                {
                    if (row.Length < 4) continue;
                    int pointer = I32(row, 0);
                    row = Row(pointer >>> 8, pointer & 255, out _, out _);
                    if (row == null) continue;
                }
                rows.Add(Crack(columns, row));
            }
        }
        return new(name, columns.Select(c => c.Name).ToArray(), rows);
    }

    private byte[]? Row(int number, int index, out bool deleted, out bool moved)
    {
        var page = PageAt(number);
        int table = (_jet4 ? 14 : 10) + index * 2, raw = U16(page, table);
        deleted = (raw & 0x8000) != 0;
        moved = (raw & 0x4000) != 0;
        int start = raw & 0x1FFF, end = index == 0 ? _page : U16(page, table - 2) & 0x1FFF;
        return start < end && end <= _page ? page[start..end].ToArray() : null;
    }

    private string[] Crack(Column[] columns, byte[] row)
    {
        int width = _jet4 ? 2 : 1, stored = _jet4 ? U16(row, 0) : row[0], mask = (stored + 7) / 8, last = row.Length - 1;
        int variable = 0;
        int[] offsets = [];
        if (columns.Any(c => !c.IsFixed))
        {
            if (_jet4)
            {
                variable = U16(row, last - mask - 1);
                offsets = Enumerable.Range(0, variable + 1).Select(i => U16(row, last - mask - 3 - i * 2)).ToArray();
            }
            else
            {
                variable = row[last - mask];
                int jumps = (row.Length - 1) / 256, pointer = last - mask - jumps - 1, used = 0;
                if ((pointer - variable) / 256 < jumps) jumps--;
                offsets = new int[variable + 1];
                for (int i = 0; i <= variable; i++)
                {
                    while (used < jumps && i == row[last - mask - used - 1]) used++;
                    offsets[i] = row[pointer - i] + used * 256;
                }
            }
        }
        var values = new string[columns.Length];
        for (int i = 0; i < columns.Length; i++)
        {
            var column = columns[i];
            bool present = column.Number < stored && (row[row.Length - mask + column.Number / 8] & 1 << column.Number % 8) != 0;
            if (column.Type == 1) { values[i] = present ? "1" : "0"; continue; }
            int start, size;
            if (column.IsFixed) (start, size) = (width + column.Fixed, column.Size);
            else if (column.Variable < variable) (start, size) = (offsets[column.Variable], offsets[column.Variable + 1] - offsets[column.Variable]);
            else present = (start = size = 0) != 0;
            values[i] = present && size >= 0 && start + size <= row.Length ? Value(column.Type, row.AsSpan(start, size)) : "";
        }
        return values;
    }

    private string Value(int type, ReadOnlySpan<byte> raw) => type switch
    {
        2 when raw.Length >= 1 => raw[0].ToString(CultureInfo.InvariantCulture),
        3 when raw.Length >= 2 => BinaryPrimitives.ReadInt16LittleEndian(raw).ToString(CultureInfo.InvariantCulture),
        4 when raw.Length >= 4 => BinaryPrimitives.ReadInt32LittleEndian(raw).ToString(CultureInfo.InvariantCulture),
        6 when raw.Length >= 4 => BinaryPrimitives.ReadSingleLittleEndian(raw).ToString(CultureInfo.InvariantCulture),
        7 when raw.Length >= 8 => BinaryPrimitives.ReadDoubleLittleEndian(raw).ToString(CultureInfo.InvariantCulture),
        10 => Text(raw),
        _ => "",
    };

    private string Text(ReadOnlySpan<byte> raw)
    {
        if (!_jet4) return Gbk.Get(raw).Trim();
        if (raw.Length < 2 || raw[0] != 0xFF || raw[1] != 0xFE) return Encoding.Unicode.GetString(raw).Trim();
        // 压缩写法：单字节和双字节两种状态，碰到 0 切换
        var text = new StringBuilder();
        bool single = true;
        for (int i = 2; i < raw.Length;)
            if (raw[i] == 0) { single = !single; i++; }
            else if (single) text.Append((char)raw[i++]);
            else { if (i + 1 < raw.Length) text.Append((char)(raw[i] | raw[i + 1] << 8)); i += 2; }
        return text.ToString().Trim();
    }
}

/// <summary>导出来的 CSV / TXT 表：第一行是列名。</summary>
public static class TextTable
{
    public static Table Read(string path)
    {
        var file = TextFile.Read(path, Path.GetFileName(path));
        if (file.State != FileState.Normal) throw new UserException(file.Reason);
        var positions = Enumerable.Range(0, file.Lines.Length).Where(i => file.Lines[i].Trim().Length > 0).ToArray();
        var lines = positions.Select(i => file.Lines[i]).ToList();
        if (lines.Count == 0) throw new UserException("里面是空的");
        char separator = new[] { ',', '\t', ';', '|' }.MaxBy(c => lines[0].Count(x => x == c));
        var rows = lines.Select(l => Split(l, separator)).ToList();
        return new(Path.GetFileNameWithoutExtension(path), rows[0], rows.Skip(1).Select(r => r.Length >= rows[0].Length ? r : [.. r, .. Enumerable.Repeat("", rows[0].Length - r.Length)]).ToList())
        { SourceLines = positions.Skip(1).Select(i => i + 1).ToArray() };
    }

    private static string[] Split(string line, char separator)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"') { if (quoted && i + 1 < line.Length && line[i + 1] == '"') { cell.Append(c); i++; } else quoted = !quoted; }
            else if (c == separator && !quoted) { cells.Add(cell.ToString().Trim()); cell.Clear(); }
            else cell.Append(c);
        }
        cells.Add(cell.ToString().Trim());
        return cells.ToArray();
    }
}

public sealed record GomItem(string Name, int StdMode, int Shape, int AniCount = -1);

/// <summary>物品、怪物、技能三张表。</summary>
public sealed class GomDatabase
{
    public List<GomItem> Items { get; } = [];
    public HashSet<string> ItemNames { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Monsters { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Magics { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<(string File, string Result, bool Good)> Sources { get; } = [];
    public List<string> Duplicates { get; } = [];
    /// <summary>物品编号 IDX → 名字和外观编号。对话框里放物品图标用。</summary>
    public Dictionary<int, (string Name, int Looks)> Looks { get; } = [];
    /// <summary>原样的表，搬入时要用到每一个字段。</summary>
    public List<Table> ItemTables { get; } = [];
    public List<Table> MonsterTables { get; } = [];
    public List<Table> MagicTables { get; } = [];

    public const string HowToExport = "用 DBC2000（或者你平时改物品的数据库工具）打开这张表，另存/导出成 CSV，文件名带上 StdItems、Monster 或 Magic，放进版本文件夹再扫一次。Excel 打开的话，另存为“CSV（逗号分隔）”。";

    /// <summary>有哪几种表是有文件、但没读成的。</summary>
    public HashSet<int> Failed { get; } = [];

    /// <summary>名字正好叫 StdItems、Monster、Magic 的是正式的，其他的（副本、备份）排后面。</summary>
    private static bool Exact(string name) => name.ToLowerInvariant() is "stditems" or "monster" or "magic";

    public GomDatabase(GameVersion version)
    {
        var used = new Dictionary<int, string>();
        // Access 里的表名都是正式的；同样正式的，Mud2 里的先看，再看放得浅的
        foreach (string path in version.DatabaseFiles.OrderByDescending(p => Path.GetExtension(p).ToLowerInvariant() is ".mdb" or ".accdb" || Exact(Path.GetFileNameWithoutExtension(p)))
            .ThenByDescending(p => p.Contains(Path.DirectorySeparatorChar + "Mud2" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ThenBy(p => p.Count(c => c == Path.DirectorySeparatorChar)).ThenBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetRelativePath(version.Root, path);
            int about = Kind(Path.GetFileNameWithoutExtension(path));
            try
            {
                string head = Head(path), ext = Path.GetExtension(path).ToLowerInvariant();
                if (head.StartsWith("SQLite format 3")) throw new UserException("这是 SQLite 格式，这个工具还不会直接读");
                if (ext is ".xls" or ".xlsx") throw new UserException("Excel 文件不直接读");
                List<Table> tables = ext switch
                {
                    ".mdb" or ".accdb" => new AccessFile(path).ReadTables(t => Kind(t) != 0),
                    ".db" => [ParadoxFile.Read(path)],
                    _ => [TextTable.Read(path)],
                };
                var parts = new List<string>();
                var spare = new List<string>();
                foreach (var table in tables.OrderByDescending(t => Exact(t.Name)))
                {
                    int kind = Kind(table.Name);
                    // 同一种表只用一张，不然备份里的旧东西会混进来
                    if (used.TryGetValue(kind, out string? first)) { spare.Add($"{Title(kind)}表没用，用的是 {first}"); continue; }
                    table.Source = tables.Count > 1 ? $"{name} 里的 {table.Name}" : name;
                    if (Add(table) is not { } text) continue;
                    parts.Add(text);
                    used[kind] = tables.Count > 1 ? $"{name} 里的 {table.Name}" : name;
                }
                if (parts.Count == 0 && spare.Count > 0) Sources.Add((name, string.Join("；", spare) + "。要用这一张的话，把那一张挪出去再扫", true));
                else if (parts.Count == 0) Sources.Add((name, "能打开，但里面没找到物品、怪物、技能表", false));
                else Sources.Add((name, "读到 " + string.Join("、", parts), true));
            }
            catch (UserException error) { Failed.Add(about); Sources.Add((name, $"没读成：{error.Message}。{HowToExport}", false)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Failed.Add(about); Sources.Add((name, $"没读成：打不开（{error.Message}）", false)); }
            catch (Exception error) when (error is ArgumentException or IndexOutOfRangeException or FormatException or OverflowException)
            { Failed.Add(about); Sources.Add((name, $"没读成：文件结构和常见的不一样。{HowToExport}", false)); }
        }
    }

    private static string Head(string path)
    {
        using var stream = File.OpenRead(path);
        var buffer = new byte[16];
        int read = stream.ReadAtLeast(buffer, 16, false);
        return Encoding.Latin1.GetString(buffer, 0, read);
    }

    private static int Kind(string name)
    {
        name = name.ToLowerInvariant();
        return name.Contains("stditem") || name.Contains("物品") ? 1 : name.Contains("monster") || name.Contains("怪物") ? 2 : name.Contains("magic") || name.Contains("技能") ? 3 : 0;
    }

    private string? Add(Table table)
    {
        int kind = Kind(table.Name), name = kind == 3 ? table.Column("MagName", "Name", "名称", "技能名称") : table.Column("Name", "ItemName", "MonName", "名称", "物品名称", "怪物名称", "名字");
        if (kind == 0 || name < 0) return null;
        (kind == 1 ? ItemTables : kind == 2 ? MonsterTables : MagicTables).Add(table);
        int mode = table.Column("StdMode"), shape = table.Column("Shape"), use = table.Column("AniCount"), id = table.Column("Idx"), looks = table.Column("Looks"), count = 0;
        var own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in table.Rows)
        {
            string text = row[name].Trim();
            if (text.Length == 0) continue;
            count++;
            if (kind == 1)
            {
                if (ItemNames.Add(text)) Items.Add(new(text, Number(row, mode), Number(row, shape), Number(row, use)));
                if (!own.Add(text)) Duplicates.Add(text);
                if (Number(row, id) is >= 0 and var idx && Number(row, looks) is >= 0 and var look) Looks.TryAdd(idx, (text, look));
            }
            else (kind == 2 ? Monsters : Magics).Add(text);
        }
        return $"{count} 个{Title(kind)}";
    }

    private static string Title(int kind) => kind == 1 ? "物品" : kind == 2 ? "怪物" : "技能";

    private static int Number(string[] row, int column) =>
        column >= 0 && column < row.Length && double.TryParse(row[column], NumberStyles.Any, CultureInfo.InvariantCulture, out double value) ? (int)value : -1;

    /// <summary>物品分类号 → 引擎的物品类型号。NPC 收购类型用。</summary>
    public static int EngineType(int stdMode) => stdMode switch
    {
        5 or 6 => (int)ItemType.Weapon,
        10 or 11 => (int)ItemType.Armour,
        15 => (int)ItemType.Helmet,
        19 or 20 or 21 => (int)ItemType.Necklace,
        24 or 26 => (int)ItemType.Bracelet,
        22 or 23 => (int)ItemType.Ring,
        25 => (int)ItemType.Amulet,
        54 or 64 => (int)ItemType.Belt,
        52 or 62 => (int)ItemType.Boots,
        53 or 63 => (int)ItemType.Stone,
        30 => (int)ItemType.Torch,
        0 or 1 => (int)ItemType.Potion,
        43 => (int)ItemType.Ore,
        40 => (int)ItemType.Meat,
        42 => (int)ItemType.CraftingMaterial,
        3 => (int)ItemType.Scroll,
        4 => (int)ItemType.Book,
        _ => 0,
    };
}
