using System.Buffers.Binary;

namespace Client.MirGraphics.Shanda;

/// <summary>只读打开一对图库、索引文件。图号从 0 起，空号和坏图返回 null，坏图另记原因。</summary>
internal sealed class ShandaLibrary : IDisposable
{
    private readonly FileStream _file;
    private readonly Action<string> _report;
    private readonly bool _wzl;
    private readonly int[] _offsets;
    private readonly int[] _positions;
    private readonly HashSet<int> _failed = new();
    private bool _reported0509;
    private readonly int[] _palette = NpcLayout.Palette;
    private readonly int _bits;
    private readonly int _header = 16;
    private readonly int _first = 1;

    public int Count => _offsets.Length;

    public static bool Accepts(string path)
    {
        string name = Path.GetFileName(path);
        return Path.GetExtension(name)?.ToLowerInvariant() is ".wzl" or ".wil"
            && !name.Contains("_ck", StringComparison.OrdinalIgnoreCase)
            && !name.Contains("cbo", StringComparison.OrdinalIgnoreCase);
    }

    public static ShandaLibrary Open(string path, Action<string> report)
    {
        FileStream file = null;
        try
        {
            if (!Accepts(path)) return null;
            string extension = Path.GetExtension(path).ToLowerInvariant();
            file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.RandomAccess);
            return new ShandaLibrary(file, extension == ".wzl", report);
        }
        catch (Exception error) when (IsFileError(error))
        {
            file?.Dispose();
            report($"图库报错｜{path}｜{Reason(error)}");
            return null;
        }
    }

    private ShandaLibrary(FileStream file, bool wzl, Action<string> report)
    {
        _file = file;
        _report = report;
        _wzl = wzl;
        int indexHeader = 48;
        if (!wzl)
        {
            byte[] info = ReadAt(0, 60, file.Length);
            if (info[2] is 72 or 73) throw new InvalidDataException("这种 WIL 还不支持");
            int colours = Int32At(info, 48);
            if (info[40] is 1 or 6 || colours == 32)
            {
                _bits = colours == 32 ? 32 : 16;
                indexHeader = 52;
                _first = 60;
            }
            else
            {
                bool old = Int32At(info, 56) == 0;
                _first = old ? 60 : 64;
                _header = old ? 8 : 12;
                indexHeader = old ? 48 : 52;
                _bits = colours > 256 ? 16 : 8;
                if (_bits == 8)
                {
                    var palette = new int[256];
                    byte[] table = ReadAt(_first, 255 * 4, file.Length);
                    _first += table.Length;
                    for (int i = 1; i <= 255; i++)
                        palette[i] = Int32At(table, (i - 1) * 4) & 0xffffff;
                    if (palette.Any(c => c != 0)) _palette = palette;
                    else report($"图库提示｜{file.Name}｜调色板为空，使用标准色表");
                }
            }
        }

        _offsets = ReadIndex(indexHeader);
        // 图号可能乱序、空缺或共用同一张图。按物理位置找下一张，不能跨图取数据。
        long fileSize = file.Length;
        _positions = PhysicalPositions(_offsets, _first, fileSize);
    }

    private static int[] PhysicalPositions(int[] offsets, int first, long size)
    {
        // 位置连续递增时索引本身就能二分，不再分配第二张表。
        int previous = first - 1;
        foreach (int offset in offsets)
        {
            if (offset <= previous || offset >= size)
                return offsets.Where(p => p >= first && p < size).Distinct().Order().ToArray();
            previous = offset;
        }
        return offsets;
    }

    private int[] ReadIndex(int header)
    {
        string path = Path.ChangeExtension(_file.Name, _wzl ? ".wzx" : ".wix");
        if (!File.Exists(path))
        {
            string name = Path.GetFileName(path);
            path = Directory.EnumerateFiles(Path.GetDirectoryName(path))
                .FirstOrDefault(p => string.Equals(Path.GetFileName(p), name, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException($"缺少索引 {name}");
        }

        using var index = new BinaryReader(File.OpenRead(path));
        long bytes = index.BaseStream.Length - header;
        if (bytes < 0 || bytes / 4 > 2_000_000)
            throw new InvalidDataException($"索引 {Path.GetFileName(path)} 长度不合理");
        if (bytes % 4 != 0)
            _report($"图库提示｜{path}｜忽略索引末尾不足一项的 {bytes % 4} 字节");
        int count = (int)(bytes / 4);
        if (_wzl)
        {
            index.BaseStream.Position = 44;
            int declared = index.ReadInt32();
            if (declared < 0) throw new InvalidDataException("索引图数为负");
            if (declared > 0 && declared != count)
            {
                _report($"图库提示｜{path}｜索引写有 {declared} 张，实际有 {count} 个位置，按较小值读取");
                count = Math.Min(count, declared);
            }
        }

        index.BaseStream.Position = header;
        var result = new int[count];
        index.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(result.AsSpan()));
        if (!BitConverter.IsLittleEndian)
            for (int i = 0; i < count; i++) result[i] = BinaryPrimitives.ReverseEndianness(result[i]);
        return result;
    }

    public ShandaImage Read(int number)
    {
        // 只记坏图，不留解出的像素。其他图号仍能并行读取。
        lock (_failed)
            if (_failed.Contains(number)) return null;

        try
        {
            if ((uint)number >= (uint)Count) throw new InvalidDataException("图号超出索引范围");
            int offset = _offsets[number];
            if (offset == 0) return null;
            int slot = Array.BinarySearch(_positions, offset);
            if (slot < 0) throw new InvalidDataException($"图像位置 {offset} 超出文件范围");
            long end = slot + 1 < _positions.Length ? _positions[slot + 1] : _file.Length;
            byte[] header = ReadAt(offset, _header, end);
            int start = _wzl ? 4 : 0;
            int width = Int16At(header, start), height = Int16At(header, start + 2);
            if (width <= 0 || height <= 0) return null;
            if (width > 8192 || height > 8192 || width * height > 16_777_216)
                throw new InvalidDataException($"宽高 {width}×{height} 不合理");

            int bits = _bits;
            if (_wzl)
            {
                if (header[0] == 5 && header[1] == 9)
                {
                    lock (_failed)
                    {
                        _failed.Add(number);
                        if (_reported0509) return null;
                        _reported0509 = true;
                    }
                    _report($"图库提示｜{_file.Name}｜图号 {number}｜有图头 05 09 的图，还不支持");
                    return null;
                }
                bits = header[0] switch { 3 => 8, 5 => 16, 6 => 24, 7 => 32, _ => 0 };
            }

            long body = (long)offset + _header;
            byte[] raw = ReadPixels(header, body, end, width, height, bits);
            return ShandaPixels.Convert(raw, width, height, Int16At(header, start + 4),
                Int16At(header, start + 6), bits, _palette);
        }
        catch (Exception error) when (IsFileError(error))
        {
            return Failed(number, Reason(error));
        }
    }

    private ShandaImage Failed(int number, string reason)
    {
        lock (_failed)
            if (!_failed.Add(number)) return null;
        _report($"图库报错｜{_file.Name}｜图号 {number}｜{reason}");
        return null;
    }

    private byte[] ReadPixels(byte[] header, long at, long end, int width, int height, int bits)
    {
        int length = _header == 16 ? Int32At(header, 12) : 0;
        if (_header != 16 || (_wzl && length == 0))
        {
            if (bits == 0) throw new InvalidDataException("无长度且色深不明");
            int tight = width * (bits / 8) * height;
            int padded = ShandaPixels.RowSize(width, bits) * height;
            return ReadAt(at, end - at == tight ? tight : padded, end);
        }

        int limit = width * height * 4;
        if (length < 0 || length > limit + 65536) throw new InvalidDataException("图像数据长度不合理");
        bool compressed;
        byte[] stored;
        if (_wzl)
        {
            stored = ReadAt(at, length, end);
            // 原样帧的首个像素碰巧也能是 zlib 文件头。无压缩标记且行宽吻合时保留原值。
            if (header[1] == 0 && bits != 0 && (length == width * (bits / 8) * height ||
                length == ShandaPixels.RowSize(width, bits) * height)) return stored;
            compressed = length > 2 && (stored[0] & 15) == 8 && (stored[0] >> 4) <= 7
                && BinaryPrimitives.ReadUInt16BigEndian(stored) % 31 == 0;
            if (header[1] == 1 && !compressed) throw new InvalidDataException("WZL 压缩数据头不完整或格式不对");
        }
        else
        {
            if (length <= 6) throw new InvalidDataException("缺少 WIL 像素数据");
            compressed = ReadAt(at, 6, end)[0] == 8;
            stored = ReadAt(at + 6, length - 6, end);
        }
        if (!compressed) return stored;
        try
        {
            return ShandaPixels.Expand(stored, _wzl, limit);
        }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException("压缩数据不完整、格式不对或解压后过大", error);
        }
    }

    private byte[] ReadAt(long offset, int size, long end)
    {
        if (size < 0 || offset < 0 || size > end - offset)
            throw new InvalidDataException("数据长度超出本图范围");
        byte[] buffer = new byte[size];
        int done = 0;
        while (done < size)
        {
            int n = RandomAccess.Read(_file.SafeFileHandle, buffer.AsSpan(done), offset + done);
            if (n == 0) throw new EndOfStreamException();
            done += n;
        }
        return buffer;
    }

    private static int Int16At(byte[] b, int at) => BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(at));
    private static int Int32At(byte[] b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at));

    private static bool IsFileError(Exception e) => e is IOException or InvalidDataException
        or UnauthorizedAccessException or ArgumentException or NotSupportedException or ObjectDisposedException;

    private static string Reason(Exception e) => e switch
    {
        EndOfStreamException => "文件提前结束",
        UnauthorizedAccessException => "没有读取权限",
        ObjectDisposedException => "图库已经关闭",
        FileNotFoundException or DirectoryNotFoundException => "找不到文件或目录",
        _ => $"读取失败，{e.Message}"
    };

    public void Dispose() => _file.Dispose();
}
