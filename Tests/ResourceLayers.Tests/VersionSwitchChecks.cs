using Client;
using Client.MirGraphics;
using Client.MirObjects;
using System.Diagnostics;
using static SampleLibrary;

static class VersionSwitchChecks
{
    private static readonly string[] Parts = ["Mon1", "Hum", "Weapon", "Items", "MMap"];
    private static readonly string[] Normal = [@"Monster\000", @"CArmour\00", @"CWeapon\00", "Items", "MMap"];

    public static void Run(string root)
    {
        string saved = Settings.P_Client, working = Directory.GetCurrentDirectory();
        string game = Directory.CreateDirectory(Path.Combine(root, "切换")).FullName;
        string original = Path.Combine(root, "原图库");
        string data = Path.Combine(original, "Data");
        var choice = new ResourceChoice(true, original);
        var errors = new HashSet<string>();
        int checks = 0;
        void Check(bool ok, string what)
        {
            checks++;
            if (!ok) errors.Add(what);
        }

        // 同一文件名、同一编号，颜色同时标识版本和部件。两个版本仅覆盖第 0 张。
        void Create(string folder, string name, byte colour) =>
            Lib(folder, Path.Combine("Data", name), 1, new() { [0] = Record(4, 2, colour) });
        for (int i = 0; i < Parts.Length; i++)
        {
            Wzl(data, Parts[i], 1);
            if (i < 3) Create(game, Normal[i], (byte)(10 + i));
            else Lib(game, Path.Combine("Data", Normal[i]), 20001, new()
            {
                [0] = Record(4, 2, (byte)(10 + i)), [20000] = Record(4, 2, (byte)(20 + i))
            });
            foreach (var (id, mark) in new[] { ("a", 50), ("b", 90) })
            {
                string folder = Path.Combine(game, "补丁", id);
                Create(folder, Parts[i], (byte)(mark + i));
                if (Normal[i] != Parts[i]) Create(folder, Normal[i], (byte)(mark + i));
            }
        }

        Create(game, @"Map\ShandaMir2\Tiles", 18);
        Wzl(data, "Tiles", 0);
        Settings.P_Client = game + Path.DirectorySeparatorChar;
        Directory.SetCurrentDirectory(game);
        if (!SpinWait.SpinUntil(() => Libraries.Loaded, 10000)) throw new Exception("等待引擎图库初始化超时");
        MLibrary[] normal = [Libraries.Monsters[0], Libraries.CArmours[0], Libraries.CWeapons[0], Libraries.Items, Libraries.MiniMap];
        foreach (var lib in normal) lib.Dispose(); // 只隔离前面的测试，四步之间不手工清库。
        var tile = Libraries.MapLibs[100];
        tile.Dispose();
        try
        {
            void Pixel(MLibrary library, int number, int expected, string label)
            {
                if (library == null) { Check(false, label + " 未选到图库"); return; }
                var image = library.Resolve(number, true, out var data);
                Check(image is { Width: 4, Height: 2 } && data.Pixels is [var colour, 0, 0, 255, ..] && colour == expected,
                    $"{label} 期望颜色 {expected}，实际 {data.Pixels?.FirstOrDefault()}");
            }

            void Switch(string id, int mark)
            {
                bool enabled = id.Length != 0;
                VersionProfile.Save(game, choice with { Enabled = enabled, Version = id });
                Settings.LoadResources();
                var resources = Settings.Originals;
                Check(Client.MirControls.LayoutStore.PatchDirectory == (enabled ? Path.Combine(game, "补丁", id) : null),
                    $"界面布局跟随版本 {id}，关闭时不残留目录");
                Check((resources != null) == enabled, $"选择 {id} 后开关");
                if (enabled)
                {
                    var monster = resources.Monster(20000);
                    Pixel(monster.Library, monster.Start, mark, "怪物");
                    Pixel(resources.Armour(20000, MirGender.Male), 0, mark + 1, "衣服");
                    Pixel(resources.Weapon(20000, MirGender.Male), 0, mark + 2, "武器");
                    Pixel(Libraries.Items, 20000, mark + 3, "物品");
                    Pixel(Libraries.MiniMap, 20000, mark + 4, "小地图");
                }
                for (int i = 0; i < normal.Length; i++)
                    Pixel(normal[i], 0, mark + i, $"普通编号 {Normal[i]}");
            }

            using var process = Process.GetCurrentProcess();
            Switch("", 10);
            long initial = 0, maximum = 0;
            int handles = 0;
            var old = new List<WeakReference>();
            for (int round = 1; round <= 20; round++)
            {
                Switch("a", 50);
                old.Add(new WeakReference(Settings.Originals));
                Switch("b", 90);
                Switch("a", 50);
                Switch("", 10);
                long bytes = GC.GetTotalMemory(true);
                process.Refresh();
                if (round == 1) (initial, handles) = (bytes, process.HandleCount);
                maximum = Math.Max(maximum, bytes);
                if (round is 1 or 10 or 20)
                    Console.WriteLine($"第 {round} 轮：回收后 {bytes} 字节，工作集 {process.WorkingSet64} 字节，句柄 {process.HandleCount}");
            }
            Check(maximum - initial < 4 * 1024 * 1024, "20 轮托管内存持续增长");
            Check(process.HandleCount <= handles + 8, "切换后句柄未归还");
            Check(old.All(w => !w.IsAlive), "上一个版本的资源对象未释放");
            foreach (string file in Directory.EnumerateFiles(Path.Combine(game, "补丁"), "*.Lib", SearchOption.AllDirectories))
            {
                using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None);
                Check(stream.Length > 0, "关闭后仍占用补丁");
            }

            string[] Errors() => File.Exists("Error.txt") ? File.ReadAllLines("Error.txt") : [];
            // 缺整卷和一卷里缺一张图分开检查。有效卷里的空帧不混入引擎同号图。
            VersionProfile.Save(game, choice);
            Settings.LoadResources();
            int start = Errors().Length;
            string index = Path.Combine(data, "Items.wzx");
            File.Move(index, index + ".hold");
            Pixel(Libraries.Items, 20000, 23, "缺少索引时使用关闭开关时的图标");
            Pixel(Libraries.Items, 20000, 23, "重复读缺少索引的图标");
            Check(Errors().Skip(start).Count(s => s.Contains("Items.wzx")) == 1, "索引缺失只记一次");
            File.Move(index + ".hold", index);

            Settings.LoadResources();
            start = Errors().Length;
            Directory.Move(original, original + ".hold");
            Pixel(tile, 0, 18, "选好目录后连接中断");
            Pixel(tile, 0, 18, "重复读断开的目录");
            Pixel(Libraries.Items, 20000, 23, "目录断开时使用引擎物品");
            Pixel(Libraries.MiniMap, 20000, 24, "目录断开时使用引擎小地图");
            // 假定引擎本身也提供相同编号的库。不能拿相邻角色或其他版本的图来填空。
            var monsters = Libraries.Monsters;
            var weapons = Libraries.CWeapons;
            try
            {
                Libraries.Monsters = new MLibrary[20001];
                Libraries.Monsters[20000] = normal[0];
                Libraries.CWeapons = new MLibrary[20001];
                Libraries.CWeapons[20000] = normal[2];
                if (ShandaActor.Preview(20000, false, 0, out var monster, out int frame))
                    Pixel(monster, frame, 10, "目录断开时使用引擎怪物");
                else Check(false, "引擎已有同号怪物，预览不应消失");
                var player = new PlayerObject { Class = MirClass.Warrior, Armour = 20000, Weapon = 20000,
                    Gender = MirGender.Male, CurrentAction = MirAction.Standing };
                player.SetLibraries();
                Pixel(player.BodyLibrary, 0, 11, "目录断开时沿用引擎衣服");
                Pixel(player.WeaponLibrary1, 0, 12, "目录断开时使用引擎武器");
            }
            finally
            {
                Libraries.Monsters = monsters;
                Libraries.CWeapons = weapons;
            }
            Check(Errors().Skip(start).Count(s => s.Contains(original)) == 1, "连接中断只记一次原目录");
            start = Errors().Length;
            Settings.LoadResources();
            Check(Settings.Originals == null && Errors().Skip(start).Count(s => s.Contains("盛大目录")) == 1,
                "下次启动目录不存在，明确报错并关闭共用库");
            Pixel(Libraries.MiniMap, 20000, 24, "目录不存在时使用引擎小地图");
            Directory.Move(original + ".hold", original);
            Settings.LoadResources();
            Pixel(Libraries.Items, 20001, 1, "目录恢复后重新打开");
            if (errors.Count > 0) throw new Exception(string.Join("；", errors));
            Console.WriteLine($"版本切换和目录回退检查通过 {checks} 项");
        }
        finally
        {
            foreach (var lib in normal) lib.Dispose();
            tile.Dispose();
            Settings.P_Client = saved;
            Directory.SetCurrentDirectory(working);
            Settings.LoadResources();
        }
    }
}
