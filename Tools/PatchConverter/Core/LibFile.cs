using System.Buffers.Binary;
using System.IO.Compression;

namespace PatchConverter;

/// <summary>.Lib 里一张图的头信息。</summary>
public readonly record struct LibEntry(short Width, short Height, short X, short Y, byte Shadow, int Length)
{
    /// <summary>空号：宽或高是 0。客户端遇到它不画，补丁里遇到它应当回底包找图。</summary>
    public bool IsEmpty => Width == 0 || Height == 0;
    public bool HasMask => (Shadow & 0x80) != 0;
}

/// <summary>只读打开一个 .Lib（第 2、3 版），按编号取出原样字节。</summary>
public sealed class LibFile : IDisposable
{
    public const int CurrentVersion = 3;
    public const int EntryHead = 17;
    private const int MaskHead = 12;
    private const int FrameSize = 1 + 8 * 4 + 2;

    private readonly FileStream _stream;
    private readonly int[] _index;

    public int Version { get; }
    public int Count => _index.Length;

    /// <summary>动作帧那一段（含开头的数量），合并时原样抄过去。</summary>
    public byte[] Frames { get; } = new byte[4];

    public LibFile(string path)
    {
        _stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            Span<byte> head = stackalloc byte[12];
            Read(0, head[..8]);
            Version = BinaryPrimitives.ReadInt32LittleEndian(head);
            int count = BinaryPrimitives.ReadInt32LittleEndian(head[4..]);
            if (Version is < 2 or > CurrentVersion) throw new UserException($"这个 .Lib 是第 {Version} 版，工具只认第 2、3 版（也可能不是 .Lib 文件）");
            if (count < 0 || count * 4L > _stream.Length) throw new UserException(".Lib 文件坏了（图片数量不对）");

            int tableStart = Version >= 3 ? 12 : 8;
            var table = new byte[count * 4];
            Read(tableStart, table);
            _index = new int[count];
            for (int i = 0; i < count; i++) _index[i] = BinaryPrimitives.ReadInt32LittleEndian(table.AsSpan(i * 4));

            if (Version >= 3)
            {
                Read(8, head[..4]);
                int frameStart = BinaryPrimitives.ReadInt32LittleEndian(head);
                Read(frameStart, head[..4]);
                int frames = BinaryPrimitives.ReadInt32LittleEndian(head);
                if (frames is < 0 or > 255) throw new UserException(".Lib 文件坏了（动作帧数量不对）");
                Frames = new byte[4 + frames * FrameSize];
                Read(frameStart, Frames);
            }
        }
        catch
        {
            _stream.Dispose();
            throw;
        }
    }

    private void Read(long position, Span<byte> target)
    {
        if (position < 0) throw new UserException(".Lib 文件坏了（位置不对）");
        while (target.Length > 0)
        {
            int got = RandomAccess.Read(_stream.SafeFileHandle, target, position);
            if (got == 0) throw new UserException(".Lib 文件坏了或没有存完整");
            target = target[got..];
            position += got;
        }
    }

    public static LibEntry ParseHead(ReadOnlySpan<byte> head) => new(
        BinaryPrimitives.ReadInt16LittleEndian(head),
        BinaryPrimitives.ReadInt16LittleEndian(head[2..]),
        BinaryPrimitives.ReadInt16LittleEndian(head[4..]),
        BinaryPrimitives.ReadInt16LittleEndian(head[6..]),
        head[12],
        BinaryPrimitives.ReadInt32LittleEndian(head[13..]));

    public LibEntry GetEntry(int index)
    {
        Span<byte> head = stackalloc byte[EntryHead];
        Read(_index[index], head);
        return ParseHead(head);
    }

    /// <summary>取一张图的全部原始字节，第二层遮罩也包括在内。</summary>
    public byte[] GetRaw(int index)
    {
        long start = _index[index];
        var entry = GetEntry(index);
        CheckLength(entry.Length);
        long total = EntryHead + entry.Length;

        if (entry.HasMask)
        {
            Span<byte> mask = stackalloc byte[MaskHead];
            Read(start + total, mask);
            int maskLength = BinaryPrimitives.ReadInt32LittleEndian(mask[8..]);
            CheckLength(maskLength);
            total += MaskHead + maskLength;
        }

        var raw = new byte[total];
        Read(start, raw);
        return raw;
    }

    private void CheckLength(int length)
    {
        if (length < 0 || length > _stream.Length) throw new UserException(".Lib 文件坏了（图片长度不对）");
    }

    /// <summary>从一张图的原始字节解出第一层像素（B G R A）。</summary>
    public static byte[] Unpack(ReadOnlySpan<byte> raw)
    {
        var entry = ParseHead(raw);
        if (entry.IsEmpty || entry.Length == 0) return [];
        using var gzip = new GZipStream(new MemoryStream(raw.Slice(EntryHead, entry.Length).ToArray()), CompressionMode.Decompress);
        var pixels = new byte[entry.Width * entry.Height * 4];
        gzip.ReadExactly(pixels);
        return pixels;
    }

    public void Dispose() => _stream.Dispose();
}

/// <summary>按编号顺序往外写 .Lib，边写边落盘，几万张图也不占很多内存。</summary>
public sealed class LibWriter : IDisposable
{
    private readonly FileStream _stream;
    private readonly byte[] _table;
    private int _next;

    /// <summary>空号的写法：17 个 0（宽 0、高 0、坐标 0、长度 0）。</summary>
    public static byte[] EmptyEntry => new byte[LibFile.EntryHead];

    public LibWriter(string path, int count)
    {
        _stream = File.Create(path);
        _table = new byte[12 + count * 4];
        _stream.Write(_table);
    }

    public static byte[] Pack(Image32 image, short x, short y)
    {
        using var memory = new MemoryStream();
        Span<byte> head = stackalloc byte[LibFile.EntryHead];
        head.Clear();
        BinaryPrimitives.WriteInt16LittleEndian(head, (short)image.Width);
        BinaryPrimitives.WriteInt16LittleEndian(head[2..], (short)image.Height);
        BinaryPrimitives.WriteInt16LittleEndian(head[4..], x);
        BinaryPrimitives.WriteInt16LittleEndian(head[6..], y);
        memory.Write(head);
        using (var gzip = new GZipStream(memory, CompressionLevel.Optimal, true)) gzip.Write(image.Pixels);

        var raw = memory.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(13), raw.Length - LibFile.EntryHead);
        return raw;
    }

    public void Add(byte[] raw)
    {
        BinaryPrimitives.WriteInt32LittleEndian(_table.AsSpan(12 + _next * 4), Position());
        _next++;
        _stream.Write(raw);
    }

    public void Finish(byte[] frames)
    {
        BinaryPrimitives.WriteInt32LittleEndian(_table, LibFile.CurrentVersion);
        BinaryPrimitives.WriteInt32LittleEndian(_table.AsSpan(4), _next);
        BinaryPrimitives.WriteInt32LittleEndian(_table.AsSpan(8), Position());
        _stream.Write(frames);
        _stream.Position = 0;
        _stream.Write(_table);
        _stream.Flush(true);
    }

    private int Position()
    {
        if (_stream.Position > int.MaxValue) throw new UserException("这个库超过 2GB，.Lib 放不下，请拆成几个库");
        return (int)_stream.Position;
    }

    public void Dispose() => _stream.Dispose();
}
