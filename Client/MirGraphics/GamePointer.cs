using System.Text;

namespace Client.MirGraphics;

// 让 Windows 管理系统指针和热点，不在场景上再画一层。使用托管 Cursor 流构造器，随换套一起释放。
internal static class GamePointer
{
    internal static InterfaceImageId Picture(MouseCursor cursor, bool pickup) => cursor switch
    {
        MouseCursor.Default => pickup ? ItemHintImages.PickUp : ItemHintImages.Normal,
        MouseCursor.Attack => ItemHintImages.Attack,
        MouseCursor.NPCTalk => ItemHintImages.Talk,
        _ => default
    };

    internal static Cursor Create(byte[] pixels)
    {
        // 32 位 CUR，原点是左上角。颜色图和透明掩码按自下而上的顺序写入。
        const int size = 32, stride = size * 4;
        if (pixels == null || pixels.Length != size * stride) throw new InvalidDataException("鼠标画布不对");
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data, Encoding.UTF8, true);
        writer.Write((ushort)0);
        writer.Write((ushort)2);
        writer.Write((ushort)1);
        writer.Write((byte)size);
        writer.Write((byte)size);
        writer.Write((ushort)0);
        writer.Write((ushort)1); // 横、纵热点都在第 2 个像素
        writer.Write((ushort)1);
        writer.Write(40 + (stride + 4) * size);
        writer.Write(22);

        writer.Write(40);
        writer.Write(size);
        writer.Write(size * 2);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(new byte[24]);
        for (int y = size - 1; y >= 0; y--) writer.Write(pixels, y * stride, stride);
        bool visible = false;
        for (int y = size - 1; y >= 0; y--)
        for (int x = 0; x < size; x += 8)
        {
            int mask = 0;
            for (int bit = 0; bit < 8; bit++)
                if (pixels[y * stride + (x + bit) * 4 + 3] == 0) mask |= 128 >> bit;
                else visible = true;
            writer.Write((byte)mask);
        }
        if (!visible) throw new InvalidDataException("鼠标图全透明");
        writer.Flush();
        data.Position = 0;
        return new Cursor(data);
    }
}
