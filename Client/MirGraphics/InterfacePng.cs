using System.Buffers.Binary;
using System.Drawing;
using System.IO;

namespace Client.MirGraphics;

/// <summary>客户端和体检工具共用读取规则。调用者负责释放返回的图片，期间保持文件打开。</summary>
internal static class InterfacePng
{
    internal static Size Canvas(Stream file)
    {
        file.Position = 0;
        Span<byte> header = stackalloc byte[24];
        file.ReadExactly(header);
        if (BinaryPrimitives.ReadUInt64BigEndian(header) != 0x89504E470D0A1A0A ||
            BinaryPrimitives.ReadUInt32BigEndian(header[8..]) != 13 ||
            !header[12..16].SequenceEqual("IHDR"u8))
            throw new InvalidDataException("不是 PNG 文件");
        return new Size(BinaryPrimitives.ReadInt32BigEndian(header[16..]), BinaryPrimitives.ReadInt32BigEndian(header[20..]));
    }

    internal static Bitmap Open(Stream file, Size size)
    {
        // 先限制文件和画布，再交给解码器，不能按输入文件声明的任意尺寸分配。
        if (file.Length < 45 || file.Length > 4L * size.Width * size.Height + 1048576)
            throw new InvalidDataException("PNG 文件长度异常");
        if (Canvas(file) != size)
            throw new InvalidDataException($"尺寸应为 {size.Width}×{size.Height}，包括透明边");
        file.Seek(-12, SeekOrigin.End);
        Span<byte> tail = stackalloc byte[12];
        file.ReadExactly(tail);
        if (BinaryPrimitives.ReadUInt32BigEndian(tail) != 0 ||
            BinaryPrimitives.ReadUInt64BigEndian(tail[4..]) != 0x49454E44AE426082)
            throw new InvalidDataException("PNG 结尾不完整");
        file.Position = 0;
        var image = (Bitmap)Image.FromStream(file, false, true);
        if (image.Size == size) return image;
        image.Dispose();
        throw new InvalidDataException("图片尺寸和文件头不符");
    }
}
