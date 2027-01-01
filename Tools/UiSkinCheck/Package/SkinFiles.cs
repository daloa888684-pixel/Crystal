using System.Buffers.Binary;
using System.Text;
using NAudio.Wave;

namespace UiSkinPackage;

internal static class SkinFiles
{
    public const int MaximumTotal = 192 * 1024 * 1024;
    public static readonly IReadOnlyDictionary<string, Size> Pictures = InterfaceImageIds.All
        .ToDictionary(i => $"图/{i.Number}.png", i => i.Canvas, StringComparer.OrdinalIgnoreCase);

    private static Size Canvas(string key) => key switch
    {
        "启动/游戏图标.png" => new Size(32, 32),
        "启动/登录背景.png" or "启动/加载图.png" => new Size(1024, 768),
        _ => Pictures.GetValueOrDefault(key)
    };

    // 一个中文目录和一个固定文件名。仅按扩展名判断会带上草稿、日志和无关文本。
    public static bool Allowed(string key)
    {
        if (key.Contains('\\') || key.Count(c => c == '/') != 1) return false;
        if (key.StartsWith("布局/", StringComparison.Ordinal) && key.EndsWith(".txt", StringComparison.Ordinal))
        {
            string window = key[3..^4];
            // 某个屏宽单写的一份叫 窗口名@1920
            int width = window.IndexOf('@');
            if (width > 0 && window.Length - width is 4 or 5 && window[(width + 1)..].All(char.IsAsciiDigit)) window = window[..width];
            // 没单独分状态的窗口（好友、设置这类）也能写布局，名字都是英文类名
            return window == BagLayouts.File || PanelLayouts.States(window).Count > 0 ||
                window.Length is > 5 and < 48 && window.All(char.IsAsciiLetter) && window.EndsWith("Dialog", StringComparison.Ordinal);
        }
        return !Canvas(key).IsEmpty || key is "启动/游戏标题.txt" or "启动/公告.txt" or "启动/登录音乐.wav" or "启动/登录音乐.mp3";
    }

    public static int Limit(string key)
    {
        Size size = Canvas(key);
        if (!size.IsEmpty) return 4 * size.Width * size.Height + 1048576;
        if (key.StartsWith("布局/", StringComparison.Ordinal)) return LayoutFile.MaximumBytes;
        return key.EndsWith(".txt", StringComparison.Ordinal) ? 1024 : 16 * 1024 * 1024;
    }

    public static byte[] Read(Stream input, string key, long length, int remaining)
    {
        if (length < 1 || length > Limit(key) || length > remaining)
            throw new InvalidDataException("文件为空、过大或整套内容超过 192 MB。");
        var bytes = new byte[(int)length];
        input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new InvalidDataException("文件长度不符。");
        using var stream = new MemoryStream(bytes, writable: false);
        Size size = Canvas(key);
        if (!size.IsEmpty) CheckPng(stream, size);
        else if (key.EndsWith(".txt", StringComparison.Ordinal)) CheckText(bytes, key);
        else CheckMusic(stream, key);
        return bytes;
    }

    private static void CheckPng(Stream stream, Size size)
    {
#if CLIENT_PNG
        using var image = Client.MirGraphics.InterfacePng.Open(stream, size);
#else
        // 也能与尚未单独提供 PNG 读取器的客户端源码一起编译。
        Span<byte> header = stackalloc byte[24];
        stream.ReadExactly(header);
        if (stream.Length < 45 || BinaryPrimitives.ReadUInt64BigEndian(header) != 0x89504E470D0A1A0A ||
            BinaryPrimitives.ReadUInt32BigEndian(header[8..]) != 13 || !header[12..16].SequenceEqual("IHDR"u8))
            throw new InvalidDataException("不是完整的 PNG。");
        if (BinaryPrimitives.ReadInt32BigEndian(header[16..]) != size.Width ||
            BinaryPrimitives.ReadInt32BigEndian(header[20..]) != size.Height)
            throw new InvalidDataException($"应为 {size.Width}×{size.Height}。");
        stream.Seek(-12, SeekOrigin.End);
        stream.ReadExactly(header[..12]);
        if (BinaryPrimitives.ReadUInt32BigEndian(header) != 0 ||
            BinaryPrimitives.ReadUInt64BigEndian(header[4..]) != 0x49454E44AE426082)
            throw new InvalidDataException("PNG 结尾不完整。");
        stream.Position = 0;
        using var image = Image.FromStream(stream, false, true);
        if (image.Size != size) throw new InvalidDataException("画布不符。");
#endif
    }

    private static void CheckText(byte[] bytes, string key)
    {
        string text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF').TrimEnd('\r', '\n');
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        if (key.StartsWith("布局/", StringComparison.Ordinal))
        {
            if (text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
                throw new InvalidDataException("布局文件含控制字符。");
            var layout = LayoutFile.Parse(lines, (line, reason) => throw new InvalidDataException($"第 {line} 行｜{reason}"));
            if (layout.Sections.Count == 0) throw new InvalidDataException("没有布局段。");
            return;
        }
        bool title = key == "启动/游戏标题.txt";
        for (int i = 0; i < lines.Length; i++)
            if (i >= (title ? 1 : 2) || string.IsNullOrWhiteSpace(lines[i]) || lines[i].Length > (title ? 32 : 40) ||
                lines[i].Any(char.IsControl))
                throw new InvalidDataException($"第 {i + 1} 行｜标题限一行 32 字，公告限两行每行 40 字。");
    }

    private static void CheckMusic(Stream stream, string key)
    {
        using WaveStream reader = key.EndsWith(".wav", StringComparison.Ordinal)
            ? new WaveFileReader(stream) : new Mp3FileReader(stream);
        var format = reader.WaveFormat;
        if (format.Channels is < 1 or > 2 || format.SampleRate <= 0 || format.AverageBytesPerSecond <= 0 ||
            reader.TotalTime < TimeSpan.FromMilliseconds(100) || reader.Read(new byte[4096], 0, 4096) <= 0)
            throw new InvalidDataException("请使用至少 0.1 秒的单声道或双声道登录音乐。");
    }
}
