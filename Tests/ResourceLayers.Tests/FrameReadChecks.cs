using System.Diagnostics;
using Client.MirGraphics;
using static SampleLibrary;

static class FrameReadChecks
{
    public static void Run(string root, bool timing)
    {
        var log = new List<string>();
        const int count = 96, width = 64, height = 48;
        var frames = Enumerable.Range(0, count).ToDictionary(i => i, i => Record(width, height, (byte)(i + 1)));
        string file = Lib(root, "逐点比对", count, frames);
        using (var library = new MLibrary(file, null, log.Add))
        {
            var expected = new byte[width * height * 4];
            expected[3] = 255;
            for (int i = 0; i < count; i++)
            {
                expected[0] = (byte)(i + 1);
                var image = library.Resolve(i, true, out var data);
                if (image?.Width != width || image.Height != height || image.X != -i - 1 || image.Y != i + 1 ||
                    !expected.AsSpan().SequenceEqual(data.Pixels)) throw new Exception($"好图 {i} 尺寸、位置或像素不符");
            }
        }
        if (log.Count != 0) throw new Exception(log[0]);
        Console.WriteLine($"正常原库逐图核对 {count} 张，共 {width * height * count} 个像素");

        if (timing)
        {
            double Median(int framesPerOpen, int repeats)
            {
                var elapsed = new List<double>();
                for (int round = 0; round < 9; round++)
                {
                    var watch = Stopwatch.StartNew();
                    for (int i = 0; i < repeats; i++)
                    {
                        using var library = new MLibrary(file, null, log.Add);
                        library.Initialize();
                        for (int j = 0; j < framesPerOpen; j++)
                        {
                            library.Resolve(j, true, out var data);
                            if (data.Pixels == null) throw new Exception("计时时读图失败");
                        }
                    }
                    if (round >= 2) elapsed.Add(watch.Elapsed.TotalMilliseconds);
                }
                return elapsed.Order().ElementAt(3);
            }
            Console.WriteLine($"原库打开 300 次 {Median(0, 300):F3} ms，打开并解码 4800 张 {Median(count, 50):F3} ms");
            return;
        }

        // 不齐的像素行允许补透明，但存储这些像素的压缩流必须完整。
        static byte[] Cut(byte[] frame, int bytes)
        {
            var shortFrame = frame[..^bytes];
            BitConverter.TryWriteBytes(shortFrame.AsSpan(13), shortFrame.Length - 17);
            return shortFrame;
        }
        var normal = Record(5, 6, 29);
        var badMask = Record(5, 6, 29, mask: true);
        var badCheck = normal.ToArray();
        badCheck[^8] ^= 1;
        var twoErrors = Record(5, 6, 29, damaged: true);
        twoErrors[12] |= 128;
        string path = Lib(root, "逐张读图", 10, new()
        {
            [0] = normal, [1] = Cut(normal, 11), [2] = Record(5, 6, 29, damaged: true),
            [3] = normal, [4] = Cut(normal, 1), [5] = normal, [6] = badMask[..^4],
            [7] = normal, [8] = badCheck, [9] = twoErrors
        });
        using (var writer = new BinaryWriter(File.OpenWrite(path)))
        {
            writer.BaseStream.Position = 12 + 3 * sizeof(int);
            writer.Write(int.MaxValue);
        }
        using var lib = new MLibrary(path, null, log.Add);
        var failures = new List<string>();
        foreach (int index in new[] { 1, 2, 3, 4, 6, 8, 9 })
        {
            log.Clear();
            lib.GetSize(index);
            for (int pass = 0; pass < 3; pass++)
            {
                lib.Resolve(index, true, out var data);
                if (data.Pixels != null || data.Mask != null || lib.VisiblePixel(index, Point.Empty, true) ||
                    !lib.GetTrueSize(index).IsEmpty) failures.Add($"图号 {index} 仍有像素");
                int good = pass switch { 0 => 0, 1 => 5, _ => 7 };
                lib.Resolve(good, true, out var next);
                if (next.Pixels?.Length != 120 || next.Pixels[0] != 29 || next.Pixels[3] != 255)
                    failures.Add($"图号 {index} 影响好图 {good}");
            }
            if (log.Count != 1 || !log[0].Contains(Path.GetFileName(path)) || !log[0].Contains($"图号 {index}｜"))
                failures.Add($"图号 {index} 日志 {log.Count} 条");
        }
        if (failures.Count != 0) throw new Exception(string.Join("，", failures.Distinct()));
        Console.WriteLine("原库 7 张异常图各读 3 遍，每张提示一次，其余图片可读");
    }
}
