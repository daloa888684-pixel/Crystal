using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Text;

internal static class Program
{
    private static int _checks;

    private static void Check(bool ok, string title)
    {
        if (!ok) throw new InvalidOperationException(title);
        _checks++;
    }

    private static int Main(string[] args)
    {
        if (args.Length != 1) return 2;
        string app = Path.GetFullPath(args[0]);
        string root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "验证-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            Exercise(app, root);
            Console.WriteLine($"界面包通过 {_checks} 项");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { Directory.Delete(root, true); }
    }

    private static void Exercise(string app, string root)
    {
        string source = Path.Combine(root, "设计", "界面", "沙城 春");
        string client = Directory.CreateDirectory(Path.Combine(root, "玩家端")).FullName;
        string target = Path.Combine(client, "界面", "沙城 春");
        string output = Path.Combine(root, "春.界面包");
        string Sample(string folder, string name, string text)
        {
            string path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
            return path;
        }

        string Run(int code, params string[] args)
        {
            Check(File.Exists(app), "缺少能对指定的一套界面做体检和打包的工具");
            var start = new ProcessStartInfo(app)
            {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            foreach (string arg in args) start.ArgumentList.Add(arg);
            using var child = Process.Start(start)!;
            var stdout = child.StandardOutput.ReadToEndAsync();
            var stderr = child.StandardError.ReadToEndAsync();
            if (!child.WaitForExit(60000)) { child.Kill(); throw new TimeoutException(args[0]); }
            string log = stdout.Result + stderr.Result;
            Check(child.ExitCode == code, $"{args[0]} 应返回 {code}，实际为 {child.ExitCode}。{log[..Math.Min(360, log.Length)]}");
            return log;
        }

        string png = Sample(source, "图/30005.png", "");
        using (var image = new Bitmap(20, 20)) image.Save(png, ImageFormat.Png);
        const string layout = "[标准/InventoryButton]\n位置=25,35";
        Sample(source, "布局/MainDialog.txt", layout);
        Sample(source, "启动/公告.txt", "欢迎来到沙城");
        Sample(source, "图/30006.png", "坏图");
        Sample(source, "布局/随手记.txt", "不属于布局");
        Sample(source, "布局/MainDialog@1920.txt", layout);
        Sample(source, "布局/FriendDialog.txt", "[常规/窗口]\n停靠=居中");
        Sample(source, "启动/其他.ini", "无关");
        Sample(source, "草稿/30006.png", "不带子目录");
        Sample(source, "备注.txt", "不带根文件");

        string review = Run(3, "--打包", source, output);
        Check(review.Contains("30007.png") && review.Contains("30006.png") && !File.Exists(output), "先列缺号和坏图，未经确认不生成");
        Run(0, "--打包", source, output, "--允许缺图");
        using (var archive = ZipFile.OpenRead(output))
        {
            string[] names = ["沙城 春/图/30005.png", "沙城 春/布局/MainDialog.txt", "沙城 春/布局/MainDialog@1920.txt", "沙城 春/布局/FriendDialog.txt", "沙城 春/启动/公告.txt"];
            Check(archive.Entries.Select(e => e.FullName).Order().SequenceEqual(names.Order()), "只打入确认过的内容");
        }

        string old = Sample(target, "布局/MainDialog.txt", "[标准/窗口]\n位置=1,2");
        string extra = Sample(target, "保留.txt", "原样");
        string stale = Sample(target, "启动/游戏标题.txt", "旧标题");
        string unchanged = Sample(target, "启动/公告.txt", "欢迎来到沙城");
        string backup = Path.Combine(client, "界面回退", "沙城 春");
        string lockPath = Sample(backup, "安装中.lock", "");
        Run(0, "--安装", output, client);
        Check(!File.Exists(lockPath), "安装可接手断电遗留的空锁，完成后释放");
        string batch = Directory.GetDirectories(backup).Single();
        Check(File.Exists(Path.Combine(batch, "回退清单.json")) && !File.Exists(Path.Combine(batch, "启动/公告.txt")),
            "保存清单且不备份未改的文件");
        Check(!File.Exists(stale) && File.ReadAllText(Path.Combine(batch, "启动/游戏标题.txt")) == "旧标题", "退下旧版独有内容");
        Run(0, "--安装", output, client);
        Check(Directory.GetDirectories(backup).Length == 1, "同版再装不覆盖上次备份");
        Check(File.ReadAllText(old) == layout && File.ReadAllText(extra) == "原样", "更新指定套名并保留无关文件");
        Check(File.ReadAllBytes(Path.Combine(target, "图/30005.png")).SequenceEqual(File.ReadAllBytes(png)), "按原图安装");
        // 父进程模拟另一个工具正在操作同一套界面。子进程不能安装或退回，也不能先删掉锁。
        using (var owner = new FileStream(lockPath, FileMode.CreateNew, FileAccess.ReadWrite,
                   FileShare.None, 1, FileOptions.DeleteOnClose))
        {
            const string busyMessage = "另一个界面包工具";
            Check(Run(1, "--安装", output, client).Contains(busyMessage), "同时安装给出中文占用提示");
            Check(Run(1, "--退回", client, "沙城 春").Contains(busyMessage), "同时退回给出中文占用提示");
            Check(File.Exists(lockPath) && File.ReadAllText(old) == layout &&
                  File.Exists(Path.Combine(batch, "回退清单.json")), "占用时保留锁、现有界面和回退记录");
        }
        File.WriteAllText(old, "装好后自改");
        Run(1, "--退回", client, "沙城 春");
        Check(File.ReadAllText(old) == "装好后自改", "保护玩家后来改过的文件");
        File.WriteAllText(old, layout);
        File.WriteAllBytes(lockPath, []);
        Run(0, "--退回", client, "沙城 春");
        Check(!File.Exists(lockPath), "退回可接手断电遗留的空锁，完成后释放");
        Check(File.ReadAllText(old) == "[标准/窗口]\n位置=1,2" && File.ReadAllText(extra) == "原样", "恢复旧内容");
        Check(!File.Exists(Path.Combine(target, "图/30005.png")), "退掉这一批新装的文件");
        Check(File.ReadAllText(stale) == "旧标题" && File.ReadAllText(unchanged) == "欢迎来到沙城", "旧版独有内容还原");

        // 整包都核验后才能落地。有效条目放在出错条目前面。
        string other = Directory.CreateDirectory(Path.Combine(root, "空客户端")).FullName;
        string bad = Path.Combine(root, "未通过.界面包");
        void Invalid(string path, int attributes = 0, string text = "内容")
        {
            using (var archive = ZipFile.Open(bad, ZipArchiveMode.Create))
            {
                void Add(string key, string body, int flags)
                {
                    var entry = archive.CreateEntry(key);
                    entry.ExternalAttributes = flags;
                    using var write = new StreamWriter(entry.Open());
                    write.Write(body);
                }
                Add("沙城/启动/公告.txt", "问好", 0);
                Add(path, text, attributes);
            }
            Run(1, "--安装", bad, other);
            Check(!Directory.EnumerateFileSystemEntries(other).Any(), "无效包不能留下半套文件");
            File.Delete(bad);
        }
        foreach (string entry in new[]
        {
            "沙城/启动/公告.txt", "沙城/布局/说明.txt", "沙城/图/30005.png", "沙城/启动/游戏标题.txt.bak",
            "另一套/启动/游戏标题.txt", "沙城/../公告.txt", "沙城/图/子目录/30005.png", "沙城/启动/公告.txt:说明",
            @"沙城\启动\游戏标题.txt", "沙城/布局/MainDialog.txt", "沙城/启动/登录音乐.mp3"
        }) Invalid(entry);
        Invalid("沙城/启动/游戏标题.txt", (int)FileAttributes.ReparsePoint);
        Invalid("沙城/启动/游戏标题.txt", unchecked((int)0xA1FF0000));
        Invalid("沙城/启动/游戏标题.txt", text: new string('字', 33));
        Invalid("沙城/布局/MainDialog.txt", text: new string(' ', 256 * 1024 + 1));
        foreach (string name in new[] { "..", "A:", "NUL", "木纹.", " 自带", "自带", "试~1" })
        {
            using (var archive = ZipFile.Open(bad, ZipArchiveMode.Create))
            using (var writer = new StreamWriter(archive.CreateEntry(name + "/启动/公告.txt").Open()))
                writer.Write("问好");
            Run(1, "--安装", bad, other);
            Check(!Directory.EnumerateFileSystemEntries(other).Any(), "套名受限");
            File.Delete(bad);
        }

        // 只用静音样本检查登录音乐格式。
        string sound = Sample(source, "启动/登录音乐.wav", "");
        using (var wav = new BinaryWriter(File.OpenWrite(sound)))
        {
            wav.Write("RIFF"u8); wav.Write(1636); wav.Write("WAVEfmt "u8); wav.Write(16);
            wav.Write((short)1); wav.Write((short)1); wav.Write(8000); wav.Write(16000);
            wav.Write((short)2); wav.Write((short)16); wav.Write("data"u8); wav.Write(1600);
            wav.Write(new byte[1600]);
        }
        string title = Sample(source, "启动/游戏标题.txt", "欢迎光临");
        string icon = Sample(source, "启动/游戏图标.png", "");
        using (var image = new Bitmap(32, 32)) image.Save(icon, ImageFormat.Png);
        string second = Path.Combine(root, "新.界面包");
        Run(0, "--打包", source, second, "--允许缺图");
        Run(0, "--安装", second, other);
        string startup = Path.Combine(other, "界面", "沙城 春", "启动");
        foreach (string path in new[] { sound, icon, title })
            Check(File.ReadAllBytes(Path.Combine(startup, Path.GetFileName(path))).SequenceEqual(File.ReadAllBytes(path)), "启动内容原样安装");

        // 先替换启动文件，再模拟布局正被占用，前面已完成的动作也应还原。
        string busy = Directory.CreateDirectory(Path.Combine(root, "运行中")).FullName;
        string busySet = Path.Combine(busy, "界面", "沙城 春");
        string notice = Sample(busySet, "启动/公告.txt", "原公告");
        string locked = Sample(busySet, "布局/MainDialog.txt", "[标准/窗口]\n位置=8,2");
        using (var hold = new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.Read))
            Run(1, "--安装", output, busy);
        Check(File.ReadAllText(notice) == "原公告" && File.ReadAllText(locked) == "[标准/窗口]\n位置=8,2" &&
            !File.Exists(Path.Combine(busySet, "图/30005.png")), "中途写入失败还原已替换内容");
        Check(!Directory.EnumerateFiles(busy, "*.tmp", SearchOption.AllDirectories).Any(), "失败不留临时文件");
        string history = Path.Combine(busy, "界面回退", "沙城 春");
        Check(!Directory.EnumerateFileSystemEntries(history).Any(), "已恢复的失败批次不留临时备份");
        Run(0, "--安装", output, busy);
        Run(0, "--安装", second, busy);
        // 模拟第二版有一个新增文件尚未写入就断开。
        string last = Directory.EnumerateDirectories(history).OrderDescending(StringComparer.Ordinal).First();
        File.Move(Path.Combine(last, "回退清单.json"), Path.Combine(last, "准备清单.json"));
        File.Delete(Path.Combine(busySet, "启动/游戏标题.txt"));
        string interrupted = Sample(history, "安装中.lock", "");
        Check(Run(1, "--安装", output, busy).Contains("上次安装中断"), "遗留锁不遮住待恢复的准备清单");
        File.WriteAllBytes(interrupted, []);
        Check(File.Exists(Path.Combine(busySet, "启动/游戏图标.png")), "未恢复前不能再装别的版本");
        Run(0, "--退回", busy, "沙城 春");
        Check(File.ReadAllText(notice) == "欢迎来到沙城" && !File.Exists(Path.Combine(busySet, "启动/游戏标题.txt")), "按批次退到第一版");
        Run(0, "--退回", busy, "沙城 春");
        Check(File.ReadAllText(notice) == "原公告" && File.ReadAllText(locked) == "[标准/窗口]\n位置=8,2", "逐次退回安装前");
        Run(1, "--退回", busy, "沙城 春");

        string modified = Path.Combine(other, "界面", "沙城 春", "启动/公告.txt");
        string original = File.ReadAllText(modified);
        string third = Path.Combine(root, "替换.界面包");
        Sample(source, "启动/公告.txt", "下次再来");
        Run(0, "--打包", source, third, "--允许缺图");
        Run(0, "--安装", third, other);
        string saved = Directory.GetFiles(Path.Combine(other, "界面回退"), "公告.txt", SearchOption.AllDirectories).Single();
        Check(File.ReadAllText(saved) == original, "只保存实际改动的旧内容");
        // 准备清单只能整份出现。直接新建再写，断在中间会让安装和退回都卡住。
        var opened = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var renamed = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using (var watch = new FileSystemWatcher(Path.Combine(other, "界面回退")) { IncludeSubdirectories = true })
        {
            watch.Created += (_, e) => opened.Enqueue(Path.GetFileName(e.Name!));
            watch.Renamed += (_, e) => renamed.Enqueue(Path.GetFileName(e.Name!));
            watch.EnableRaisingEvents = true;
            Run(0, "--安装", second, other);
            SpinWait.SpinUntil(() => renamed.Contains("回退清单.json"), 5000);
        }
        Check(!opened.Contains("准备清单.json") && renamed.Contains("准备清单.json") && renamed.Contains("回退清单.json"),
            "准备清单写完才改成正式名字");
        // 断在改名以前，只多出一份没用的临时清单，安装和退回都照常。
        string half = Path.Combine(other, "界面回退", "沙城 春", "99990101000000000000-断电", "准备清单.json.tmp");
        Directory.CreateDirectory(Path.GetDirectoryName(half)!);
        File.WriteAllText(half, "{\"Name\":\"沙");
        Run(0, "--退回", other, "沙城 春");
        Check(File.ReadAllText(modified) == "下次再来", "没写完的清单不挡退回");
        File.WriteAllText(saved, "改过的备份");
        Run(1, "--退回", other, "沙城 春");
        Check(File.ReadAllText(modified) == "下次再来", "备份被修改时不覆盖已安装内容");
    }
}
