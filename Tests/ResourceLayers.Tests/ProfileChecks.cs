using Client;
using Client.MirGraphics;
using Client.Utils;
using Launcher;
using System.Runtime.CompilerServices;
using System.Reflection;
using static SampleLibrary;

static class ProfileChecks
{
    public static void Run(string root)
    {
        int count = 0;
        void Check(bool condition, string name)
        {
            if (!condition) throw new Exception(name);
            count++;
        }

        // 不加载登录器窗口、网页或网络，只让更新器处理本地文件清单。
        string game = Directory.CreateDirectory(Path.Combine(root, "本机")).FullName;
        string previous = Settings.P_Client;
        string working = Directory.GetCurrentDirectory();
        Settings.P_Client = game + Path.DirectorySeparatorChar;
        Directory.SetCurrentDirectory(game);
        try
        {
            var launcher = (AMain)RuntimeHelpers.GetUninitializedObject(typeof(AMain));
            GC.SuppressFinalize(launcher);
            launcher.DownloadList = new();
            CheckSaveFailure(Check);
            launcher.CheckFile(new FileInformation { FileName = @"补丁\demo_1\Data\Items.Lib" });
            Check(launcher.DownloadList.Count == 0 && !launcher.ErrorFound, "补丁目录不更新也不报失败");
            launcher.CheckFile(new FileInformation { FileName = ResourcePaths.LocalFile });
            Check(!launcher.ErrorFound && launcher.DownloadList.Count == 0, "本机设置正常保留");

            // 可以传入本次测试预先建好的目录联接。权限允许时另用临时符号链接覆盖同一条逻辑。
            void CheckLinked(string folder)
            {
                string previousClient = Settings.P_Client;
                try
                {
                    Settings.P_Client = folder + Path.DirectorySeparatorChar;
                    Check(File.GetAttributes(Path.Combine(folder, "Data")).HasFlag(FileAttributes.ReparsePoint),
                        "确认样本使用联接目录");
                    launcher.CheckFile(new FileInformation { FileName = @"Data\Items.Lib" });
                    Check(launcher.ErrorFound && launcher.DownloadList.Count == 0, "普通资源无法更新时标明失败");
                    launcher.ErrorFound = false;
                }
                finally { Settings.P_Client = previousClient; }
            }

            string prepared = Environment.GetEnvironmentVariable("CRYSTAL_TEST_JUNCTION");
            if (!string.IsNullOrEmpty(prepared)) CheckLinked(prepared);
            else
            {
                string linkRoot = Directory.CreateDirectory(Path.Combine(root, "链接检查")).FullName;
                string linkTarget = Directory.CreateDirectory(Path.Combine(root, "链接目标")).FullName;
                string link = Path.Combine(linkRoot, "Data");
                try { Directory.CreateSymbolicLink(link, linkTarget); }
                catch (Exception error) when (error is UnauthorizedAccessException || (error.HResult & 65535) == 1314)
                {
                    Console.WriteLine("本机不能创建目录链接，跳过链接检查。");
                }
                if (Directory.Exists(link))
                {
                    try { CheckLinked(linkRoot); }
                    finally { Directory.Delete(link); }
                }
            }

            var click = typeof(AMain).GetMethod("Config_pb_Click", BindingFlags.Instance | BindingFlags.NonPublic)!;
            foreach (var button in new[] { MouseButtons.Right, MouseButtons.Middle, MouseButtons.XButton1 })
            {
                click.Invoke(launcher, [null, new MouseEventArgs(button, 1, 0, 0, 0)]);
                Check(!launcher.ErrorFound, "非左键不会打开普通设置");
            }
            launcher.CheckFile(new FileInformation { FileName = @"Data\Items.Lib" });
            Check(launcher.DownloadList.Count == 1, "正常文件照常更新");

            string local = Path.Combine(game, ResourcePaths.LocalFile);
            string original = Directory.CreateDirectory(Path.Combine(root, "原版 2")).FullName;
            string data = Path.Combine(original, "Data");
            string patch = Path.Combine(game, "补丁", "demo_1");
            string ini = Path.Combine(patch, "版本.ini");
            const string map = @"Data\Map\ShandaMir2\Tiles";
            const string ui = @"Data\Prguse";
            const string version = "[版本]\r\n名称=体验版\r\n地图=盛大\r\n格子=60x40\r\n";
            var log = new List<string>();
            int Width(string key, int index = 0)
            {
                using var library = new MLibrary(key);
                return library.GetSize(index).Width;
            }
            void ExpectError(string file, int line, string reason)
            {
                log.Clear();
                Check(VersionProfile.Load(game, log.Add) == null && log.Count == 1 &&
                    log[0].Contains($"配置报错｜{file}｜第 {line} 行") && log[0].Contains(reason),
                    $"配置提示 {file} 第 {line} 行 {reason}，实际 {log.LastOrDefault()}");
            }
            Lib(game, ui, 1, new() { [0] = Record(2, 2, 1) });
            Lib(game, map, 4, new() { [0] = Record(2, 2, 1), [3] = Record(3, 2, 2) });
            Lib(patch, map, 1, new() { [0] = Record(8, 2, 4) });
            Lib(patch, @"Data\Tiles", 2, new() { [0] = Record(7, 2, 3), [1] = Record(7, 2, 3) });
            Lib(patch, @"Data\Monster\012", 1, new() { [0] = Record(5, 2, 2) });
            string alt = Path.Combine(game, "补丁", "demo_2");
            Lib(alt, ui, 1, new() { [0] = Record(9, 2, 1) });
            Wzl(data, "Tiles", 0, 1, 2);
            Wzl(data, "Prguse", 0);
            File.WriteAllText(ini, version);

            Settings.LoadResources();
            Check(Settings.ResourceProfile == null && Width(ui) == 2 && Width(map) == 2, "初次启动沿用原库");
            Check(!File.Exists(local), "初次启动不落盘");
            Check(VersionProfile.Versions(game).SequenceEqual(["demo_1", "demo_2"]), "仅列出合法版本");
            Check(VersionProfile.ValidId("0" + new string('a', 47)), "版本名称有效长度");
            foreach (string id in new[] { "Demo", "_test", "a.b", "con", "com1", "x y", new string('a', 49) })
                Check(!VersionProfile.ValidId(id), "无效版本名");
            foreach (string key in new[] { ResourcePaths.LocalFile, @"补丁\demo_1", "补丁/demo_2/Data/Prguse.Lib",
                         "../Other.Lib", Path.Combine(data, "Tiles.wzl"), @"Data\..\Shared.Lib", @"Data\\Items.Lib" })
                Check(ResourcePaths.UpdateTarget(game, key) == null, "更新范围");
            Check(ResourcePaths.UpdateTarget(game, "Data/有 空格.Lib") == Path.Combine(game, "Data", "有 空格.Lib"),
                "保留普通资源名中的空格");

            // 真实设置窗的保存处理，在线程内构造，不显示对话框。
            CheckDialog(game, original, log.Add, Check);
            Check(VersionProfile.ReadChoice(game) == new ResourceChoice(true, original, "demo_1"), "保存本机选择");
            Settings.LoadResources();
            var profile = Settings.ResourceProfile;
            Check(profile is { Title: "体验版", PreferOriginalMaps: true } && profile.CellSize == new Size(60, 40),
                "版本只含名称、地图和格子");
            Check(MapCellSize.Current == new Size(60, 40), "进游戏时使用版本格子");
            MapSourceChecks.Run(profile, Check);
            Check(Width(map) == 8 && Width(map, 1) == 7 && Width(map, 2) == 4 && Width(map, 3) == 3, "本机启动依次读取四层");
            Check(Width(ui) == 2, "界面不向原版取图");
            Check(ResourceLayers.VolumeCount(profile.PatchDirectory(@".\Data\Monster\"), "000", "") == 13,
                "仅有补丁的高编号分库可用");
            Check(profile.Route(Path.Combine(root, "其他.Lib"), log.Add) == null, "仅匹配客户端 Data 内部的路径");
            Check(VersionProfile.Description(game, "demo_1").Contains("体验版"), "显示选中的版本名");

            foreach (string key in new[] { @"Data\foo_CK.Lib", @"Data\HairCbo3.Lib", @"Data\foo.jpk", @"Data\foo.pak" })
                Check(profile.Route(key, log.Add) == null, "排除不使用的图库");
            Check(profile.Route(@"Data\Map\ShandaMir2\Prguse.Lib", log.Add)?.Original == null,
                "只有已知地图名称读取原版");
            Check(profile.Route(@"Data\Map\WemadeMir2\Tiles.Lib", log.Add)?.Original == null,
                "保留引擎原有地图编号");
            var stamp = new DateTime(2025, 5, 3, 12, 30, 0);
            string target = ResourcePaths.UpdateTarget(game, @"Data\写入检查.txt");
            File.WriteAllText(target, "旧文件");
            ResourcePaths.Write(target, [1, 2, 3], stamp);
            Check(File.ReadAllBytes(target).SequenceEqual(new byte[] { 1, 2, 3 }) && File.GetLastWriteTime(target) == stamp,
                "正常更新写入并保留清单时间");

            var active = VersionProfile.ReadChoice(game);
            VersionProfile.Save(game, active with { Version = "demo_2" });
            Check(Width(ui) == 2, "保存时不热更");
            Settings.LoadResources();
            Check(Width(ui) == 9 && Width(map) == 4, "另一版本不串库");
            Check(Settings.ResourceProfile.CellSize == new Size(48, 32) && !Settings.ResourceProfile.PreferOriginalMaps,
                "未指定版本参数时保留默认值");
            MapSourceChecks.CheckEngine(Check);
            VersionProfile.Save(game, active with { Version = "" });
            Settings.LoadResources();
            Check(Width(ui) == 2 && Width(map) == 4 && Settings.ResourceProfile.Patch == null, "不选补丁");
            VersionProfile.Save(game, active with { Enabled = false });
            Settings.LoadResources();
            Check(Settings.ResourceProfile == null && Width(map) == 2, "关闭后不读取补丁和原版");
            MapSourceChecks.CheckEngine(Check);
            Check(VersionProfile.ReadChoice(game).Original == original, "关闭后仍记住目录");

            File.WriteAllText(ini, "格子=无效");
            log.Clear();
            Check(VersionProfile.Load(game, log.Add) == null && log.Count == 0, "停用后不读取版本设置");
            File.WriteAllText(ini, version);
            var empty = Directory.CreateDirectory(Path.Combine(root, "非底包")).FullName;
            Wzl(Path.Combine(empty, "Data"), "Hum_ck", 0);
            Wzl(Path.Combine(empty, "Data"), "cbowep", 0);
            string saved = File.ReadAllText(local);
            foreach (string bad in new[] { "", game, Path.Combine(game, "Data"), root, "Data", empty })
            {
                try { VersionProfile.Save(game, active with { Original = bad }); }
                catch (InvalidDataException) { Check(File.ReadAllText(local) == saved, "无效选择不改写已有设置"); continue; }
                throw new Exception("无效目录被接受");
            }
            File.WriteAllText(local, "启用=开");
            ExpectError(local, 1, "启用");
            File.WriteAllText(local, "启用=是\n盛大目录=Data");
            ExpectError(local, 2, "盛大目录");
            File.WriteAllText(local, $"启用=是\n盛大目录={original}\n版本=demo_3");
            ExpectError(local, 3, "demo_3");
            VersionProfile.Save(game, active);
            foreach (string key in new[] { "盛大目录", "版本", "启用", "名称" })
            {
                File.WriteAllText(ini, version + key + "=其它");
                ExpectError(ini, 5, key);
            }
            File.WriteAllText(ini, version.Replace("60x40", "30x20"));
            ExpectError(ini, 4, "格子");
            File.WriteAllText(ini, version.Replace("地图=盛大", "地图=其它"));
            ExpectError(ini, 3, "地图");
            File.WriteAllText(ini, version);

            string keep = Path.Combine(patch, "Data", "Old__保留.Lib");
            File.WriteAllText(keep, "保持原样");
            string outside = Path.Combine(original, "Old__保留.txt");
            File.WriteAllText(outside, "原版");
            string configBackup = Path.Combine(game, "Old__" + ResourcePaths.LocalFile);
            string normal = Path.Combine(game, "Old__正常.txt");
            File.WriteAllText(configBackup, "本机设置备份");
            File.WriteAllText(normal, "正常");
            AMain.RestoreBackups(false);
            Check(File.ReadAllText("正常.txt") == "正常", "正常恢复");
            File.WriteAllText(normal, "替换前");
            AMain.RestoreBackups(true);
            Check(!File.Exists(normal) && File.Exists(configBackup) && File.Exists(keep), "保留受保护目录中的备份");
            string before = File.ReadAllText(local);
            // 更新清单里没有的本机内容：装好的界面、回退备份、布局、登录器外观、窗口位置和按键。
            string[] personal = [@"界面\测试\图\39000.png", @"界面回退\测试\批次\回退清单.json", @"布局\InventoryDialog.txt",
                @"登录器\背景.png", @"Data\UserData\WindowPositions.ini", @"data\userdata\AutoPlay.ini", "KeyBinds.ini", @"Screenshots\1.png"];
            string[] stale = [@"界面旧\多余.png", @"Data\多余.Lib", @"Data\界面\多余.png", @"Data\KeyBinds.ini"];
            foreach (string name in personal.Concat(stale))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(name))!);
                File.WriteAllText(name, name);
            }
            launcher.CleanFiles = true;
            launcher.OldList = new() { new FileInformation { FileName = ui + ".Lib" } };
            typeof(AMain).GetMethod("CleanUp", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(launcher, null);
            Check(!File.Exists("正常.txt") && File.Exists(ui + ".Lib"), "清理目标保持正确");
            foreach (string name in personal) Check(File.Exists(name) && File.ReadAllText(name) == name, $"清理保留 {name}");
            foreach (string name in stale) Check(!File.Exists(name), $"清理仍删掉 {name}");
            Check(File.ReadAllText(local) == before && File.ReadAllText(ini) == version && File.ReadAllText(keep) == "保持原样",
                "清理保留本机设置和所有版本");
            Check(File.ReadAllText(outside) == "原版", "原版目录不变");
        }
        finally
        {
            Settings.P_Client = previous;
            Directory.SetCurrentDirectory(working);
        }
        Console.WriteLine($"本机选择与更新范围检查通过 {count} 项");
    }

    private static void CheckSaveFailure(Action<bool, string> check)
    {
        // 只监听本机临时端口。等实际下载一个字节后，让更新器遇到被占用的测试文件。
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var response = Task.Run(async () =>
        {
            using var peer = await listener.AcceptTcpClientAsync(timeout.Token);
            using var stream = peer.GetStream();
            using var reader = new StreamReader(stream);
            while (await reader.ReadLineAsync(timeout.Token) is { Length: > 0 }) { }
            await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 1\r\nConnection: close\r\n\r\nX"u8.ToArray(), timeout.Token);
        });

        string host = Settings.P_Host;
        bool login = Settings.P_NeedLogin;
        try
        {
            Settings.P_Host = $"http://{listener.LocalEndpoint}/";
            Settings.P_NeedLogin = false;
            var launcher = (AMain)RuntimeHelpers.GetUninitializedObject(typeof(AMain));
            GC.SuppressFinalize(launcher);
            launcher.DownloadList = new();
            launcher.ActiveDownloads = new();
            // 超过单项提示次数，不弹出对话框。
            typeof(AMain).GetField("errorcount", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(launcher, 5);
            const string name = "sample.bin";
            File.WriteAllBytes(name, [42]);
            var download = new Download { Info = new FileInformation
                { FileName = name, Length = 1, Compressed = 1, Creation = DateTime.Now } };
            using (File.Open(name, FileMode.Open, FileAccess.Read, FileShare.None))
                launcher.DownloadFile(download);
            response.GetAwaiter().GetResult();
            check(download.Completed && launcher.Completed && File.ReadAllBytes(name).SequenceEqual(new byte[] { 42 }),
                "已下载但无法替换时保留原文件");
            check(launcher.ErrorFound, "写盘失败后保留失败状态");
        }
        finally
        {
            Settings.P_Host = host;
            Settings.P_NeedLogin = login;
        }
    }

    private static void CheckDialog(string game, string original, Action<string> log, Action<bool, string> check)
    {
        Exception failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var dialog = new ResourceSettings(game, log);
                var enabled = dialog.Controls.OfType<CheckBox>().Single();
                var path = dialog.Controls.OfType<TextBox>().Single();
                var list = dialog.Controls.OfType<ComboBox>().Single();
                check(!enabled.Checked && !path.Enabled && !list.Enabled, "设置窗默认关闭");
                check(dialog.Controls.Cast<Control>().All(c => dialog.ClientRectangle.Contains(c.Bounds)), "控件在窗内");
                enabled.Checked = true;
                path.Text = original;
                list.SelectedItem = "demo_1";
                check(path.Enabled && list.Enabled && list.Items.Count == 3, "选目录和版本");
                typeof(Button).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(dialog.AcceptButton, [EventArgs.Empty]);
                check(dialog.DialogResult == DialogResult.OK, "在窗口保存");
                using var reopened = new ResourceSettings(game, log);
                check(reopened.Controls.OfType<TextBox>().Single().Text == original &&
                    (string)reopened.Controls.OfType<ComboBox>().Single().SelectedItem == "demo_1", "重开记住选择");
                reopened.Controls.OfType<TextBox>().Single().Text = "";
                reopened.DialogResult = DialogResult.Cancel;
            }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new Exception("设置窗口检查", failure);
    }
}