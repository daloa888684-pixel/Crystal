using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using Client.MirControls;
using NAudio.Wave;

namespace Client.MirGraphics;

/// <summary>一套界面可单独带启动外观。所有文件名固定，不从文字中读取命令或路径。</summary>
internal sealed class EntrySkin
{
    public static EntrySkin Current => InterfaceImages.Current?.Entry;
    internal const string Background = "登录背景.png", Loading = "加载图.png";
    private const string IconFile = "游戏图标.png";
    private readonly string _folder;
    private readonly Action<string> _report;
    private readonly HashSet<string> _reported = new(StringComparer.OrdinalIgnoreCase);
    internal string Title { get; }
    internal string Notice { get; }

    internal static EntrySkin Open(string directory, Action<string> report)
    {
        string folder = Path.Combine(directory, "启动");
        if (!Directory.Exists(folder)) return null;
        if (ResourcePaths.Resolve(directory, "启动") == null)
        {
            report($"界面启动｜{folder}｜不能使用链接目录，沿用自带外观");
            return null;
        }
        return new EntrySkin(folder, report);
    }

    private EntrySkin(string folder, Action<string> report)
    {
        _folder = folder;
        _report = report;
        Title = ReadText("游戏标题.txt", 1, 32);
        Notice = ReadText("公告.txt", 2, 40);
    }

    internal void Reject(string name, string reason)
    {
        if (_reported.Add(name))
            _report($"界面启动｜{Path.Combine(_folder, name)}｜{reason}，沿用自带设置");
    }

    private T Read<T>(string name, Func<string, T> load) where T : class
    {
        if (_reported.Contains(name)) return null;
        try
        {
            string file = ResourcePaths.Resolve(_folder, name);
            if (file == null) throw new InvalidDataException("不能使用链接或不可读文件");
            return File.Exists(file) ? load(file) : null;
        }
        catch (Exception error)
        {
            Reject(name, error is InvalidDataException ? error.Message : "文件损坏或无法读取");
            return null;
        }
    }

    private string ReadText(string name, int rows, int columns) => Read(name, path =>
    {
        using var input = File.OpenRead(path);
        if (input.Length > 1024) throw new InvalidDataException("文字文件超过 1 KB");
        using var reader = new StreamReader(input, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false);
        string text;
        try { text = reader.ReadToEnd().TrimStart('\uFEFF').TrimEnd('\r', '\n'); }
        catch (DecoderFallbackException) { throw new InvalidDataException("请用 UTF-8 保存文字"); }
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i >= rows) throw new InvalidDataException($"第 {i + 1} 行｜最多写 {rows} 行");
            if (string.IsNullOrWhiteSpace(lines[i]) || lines[i].Any(char.IsControl) || lines[i].Length > columns)
                throw new InvalidDataException($"第 {i + 1} 行｜请写 1 到 {columns} 个字，不要用控制字符");
        }
        return string.Join(Environment.NewLine, lines);
    });

    internal MirLabel AddNotice(MirControl parent)
    {
        if (Notice == null) return null;
        // 先于登录窗创建，不能挡住按钮，也不接管服务器的游戏公告。
        return new MirLabel
        {
            Parent = parent, NotControl = true, Location = new Point((Settings.ScreenWidth - 800) / 2, 40),
            Size = new Size(800, 52), DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix,
            ForeColour = Color.White, BackColour = Color.FromArgb(155, 20, 18, 16), Text = Notice
        };
    }

    internal byte[] Picture(string name) =>
        Read(name, file => InterfaceImages.Decode(file, new Size(1024, 768)));

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    internal Icon CreateIcon() => Read(IconFile, path =>
    {
        var pixels = InterfaceImages.Decode(path, new Size(32, 32));
        using var bitmap = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, 32, 32), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
        finally { bitmap.UnlockBits(data); }
        var handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally { DestroyIcon(handle); }
    });

    // 和登录音乐通道共用解码器。优先 WAV，存在但损坏时回到声音表里的原曲。
    internal string MusicFile()
    {
        string name = File.Exists(Path.Combine(_folder, "登录音乐.wav")) ? "登录音乐.wav" : "登录音乐.mp3";
        return Read(name, path =>
        {
            if (new FileInfo(path).Length > 16 * 1024 * 1024) throw new InvalidDataException("登录音乐超过 16 MB");
            using var audio = new AudioFileReader(path);
            if (audio.WaveFormat.Channels is < 1 or > 2) throw new InvalidDataException("登录音乐只支持单声道或双声道");
            if (audio.TotalTime < TimeSpan.FromMilliseconds(100) || audio.Read(new float[512], 0, 512) == 0)
                throw new InvalidDataException("登录音乐缺少有效音频");
            return path;
        });
    }

    internal static Rectangle Fit(Size screen)
    {
        int width = Math.Min(screen.Width, (screen.Height * 4 + 1) / 3);
        int height = Math.Min(screen.Height, (screen.Width * 3 + 2) / 4);
        return new Rectangle((screen.Width - width) / 2, (screen.Height - height) / 2, width, height);
    }

    internal void ShowLoading(Action<MImage> render)
    {
        var pixels = Picture(Loading);
        if (pixels == null) return;
        // 刚换分辨率时，即使重建成功也要等第一次设备检查。只在有加载图时提前检查。
        if (DXManager.DeviceLost) DXManager.AttemptReset();
        if (DXManager.DeviceLost) return;
        var image = new MImage { Width = 1024, Height = 768 };
        try
        {
            image.CreateTexture(new ImageData(pixels, null));
            render(image);
        }
        catch (Exception) { Reject(Loading, "无法显示加载图"); }
        finally { image.DisposeTexture(); }
    }
}
