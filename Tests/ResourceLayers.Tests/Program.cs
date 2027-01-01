using Client.MirGraphics;
using static SampleLibrary;

if (args is ["--建角职业"])
{
    string test = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "classes-" + Guid.NewGuid().ToString("N"))).FullName;
    try { CharacterCreationChecks.Run(test); }
    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    finally { Directory.Delete(test, recursive: true); }
    return;
}

bool entry = args is ["--登录选人布局"];
bool measure = args is ["--large-library-on" or "--large-library-off"];
bool positions = args is ["--窗口位置"];
if (args is ["--战斗外观" or "--飘字计时"])
{
    string temp = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "飘字-" + Guid.NewGuid().ToString("N"))).FullName;
    try
    {
        if (args[0] == "--飘字计时") DamageDrawingCost.Run(temp);
        else CombatAppearanceChecks.Run(temp);
    }
    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    finally { Directory.Delete(temp, true); }
    return;
}
if (args is ["--登录器外观"])
{
    try { LauncherAppearanceChecks.Run(); }
    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    return;
}
bool images = args is ["--interface-images"] or ["--启动外观"];
bool panels = args is ["--主界面布局"] or ["--常用窗口布局"] or ["--社交窗口布局"] or ["--搬来的界面"];
if (args.Length > 0 && !entry && !measure && !images && !panels && !positions)
{
    Environment.ExitCode = MapComparison.Run(args, Console.WriteLine);
    return;
}

Directory.SetCurrentDirectory(AppContext.BaseDirectory);
string root = Directory.CreateDirectory("case-" + Guid.NewGuid().ToString("N")).FullName;
try
{
    if (entry)
    {
        try { EntryLayoutChecks.Run(root); }
        catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
        return;
    }
    if (images)
    {
        if (args[0] == "--启动外观")
        {
            try { EntrySkinTests.Run(root); }
            catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
        }
        else InterfaceImageTests.Run(root);
        return;
    }
    if (positions)
    {
        try { WindowPositionChecks.Run(root); }
        catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
        return;
    }
    if (panels)
    {
        try
        {
            if (args[0] == "--常用窗口布局") WindowLayoutChecks.Run(root);
            else if (args[0] == "--搬来的界面") VersionInterfaceChecks.Run(root);
            else if (args[0] == "--社交窗口布局") CommunityLayoutChecks.Run(root);
            else PanelLayoutChecks.Run(root);
        }
        catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
        return;
    }
    if (measure)
    {
        LibraryCostChecks.Run(root, args[0] == "--large-library-on");
        return;
    }
    Run(root);
    FrameReadChecks.Run(root, args is ["--timing"]);
    if (args is ["--timing"]) return;
    EngineLibraryChecks.Run(root);
    ProfileChecks.Run(root);
    ActorChecks.Run(root);
    PlayerLayerChecks.Run(root);
    ItemMapChecks.Run(root);
    VersionSwitchChecks.Run(root);
    InterfaceImageTests.Run(root);
    EntrySkinTests.Run(root);
}
finally
{
    Directory.Delete(root, recursive: true);
}

static void Run(string root)
{
    int passed = 0;
    var log = new List<string>();
    void Check(bool condition, string title)
    {
        if (!condition) throw new Exception($"{title}，最近日志 {log.LastOrDefault()}");
        passed++;
    }

    void CheckImage(MLibrary lib, int i, int width, int shift, int colour, bool clear = false)
    {
        Check(lib.GetSize(i) == new Size(width, 2), $"图号 {i} 尺寸");
        Check(lib.GetOffSet(i) == new Point(-shift, shift), $"图号 {i} 偏移");
        var image = lib.Resolve(i, true, out var data);
        Check(image != null && data.Pixels.Length == width * 8 && data.Pixels[0] == colour,
            $"图号 {i} 绘制像素");
        Check(lib.VisiblePixel(i, Point.Empty, true) == !clear &&
              !lib.VisiblePixel(i, new Point(0, 1), true), $"图号 {i} 命中");
        Check(lib.GetTrueSize(i) == (clear ? new Size(width, 2) : new Size(1, 1)), $"图号 {i} 裁剪尺寸");
    }

    foreach (int pitch in new[] { 12, 16, 32 })
    {
        var buffer = Enumerable.Repeat((byte)222, pitch * 5).ToArray();
        using var texture = new MemoryStream(buffer);
        byte[] source = Enumerable.Range(1, 60).Select(i => (byte)i).ToArray();
        MImage.WriteRows(texture, pitch, 3, 5, source);
        for (int row = 0; row < 5; row++)
        {
            Check(buffer.AsSpan(row * pitch, 12).SequenceEqual(source.AsSpan(row * 12, 12)), "纹理逐行写入");
            Check(buffer.AsSpan(row * pitch + 12, pitch - 12).IndexOfAnyExcept((byte)222) < 0, "行尾保持不变");
        }
    }

    string origin = Lib(root, "引擎", 129, new()
    {
        [40] = Record(2, 2, 10), [42] = Record(2, 2, 12, mask: true), [44] = Record(2, 2, 14),
        [45] = Record(2, 2, 15), [128] = Record(2, 2, 18)
    }, 2);
    var patch = Lib(root, @"补丁\Monster\000", 43, new() { [42] = Record(5, 2, 20, clear: true) });
    var named = Lib(root, @"补丁\Mon1", 644, new()
    {
        [641] = Record(3, 2, 31), [642] = Record(3, 2, 32), [643] = Record(3, 2, 33)
    });
    var original = Wzl(Path.Combine(root, "原版"), "Mon1", 640, 641, 642, 643, 644, 727, 728);
    // 仅用于这组色块的编号，实际换算由调用方指定。
    var route = new ResourceRoute(patch, named, original, i => i is >= 0 and < 128 ? i + 600 : -1);

    using (var plain = new MLibrary(origin))
    {
        CheckImage(plain, 40, 2, 10, 10);
        CheckImage(plain, 42, 2, 12, 12);
        var image = plain.Resolve(42, true, out var colour);
        Check(image.HasMask && image.MaskWidth == 1 && image.MaskHeight == 2 &&
              colour.Mask.Length == 8 && colour.Mask[0] == 13, "遮罩按自己的尺寸与长度读取");
        Check(plain.VisiblePixel(40, new Point(1, 1), false), "宽松命中");
        Check(plain.GetSize(43).IsEmpty && plain.GetSize(727).IsEmpty, "缺省只读引擎库");
    }

    using (var lib = new MLibrary(origin, route, log.Add))
    {
        CheckImage(lib, 40, 4, 40, 640 % 256);
        CheckImage(lib, 41, 3, 31, 31);
        CheckImage(lib, 42, 5, 20, 0, true);
        CheckImage(lib, 43, 3, 33, 33);
        CheckImage(lib, 44, 4, 40, 644 % 256);
        CheckImage(lib, 45, 2, 15, 15);
        CheckImage(lib, 127, 4, 40, 727 % 256);
        CheckImage(lib, 128, 2, 18, 18);
        Check(!lib.Resolve(42, true, out var data).HasMask && data.Mask == null, "不混入底层遮罩");
        Check(lib.GetSize(-1).IsEmpty && lib.GetOffSet(int.MaxValue).IsEmpty, "越界不取图");
    }

    using (var lib = new MLibrary(origin, route with { EnginePatch = null }, log.Add))
        CheckImage(lib, 42, 3, 32, 32);
    using (var lib = new MLibrary(null, route with { EnginePatch = null, OriginalPatch = null }, log.Add))
        CheckImage(lib, 42, 4, 40, 642 % 256);
    using (var lib = new MLibrary(origin, new ResourceRoute(EnginePatch: Path.Combine(root, "缺库.Lib")), log.Add))
        CheckImage(lib, 42, 2, 12, 12);
    Check(log.Count == 0, "正常空号与回退不报错");

    string bad = Lib(root, "单张检查", 43, new() { [42] = Record(7, 4, 13, damaged: true) });
    using (var lib = new MLibrary(origin, route with { EnginePatch = bad }, log.Add))
    {
        for (int i = 0; i < 3; i++) CheckImage(lib, 42, 3, 32, 32);
        Check(log.Count == 1 && log[0].Contains(bad) && log[0].Contains("图号 42"), "损坏的补丁只提示一次");
    }

    log.Clear();
    var offsets = Lib(root, "位置检查", 2, new() { [0] = Record(3, 2, 60), [1] = Record(1, 2, 30) });
    using (var output = new BinaryWriter(File.OpenWrite(offsets)))
    {
        output.BaseStream.Position = 12;
        output.Write(int.MaxValue);
    }
    using (var lib = new MLibrary(offsets, null, log.Add))
    {
        Check(lib.GetSize(0).IsEmpty && lib.GetTrueSize(0).IsEmpty &&
              !lib.VisiblePixel(0, Point.Empty, true), "单个图号不可用时安全返回");
        CheckImage(lib, 1, 1, 30, 30);
        Check(log.Count == 1, "损坏的图号单独报错");
    }

    log.Clear();
    var broken = Path.Combine(root, "不可用.Lib");
    File.WriteAllBytes(broken, [3,0,0,0,1]);
    using (var lib = new MLibrary(origin, new ResourceRoute(broken, broken), log.Add))
    {
        CheckImage(lib, 40, 2, 10, 10);
        Check(log.Count == 1 && log[0].Contains(broken), "同名补丁只打开一次");
    }

    string numbered = Path.Combine(root, "版本2026", "分库12");
    Directory.CreateDirectory(numbered);
    foreach (string name in new[] { "012", "003", "0002", "015 R", "060 S", "5000a", "99999999999" })
        File.WriteAllBytes(Path.Combine(numbered, name + ".Lib"), []);
    Check(ResourceLayers.VolumeCount(numbered, "000", "") == 13, "只看有效文件主名");
    Check(ResourceLayers.VolumeCount(numbered, "000", " R") == 16, "分卷后缀独立计数");
    Check(ResourceLayers.VolumeCount(numbered, "000", " L") == 1, "缺分卷保留空槽");

    log.Clear();
    for (int round = 0; round < 32; round++)
    {
        using var lib = new MLibrary(origin, route, log.Add);
        for (int i = 40; i <= 45; i++) Check(!lib.GetSize(i).IsEmpty, "反复打开与关闭");
    }
    foreach (var file in new[] { origin, patch, named, original })
    {
        using var handle = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None);
        Check(handle.Length > 0, "释放文件句柄");
    }
    Check(log.Count == 0, "有效图库无额外日志");
    Console.WriteLine($"图库选择、回退、偏移和命中检查通过 {passed} 项");
}
