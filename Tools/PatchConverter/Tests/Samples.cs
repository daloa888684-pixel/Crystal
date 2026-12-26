using System.Buffers.Binary;
using PatchConverter;

public static class Samples
{
    /// <summary>两个动作帧，内容随便填，只看合并后变没变。</summary>
    public static readonly byte[] OldFrames = MakeFrames();

    private static byte[] MakeFrames()
    {
        var data = new byte[4 + 2 * 35];
        data[0] = 2;
        for (int i = 0; i < 2; i++)
        {
            int at = 4 + i * 35;
            data[at] = (byte)i;
            for (int f = 0; f < 8; f++) BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(at + 1 + f * 4), i * 10 + f);
            data[at + 33] = 1;
        }
        return data;
    }

    /// <summary>做一个 10 个编号的旧库：2 号带第二层遮罩，7 号是空号，返回每个编号的原始字节。</summary>
    public static byte[][] OldLibrary(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var raws = new byte[10][];
        for (int i = 0; i < raws.Length; i++)
        {
            raws[i] = i == 7 ? LibWriter.EmptyEntry
                : LibWriter.Pack(new Image32 { Width = 4 + i, Height = 3 + i, Pixels = TestImages.Draw(100 + i, 4 + i, 3 + i) }, (short)i, (short)-i);
            if (i != 7) raws[i][8] = (byte)(i + 1); // 影子坐标也要跟着保留
            if (i is not (2 or 5)) continue;

            // 第二层：宽 高 X Y 长度 + 数据
            var body = raws[i][LibFile.EntryHead..];
            var mask = new byte[12 + body.Length];
            BinaryPrimitives.WriteInt16LittleEndian(mask, (short)(4 + i));
            BinaryPrimitives.WriteInt16LittleEndian(mask.AsSpan(2), (short)(3 + i));
            BinaryPrimitives.WriteInt32LittleEndian(mask.AsSpan(8), body.Length);
            body.CopyTo(mask, 12);
            raws[i][12] = 0x80;
            raws[i] = [.. raws[i], .. mask];
        }
        using var writer = new LibWriter(path, raws.Length);
        foreach (var raw in raws) writer.Add(raw);
        writer.Finish(OldFrames);
        return raws;
    }

    /// <summary>给 ReadBack 和界面试用的一套样本：两个新库、一个旧库，加几张故意有毛病的图。</summary>
    public static void Create(string dir)
    {
        string export = Path.Combine(dir, "导出的图");
        foreach (int n in new[] { 0, 1, 5, 40, 41, 120 })
        {
            int w = 24 + n % 30, h = 20 + n % 17;
            TestImages.SavePng(Path.Combine(export, "Prguse", $"{n:000000}.png"), TestImages.Draw(n, w, h), w, h);
            TestImages.WriteText(Path.Combine(export, "Prguse", "Placements", $"{n:000000}.txt"), $"{-n}\r\n{n * 2}\r\n");
        }
        foreach (int n in new[] { 2, 3, 12 }) TestImages.SavePng(Path.Combine(export, "Hum", $"{n}.png"), TestImages.Draw(50 + n, 30, 30), 30, 30);
        TestImages.WriteText(Path.Combine(export, "Hum", "坐标.txt"), "2,-7,8\r\n12,9,-10\r\n");
        TestImages.SavePng(Path.Combine(export, "Hum", "背景.png"), TestImages.Draw(1, 8, 8), 8, 8);
        OldLibrary(Path.Combine(dir, "旧库", "Hum.Lib"));
    }
}
