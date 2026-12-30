using Client.MirGraphics.Shanda;
using static Samples;

// 只生成临时的色块、索引和异常样本，不需要游戏目录。
string root = Path.Combine(AppContext.BaseDirectory, "samples-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    Run(root);
}
finally
{
    Directory.Delete(root, recursive: true);
}

static void Run(string root)
{
    var messages = new List<string>();
    int passed = 0;
    void Check(bool ok, string step)
    {
        if (!ok) throw new InvalidOperationException($"{step}，最近日志 {messages.LastOrDefault()}");
        passed++;
    }

    void Pixels(ShandaLibrary lib, int number, int bits, byte[] expected)
    {
        var image = lib.Read(number);
        Check(image is { Width: 3, Height: 2, OffsetX: -13, OffsetY: 21 } && image.BitsPerPixel == bits,
            $"图号 {number} 尺寸、偏移及色深");
        Check(image.Bgra.AsSpan().SequenceEqual(expected), $"图号 {number} 全部像素");
    }

    Check(ShandaLibrary.Accepts("Background.wzl") && ShandaLibrary.Accepts("物品.WIL") &&
        !ShandaLibrary.Accepts("hum_CK.WZL") && !ShandaLibrary.Accepts("HairCbo4.wil") &&
        !ShandaLibrary.Accepts("其他.tmp"), "按库名筛选");
    Check(ShandaLibrary.Open(Path.Combine(root, "hum_ck.wzl"), messages.Add) == null &&
        messages.Count == 0, "跳过的库不访问磁盘");

    // 输入按文件行序写，期望值独立按屏幕行序列出。
    byte[] indexed = [252, 0, 255, 77, 249, 250, 251, 88];
    byte[] indexedOut = [0,0,255,255, 0,255,0,255, 0,255,255,255, 255,0,0,255, 0,0,0,0, 255,255,255,255];
    byte[] rgb565 = [0,0, 255,255, 31,0, 0,248, 224,7, 0,0];
    byte[] aligned = [0,0, 255,255, 31,0, 77,88, 0,248, 224,7, 0,0, 55,66];
    byte[] rgbOut = [0,0,248,255, 0,252,0,255, 0,0,0,0, 0,0,0,0, 248,252,248,255, 248,0,0,255];
    byte[] bgr = [0,0,0, 11,12,13, 14,15,16, 1,2,3, 4,5,6, 7,8,9];
    byte[] bgrOut = [1,2,3,255, 4,5,6,255, 7,8,9,255, 0,0,0,0, 11,12,13,255, 14,15,16,255];
    byte[] rgba = [10,20,30,0, 0,0,0,255, 3,4,5,127, 1,2,3,1, 4,5,6,63, 7,8,9,255];
    byte[] rgbaOut = [.. rgba[12..], .. rgba[..12]];
    byte[] unusedAlpha = [0,0,0,0, 11,12,13,0, 14,15,16,0, 1,2,3,0, 4,5,6,0, 7,8,9,0];

    string wzl = Write(root, "几种色深.WZL", new byte[64], 48,
        Frame(indexed, type: 3), null, Frame(Pack(indexed, true), type: 3, flag: 1),
        Frame(aligned, type: 5, length: 0), Frame(Pack(rgb565, true), type: 5, flag: 1),
        Frame(bgr, type: 6), Frame(rgba, type: 7), Frame(Pack(rgba, true), type: 7, flag: 1),
        Frame(unusedAlpha, type: 7), Frame(new byte[24], type: 7), Frame([], type: 5, width: 0),
        Frame([], type: 3, height: 0), Frame(Pack(bgr, true), type: 6, flag: 1),
        Frame(rgb565, type: 5, length: 0), Frame(aligned, type: 4));
    byte[] original = File.ReadAllBytes(wzl);
    using (var lib = ShandaLibrary.Open(wzl, messages.Add))
    {
        Check(lib.Count == 15, "读取索引中的空号");
        Pixels(lib, 0, 8, indexedOut);
        Check(lib.Read(1) == null && lib.Read(10) == null && lib.Read(11) == null, "空号和零尺寸");
        Pixels(lib, 2, 8, indexedOut);
        Pixels(lib, 3, 16, rgbOut);
        Pixels(lib, 4, 16, rgbOut);
        Pixels(lib, 5, 24, bgrOut);
        Pixels(lib, 6, 32, rgbaOut);
        Pixels(lib, 7, 32, rgbaOut);
        Pixels(lib, 8, 32, bgrOut);
        Pixels(lib, 9, 32, new byte[24]);
        Pixels(lib, 12, 24, bgrOut);
        Pixels(lib, 13, 16, rgbOut);
        Pixels(lib, 14, 16, rgbOut);
        Parallel.For(0, 128, i =>
        {
            var frame = lib.Read(i % 2 == 0 ? 4 : 7);
            if (!frame.Bgra.SequenceEqual(i % 2 == 0 ? rgbOut : rgbaOut))
                throw new InvalidOperationException("并行按号读取");
        });
        Check(messages.Count == 0, "正常 WZL 无报错");
    }
    Check(original.SequenceEqual(File.ReadAllBytes(wzl)), "图库内容保持不变");

    // 像素的头两个字节也可能刚好等于 zlib 标记。
    byte[] plain = [120,156, .. rgba[2..]];
    var literal = Write(root, "原样色块.wzl", new byte[64], 48, Frame(plain, type: 7));
    using (var lib = ShandaLibrary.Open(literal, messages.Add))
        Pixels(lib, 0, 32, [.. plain[12..], .. plain[..12]]);

    foreach (int version in new[] { 0, 1 })
    {
        int head = version == 0 ? 8 : 12, ix = version == 0 ? 48 : 52;
        var info = WilHeader(8, false, version);
        int palette = (version == 0 ? 60 : 64) + 248 * 4;
        new byte[] { 7, 11, 19, 0 }.CopyTo(info, palette);
        var custom = Write(root, $"色表{version}.wil", info, ix,
            Frame(indexed, head), Frame([252, 0, 255, 249, 250, 251], head));
        byte[] result = [7,11,19,255, 0,0,0,255, 0,0,0,255, 0,0,0,255, 0,0,0,0, 0,0,0,255];
        using var colours = ShandaLibrary.Open(custom, messages.Add);
        Pixels(colours, 0, 8, result);
        Pixels(colours, 1, 8, result);

        var file = Write(root, $"窄图{version}.WIL", WilHeader(16, false, version), ix,
            Frame(rgb565, head), null, Frame(aligned, head));
        // 索引按反序引用，越过空号，再次引用同一张图。
        using (var index = new BinaryWriter(File.Open(Path.ChangeExtension(file, ".WiX"), FileMode.Open)))
        {
            index.BaseStream.Position = ix;
            index.Write(64 + head + rgb565.Length);
            index.Write(0);
            index.Write(64);
            index.Write(64);
        }
        using var library = ShandaLibrary.Open(file, messages.Add);
        Pixels(library, 0, 16, rgbOut);
        Pixels(library, 2, 16, rgbOut);
        Pixels(library, 3, 16, rgbOut);
    }

    foreach (int bits in new[] { 16, 32 })
    {
        byte[] data = bits == 16 ? aligned : rgba;
        byte[] expected = bits == 16 ? rgbOut : rgbaOut;
        var path = Write(root, $"新式{bits}.wil", WilHeader(bits, true), 52,
            Frame([0,0,0,0,0,0, .. data]), Frame([8,0,0,0,0,0, .. Pack(data, false)]));
        using var lib = ShandaLibrary.Open(path, messages.Add);
        Pixels(lib, 0, bits, expected);
        Pixels(lib, 1, bits, expected);
    }
    Check(messages.Count == 0, "正常 WIL 无报错");

    var fallback = Write(root, "空色表.wil", WilHeader(8, false), 48, Frame(indexed, 8));
    using (var lib = ShandaLibrary.Open(fallback, messages.Add))
        Pixels(lib, 0, 8, indexedOut);
    Check(messages.Count == 1 && messages[0].Contains("标准色表"), "空色表提示");
    Console.WriteLine($"像素、偏移、索引及读取通过 {passed} 项，另并行读取 128 次");

    int good = passed;
    // 保留完整的索引项，提示末尾字节。正常图和坏图之后的空号都仍能访问。
    for (int tail = 1; tail <= 3; tail++)
    foreach (bool wil in new[] { false, true })
    {
        var path = wil
            ? Write(root, $"尾部{tail}.wil", WilHeader(16, false), 48, Frame(rgb565, 8), null)
            : Write(root, $"尾部{tail}.wzl", new byte[64], 48, Frame(rgb565, type: 5), null);
        using (var stream = File.Open(Path.ChangeExtension(path, wil ? ".WiX" : ".WzX"), FileMode.Append))
            stream.Write(new byte[tail]);
        messages.Clear();
        using var lib = ShandaLibrary.Open(path, messages.Add);
        Check(lib?.Count == 2 && lib.Read(1) == null && messages.Count == 1 &&
            messages[0].Contains($"{tail} 字节"), "索引末尾的零头单独提示");
        Pixels(lib, 0, 16, rgbOut);
    }

    var little = Write(root, "空位置.wzl", new byte[64], 48,
        Frame([], type: 7, width: -3), Frame([], type: 7, height: -4), Frame(indexed, type: 3));
    messages.Clear();
    using (var lib = ShandaLibrary.Open(little, messages.Add))
    {
        Check(lib.Read(0) == null && lib.Read(1) == null && messages.Count == 0, "负尺寸视为空号");
        Pixels(lib, 2, 8, indexedOut);
    }
    void Rejected(ShandaLibrary lib, string path, int number, string why = "")
    {
        messages.Clear();
        Check(lib.Read(number) == null && messages.Count == 1 &&
            messages[0].Contains(Path.GetFileName(path)) && messages[0].Contains($"图号 {number}｜") &&
            messages[0].Contains(why), $"图号 {number} 的中文报错");
    }

    var damaged = Write(root, "逐图检查.wzl", new byte[64], 48,
        Frame([1,2,3,4,5,6], type: 5, flag: 9), Frame([], type: 5, length: -1),
        Frame([1,2,3], type: 3, length: 200), Frame([1,2,3], type: 3),
        Frame([1,2], type: 5, width: -1), Frame([1,2], type: 5, height: 9000),
        Frame([1,2], type: 7, width: 8192, height: 8192), Frame(Pack(new byte[300], true), type: 7),
        Frame([120,156,255,255,255,255,255,255], type: 5, flag: 1),
        Frame([], type: 3, length: int.MaxValue), [1,2,3], null, Frame(indexed, type: 3));
    using (var lib = ShandaLibrary.Open(damaged, messages.Add))
    {
        Rejected(lib, damaged, 0, "有图头 05 09 的图，还不支持");
        for (int i = 1; i <= 10; i++)
            if (i != 4) Rejected(lib, damaged, i);
        messages.Clear();
        for (int i = 0; i <= 10; i++)
            Check(lib.Read(i) == null && messages.Count == 0, "记住各自坏图，不重复报告");
        Rejected(lib, damaged, -1);
        Rejected(lib, damaged, lib.Count);
        Pixels(lib, 12, 8, indexedOut);
    }

    var unsupported = Write(root, "不支持的图头.wzl", new byte[64], 48,
        Frame([1,2,3,4,5,6], type: 5, flag: 9), Frame([1,2,3,4,5,6], type: 5, flag: 9),
        Frame([1,2,3,4,5,6], type: 5, flag: 9), Frame(indexed, type: 3));
    messages.Clear();
    using (var lib = ShandaLibrary.Open(unsupported, messages.Add))
    {
        for (int i = 0; i < 3; i++) Check(lib.Read(i) == null, "跳过暂不支持的图头");
        Check(messages.Count == 1 && messages[0].Contains("05 09") && messages[0].Contains(unsupported),
            "同一库同类提示只报一次");
        Pixels(lib, 3, 8, indexedOut);
    }

    var reports = new System.Collections.Concurrent.ConcurrentQueue<string>();
    using (var other = ShandaLibrary.Open(damaged, reports.Enqueue))
    {
        Parallel.For(0, 64, i => other.Read(i % 2));
        Check(reports.Count == 2, "每个库各自记错，并行读取不重复提示");
        Pixels(other, 12, 8, indexedOut);
    }

    var incomplete = Write(root, "不完整的图.wzl", new byte[64], 48,
        Frame(Pack(rgba, true)[..^3], type: 7, flag: 1), Frame(Pack(rgba, true), type: 7, flag: 1));
    using (var lib = ShandaLibrary.Open(incomplete, messages.Add))
    {
        Rejected(lib, incomplete, 0, "压缩数据");
        Pixels(lib, 1, 32, rgbaOut);
    }

    var badWil = Write(root, "短图.wil", WilHeader(16, true), 52,
        Frame([8,0,0,0]), Frame([8,0,0,0,0,0,255,255,255]), Frame([0,0,0,0,0,0, .. aligned]),
        Frame([8,0,0,0,0,0, .. Pack(aligned, false)[..^1]]));
    using (var lib = ShandaLibrary.Open(badWil, messages.Add))
    {
        Rejected(lib, badWil, 0);
        Rejected(lib, badWil, 1);
        Rejected(lib, badWil, 3, "压缩数据");
        Pixels(lib, 2, 16, rgbOut);
    }

    var holes = Write(root, "位置.wzl", new byte[64], 48, null, null, Frame(indexed, type: 3));
    using (var index = new BinaryWriter(File.Open(Path.ChangeExtension(holes, ".WzX"), FileMode.Open)))
    {
        index.BaseStream.Position = 48;
        index.Write(-1);
        index.Write(int.MaxValue);
    }
    using (var lib = ShandaLibrary.Open(holes, messages.Add))
    {
        Rejected(lib, holes, 0);
        Rejected(lib, holes, 1);
        Pixels(lib, 2, 8, indexedOut);
    }

    void BadFile(string path)
    {
        messages.Clear();
        using var lib = ShandaLibrary.Open(path, messages.Add);
        Check(lib == null && messages.Count == 1 && messages[0].Contains(Path.GetFileName(path)), "文件诊断");
    }
    BadFile(Path.Combine(root, "不存在.wzl"));
    BadFile(Write(root, "短头.wil", new byte[18], 52));
    BadFile(Write(root, "短索引.wzl", new byte[64], 20));
    BadFile(Write(root, "短色表.wil", new byte[64], 48));
    string missing = Path.Combine(root, "缺索引.wzl");
    File.WriteAllBytes(missing, new byte[64]);
    BadFile(missing);
    using (var handle = File.Open(missing, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        Check(handle.Length == 64, "打开失败后释放图库句柄");

    string mismatch = Write(root, "索引数量.wzl", new byte[64], 48, Frame(indexed, type: 3), null);
    foreach (int count in new[] { 1, 3 })
    {
        messages.Clear();
        using (var index = new BinaryWriter(File.Open(Path.ChangeExtension(mismatch, ".WzX"), FileMode.Open)))
        {
            index.BaseStream.Position = 44;
            index.Write(count);
        }
        using var lib = ShandaLibrary.Open(mismatch, messages.Add);
        Check(lib.Count == Math.Min(2, count) && messages.Count == 1 && messages[0].Contains("较小值"),
            "图数与索引实际长度不符时只读有效部分");
        Pixels(lib, 0, 8, indexedOut);
    }
    // 每个库各留两张正常图夹住三个坏号，顺序读和回头读都不能串到邻图。
    foreach (bool wz in new[] { false, true })
    {
        byte[] ok = wz ? Frame(Pack(rgba, true), type: 7, flag: 1) : Frame([8, 0, 0, 0, 0, 0, .. Pack(rgba, false)]);
        byte[] shortFrame = ok[..^3];
        byte[] broken = wz ? Frame(new byte[rgba.Length], type: 7, flag: 1)
            : Frame([8, 0, 0, 0, 0, 0, 255, 255, 255, 255]);
        int start = wz ? 48 : 52;
        string path = Write(root, wz ? "独立读图.wzl" : "独立读图.wil", wz ? new byte[64] : WilHeader(32, true),
            start, ok, shortFrame, broken, null, ok);
        using (var index = new BinaryWriter(File.OpenWrite(Path.ChangeExtension(path, wz ? ".WzX" : ".WiX"))))
        {
            index.BaseStream.Position = start + 3 * sizeof(int);
            index.Write(int.MaxValue);
        }
        messages.Clear();
        using var lib = ShandaLibrary.Open(path, messages.Add);
        Pixels(lib, 0, 32, rgbaOut);
        foreach (int number in new[] { 1, 3, 2 })
        {
            Rejected(lib, path, number);
            messages.Clear();
            for (int pass = 0; pass < 2; pass++)
            {
                Check(lib.Read(number) == null && messages.Count == 0, "重复访问坏图不再报错");
                Pixels(lib, pass == 0 ? 4 : 0, 32, rgbaOut);
            }
        }
    }
    Console.WriteLine($"异常文件与后续读图通过 {passed - good} 项，总计 {passed} 项通过");
}
