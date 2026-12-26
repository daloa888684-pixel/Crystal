using System.Buffers.Binary;
using System.Text;
using PatchConverter;

// 用法：dotnet run -c Release            跑全部测试
//       dotnet run -c Release -- 样本 目录  生成一套自画的样本（给 ReadBack 和界面试用）
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

if (args is ["样本", var sampleDir])
{
    Samples.Create(sampleDir);
    Console.WriteLine("样本已生成：" + sampleDir);
    return 0;
}

string root = Path.Combine(Path.GetTempPath(), "patch-converter-tests-" + Guid.NewGuid().ToString("N"));
int passed = 0, failed = 0;

void Test(string name, Action<string> body)
{
    string dir = Path.Combine(root, (passed + failed).ToString("000"));
    Directory.CreateDirectory(dir);
    try
    {
        body(dir);
        passed++;
        Console.WriteLine($"通过  {name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"失败  {name}\n      {ex.Message}\n{ex.StackTrace}");
    }
}

static void Check(bool ok, string what)
{
    if (!ok) throw new Exception("不对：" + what);
}

static void Same<T>(T expected, T actual, string what) => Check(Equals(expected, actual), $"{what}，应该是 {expected}，实际是 {actual}");

static void Png(string path, int seed, int w = 9, int h = 7) => TestImages.SavePng(path, TestImages.Draw(seed, w, h), w, h);

static ConvertResult Run(string source, string output, Action<ConvertOptions>? set = null)
{
    var options = new ConvertOptions();
    set?.Invoke(options);
    return Converter.Convert(Scanner.Scan(source, options), output, options);
}

static void CheckImage(LibFile lib, int index, int seed, int w, int h, int x, int y)
{
    var entry = lib.GetEntry(index);
    Same((w, h, x, y), ((int)entry.Width, (int)entry.Height, (int)entry.X, (int)entry.Y), $"编号 {index} 的宽高和坐标");
    Check(LibFile.Unpack(lib.GetRaw(index)).AsSpan().SequenceEqual(TestImages.Draw(seed, w, h)), $"编号 {index} 的像素和透明度");
}

// ---------------- 文件名 ----------------
Test("文件名：认得出的写法", dir =>
{
    var cases = new (string Stem, string Folder, string? Lib, long Index, int? X, int? Y)[]
    {
        ("123", "Hum", null, 123, null, null), ("000123", "Hum", null, 123, null, null),
        ("Hum_000123", "Hum", "Hum", 123, null, null), ("Prguse-45", "随便", "Prguse", 45, null, null),
        ("Prguse 45", "随便", "Prguse", 45, null, null), ("mon12_000720", "x", "mon12", 720, null, null),
        ("Prguse_2_000123", "x", "Prguse_2", 123, null, null), ("Hum000123", "Hum", null, 123, null, null),
        ("image123", "Hum", null, 123, null, null), ("图片_123", "Hum", null, 123, null, null), ("第123张", "Hum", null, 123, null, null),
        ("Hum(123)", "x", "Hum", 123, null, null), ("[123]", "x", null, 123, null, null), ("Hum.wzl_12", "x", "Hum", 12, null, null),
        ("000123_-12_34", "x", null, 123, -12, 34), ("123,5,-6", "x", null, 123, 5, -6), ("123_x-5_y6", "x", null, 123, -5, 6),
        ("123(-12,34)", "x", null, 123, -12, 34), ("123[-12,34]", "x", null, 123, -12, 34), ("123 X=-1 Y=2", "x", null, 123, -1, 2),
        ("123（X：-1，Y：2）", "x", null, 123, -1, 2),
        ("Hum_000123_-12_34", "x", "Hum", 123, -12, 34), ("mon-1_000123_-5_6", "x", "mon-1", 123, -5, 6),
    };
    foreach (var c in cases)
    {
        Check(NameRules.TryParse(c.Stem, c.Folder, "", out var info, out string reason), $"{c.Stem} 没认出来：{reason}");
        Same((c.Lib, c.Index, c.X, c.Y), (info.Library, info.Index, info.X, info.Y), c.Stem);
    }
});

Test("文件名：拿不准的不猜", dir =>
{
    foreach (string stem in new[] { "背景", "000123_1", "000123 (1)", "12a", "1_2_3_4", "123_007_008", "Hum123" })
        Check(!NameRules.TryParse(stem, "Prguse", "", out var info, out string reason) && reason.Length > 0, $"{stem} 不该认成 {info}");
});

Test("文件名：自己填模板", dir =>
{
    Check(NameRules.TryParse("a12b_Hum@77", "x", "a*b_{库}@{编号}", out var info, out _) && info is { Library: "Hum", Index: 77 }, "模板");
    Check(!NameRules.TryParse("77", "x", "{库}@{编号}", out _, out _), "对不上模板的不能用自动规则顶替");
    foreach (string bad in new[] { "{库}", "{编号}{X}", "{编号}{编号}" })
    {
        bool thrown = false;
        try { NameRules.Template(bad); } catch (UserException) { thrown = true; }
        Check(thrown, "坏模板要报错：" + bad);
    }
});

// ---------------- 图片解码 ----------------
Test("PNG：32/24 位、16 位深、隔行、全部滤波", dir =>
{
    foreach (var (w, h) in new[] { (1, 1), (1, 9), (3, 2), (17, 13), (64, 5) })
        foreach (int depth in new[] { 8, 16 })
            foreach (bool interlaced in new[] { false, true })
                foreach (int type in new[] { 6, 2 })
                {
                    string file = Path.Combine(dir, $"{w}x{h}.png");
                    var want = TestImages.Draw(5, w, h);
                    TestImages.SavePng(file, want, w, h, type, depth, interlaced);
                    if (type == 2) for (int i = 3; i < want.Length; i += 4) want[i] = 255;
                    var got = ImageReader.Read(file);
                    Same((w, h), ImageReader.ReadSize(file), "文件头宽高");
                    Check(got.Pixels.AsSpan().SequenceEqual(want), $"{w}x{h} 位深{depth} 隔行{interlaced} 类型{type}");
                    Same(type == 6, got.HasAlphaInfo, "有没有透明信息");
                }
});

Test("PNG：8 位调色板带透明表", dir =>
{
    string file = Path.Combine(dir, "p.png");
    TestImages.SavePalettePng(file, 3, 1, [0, 1, 2], [0, 0, 0, 10, 20, 30, 40, 50, 60], [0, 128]);
    var got = ImageReader.Read(file);
    Check(got.HasAlphaInfo && got.Pixels.AsSpan().SequenceEqual(new byte[] { 0, 0, 0, 0, 30, 20, 10, 128, 60, 50, 40, 255 }), "调色板颜色和透明");
});

Test("图片坏了、格式不对都有中文原因", dir =>
{
    string good = Path.Combine(dir, "good.png");
    Png(good, 1, 40, 40);
    var data = File.ReadAllBytes(good);
    var broken = (byte[])data.Clone();
    broken[60] ^= 0xFF;
    var cases = new (string Name, byte[] Data)[] { ("截断", data[..(data.Length / 2)]), ("改坏", broken), ("空", []), ("JPG", [0xFF, 0xD8, 0xFF, 0xE0]), ("文字", "hello world"u8.ToArray()) };
    foreach (var (name, bytes) in cases)
    {
        string file = Path.Combine(dir, name + ".png");
        File.WriteAllBytes(file, bytes);
        string message = "";
        try { ImageReader.Read(file); } catch (UserException ex) { message = ex.Message; }
        Check(message.Length > 0, name + " 应该报错");
    }
});

// ---------------- 新建库 ----------------
Test("新建：编号不错位、空号补上、偏移和透明都对", dir =>
{
    string src = Path.Combine(dir, "Prguse"), dst = Path.Combine(dir, "补丁");
    var numbers = new[] { 0, 1, 5, 10, 300, 1000 };
    foreach (int n in numbers)
    {
        Png(Path.Combine(src, $"{n:000000}.png"), n, 5 + n % 7, 4 + n % 5);
        TestImages.WriteText(Path.Combine(src, "Placements", $"{n:000000}.txt"), $"{n - 500}\r\n{-n}\r\n");
    }
    var result = Run(src, dst);
    Check(!result.HasProblems, "不该有问题：" + Report.Build(result));
    using var lib = new LibFile(Path.Combine(dst, "Prguse.Lib"));
    Same(1001, lib.Count, "总编号数");
    for (int i = 0; i < lib.Count; i++)
    {
        if (numbers.Contains(i)) CheckImage(lib, i, i, 5 + i % 7, 4 + i % 5, i - 500, -i);
        else Check(lib.GetEntry(i) is { IsEmpty: true, Width: 0, Height: 0, X: 0, Y: 0, Length: 0 } && lib.GetRaw(i).Length == 17, $"编号 {i} 应该是空号");
    }
    Same(995, result.Libraries[0].Empty.Count, "报告里的空号数");
    Check(File.ReadAllText(result.ReportPath).Contains("空号 995 个：2-4、6-9、11-299、301-999"), "报告要列出空号");
});

Test("新建：空号和真的空白图分得开", dir =>
{
    string src = Path.Combine(dir, "Hum"), dst = Path.Combine(dir, "out");
    Png(Path.Combine(src, "0.png"), 1);
    TestImages.SavePng(Path.Combine(src, "2.png"), new byte[4 * 4 * 4], 4, 4);
    TestImages.SavePng(Path.Combine(src, "3.png"), new byte[4], 1, 1);
    var library = Run(src, dst).Libraries[0];
    using (var lib = new LibFile(Path.Combine(dst, "Hum.Lib")))
        Check(lib.GetEntry(1).IsEmpty && !lib.GetEntry(2).IsEmpty && !lib.GetEntry(3).IsEmpty, "1 是空号，2、3 是空白图");
    Check(library.BlankImages.SequenceEqual([2, 3]) && library.TinyBlank.SequenceEqual([3]), "报告分开记");

    library = Run(src, dst, o => { o.Mode = ConvertMode.Rebuild; o.TinyBlankAsEmpty = true; }).Libraries[0];
    using (var lib = new LibFile(Path.Combine(dst, "Hum.Lib")))
        Check(lib.Count == 4 && !lib.GetEntry(2).IsEmpty && lib.GetEntry(3).IsEmpty, "勾选以后 1×1 当空号，4×4 不受影响");
    Check(library.TinyAsEmpty.SequenceEqual([3]) && File.Exists(library.BackupPath), "记进报告、旧库有备份");
});

Test("新建：同名库已经在，就不动它", dir =>
{
    string src = Path.Combine(dir, "Hum"), dst = Path.Combine(dir, "out");
    Png(Path.Combine(src, "0.png"), 1);
    Run(src, dst);
    var before = File.ReadAllBytes(Path.Combine(dst, "Hum.Lib"));
    var second = Run(src, dst).Libraries[0];
    Check(second.Status == LibraryStatus.Failed && second.Error.Contains("同名"), "要报错");
    Check(before.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(dst, "Hum.Lib"))), "原文件不能变");
});

Test("纯黑：自动、总是、不去", dir =>
{
    byte[] pixels = [0, 0, 0, 255, 9, 8, 7, 255];
    foreach (var (type, mode, alpha) in new[] { (2, BlackMode.Auto, 0), (6, BlackMode.Auto, 255), (6, BlackMode.Always, 0), (2, BlackMode.Never, 255) })
    {
        string src = Path.Combine(dir, $"{type}{mode}", "Hum"), dst = src + "out";
        TestImages.SavePng(Path.Combine(src, "0.png"), pixels, 2, 1, type);
        Run(src, dst, o => o.Black = mode);
        using var lib = new LibFile(Path.Combine(dst, "Hum.Lib"));
        var got = LibFile.Unpack(lib.GetRaw(0));
        Check(got[3] == alpha && got[7] == 255, $"类型{type} 模式{mode}");
    }
});

// ---------------- 合并 ----------------
Test("合并：给了的覆盖，没给的一个字节都不变", dir =>
{
    string old = Path.Combine(dir, "Data", "Hum.Lib"), src = Path.Combine(dir, "Hum");
    byte[][] raws = Samples.OldLibrary(old);
    Png(Path.Combine(src, "2.png"), 77, 8, 8);
    TestImages.WriteText(Path.Combine(src, "Placements", "2.txt"), "11\n-22");
    Png(Path.Combine(src, "3.png"), 78, 6, 6);
    Png(Path.Combine(src, "20.png"), 79, 5, 5);
    var library = Run(src, Path.GetDirectoryName(old)!, o => o.Mode = ConvertMode.Merge).Libraries[0];

    Check(library.Merged && library.Error == "", library.Error);
    using var lib = new LibFile(old);
    Same(21, lib.Count, "总编号数");
    CheckImage(lib, 2, 77, 8, 8, 11, -22);
    CheckImage(lib, 3, 78, 6, 6, 3, -3); // 没给坐标，沿用旧坐标
    CheckImage(lib, 20, 79, 5, 5, 0, 0);
    for (int i = 0; i < raws.Length; i++)
        if (i is not (2 or 3)) Check(lib.GetRaw(i).AsSpan().SequenceEqual(raws[i]), $"编号 {i} 应该原样不变");
    for (int i = raws.Length; i < 20; i++) Check(lib.GetEntry(i).IsEmpty, $"编号 {i} 应该是空号");
    Check(lib.Frames.AsSpan().SequenceEqual(Samples.OldFrames), "动作帧要保留");
    Check(library.Replaced.SequenceEqual([2, 3]) && library.Added.SequenceEqual([20]) && library.OldCoordKept.SequenceEqual([3]) && library.NoCoord.SequenceEqual([20]), "报告的分类");
    Check(library.Notes.Any(n => n.Contains("编号 2") && n.Contains("遮罩")), "丢了遮罩要说");
    using var backup = new LibFile(library.BackupPath);
    Same(raws.Length, backup.Count, "备份能打开");
});

Test("合并：旧库只读，整库另存到补丁文件夹的同样位置", dir =>
{
    string data = Path.Combine(dir, "客户端", "Data"), old = Path.Combine(data, "Monster", "000.Lib"), src = Path.Combine(dir, "000"), patch = Path.Combine(dir, "补丁", "classic_01", "Data");
    byte[][] raws = Samples.OldLibrary(old);
    var before = File.ReadAllBytes(old);
    Png(Path.Combine(src, "2.png"), 77, 8, 8);
    var result = Run(src, patch, o => { o.Mode = ConvertMode.Merge; o.BaseDir = data; });
    var library = result.Libraries[0];
    Same(Path.Combine(patch, "Monster", "000.Lib"), library.OutputPath, "输出位置");
    Check(before.AsSpan().SequenceEqual(File.ReadAllBytes(old)) && library.BackupPath == "", "旧库不能动，也不用备份");
    using (var lib = new LibFile(library.OutputPath))
    {
        CheckImage(lib, 2, 77, 8, 8, 2, -2);
        for (int i = 0; i < raws.Length; i++) if (i != 2) Check(lib.GetRaw(i).AsSpan().SequenceEqual(raws[i]), $"编号 {i} 原样带过来");
        Check(lib.Count == raws.Length && lib.Frames.AsSpan().SequenceEqual(Samples.OldFrames), "总数和动作帧");
    }
    Check(File.ReadAllText(result.ReportPath).Contains(old), "报告写明用的哪个旧库");
    Check(Directory.GetFiles(patch, "*", SearchOption.AllDirectories).Length == 1, "补丁文件夹里只有库，没有报告和备份");
    Check(Run(src, patch, o => { o.Mode = ConvertMode.Merge; o.BaseDir = data; }).Libraries[0].Error.Contains("已经有这个库"), "再来一次不能盖掉");
});

Test("文件结构：索引连续、结尾和动作表对得上", dir =>
{
    string old = Path.Combine(dir, "Data", "Hum.Lib"), src = Path.Combine(dir, "Hum");
    Samples.OldLibrary(old);
    Png(Path.Combine(src, "2.png"), 1);
    Png(Path.Combine(src, "15.png"), 2);
    Run(src, Path.GetDirectoryName(old)!, o => o.Mode = ConvertMode.Merge);
    var file = File.ReadAllBytes(old);
    int At(int position) => BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(position));
    int count = At(4), frames = At(8), next = 12 + 4 * count;
    Same(3, At(0), "版本");
    for (int i = 0; i < count; i++)
    {
        Same(next, At(12 + i * 4), $"编号 {i} 的位置");
        int length = 17 + At(next + 13);
        if ((file[next + 12] & 0x80) != 0) length += 12 + At(next + length + 8);
        next += length;
    }
    Same(frames, next, "最后一张图正好接着动作表");
    Same(file.Length, frames + 4 + 35 * At(frames), "文件总长度");
});

Test("合并：坏图保持旧图，坏库不动", dir =>
{
    string old = Path.Combine(dir, "Data", "Hum.Lib"), src = Path.Combine(dir, "Hum");
    byte[][] raws = Samples.OldLibrary(old);
    Png(Path.Combine(src, "4.png"), 5);
    Png(Path.Combine(src, "5.png"), 5, 30, 30);
    var data = File.ReadAllBytes(Path.Combine(src, "5.png"));
    data[70] ^= 1;
    File.WriteAllBytes(Path.Combine(src, "5.png"), data);
    var library = Run(src, Path.GetDirectoryName(old)!, o => o.Mode = ConvertMode.Merge).Libraries[0];
    using (var lib = new LibFile(old)) Check(lib.GetRaw(5).AsSpan().SequenceEqual(raws[5]), "坏图的编号保持旧图");
    Check(library.Failed.Single().Index == 5, "坏图进报告");

    File.WriteAllBytes(old, [1, 2, 3, 4, 5]);
    library = Run(src, Path.GetDirectoryName(old)!, o => o.Mode = ConvertMode.Merge).Libraries[0];
    Check(library.Status == LibraryStatus.Failed && new FileInfo(old).Length == 5, "坏库报错并且不动");
    Check(!Directory.GetFiles(Path.GetDirectoryName(old)!, "*正在转换*").Any(), "不留半成品");
});

Test("合并：第 2 版旧库也能用", dir =>
{
    string old = Path.Combine(dir, "Data", "sub", "hum.lib"), src = Path.Combine(dir, "Hum");
    var raw = LibWriter.Pack(new Image32 { Width = 3, Height = 3, Pixels = TestImages.Draw(9, 3, 3) }, 4, 5);
    var file = new byte[12 + raw.Length];
    BinaryPrimitives.WriteInt32LittleEndian(file, 2);
    BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(4), 1);
    BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(8), 12);
    raw.CopyTo(file, 12);
    Directory.CreateDirectory(Path.GetDirectoryName(old)!);
    File.WriteAllBytes(old, file);
    Png(Path.Combine(src, "1.png"), 6);
    var library = Run(src, Path.Combine(dir, "Data"), o => o.Mode = ConvertMode.Merge).Libraries[0];
    Same(old, library.OutputPath, "在子文件夹里找到，不分大小写");
    using var lib = new LibFile(old);
    CheckImage(lib, 0, 9, 3, 3, 4, 5);
    CheckImage(lib, 1, 6, 9, 7, 0, 0);
});

// ---------------- 坐标 ----------------
Test("坐标：单张文件的各种写法", dir =>
{
    foreach (string text in new[] { "-5\r\n6", "-5\n6\n0\n0", "-5,6", "-5 6", "(-5, 6)", "X=-5\r\nY=6", "x:-5 y:6", "OffsetX=-5;OffsetY=6", "坐标X：-5 坐标Y：6", "-5.0,6.0", "\"\"" })
    {
        bool ok = Coordinates.TryPair(text, out int x, out int y);
        if (text == "\"\"") Check(!ok, "空内容不能当坐标");
        else Check(ok && (x, y) == (-5, 6), $"{text} → {ok} {x},{y}");
    }
    foreach (string text in new[] { "5", "1,2,3", "abc", "X=5", "1.5,2" }) Check(!Coordinates.TryPair(text, out _, out _), text + " 不能认");
});

Test("坐标：汇总表的各种写法", dir =>
{
    var sheets = new (string Name, string Text)[]
    {
        ("坐标.txt", "0,-1,2\r\n000003,-4,5"), ("Prguse.csv", "编号,宽,高,X,Y\n0,9,7,-1,2\n3,9,7,-4,5"),
        ("offset.txt", "000000.png -1 2\n000003.png -4 5"), ("Placements.txt", "0=-1,2\n3=-4,5"),
        ("坐标.txt", "0 9 7 -1 2\n3 9 7 -4 5"), ("坐标.txt", "0 -1 2 9 7\n3 -4 5 9 7"),
        ("坐标.ini", "[0]\nX=-1\nY=2\n[3]\nX=-4\nY=5"), ("坐标.txt", "0 X=-1 Y=2\n3 X=-4 Y=5"),
        ("坐标.txt", "Prguse\\0.png,-1,2\nPrguse\\3.png,-4,5\nHum\\3.png,100,100"),
        ("坐标.csv", "file\tx\ty\n000000.png\t-1\t2\n000003.png\t-4\t5"),
    };
    int n = 0;
    foreach (var (name, text) in sheets)
        foreach (bool above in new[] { false, true })
            foreach (var encoding in new[] { new UTF8Encoding(true), Encoding.GetEncoding(936), Encoding.Unicode })
            {
                string home = Path.Combine(dir, (n++).ToString()), src = Path.Combine(home, "导出", "Prguse");
                Png(Path.Combine(src, "0.png"), 1);
                Png(Path.Combine(src, "000003.png"), 2);
                TestImages.WriteText(Path.Combine(above ? Path.GetDirectoryName(src)! : src, name), text, encoding);
                var result = Run(Path.Combine(home, "导出"), Path.Combine(home, "out"));
                using var lib = new LibFile(Path.Combine(home, "out", "Prguse.Lib"));
                Check(lib.GetEntry(0) is { X: -1, Y: 2 } && lib.GetEntry(3) is { X: -4, Y: 5 }, $"{name} 上一层={above} {encoding.WebName}\n{text}\n{Report.Build(result)}");
                Check(result.Scan.CoordProblems.Count == 0, string.Join("；", result.Scan.CoordProblems));
            }
});

Test("坐标：看不懂的表整份不用，还要说出来", dir =>
{
    foreach (var (text, word) in new[] { ("-1,2\n-4,5", "没有编号"), ("0,1,2,3,4\n3,1,2,3,4", "四个数"), ("乱七八糟\n什么也不是", "认不出"), ("0,1,2\n坏,行\n又坏", "大半") })
    {
        string src = Path.Combine(dir, word, "Hum");
        Png(Path.Combine(src, "0.png"), 1);
        Png(Path.Combine(src, "3.png"), 2);
        TestImages.WriteText(Path.Combine(src, "坐标.txt"), text);
        var result = Run(src, src + "out");
        Check(result.Scan.CoordProblems.Count == 1 && result.Scan.CoordProblems[0].Contains(word), $"{text} → {string.Join("；", result.Scan.CoordProblems)}");
        Same(2, result.Libraries[0].NoCoord.Count, "没坐标的张数");
    }
});

Test("坐标：自己填模板", dir =>
{
    string src = Path.Combine(dir, "Hum");
    Png(Path.Combine(src, "3.png"), 1);
    TestImages.WriteText(Path.Combine(src, "坐标.txt"), "图3的位置<7|-8>其他");
    Run(src, src + "out", o => o.CoordTemplate = "图{编号}的位置<{X}|{Y}>*");
    using var lib = new LibFile(Path.Combine(src + "out", "Hum.Lib"));
    Check(lib.GetEntry(3) is { X: 7, Y: -8 }, "模板坐标");
});

Test("坐标：写在文件名里；其实是宽高时不当坐标", dir =>
{
    string src = Path.Combine(dir, "Hum");
    Png(Path.Combine(src, "000001_-12_34.png"), 1);
    Run(src, src + "out");
    using (var lib = new LibFile(Path.Combine(src + "out", "Hum.Lib"))) Check(lib.GetEntry(1) is { X: -12, Y: 34 }, "文件名坐标");

    string size = Path.Combine(dir, "Mon");
    Png(Path.Combine(size, "000001_9_7.png"), 1);
    Png(Path.Combine(size, "000002_10_8.png"), 1, 10, 8);
    var library = Run(size, size + "out").Libraries[0];
    Check(library.NoCoord.Count == 2 && library.Notes.Any(n => n.Contains("宽高")), "宽高不能当坐标");
});

Test("坐标：两份打架、超出范围都说出来", dir =>
{
    string src = Path.Combine(dir, "Hum");
    Png(Path.Combine(src, "1_5_6.png"), 1);
    Png(Path.Combine(src, "2.png"), 1);
    TestImages.WriteText(Path.Combine(src, "Placements", "1.txt"), "7\n8");
    TestImages.WriteText(Path.Combine(src, "Placements", "2.txt"), "70000\n8");
    var library = Run(src, src + "out").Libraries[0];
    using var lib = new LibFile(library.OutputPath);
    Check(lib.GetEntry(1) is { X: 7, Y: 8 } && lib.GetEntry(2) is { X: 0, Y: 0 }, "取用顺序");
    Check(library.Notes.Any(n => n.Contains("两份")) && library.Notes.Any(n => n.Contains("太大")) && library.NoCoord.SequenceEqual([2]), string.Join("；", library.Notes));
});

// ---------------- 批量 ----------------
Test("批量：多个库、散放前缀、没意义的文件夹名、认不出的都进报告", dir =>
{
    string src = Path.Combine(dir, "导出"), dst = Path.Combine(dir, "out");
    Png(Path.Combine(src, "Hum.pak", "5.png"), 1);
    Png(Path.Combine(src, "Prguse", "图片", "7.png"), 2);
    Png(Path.Combine(src, "散放", "Mon1_000003.png"), 3);
    Png(Path.Combine(src, "散放", "Mon2_000004.png"), 4);
    Png(Path.Combine(src, "散放", "20261226.png"), 4);
    Png(Path.Combine(src, "散放", "背景.png"), 4);
    File.WriteAllBytes(Path.Combine(src, "散放", "9.png"), [0xFF, 0xD8, 0xFF]);
    File.WriteAllBytes(Path.Combine(src, "散放", "9.jpg"), [0xFF, 0xD8, 0xFF]);
    TestImages.WriteText(Path.Combine(src, "散放", "坐标.json"), "{}");
    TestImages.WriteText(Path.Combine(src, "说明.txt"), "随便写的说明");
    var result = Run(src, dst);
    Same("Hum,Mon1,Mon2,Prguse", string.Join(",", result.Libraries.Select(l => l.Name)), "库名");
    foreach (var (name, index, seed) in new[] { ("Hum", 5, 1), ("Prguse", 7, 2), ("Mon1", 3, 3), ("Mon2", 4, 4) })
        using (var lib = new LibFile(Path.Combine(dst, name + ".Lib")))
        {
            Same(index + 1, lib.Count, name);
            CheckImage(lib, index, seed, 9, 7, 0, 0);
        }
    string report = File.ReadAllText(result.ReportPath);
    foreach (string word in new[] { "20261226.png", "背景.png", "9.png", "9.jpg", "坐标.json", "说明.txt" }) Check(report.Contains(word), "报告里要有 " + word);
    Check(result.HasProblems, "要提醒有问题");
});

Test("批量：编号重复不猜；保留子文件夹能分开；改名能合成一个", dir =>
{
    string src = Path.Combine(dir, "导出");
    Png(Path.Combine(src, "Monster", "000", "0.png"), 1);
    Png(Path.Combine(src, "NPC", "000", "0.png"), 2);
    var result = Run(src, Path.Combine(dir, "a"));
    Check(result.Libraries.Single() is { Status: LibraryStatus.Failed } one && one.Error.Contains("重复") && one.Error.Contains("保留子文件夹"), "重复要停");
    Check(!File.Exists(Path.Combine(dir, "a", "000.Lib")), "不能生成");

    result = Run(src, Path.Combine(dir, "b"), o => o.KeepFolders = true);
    using (var lib = new LibFile(Path.Combine(dir, "b", "Monster", "000.Lib"))) CheckImage(lib, 0, 1, 9, 7, 0, 0);
    using (var lib = new LibFile(Path.Combine(dir, "b", "NPC", "000.Lib"))) CheckImage(lib, 0, 2, 9, 7, 0, 0);

    string same = Path.Combine(dir, "一个库");
    Png(Path.Combine(same, "Hum", "0.png"), 1);
    Png(Path.Combine(same, "Hum", "000.png"), 2);
    Check(Run(same, Path.Combine(dir, "c")).Libraries[0].Error.Contains("编号 0"), "同一文件夹里重复");

    string split = Path.Combine(dir, "分段");
    Png(Path.Combine(split, "0-9", "3.png"), 3);
    Png(Path.Combine(split, "10-19", "12.png"), 4);
    var options = new ConvertOptions();
    var scan = Scanner.Scan(split, options);
    foreach (var plan in scan.Libraries) plan.Name = "Prguse";
    Converter.Convert(scan, Path.Combine(dir, "d"), options);
    using (var lib = new LibFile(Path.Combine(dir, "d", "Prguse.Lib")))
    {
        CheckImage(lib, 3, 3, 9, 7, 0, 0);
        CheckImage(lib, 12, 4, 9, 7, 0, 0);
    }
});

Test("LibraryEditor 导出的 BMP + Placements 原样转回来", dir =>
{
    string src = Path.Combine(dir, "Items");
    foreach (int bits in new[] { 32, 24 })
    {
        var pixels = TestImages.Draw(bits, 7, 5);
        if (bits == 24) for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        TestImages.SaveBmp(Path.Combine(src, $"{bits}.bmp"), pixels, 7, 5, bits);
        TestImages.WriteText(Path.Combine(src, "Placements", $"{bits}.txt"), $"{bits}\r\n-{bits}\r\n");
        Run(src, src + bits, o => o.Black = BlackMode.Never);
        using var lib = new LibFile(Path.Combine(src + bits, "Items.Lib"));
        Check(lib.GetEntry(bits).X == bits && lib.GetEntry(bits).Y == -bits && LibFile.Unpack(lib.GetRaw(bits)).AsSpan().SequenceEqual(pixels), $"{bits} 位 BMP");
    }
});

Test("随机来回：300 张随机编号、大小、坐标", dir =>
{
    var random = new Random(20261226);
    string src = Path.Combine(dir, "Mon9"), dst = Path.Combine(dir, "out");
    var want = new Dictionary<int, (int W, int H, int X, int Y)>();
    while (want.Count < 300) want[random.Next(20000)] = (random.Next(1, 90), random.Next(1, 90), random.Next(short.MinValue, short.MaxValue + 1), random.Next(-900, 900));
    foreach (var (n, v) in want)
    {
        Png(Path.Combine(src, n.ToString(random.Next(2) == 0 ? "0" : "000000") + ".png"), n, v.W, v.H);
        TestImages.WriteText(Path.Combine(src, "Placements", $"{n:000000}.txt"), $"{v.X}\r\n{v.Y}");
    }
    var library = Run(src, dst).Libraries[0];
    using var lib = new LibFile(library.OutputPath);
    Same(want.Keys.Max() + 1, lib.Count, "总编号数");
    for (int i = 0; i < lib.Count; i++)
        if (want.TryGetValue(i, out var v)) CheckImage(lib, i, i, v.W, v.H, v.X, v.Y);
        else Check(lib.GetEntry(i).IsEmpty, $"编号 {i} 应该是空号");
});

if (Directory.Exists(root)) Directory.Delete(root, true);
Console.WriteLine($"\n共 {passed + failed} 项，通过 {passed}，失败 {failed}");
return failed == 0 ? 0 : 1;
