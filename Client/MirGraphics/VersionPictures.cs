using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Client.MirGraphics;

/// <summary>按编号给图的地方：一个图库文件，或者一个放散图的文件夹。</summary>
internal interface IFrameSource : IDisposable
{
    MImage Read(int index, bool pixels, out ImageData data);
}

/// <summary>
/// 界面套自带的图库（claude/gom-ui-parity）：界面\套名\图库\名字.Lib，或者 界面\套名\图库\名字\编号.png。
/// 买来的版本怎么编号就怎么放，布局文件和图号对照里直接写「名字,编号」。图多大都行。
/// </summary>
internal sealed class VersionPictures : IDisposable
{
    internal const string DirectoryName = "图库";
    private readonly string _root;
    private readonly ImageNumbers _numbers;
    private readonly Action<string> _log;
    private readonly Dictionary<string, MLibrary> _libraries = new(StringComparer.OrdinalIgnoreCase);

    internal VersionPictures(string root, ImageNumbers numbers, Action<string> log)
    {
        _root = root;
        _numbers = numbers;
        _log = log;
    }

    /// <summary>没有这个图库返回 null。没有的也记住，不反复翻文件夹。</summary>
    internal MLibrary Find(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (_libraries.TryGetValue(name, out var library)) return library;
        IFrameSource source = null;
        if (ResourcePaths.ValidPart(name) && ResourcePaths.Resolve(_root, name + MLibrary.Extention) is { } file && File.Exists(file))
        {
            source = CrystalLibrary.Open(file, true, _log);
            if (source != null && _numbers?.BlackIsClear.Contains(name) == true)
                _log($"界面图库｜{file}｜黑底透明只管散图。这个已经转成 .Lib，要在转之前去掉黑底");
        }
        if (source == null && ResourcePaths.Resolve(_root, name) is { } folder && Directory.Exists(folder))
            source = new PictureFolder(folder, _numbers?.BlackIsClear.Contains(name) == true, _log);
        return _libraries[name] = source == null ? null : new MLibrary(source);
    }

    public void Dispose()
    {
        foreach (var library in _libraries.Values) library?.Dispose();
        _libraries.Clear();
    }
}

/// <summary>
/// 一个文件夹里的散图，文件名是编号，前面补几个零都行，PNG 或 BMP。
/// 导出工具一起给的 Placements\编号.txt（两行，横和竖）当这张图的偏移。
/// </summary>
internal sealed class PictureFolder : IFrameSource
{
    private const int MaximumSide = 4096;
    private readonly Dictionary<int, string> _files = new();
    private readonly Dictionary<int, MImage> _images = new();
    private readonly string _folder;
    private readonly bool _blackIsClear;
    private readonly Action<string> _log;

    internal PictureFolder(string folder, bool blackIsClear, Action<string> log)
    {
        _folder = folder;
        _blackIsClear = blackIsClear;
        _log = log;
        foreach (string path in Directory.EnumerateFiles(folder))
        {
            string type = Path.GetExtension(path);
            if (!type.Equals(".png", StringComparison.OrdinalIgnoreCase) && !type.Equals(".bmp", StringComparison.OrdinalIgnoreCase)) continue;
            string name = Path.GetFileNameWithoutExtension(path);
            if (name.Length <= 9 && name.All(char.IsAsciiDigit) && int.TryParse(name, out int index) &&
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 && !_files.TryAdd(index, path))
                log($"界面图库｜{path}｜{index} 号图有两张，用先找到的那张");
        }
    }

    public MImage Read(int index, bool pixels, out ImageData data)
    {
        data = default;
        if (_images.TryGetValue(index, out var image))
        {
            if (image == null || !pixels || image.TextureValid) return image;
        }
        else if (!_files.ContainsKey(index)) return null;

        string path = _files[index];
        try
        {
            using var file = File.OpenRead(path);
            var size = Measure(file);
            if (image == null)
            {
                var place = Placement(path);
                // 别人的界面按整张图定位和点击，透明边也算在内，不裁
                image = new MImage { Width = (short)size.Width, Height = (short)size.Height, TrueSize = size, X = (short)place.X, Y = (short)place.Y };
            }
            if (pixels) data = new ImageData(Decode(file, size, _blackIsClear || path.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase)), null);
            return _images[index] = image;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or ExternalException)
        {
            _log($"界面图库｜{path}｜{(error is InvalidDataException ? error.Message : "图片损坏或读不出来")}，当没有这张图");
            return _images[index] = null;
        }
    }

    /// <summary>只看文件头就知道多大，先拦住离谱的尺寸，再交给解码器。</summary>
    internal static Size Measure(FileStream file)
    {
        Span<byte> head = stackalloc byte[26];
        file.Position = 0;
        file.ReadExactly(head);
        int width, height;
        if (BinaryPrimitives.ReadUInt64BigEndian(head) == 0x89504E470D0A1A0A && head[12..16].SequenceEqual("IHDR"u8))
        {
            width = BinaryPrimitives.ReadInt32BigEndian(head[16..]);
            height = BinaryPrimitives.ReadInt32BigEndian(head[20..]);
        }
        else if (head[0] == 'B' && head[1] == 'M' && BinaryPrimitives.ReadInt32LittleEndian(head[14..]) >= 40)
        {
            width = BinaryPrimitives.ReadInt32LittleEndian(head[18..]);
            height = BinaryPrimitives.ReadInt32LittleEndian(head[22..]);
            if (height < 0 && height > int.MinValue) height = -height; // 从上往下存的位图
        }
        else throw new InvalidDataException("不是 PNG 或 BMP");
        if (width is < 1 or > MaximumSide || height is < 1 or > MaximumSide)
            throw new InvalidDataException($"图太大，宽高最多 {MaximumSide}");
        if (file.Length > 4L * width * height + 1048576) throw new InvalidDataException("文件长度异常");
        file.Position = 0;
        return new Size(width, height);
    }

    internal static byte[] Decode(Stream file, Size size, bool blackIsClear)
    {
        file.Position = 0;
        using var image = (Bitmap)Image.FromStream(file, false, true);
        if (image.Size != size) throw new InvalidDataException("图片尺寸和文件头不符");
        int stride = size.Width * 4;
        var pixels = new byte[stride * size.Height];
        var data = image.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < size.Height; y++)
                Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * stride, stride);
        }
        finally { image.UnlockBits(data); }
        if (blackIsClear)
            for (int i = 0; i < pixels.Length; i += 4)
                if (pixels[i] == 0 && pixels[i + 1] == 0 && pixels[i + 2] == 0) pixels[i + 3] = 0;
        return pixels;
    }

    private Point Placement(string picture)
    {
        string path = Path.Combine(_folder, "Placements", Path.GetFileNameWithoutExtension(picture) + ".txt");
        if (!File.Exists(path) || new FileInfo(path).Length > 64) return Point.Empty;
        string[] rows = File.ReadAllLines(path);
        return rows.Length >= 2 && short.TryParse(rows[0], out short x) && short.TryParse(rows[1], out short y) ? new Point(x, y) : Point.Empty;
    }

    public void Dispose()
    {
        // 纹理由 DXManager 统一收，这里只放掉还没过期的
        foreach (var image in _images.Values)
            if (image?.TextureValid == true) image.DisposeTexture();
        _images.Clear();
    }
}
