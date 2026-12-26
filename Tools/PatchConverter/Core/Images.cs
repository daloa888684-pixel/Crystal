using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace PatchConverter;

/// <summary>解码后的 32 位图片，像素顺序 B G R A，和 .Lib 里一致。</summary>
public sealed class Image32
{
    public int Width { get; init; }
    public int Height { get; init; }
    public byte[] Pixels { get; init; } = [];

    /// <summary>原图自己有没有透明信息（透明通道或透明色）。</summary>
    public bool HasAlphaInfo { get; init; }
}

public static class ImageReader
{
    // .Lib 的宽高是 16 位有符号数
    private const int MaxSide = short.MaxValue;
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>只读文件头，返回宽高；认不出格式就抛中文错误。</summary>
    public static (int Width, int Height) ReadSize(string path)
    {
        Span<byte> head = stackalloc byte[30];
        int got;
        using (var stream = File.OpenRead(path))
            got = stream.ReadAtLeast(head, head.Length, false);

        head = head[..got];
        if (IsPng(head) && got >= 24)
            return (BinaryPrimitives.ReadInt32BigEndian(head[16..]), BinaryPrimitives.ReadInt32BigEndian(head[20..]));
        if (IsBmp(head) && got >= 26)
            return (BinaryPrimitives.ReadInt32LittleEndian(head[18..]), Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(head[22..])));
        throw WrongFormat(head);
    }

    public static Image32 Read(string path)
    {
        byte[] file = File.ReadAllBytes(path);
        if (IsPng(file)) return ReadPng(file);
        if (IsBmp(file)) return ReadBmp(file);
        throw WrongFormat(file);
    }

    private static bool IsPng(ReadOnlySpan<byte> data) => data.StartsWith(PngSignature);
    private static bool IsBmp(ReadOnlySpan<byte> data) => data.Length > 2 && data[0] == 'B' && data[1] == 'M';

    private static UserException WrongFormat(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0) return new UserException("文件是空的");
        if (data.Length > 2 && data[0] == 0xFF && data[1] == 0xD8) return new UserException("内容其实是 JPG，不是 PNG，请重新导出成 PNG");
        if (data.StartsWith("GIF"u8)) return new UserException("内容其实是 GIF，不是 PNG，请重新导出成 PNG");
        if (data.StartsWith("DDS "u8)) return new UserException("内容其实是 DDS，不是 PNG，请重新导出成 PNG");
        return new UserException("不是 PNG 或 BMP 图片，或者文件已经坏了");
    }

    private static void CheckSize(int width, int height)
    {
        if (width <= 0 || height <= 0) throw new UserException("图片的宽或高是 0");
        if (width > MaxSide || height > MaxSide) throw new UserException($"图片太大（{width}×{height}），.Lib 最多放 {MaxSide}×{MaxSide}");
        if ((long)width * height * 4 > int.MaxValue) throw new UserException($"图片太大（{width}×{height}）");
    }

    // ---------------- PNG ----------------

    private static Image32 ReadPng(byte[] file)
    {
        int width = 0, height = 0, depth = 0, colorType = -1;
        bool interlaced = false, ended = false;
        byte[]? palette = null, transparency = null;
        using var packed = new MemoryStream();

        int pos = 8;
        while (pos + 12 <= file.Length)
        {
            uint rawLength = BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(pos));
            if (rawLength > file.Length - pos - 12) throw new UserException("PNG 没有存完整，文件被截断了");
            int length = (int)rawLength;
            string type = Encoding.ASCII.GetString(file, pos + 4, 4);
            var body = file.AsSpan(pos + 8, length);

            if (Crc(file.AsSpan(pos + 4, length + 4)) != BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(pos + 8 + length)))
                throw new UserException("PNG 内容坏了（校验对不上）");

            switch (type)
            {
                case "IHDR":
                    if (length < 13) throw new UserException("PNG 文件头坏了");
                    width = BinaryPrimitives.ReadInt32BigEndian(body);
                    height = BinaryPrimitives.ReadInt32BigEndian(body[4..]);
                    depth = body[8];
                    colorType = body[9];
                    interlaced = body[12] == 1;
                    break;
                case "PLTE": palette = body.ToArray(); break;
                case "tRNS": transparency = body.ToArray(); break;
                case "IDAT": packed.Write(body); break;
                case "IEND": ended = true; break;
            }

            if (ended) break;
            pos += 12 + length;
        }

        if (!ended) throw new UserException("PNG 没有存完整，文件被截断了");
        CheckSize(width, height);

        int channels = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => throw new UserException("PNG 的颜色格式认不出来") };
        bool depthOk = colorType switch
        {
            0 => depth is 1 or 2 or 4 or 8 or 16,
            3 => depth is 1 or 2 or 4 or 8,
            _ => depth is 8 or 16
        };
        if (!depthOk) throw new UserException("PNG 的颜色位数认不出来");
        if (colorType == 3 && palette == null) throw new UserException("PNG 缺少调色板");

        int bitsPerPixel = channels * depth;
        var passes = interlaced
            ? new (int X, int Y, int Dx, int Dy)[] { (0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2) }
            : [(0, 0, 1, 1)];

        var pixels = new byte[width * height * 4];
        packed.Position = 0;

        try
        {
            using var zlib = new ZLibStream(packed, CompressionMode.Decompress);
            foreach (var pass in passes)
            {
                int passWidth = (width - pass.X + pass.Dx - 1) / pass.Dx;
                int passHeight = (height - pass.Y + pass.Dy - 1) / pass.Dy;
                if (passWidth <= 0 || passHeight <= 0) continue;

                int stride = (int)(((long)passWidth * bitsPerPixel + 7) / 8);
                int step = Math.Max(1, bitsPerPixel / 8);
                var previous = new byte[stride];
                var current = new byte[stride];

                for (int row = 0; row < passHeight; row++)
                {
                    int filter = zlib.ReadByte();
                    if (filter < 0) throw new EndOfStreamException();
                    zlib.ReadExactly(current);
                    Unfilter(filter, current, previous, step);

                    for (int col = 0; col < passWidth; col++)
                    {
                        int target = ((pass.Y + row * pass.Dy) * width + pass.X + col * pass.Dx) * 4;
                        PutPixel(pixels, target, current, col, depth, colorType, palette, transparency);
                    }
                    (previous, current) = (current, previous);
                }
            }
        }
        catch (Exception ex) when (ex is EndOfStreamException or InvalidDataException)
        {
            throw new UserException("PNG 内容坏了，解不开");
        }

        return new Image32 { Width = width, Height = height, Pixels = pixels, HasAlphaInfo = colorType is 4 or 6 || transparency != null };
    }

    private static void PutPixel(byte[] pixels, int target, byte[] line, int col, int depth, int colorType, byte[]? palette, byte[]? transparency)
    {
        byte r, g, b, a = 255;
        // 16 位颜色只取高 8 位
        int size = depth == 16 ? 2 : 1;

        switch (colorType)
        {
            case 0:
            {
                int raw = depth == 16 ? BinaryPrimitives.ReadUInt16BigEndian(line.AsSpan(col * 2)) : Sample(line, col, depth);
                r = g = b = depth == 16 ? (byte)(raw >> 8) : (byte)(raw * 255 / ((1 << depth) - 1));
                if (transparency is { Length: >= 2 } && BinaryPrimitives.ReadUInt16BigEndian(transparency) == raw) a = 0;
                break;
            }
            case 3:
            {
                int entry = Sample(line, col, depth);
                if (entry * 3 + 2 >= palette!.Length) throw new InvalidDataException();
                r = palette[entry * 3];
                g = palette[entry * 3 + 1];
                b = palette[entry * 3 + 2];
                if (transparency != null && entry < transparency.Length) a = transparency[entry];
                break;
            }
            case 4:
                r = g = b = line[col * 2 * size];
                a = line[(col * 2 + 1) * size];
                break;
            default:
            {
                int channels = colorType == 6 ? 4 : 3;
                int at = col * channels * size;
                r = line[at];
                g = line[at + size];
                b = line[at + size * 2];
                if (colorType == 6) a = line[at + size * 3];
                else if (transparency is { Length: >= 6 })
                {
                    bool same = true;
                    for (int c = 0; c < 3 && same; c++)
                    {
                        int value = size == 2 ? BinaryPrimitives.ReadUInt16BigEndian(line.AsSpan(at + c * 2)) : line[at + c];
                        same = value == BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(c * 2));
                    }
                    if (same) a = 0;
                }
                break;
            }
        }

        pixels[target] = b;
        pixels[target + 1] = g;
        pixels[target + 2] = r;
        pixels[target + 3] = a;
    }

    private static int Sample(byte[] line, int col, int depth)
    {
        if (depth == 8) return line[col];
        int bit = col * depth;
        return (line[bit >> 3] >> (8 - depth - (bit & 7))) & ((1 << depth) - 1);
    }

    private static void Unfilter(int filter, byte[] current, byte[] previous, int step)
    {
        switch (filter)
        {
            case 0: return;
            case 1:
                for (int i = step; i < current.Length; i++) current[i] += current[i - step];
                return;
            case 2:
                for (int i = 0; i < current.Length; i++) current[i] += previous[i];
                return;
            case 3:
                for (int i = 0; i < current.Length; i++)
                    current[i] += (byte)(((i >= step ? current[i - step] : 0) + previous[i]) / 2);
                return;
            case 4:
                for (int i = 0; i < current.Length; i++)
                {
                    int left = i >= step ? current[i - step] : 0, up = previous[i], corner = i >= step ? previous[i - step] : 0;
                    int guess = left + up - corner;
                    int dLeft = Math.Abs(guess - left), dUp = Math.Abs(guess - up), dCorner = Math.Abs(guess - corner);
                    current[i] += (byte)(dLeft <= dUp && dLeft <= dCorner ? left : dUp <= dCorner ? up : corner);
                }
                return;
            default: throw new InvalidDataException();
        }
    }

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }

    public static uint Crc(ReadOnlySpan<byte> data)
    {
        uint c = 0xFFFFFFFFu;
        foreach (byte value in data) c = CrcTable[(c ^ value) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }

    // ---------------- BMP（WIL 编辑器、LibraryEditor 导出的就是它） ----------------

    private static Image32 ReadBmp(byte[] file)
    {
        try
        {
            int dataStart = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(10));
            int headSize = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(14));
            if (headSize < 40) throw new UserException("BMP 格式太老，认不出来");

            int width = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(18));
            int signedHeight = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(22));
            int bits = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(28));
            int compression = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(30));
            int colors = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(46));
            if (signedHeight == int.MinValue) throw new UserException("BMP 文件头坏了");
            int height = Math.Abs(signedHeight);
            CheckSize(width, height);

            uint redMask = 0x7C00, greenMask = 0x3E0, blueMask = 0x1F, alphaMask = 0;
            if (bits == 32) (redMask, greenMask, blueMask, alphaMask) = (0xFF0000, 0xFF00, 0xFF, 0xFF000000);
            if (compression is 3 or 6)
            {
                redMask = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(54));
                greenMask = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(58));
                blueMask = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(62));
                alphaMask = headSize >= 56 || compression == 6 ? BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(66)) : 0;
            }
            else if (compression != 0) throw new UserException("BMP 是压缩过的，请改导出 PNG");
            if (bits is not (8 or 16 or 24 or 32)) throw new UserException($"不支持 {bits} 位的 BMP，请改导出 PNG");

            int stride = (int)(((long)width * bits + 31) / 32 * 4);
            int paletteStart = 14 + headSize;
            if (colors == 0) colors = 256;

            var pixels = new byte[width * height * 4];
            bool anyAlpha = false;

            for (int y = 0; y < height; y++)
            {
                int line = dataStart + stride * (signedHeight > 0 ? height - 1 - y : y);
                for (int x = 0; x < width; x++)
                {
                    int target = (y * width + x) * 4;
                    if (bits == 8)
                    {
                        int entry = file[line + x];
                        if (entry >= colors) throw new UserException("BMP 调色板坏了");
                        file.AsSpan(paletteStart + entry * 4, 3).CopyTo(pixels.AsSpan(target));
                        pixels[target + 3] = 255;
                    }
                    else if (bits == 24)
                    {
                        file.AsSpan(line + x * 3, 3).CopyTo(pixels.AsSpan(target));
                        pixels[target + 3] = 255;
                    }
                    else
                    {
                        uint value = bits == 16
                            ? BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(line + x * 2))
                            : BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(line + x * 4));
                        pixels[target] = Channel(value, blueMask);
                        pixels[target + 1] = Channel(value, greenMask);
                        pixels[target + 2] = Channel(value, redMask);
                        pixels[target + 3] = Channel(value, alphaMask);
                        anyAlpha |= pixels[target + 3] != 0;
                    }
                }
            }

            // 很多软件存 32 位 BMP 时透明度全写 0，其实是“没有透明信息”
            if (bits is 16 or 32 && !anyAlpha)
                for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;

            return new Image32 { Width = width, Height = height, Pixels = pixels, HasAlphaInfo = anyAlpha };
        }
        catch (ArgumentException)
        {
            throw new UserException("BMP 没有存完整，文件被截断了");
        }
        catch (IndexOutOfRangeException)
        {
            throw new UserException("BMP 没有存完整，文件被截断了");
        }
    }

    private static byte Channel(uint value, uint mask)
    {
        if (mask == 0) return 0;
        int shift = System.Numerics.BitOperations.TrailingZeroCount(mask);
        ulong top = mask >> shift;
        return (byte)((ulong)((value & mask) >> shift) * 255 / top);
    }
}
