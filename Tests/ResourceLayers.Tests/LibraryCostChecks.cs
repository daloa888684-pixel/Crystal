using Client;
using Client.MirGraphics;
using Client.MirObjects;
using System.Diagnostics;
using static SampleLibrary;

// 两种模式分进程运行，避免静态图库和已解码帧影响另一种模式的首次计时。
static class LibraryCostChecks
{
    private const int Count = 32768;
    private static readonly string[] Tiles = ["Tiles", "SmTiles", "Objects"];

    public static void Run(string root, bool enabled)
    {
        string game = Directory.CreateDirectory(Path.Combine(root, "测试端")).FullName;
        string original = Path.Combine(root, "大图库");
        string patch = Path.Combine(game, "补丁", "bench");
        string data = Path.Combine(original, "Data");
        foreach (string name in Tiles)
        {
            Lib(game, @"Data\Map\WemadeMir2\" + name, 2, new() { [1] = Record(4, 2, 17) });
            Wzl(data, name, Enumerable.Range(0, Count).ToArray());
        }
        // 实际取图的三卷每个位置都有独立像素。其余 1,072 卷用同样长度的索引，复用卷内第一张。
        byte[] offsets = new byte[Count * sizeof(int)];
        for (int i = 0; i < Count; i++) offsets[i * 4] = 64;
        void Volume(string name)
        {
            string file = Wzl(data, name, 0);
            using var stream = new BinaryWriter(File.OpenWrite(Path.ChangeExtension(file, ".wzx")));
            stream.BaseStream.Position = 44;
            stream.Write(Count);
            stream.Write(offsets);
        }
        for (int i = 1; i <= 1024; i++) Volume($"Mon{i}");
        foreach (string prefix in Tiles)
            for (int i = 2; i <= (prefix == "Objects" ? 31 : 10); i++) Volume(prefix + i);
        int volumes = Directory.EnumerateFiles(data, "*.wzx").Count();
        if (volumes != 1075) throw new Exception("合成分卷数量不符");

        Lib(patch, @"Data\Items", 1, new() { [0] = Record(4, 2, 3) });
        File.WriteAllText(Path.Combine(patch, "版本.ini"), "[版本]\n地图=盛大\n");
        const int side = 200;
        var map = new byte[52 + side * side * 12];
        map[0] = map[2] = side;
        map[4] = 15;
        for (int p = 52; p < map.Length; p += 12)
            map[p] = map[p + 2] = map[p + 4] = 2;
        foreach (string folder in new[] { game, original })
            File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "Map")).FullName, "场景.map"), map);

        string saved = Settings.P_Client, working = Directory.GetCurrentDirectory();
        VersionProfile.Save(game, new ResourceChoice(enabled, original, "bench"));
        Directory.SetCurrentDirectory(game);
        Settings.P_Client = game + Path.DirectorySeparatorChar;
        try
        {
            long initial = GC.GetTotalAllocatedBytes(true);
            var clock = Stopwatch.StartNew();
            Settings.LoadResources();
            if (!SpinWait.SpinUntil(() => Libraries.Loaded, 30000) || (Settings.Originals != null) != enabled)
                throw new Exception("共用图库选择或初始化不符");
            double startup = clock.Elapsed.TotalMilliseconds;
            long allocated = GC.GetTotalAllocatedBytes(true) - initial;
            clock.Restart();
            var cell = new MapReader(Path.Combine(Settings.MapPath, "场景.map")).MapCells[100, 100];
            double read = clock.Elapsed.TotalMilliseconds;
            foreach (var (library, index) in new[] { (cell.BackIndex, cell.BackImage), (cell.MiddleIndex, cell.MiddleImage),
                         (cell.FrontIndex, cell.FrontImage) })
            {
                if (Libraries.MapLibs[library].Resolve(index - 1, true, out var pixels) == null ||
                    pixels.Pixels[0] != (enabled ? 1 : 17)) throw new Exception($"地图库 {library} 第 {index} 张取色不符");
            }
            double first = clock.Elapsed.TotalMilliseconds;
            Console.WriteLine($"启用={enabled} 库={volumes} 每库={Count} 初始化毫秒={startup:F2} 初始化分配字节={allocated} " +
                $"读地图毫秒={read:F2} 进图含三层像素毫秒={first:F2}");
            foreach (string name in new[] { "Mon1", "Mon1024", "Tiles10", "SmTiles10", "Objects31" })
            {
                using var probe = File.Open(Path.Combine(data, name + ".wzl"), FileMode.Open, FileAccess.Read, FileShare.None);
                if (probe.Length == 0) throw new Exception("未用分卷不应被占用");
            }
            Console.WriteLine("五个未用分卷均未占用");
        }
        finally
        {
            foreach (var library in Libraries.MapLibs) library?.Dispose();
            Libraries.Items.Dispose();
            Settings.P_Client = saved;
            Directory.SetCurrentDirectory(working);
            Settings.LoadResources();
        }
    }
}
