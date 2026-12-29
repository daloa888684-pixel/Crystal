using System.Buffers.Binary;
using System.IO.Compression;

// 所有样本在测试目录现做。行从下往上存，非零填充字节用来检查行距。
static class Samples
{
    public static string Write(string dir, string name, byte[] header, int indexSize, params byte[][] frames)
    {
        string path = Path.Combine(dir, name);
        bool wzl = name.EndsWith(".wzl", StringComparison.OrdinalIgnoreCase);
        string index = Path.ChangeExtension(path, wzl ? ".WzX" : ".WiX");
        using var images = File.Create(path);
        using var offsets = new BinaryWriter(File.Create(index));
        images.Write(header);
        offsets.Write(new byte[Math.Min(indexSize, 48) - 4]);
        offsets.Write(frames.Length);
        if (indexSize > 48) offsets.Write(new byte[indexSize - 48]);
        foreach (var frame in frames)
        {
            offsets.Write(frame == null ? 0 : (int)images.Position);
            if (frame != null) images.Write(frame);
        }
        return path;
    }

    public static byte[] Frame(byte[] body, int header = 16, int type = 0, int flag = 0,
        int width = 3, int height = 2, int? length = null)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        if (type != 0) writer.Write(new byte[] { (byte)type, (byte)flag, 0, 0 });
        writer.Write((short)width);
        writer.Write((short)height);
        writer.Write((short)-13);
        writer.Write((short)21);
        if (type == 0 && header > 8) writer.Write(0);
        if (header == 16) writer.Write(length ?? body.Length);
        writer.Write(body);
        return stream.ToArray();
    }

    public static byte[] WilHeader(int bits, bool modern, int version = 0)
    {
        int start = version == 0 ? 60 : 64;
        byte[] header = new byte[!modern && bits == 8 ? start + 255 * 4 : 64];
        if (modern) header[40] = 6;
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(48), modern ? bits : 1 << bits);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(56), version);
        return header;
    }

    public static byte[] Pack(byte[] raw, bool zlib)
    {
        using var buffer = new MemoryStream();
        using (Stream encoder = zlib
            ? new ZLibStream(buffer, CompressionLevel.Fastest, true)
            : new DeflateStream(buffer, CompressionLevel.Fastest, true))
            encoder.Write(raw);
        return buffer.ToArray();
    }
}
