using System.Drawing.Imaging;
using System.Reflection;
using Client.MirSounds;
using Client;
using Client.MirGraphics;

internal static class EntrySkinTests
{
    internal static void Run(string root)
    {
        int count = 0;
        void Check(bool pass, string message)
        {
            if (!pass) throw new InvalidOperationException(message);
            count++;
        }
        string home = Directory.CreateDirectory(Path.Combine(root, "启动外观")).FullName;
        string skin = Path.Combine(home, "界面", "晨光");
        string entry = Path.Combine(skin, "启动");
        string pictures = Path.Combine(skin, "图");
        string ini = Path.Combine(home, "Mir2Config.ini");
        string FileAt(string name) => Path.Combine(entry, name);
        var log = new List<string>();
        var previous = InIReader.Diagnostic;
        void Choose(string name)
        {
            File.WriteAllText(ini, "[Layout]\nSkin=" + name + "\n");
            InterfaceImages.Configure(new InIReader(ini), name == "" ? null : home, log.Add);
        }
        static void Make(string path, int width, int height, Color colour)
        {
            using var image = new Bitmap(width, height);
            image.SetPixel(0, 0, colour);
            image.Save(path, ImageFormat.Png);
        }
        try
        {
            InIReader.Diagnostic = log.Add;
            Choose("");
            Check(InterfaceImages.Current == null && !Directory.Exists(skin) && log.Count == 0, "不选界面时不检查启动文件");
            Directory.CreateDirectory(entry);
            Make(FileAt("登录背景.png"), 1024, 768, Color.Red);
            Choose("晨光");
            var login = InterfaceImageIds.All.Single(i => i.Number == 39000);
            var frame = InterfaceImages.Current?.Get(login);
            Check(frame?.Pixels[2] == 255 && log.Count == 0, "只放启动文件时能读取登录背景");
            Directory.CreateDirectory(pictures);
            Make(Path.Combine(pictures, "39000.png"), 1024, 768, Color.Blue);
            Choose("晨光");
            Check(InterfaceImages.Current.Get(login).Pixels[0] == 255, "首帧编号图优先");
            Check(InterfaceImages.Current.Get(InterfaceImageIds.All.Single(i => i.Number == 39601)) == null,
                "登录背景不替代后续开门帧");
            var active = EntrySkin.Current;
            Check(active.Title == null && active.Notice == null && active.CreateIcon() == null &&
                active.Picture(EntrySkin.Loading) == null && active.MusicFile() == null && log.Count == 0,
                "仅有背景时其余各项照旧");
            string title = FileAt("游戏标题.txt"), notice = FileAt("公告.txt"), icon = FileAt("游戏图标.png");
            string loading = FileAt(EntrySkin.Loading), wav = FileAt("登录音乐.wav"), mp3 = FileAt("登录音乐.mp3");
            File.WriteAllText(title, "晨光测试\r\n", System.Text.Encoding.UTF8);
            File.WriteAllText(notice, "欢迎 & 你好\n第二行");
            Make(icon, 32, 32, Color.Blue);
            Make(loading, 1024, 768, Color.Yellow);
            using (var stream = File.Create(wav))
            using (var writer = new BinaryWriter(stream))
            {
                // 只写四分之一秒的单声道静音，不需要声卡或外部声音文件。
                writer.Write("RIFF"u8);
                writer.Write(4036);
                writer.Write("WAVEfmt "u8);
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(8000);
                writer.Write(16000);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write("data"u8);
                writer.Write(4000);
                writer.Write(new byte[4000]);
            }
            File.WriteAllBytes(mp3, [0, 1, 2]);
            Choose("晨光");
            active = EntrySkin.Current;
            Check(active.Title == "晨光测试" && active.Notice == "欢迎 & 你好" + Environment.NewLine + "第二行",
                "标题和两行公告按纯文字显示");
            using (var form = new CMain())
            {
                var stockIcon = form.Icon;
                form.ApplyEntrySkin();
                Check(form.Text == "晨光测试" && form.Icon?.Size == new Size(32, 32) && form.Icon != stockIcon, "窗口换标题和图标");
                using var copy = form.Icon.ToBitmap();
                Check(copy.GetPixel(0, 0).B == 255, "图标像素有效");
                using var parent = new Client.MirControls.MirControl { Size = new Size(1024, 768) };
                var label = active.AddNotice(parent);
                var point = new Point(label.DisplayLocation.X + 20, label.DisplayLocation.Y + 10);
                Check(label.Text == active.Notice && label.Visible && label.DisplayRectangle.Contains(point) && !label.IsMouseOver(point),
                    "公告不截获登录操作");
            }
            var picture = active.Picture(EntrySkin.Loading);
            Check(picture is { Length: 3145728 } && picture[1] == 255 && picture[2] == 255, "加载画布");
            foreach (var screen in new[] { new Size(1024, 768), new Size(1280, 800), new Size(1366, 768), new Size(1920, 1080) })
            {
                Rectangle box = EntrySkin.Fit(screen);
                Check(box.Height == screen.Height && Math.Abs(screen.Width - box.Left - box.Right) <= 1 &&
                    Math.Abs(3 * box.Width - 4 * box.Height) <= 3, "加载图居中、等比、不裁边");
            }
            Check(active.MusicFile() == wav && log.Count == 0, "同时放两种格式时 WAV 优先");
            // 没有声卡也能模拟播放中途才出现的读取失败。从未启动过输出设备。
            const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Instance;
            var type = typeof(Client.MirSounds.Libraries.LoopProvider);
            var music = typeof(SoundManager).GetField("_music", BindingFlags.Static | BindingFlags.NonPublic);
            object SilentChannel()
            {
                var provider = Activator.CreateInstance(type, instance, null, [SoundList.IntroMusic, wav, true], null);
                type.GetField("_customMusic", instance).SetValue(provider, true);
                music.SetValue(null, provider);
                return provider;
            }
            SoundManager.PlayLoginMusic();
            var broken = SilentChannel();
            type.GetMethod("OutputDevice_PlaybackStopped", instance).Invoke(broken, [new InvalidDataException()]);
            SoundManager.CheckLoginMusic();
            Check(SoundManager.Music == null && log.Count == 1 && log[0].Contains("播放中断") &&
                active.MusicFile() == null, "音乐中途损坏时退回原曲，重试不再选坏文件");
            log.Clear();
            Choose("晨光");
            active = EntrySkin.Current;
            SoundManager.PlayLoginMusic();
            var old = SilentChannel();
            SoundManager.PlayMusic(SoundList.SelectMusic, true);
            Check(SoundManager.Music == null && (bool)type.GetField("_isDisposing", instance).GetValue(old),
                "声卡离线时切场也释放上一首");
            SoundManager.StopMusic();
            File.Delete(wav);
            Check(active.MusicFile() == null && active.MusicFile() == null && log.Count == 1 && log[0].Contains("登录音乐.mp3"),
                "无效音乐回到原音乐，同一文件只报一次");

            log.Clear();
            File.WriteAllText(title, "标题\n多出一行");
            File.WriteAllText(notice, "第一行\n" + new string('长', 41));
            Make(icon, 64, 64, Color.Red);
            Make(loading, 1024, 767, Color.Blue);
            File.Delete(Path.Combine(pictures, "39000.png"));
            File.WriteAllBytes(FileAt(EntrySkin.Background), [0, 1, 2]);
            using (var stream = File.Create(wav)) stream.SetLength(16 * 1024 * 1024 + 1);
            Choose("晨光");
            active = EntrySkin.Current;
            Check(active.Title == null && active.Notice == null && log.Count == 2 && log.All(m => m.Contains("第 2 行")),
                "文字错误标明实际行");
            using (var fallback = new CMain())
            {
                var original = fallback.Icon;
                fallback.ApplyEntrySkin();
                Check(fallback.Text == Globals.ProductDisplayName && fallback.Icon == original, "保留自带标题和图标");
            }
            Check(active.Picture(EntrySkin.Loading) == null && active.MusicFile() == null &&
                InterfaceImages.Current.Get(login) == null && InterfaceImages.Current.Get(login) == null, "大文件和坏图分别回退");
            Check(log.Count == 6 && new[] { title, notice, icon, loading, wav, FileAt(EntrySkin.Background) }
                .All(file => log.Count(line => line.Contains(file)) == 1), "逐文件记录一次");
            File.WriteAllBytes(title, [255, 254, 255]);
            File.WriteAllText(notice, new string('a', 1025));
            log.Clear();
            Choose("晨光");
            Check(EntrySkin.Current.Title == null && EntrySkin.Current.Notice == null && log.Count == 2 &&
                log.Any(m => m.Contains("UTF-8")) && log.Any(m => m.Contains("1 KB")), "文本编码和字节上限");
            Directory.CreateDirectory(Path.Combine(home, "界面", "普通", "图"));
            Choose("普通");
            Check(InterfaceImages.Current != null && EntrySkin.Current == null && log.Count == 2, "只有编号图的界面不变");
            Choose("");
            Check(EntrySkin.Current == null && InterfaceImages.Current == null, "恢复自带界面后不留上套设置");
            Console.WriteLine($"启动外观 {count}/{count}");
        }
        finally
        {
            Choose("");
            InIReader.Diagnostic = previous;
        }
    }
}
