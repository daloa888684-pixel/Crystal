using System.Buffers.Binary;
using System.IO.Compression;

namespace Client.MirGraphics.Shanda;

// 行从上往下，像素按 B、G、R、A 排列，保留原始透明度，不预乘颜色。
internal sealed record ShandaImage(int Width, int Height, int OffsetX, int OffsetY, int BitsPerPixel, byte[] Bgra);

internal static class ShandaPixels
{
    private static readonly int[] Depths = [8, 16, 32, 24];

    public static int RowSize(int width, int bits) => (width * (bits / 8) + 3) & ~3;

    // 解码器尚未读到结束标记就要更多输入时，应报告截断。
    // 普通 MemoryStream 在这里返回 0，部分运行时会把已经解出的像素直接交给调用方。
    private sealed class CompressedInput(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count > 0 && Position >= Length) throw new InvalidDataException("压缩流提前结束");
            return base.Read(buffer, offset, count);
        }

        public override int Read(Span<byte> buffer)
        {
            if (!buffer.IsEmpty && Position >= Length) throw new InvalidDataException("压缩流提前结束");
            return base.Read(buffer);
        }
    }

    public static byte[] Expand(byte[] stored, bool zlib, int limit)
    {
        using var input = new CompressedInput(stored);
        using Stream decoder = zlib ? new ZLibStream(input, CompressionMode.Decompress)
                                    : new DeflateStream(input, CompressionMode.Decompress);
        // 读到上限就停，不能让损坏的压缩流无限扩张。
        byte[] raw = new byte[limit];
        int size = decoder.ReadAtLeast(raw, limit, throwOnEndOfStream: false);
        if (decoder.ReadByte() >= 0) throw new InvalidDataException("解压后的数据超过图像大小");
        if (size == 0) throw new InvalidDataException("没有解出像素");
        if (size != limit) Array.Resize(ref raw, size);
        return raw;
    }

    // 有些库的类型标记不准。优先采用标记能解释的行宽，再按实际字节数判定。
    private static int Depth(int row, int width, int hint)
    {
        if (hint != 0 && (row == RowSize(width, hint) || row == width * hint / 8)) return hint;
        foreach (int bits in Depths)
            if (row == RowSize(width, bits)) return bits;
        foreach (int bits in Depths)
            if (row == width * bits / 8) return bits;
        throw new InvalidDataException($"每行 {row} 字节与宽度 {width} 不符");
    }

    public static ShandaImage Convert(byte[] data, int w, int h, int x, int y, int hint, int[] palette)
    {
        if (data.Length % h != 0) throw new InvalidDataException("像素长度不是整行");
        int stride = data.Length / h;
        int bits = Depth(stride, w, hint);
        bool alpha = false;
        if (bits == 32)
        {
            // 部分旧图把第四个字节全部留空，此时仍用黑色作透明色。
            for (int a = 3; a < data.Length && !alpha; a += 4)
                alpha = data[a] != 0;
        }

        byte[] bgra = new byte[w * h * 4];
        for (int row = 0; row < h; row++)
        {
            int src = (h - 1 - row) * stride;
            int dst = row * w * 4;
            for (int col = 0; col < w; col++, src += bits / 8, dst += 4)
            {
                if (bits == 8)
                {
                    int index = data[src];
                    if (index == 0) continue;
                    int colour = palette[index];
                    bgra[dst] = (byte)colour;
                    bgra[dst + 1] = (byte)(colour >> 8);
                    bgra[dst + 2] = (byte)(colour >> 16);
                }
                else if (bits == 16)
                {
                    ushort pixel = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(src));
                    if (pixel == 0) continue;
                    bgra[dst] = (byte)((pixel & 31) << 3);
                    bgra[dst + 1] = (byte)(((pixel >> 5) & 63) << 2);
                    bgra[dst + 2] = (byte)((pixel >> 11) << 3);
                }
                else
                {
                    if (!alpha && (data[src] | data[src + 1] | data[src + 2]) == 0) continue;
                    data.AsSpan(src, 3).CopyTo(bgra.AsSpan(dst));
                }
                bgra[dst + 3] = alpha ? data[src + 3] : (byte)255;
            }
        }
        return new ShandaImage(w, h, x, y, bits, bgra);
    }
}
