// SPDX-License-Identifier: GPL-3.0-only
using System.Reflection;
using System.Text.RegularExpressions;
using PatchConverter;

namespace UiEditor;

/// <summary>
/// 图片从两种地方来：客户端 Data 文件夹里的 .Lib，和「图库名\编号.png」这样摆的图片文件夹。
/// 图片文件夹优先，方便新图还没合进图库就先拿来拼。
/// </summary>
public sealed class ImageStore : IDisposable
{
    /// <summary>脚本里能写的图库名 → Data 里的文件名。取自客户端源码里的 Libraries。</summary>
    public static readonly IReadOnlyDictionary<string, string> ClientNames = ReadClientNames();

    private readonly Dictionary<string, LibFile?> _open = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SortedDictionary<int, string>> _loose = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string, int), Image32?> _cache = [];
    private long _cachedBytes;

    public string DataFolder { get; private set; } = "";
    public string PictureFolder { get; private set; } = "";
    public bool HasAny => DataFolder.Length > 0 || _loose.Count > 0;

    private static Dictionary<string, string> ReadClientNames()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("客户端图库清单")!;
        string source = new StreamReader(stream).ReadToEnd();
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in Regex.Matches(source, @"(\w+)\s*=\s*new MLibrary\(Settings\.DataPath \+ @?""([^""]+)""\)"))
            names[match.Groups[1].Value] = match.Groups[2].Value;
        // 客户端也认文件名本身，比如 MMap 就是 MiniMap
        foreach (string file in names.Values.ToList()) names.TryAdd(Path.GetFileName(file), file);
        return names;
    }

    public void UseData(string folder)
    {
        if (Directory.Exists(Path.Combine(folder, "Data"))) folder = Path.Combine(folder, "Data");
        if (!Directory.EnumerateFiles(folder, "*.Lib").Any()) throw new UserException("这个文件夹里没有 .Lib 图库，请选客户端的 Data 文件夹");
        Reset();
        DataFolder = folder;
    }

    /// <summary>选的可以是总文件夹，也可以直接是某个图库名的文件夹。</summary>
    public int UsePictures(string folder)
    {
        var found = new Dictionary<string, SortedDictionary<int, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories))
        {
            if (Path.GetExtension(path).ToLowerInvariant() is not (".png" or ".bmp")) continue;
            if (!int.TryParse(Path.GetFileNameWithoutExtension(path), out int number) || number < 0) continue;
            string library = Path.GetFileName(Path.GetDirectoryName(path)!);
            if (!found.TryGetValue(library, out var files)) found.Add(library, files = []);
            files.TryAdd(number, path);
        }
        if (found.Count == 0) throw new UserException("没找到能用的图。要按「图库名\\编号.png」摆，比如 Title\\005000.png");
        Reset();
        _loose.Clear();
        foreach (var (library, files) in found) _loose.Add(library, files);
        PictureFolder = folder;
        return found.Values.Sum(f => f.Count);
    }

    /// <summary>有图可挑的图库名。</summary>
    public List<string> Libraries()
    {
        var result = new SortedSet<string>(_loose.Keys, StringComparer.OrdinalIgnoreCase);
        if (DataFolder.Length > 0)
            foreach (var (name, file) in ClientNames)
                if (File.Exists(LibraryPath(file)) && !result.Any(r => SameFile(r, file))) result.Add(name);
        return result.ToList();

        static bool SameFile(string name, string file) => ClientNames.TryGetValue(name, out var other) && other.Equals(file, StringComparison.OrdinalIgnoreCase);
    }

    private string LibraryPath(string file) => Path.Combine(DataFolder, file.Replace('\\', Path.DirectorySeparatorChar) + ".Lib");

    private LibFile? Open(string library)
    {
        if (_open.TryGetValue(library, out var known)) return known;
        LibFile? opened = null;
        if (DataFolder.Length > 0 && ClientNames.TryGetValue(library, out var file) && File.Exists(LibraryPath(file)))
        {
            try { opened = new LibFile(LibraryPath(file)); }
            catch (Exception error) when (error is UserException or IOException or UnauthorizedAccessException) { }
        }
        _open.Add(library, opened);
        return opened;
    }

    /// <summary>这个图库里真正有图的编号。</summary>
    public List<int> Numbers(string library)
    {
        var numbers = new SortedSet<int>();
        if (_loose.TryGetValue(library, out var files)) numbers.UnionWith(files.Keys);
        if (Open(library) is { } lib)
            for (int i = 0; i < lib.Count; i++)
                if (lib.GetEntry(i) is { IsEmpty: false, Length: > 0 }) numbers.Add(i);
        return numbers.ToList();
    }

    public static bool TryParse(string reference, out string library, out int number)
    {
        string[] parts = reference.Split('/');
        library = parts[0];
        number = 0;
        return parts.Length == 2 && library.Length > 0 && int.TryParse(parts[1], out number) && number >= 0;
    }

    public Image32? Get(string reference) => TryParse(reference, out string library, out int number) ? Get(library, number) : null;

    public Image32? Get(string library, int number)
    {
        if (_cache.TryGetValue((library, number), out var known)) return known;
        Image32? image = null;
        try
        {
            if (_loose.TryGetValue(library, out var files) && files.TryGetValue(number, out var path)) image = ImageReader.Read(path);
            else if (Open(library) is { } lib && number < lib.Count && lib.GetEntry(number) is { IsEmpty: false, Length: > 0 } entry)
                image = new Image32 { Width = entry.Width, Height = entry.Height, Pixels = LibFile.Unpack(lib.GetRaw(number)), HasAlphaInfo = true };
        }
        catch (Exception error) when (error is UserException or IOException or UnauthorizedAccessException or InvalidDataException) { }

        _cachedBytes += image?.Pixels.Length ?? 0;
        if (_cachedBytes > 256L * 1024 * 1024)
        {
            _cache.Clear();
            _cachedBytes = image?.Pixels.Length ?? 0;
        }
        _cache[(library, number)] = image;
        return image;
    }

    /// <summary>脚本里写的图客户端找不找得到。找得到或者没法查时返回 null。</summary>
    public string? Missing(string reference)
    {
        if (!TryParse(reference, out string library, out int number)) return null;
        if (!ClientNames.ContainsKey(library)) return $"客户端没有叫 {library} 的图库，这张图不会显示";
        if (_loose.TryGetValue(library, out var files) && files.ContainsKey(number)) return null;
        if (DataFolder.Length == 0 || Open(library) == null) return null;
        return Get(library, number) == null ? $"图库 {library} 里没有 {number} 号图" : null;
    }

    /// <summary>新图放进图片文件夹时用的编号：接在已有的后面。</summary>
    public int NextNumber(string library) => Math.Max(Numbers(library).LastOrDefault(-1), Open(library)?.Count - 1 ?? -1) + 1;

    /// <summary>把一张 PNG 按「图库名\编号.png」抄进图片文件夹，返回脚本里的写法。</summary>
    public string AddPicture(string source, string folder, string library, int number)
    {
        var image = ImageReader.Read(source);
        if (image.Width > 1280 || image.Height > 960) throw new UserException($"这张图 {image.Width}×{image.Height}，比最大的窗口还大");
        string target = Path.Combine(folder, library, number.ToString("000000") + Path.GetExtension(source).ToLowerInvariant());
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target, false);
        UsePictures(folder);
        return $"{library}/{number}";
    }

    private void Reset()
    {
        foreach (var library in _open.Values) library?.Dispose();
        _open.Clear();
        _cache.Clear();
        _cachedBytes = 0;
    }

    public void Dispose() => Reset();
}
