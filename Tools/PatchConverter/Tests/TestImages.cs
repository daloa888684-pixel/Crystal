using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using PatchConverter;

/// <summary>测试图全部用代码现画，不用任何版本的素材。</summary>
public static class TestImages
{
    /// <summary>每个编号画出来都不一样，带从 0 到 255 的半透明，像素顺序 B G R A。</summary>
    public static byte[] Draw(int seed, int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int at = (y * width + x) * 4;
                pixels[at] = (byte)(seed * 7 + x * 3);
                pixels[at + 1] = (byte)(seed * 13 + y * 5);
                pixels[at + 2] = (byte)(seed * 29 + x + y);
                pixels[at + 3] = (byte)((x + y + seed) * 255 / Math.Max(1, width + height - 2));
            }
        return pixels;
    }

    public static void SavePng(string path, byte[] bgra, int width, int height, int colorType = 6, int depth = 8, bool interlaced = false)
    {
        var passes = interlaced
            ? new (int X, int Y, int Dx, int Dy)[] { (0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2) }
            : [(0, 0, 1, 1)];
        using var raw = new MemoryStream();
        int channels = colorType == 6 ? 4 : 3, step = channels * depth / 8, filter = 0;
        foreach (var p in passes)
        {
            byte[]? previous = null;
            for (int y = p.Y; y < height; y += p.Dy)
            {
                using var line = new MemoryStream();
                for (int x = p.X; x < width; x += p.Dx)
                    foreach (int c in colorType == 6 ? new[] { 2, 1, 0, 3 } : [2, 1, 0])
                    {
                        byte value = bgra[(y * width + x) * 4 + c];
                        line.WriteByte(value);
                        if (depth == 16) line.WriteByte(value);
                    }
                if (line.Length == 0) break;
                var current = line.ToArray();
                previous ??= new byte[current.Length];
                filter = (filter + 1) % 5; // 五种滤波轮流用，全都测到
                raw.WriteByte((byte)filter);
                for (int i = 0; i < current.Length; i++)
                {
                    int a = i >= step ? current[i - step] : 0, b = previous[i], c = i >= step ? previous[i - step] : 0;
                    int pa = Math.Abs(b - c), pb = Math.Abs(a - c), pc = Math.Abs(a + b - 2 * c);
                    int guess = filter switch { 0 => 0, 1 => a, 2 => b, 3 => (a + b) / 2, _ => pa <= pb && pa <= pc ? a : pb <= pc ? b : c };
                    raw.WriteByte((byte)(current[i] - guess));
                }
                previous = current;
            }
        }
        WritePng(path, width, height, depth, colorType, interlaced, raw.ToArray(), []);
    }

    /// <summary>8 位调色板 PNG，可带 tRNS 透明表。</summary>
    public static void SavePalettePng(string path, int width, int height, byte[] entries, byte[] palette, byte[]? transparency)
    {
        using var raw = new MemoryStream();
        for (int y = 0; y < height; y++)
        {
            raw.WriteByte(0);
            raw.Write(entries, y * width, width);
        }
        var extra = new List<(string, byte[])> { ("PLTE", palette) };
        if (transparency != null) extra.Add(("tRNS", transparency));
        WritePng(path, width, height, 8, 3, false, raw.ToArray(), extra);
    }

    private static void WritePng(string path, int width, int height, int depth, int colorType, bool interlaced, byte[] raw, List<(string, byte[])> extra)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file = File.Create(path);
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var head = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(head, width);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), height);
        (head[8], head[9], head[12]) = ((byte)depth, (byte)colorType, (byte)(interlaced ? 1 : 0));
        Chunk(file, "IHDR", head);
        foreach (var (type, data) in extra) Chunk(file, type, data);
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Fastest, true)) zlib.Write(raw);
        Chunk(file, "IDAT", packed.ToArray());
        Chunk(file, "IEND", []);
    }

    private static void Chunk(Stream file, string type, byte[] data)
    {
        var body = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        file.Write(number);
        file.Write(body);
        BinaryPrimitives.WriteUInt32BigEndian(number, ImageReader.Crc(body));
        file.Write(number);
    }

    public static void SaveBmp(string path, byte[] bgra, int width, int height, int bits)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        int stride = (width * bits + 31) / 32 * 4;
        var file = new byte[54 + stride * height];
        (file[0], file[1]) = ((byte)'B', (byte)'M');
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(22), height);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(28), (short)bits);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                bgra.AsSpan((y * width + x) * 4, bits / 8).CopyTo(file.AsSpan(54 + (height - 1 - y) * stride + x * bits / 8));
        File.WriteAllBytes(path, file);
    }

    public static void WriteText(string path, string text, Encoding? encoding = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, encoding ?? new UTF8Encoding(false));
    }
}
