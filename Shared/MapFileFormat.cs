using System.Buffers.Binary;

/// <summary>客户端、服务端和 M2 预览共用原有地图读法的编号。</summary>
public static class MapFileFormat
{
    private const int Header = 52;

    public static byte Detect(ReadOnlySpan<byte> file, string name = null)
    {
        InvalidDataException Error(string reason) => new(name == null ? reason : $"读取地图 {name} 失败，{reason}");
        if (file.Length < 20) throw Error("地图文件头不完整。");

        // 引擎格式的前四字节是版本和标记，实际尺寸在后面。不能当作普通图的宽高。
        if (file[0] == 1 && file[1] == 0 && file[2] == 0x43 && file[3] == 0x23) return 100;

        // 普通地图前两个 Int16 是宽、高。先核对完整的格子区，不能把宽 256 的低字节当作标题。
        int width = BinaryPrimitives.ReadInt16LittleEndian(file);
        int height = BinaryPrimitives.ReadInt16LittleEndian(file[2..]);
        long cells = (long)width * height;
        int data = file.Length - Header;
        if (width > 0 && height > 0 && data > 0 && data % cells == 0)
        {
            switch (data / cells)
            {
                case 12: return 0;
                case 14: return 2;
                case 36: return 3;
                case 38: throw Error("这是高清地图（每格 38 字节），现在不支持。");
            }
        }

        // 独立格式的尺寸和格子起点不同，仍由原来的读取器处理。
        if (file[2] == 0x43 && file[3] == 0x23) throw Error("不支持此版本的 C# 地图。");
        if (file[0] == 0)
        {
            if (file.Length < 28 || BinaryPrimitives.ReadInt16LittleEndian(file[22..]) <= 0 ||
                BinaryPrimitives.ReadInt16LittleEndian(file[24..]) <= 0)
                throw Error("地图宽高无效。");
            return 5;
        }
        if (file[0] == 0x0F && file[5] == 0x53 && file[14] == 0x33) return 6;
        if (file[0] == 0x15 && file[4] == 0x32 && file[6] == 0x41 && file[19] == 0x31) return 4;
        if (file[0] == 0x10 && file[2] == 0x61 && file[7] == 0x31 && file[14] == 0x31) return 1;
        if (file[0] == 0x0D && file[1] == 0x4C && file[7] == 0x20 && file[11] == 0x6D) return 7;

        // 少量旧图的格子后有附加数据。按文件头退回时也要能容纳全部格子。
        if (width <= 0 || height <= 0 || data < 12 * cells)
            throw Error("地图宽高无效或格子数据不完整。");
        if (file[4] == 0x0F || (file[4] == 0x03 && file[18] == 0x0D && file[19] == 0x0A))
        {
            if (data >= 36 * cells) return 3;
            if (data >= 14 * cells) return 2;
        }
        return 0;
    }
}