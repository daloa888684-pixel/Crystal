using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace GomImportCheck;

/// <summary>对话框里用到的一张图：哪个图库第几张，在哪里用。</summary>
public sealed record PictureUse(string Library, int Index, string For, string File, string Page, int Line);

/// <summary>
/// 对话框用的图片。GOM 按“第几个图库、第几张”取图，图库的先后顺序在 Envir\EffectImageList.txt 里。
/// 图库不解包，图片由用户自己导成 PNG；给了 PNG 文件夹就按真实大小排版，并整理成引擎读的位置 Data\NpcUI\GOM\图库\编号.png。
/// </summary>
public sealed class DialogPictures
{
    public const string ListFile = "EffectImageList.txt", Folder = "GOM";
    private readonly List<string> _libraries = [];
    private readonly List<string> _originalNames = [];
    internal string LibraryRow(int index) => index >= 0 && index < _originalNames.Count ? _originalNames[index] : "";
    private readonly Dictionary<(string Library, int Index), (string Path, int Width, int Height)> _files = [];
    private readonly HashSet<(string Library, int Index)> _taken = [];

    public List<PictureUse> Uses { get; } = [];
    public string Source { get; private set; } = "";
    public List<string> Problems { get; } = [];
    /// <summary>有没有图库顺序表。没有的话只知道是第几个图库，不知道名字。</summary>
    public bool HasList => _libraries.Count > 0;

    public DialogPictures(IEnumerable<string> list, string? folder)
    {
        // 空行也占一个号，GOM 是按行数数的
        foreach (string line in list)
        {
            _originalNames.Add(line);
            _libraries.Add(Clean(line));
        }
        while (_libraries.Count > 0 && _libraries[^1].Length == 0) _libraries.RemoveAt(_libraries.Count - 1);
        if (string.IsNullOrWhiteSpace(folder)) return;
        Source = folder.Trim().Trim('"');
        try
        {
            var scan = PatchConverter.Scanner.Scan(Source, new());
            foreach (var library in scan.Libraries)
                foreach (var image in library.Images)
                    _files.TryAdd((Clean(library.Name).ToLowerInvariant(), image.Index), (image.Path, image.Width, image.Height));
            if (scan.UnknownNames.Count + scan.BadImages.Count > 0)
                Problems.Add($"导出的图里有 {scan.UnknownNames.Count + scan.BadImages.Count} 张认不出编号或者坏了，没用上：{string.Join("、", scan.UnknownNames.Concat(scan.BadImages).Take(4).Select(f => Path.GetFileName(f.File)))}");
        }
        catch (PatchConverter.UserException error) { throw new UserException($"导出的图片文件夹读不了：{error.Message}"); }
        if (_files.Count == 0) throw new UserException("导出的图片文件夹里没有认得的图片。图片要按图库分文件夹放，文件名是编号，例如 ui_n\\122.png。");
    }

    /// <summary>图库名：去掉路径和后缀，不能用在文件名里的字换掉。</summary>
    private static string Clean(string name)
    {
        name = Regex.Replace(name.Trim().Trim('"').Replace('\\', '/'), @"^.*/", "");
        name = Regex.Replace(name, @"\.(pak|wil|wzl|wix|wzx|jpk|lib)$", "", RegexOptions.IgnoreCase);
        return Regex.Replace(name, @"[^\w\-一-鿿]", "_");
    }

    /// <summary>脚本里写的图库：数字是第几个，也可以直接写名字。</summary>
    public string Library(string text)
    {
        if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)) return Clean(text);
        return number >= 0 && number < _libraries.Count && _libraries[number].Length > 0 ? _libraries[number] : $"第{number}号图库";
    }

    public static string Reference(string library, string index) => $"{Folder}\\{library}\\{index}.png";

    /// <summary>记下用到这张图，返回大小。没给图、或者给的里面没有，返回空。</summary>
    public (int Width, int Height)? Use(string library, int index, string what, string file, string page, int line)
    {
        Uses.Add(new(library, index, what, file, page, line));
        var key = (library.ToLowerInvariant(), index);
        if (!_files.TryGetValue(key, out var found)) return null;
        _taken.Add(key);
        return (found.Width, found.Height);
    }

    /// <summary>只看大小，不算用到。</summary>
    public (int Width, int Height) Peek(string library, int index) => _files.TryGetValue((library.ToLowerInvariant(), index), out var found) ? (found.Width, found.Height) : (0, 0);

    public bool Has(string library, int index) => _files.ContainsKey((library.ToLowerInvariant(), index));

    /// <summary>用到的图写成 PNG。没有透明信息的图，纯黑当透明，和补丁转换工具一样。</summary>
    public int Write(string folder)
    {
        int written = 0;
        foreach (var use in Uses.Where(u => Has(u.Library, u.Index)).DistinctBy(u => (u.Library.ToLowerInvariant(), u.Index)))
        {
            string path = Path.Combine(folder, Folder, use.Library, use.Index.ToString(CultureInfo.InvariantCulture) + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            try
            {
                var image = PatchConverter.ImageReader.Read(_files[(use.Library.ToLowerInvariant(), use.Index)].Path);
                File.WriteAllBytes(path, Png(image));
                written++;
            }
            catch (PatchConverter.UserException error) { Problems.Add($"{use.Library} 的 {use.Index} 号图写不出来：{error.Message}"); }
        }
        return written;
    }

    /// <summary>像素是 BGRA。</summary>
    internal static byte[] Png(PatchConverter.Image32 image)
    {
        var raw = new byte[(image.Width * 4 + 1) * image.Height];
        for (int y = 0, to = 0, from = 0; y < image.Height; y++)
        {
            raw[to++] = 0;
            for (int x = 0; x < image.Width; x++, from += 4)
            {
                var (b, g, r, a) = (image.Pixels[from], image.Pixels[from + 1], image.Pixels[from + 2], image.Pixels[from + 3]);
                if (!image.HasAlphaInfo) a = (byte)(b == 0 && g == 0 && r == 0 ? 0 : 255);
                (raw[to], raw[to + 1], raw[to + 2], raw[to + 3]) = (r, g, b, a);
                to += 4;
            }
        }
        using var output = new MemoryStream();
        output.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        var head = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(head, image.Width);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), image.Height);
        (head[8], head[9]) = (8, 6);
        Chunk("IHDR", head);
        using var packed = new MemoryStream();
        using (var zip = new ZLibStream(packed, CompressionLevel.Optimal, true)) zip.Write(raw);
        Chunk("IDAT", packed.ToArray());
        Chunk("IEND", []);
        return output.ToArray();

        void Chunk(string type, byte[] data)
        {
            var body = new byte[data.Length + 4];
            for (int i = 0; i < 4; i++) body[i] = (byte)type[i];
            data.CopyTo(body, 4);
            var number = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            output.Write(number);
            output.Write(body);
            BinaryPrimitives.WriteUInt32BigEndian(number, PatchConverter.ImageReader.Crc(body));
            output.Write(number);
        }
    }
}
