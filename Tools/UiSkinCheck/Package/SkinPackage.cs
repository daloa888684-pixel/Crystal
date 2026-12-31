using System.IO.Compression;
using System.Text;

namespace UiSkinPackage;

internal sealed class SkinPackage
{
    public const string Extension = ".界面包";
    public string Name { get; }
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyDictionary<string, byte[]> Files => _files;
    public List<string> Issues { get; } = [];
    public int Bytes { get; private set; }
    public int Missing { get; private set; }
    public string Summary => $"{Name}　{Files.Count} 份可用，合计 {Bytes / 1048576.0:F2} MB";

    private SkinPackage(string name) => Name = SkinPaths.Name(name);

    private void Add(string key, Stream stream, long length)
    {
        var data = SkinFiles.Read(stream, key, length, SkinFiles.MaximumTotal - Bytes);
        _files.Add(key, data);
        Bytes += data.Length;
    }

    public static SkinPackage Inspect(string source)
    {
        var folder = new DirectoryInfo(SkinPaths.Folder(source));
        if (folder.Parent?.Name != "界面") throw new InvalidDataException("请选择「界面」下的一套界面文件夹。");
        var pack = new SkinPackage(folder.Name);
        foreach (var (key, path) in SkinPaths.Members(folder.FullName, name => pack.Issues.Add($"不收录　{name}")))
        {
            try
            {
                using var input = File.OpenRead(path);
                if (input.Length > SkinFiles.MaximumTotal - pack.Bytes && input.Length <= SkinFiles.Limit(key))
                    throw new InvalidOperationException("整套可用内容超过 192 MB，请先缩小素材。");
                pack.Add(key, input, input.Length);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
                                       UnauthorizedAccessException or FormatException or NotSupportedException)
            {
                pack.Issues.Add($"不收录　{key}　{ex.Message}");
            }
        }
        foreach (var (key, size) in SkinFiles.Pictures.OrderBy(p => p.Key))
        {
            if (pack.Files.ContainsKey(key)) continue;
            pack.Issues.Add($"缺图　{key}　{size.Width}×{size.Height}");
            pack.Missing++;
        }
        return pack;
    }

    public void Save(string output)
    {
        output = SkinPaths.Plain(output);
        if (!output.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"包名应以 {Extension} 结尾。");
        if (Files.Count == 0) throw new InvalidDataException("没有可打包的文件。");
        if (File.Exists(output)) throw new IOException("已存在同名包，请另取文件名。");
        string temp = Path.Combine(SkinPaths.Folder(Path.GetDirectoryName(output)!), $".打包-{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                using var archive = new ZipArchive(file, ZipArchiveMode.Create, false, Encoding.UTF8);
                foreach (var (key, data) in Files)
                {
                    var entry = archive.CreateEntry($"{Name}/{key}", CompressionLevel.Fastest);
                    using var stream = entry.Open();
                    stream.Write(data);
                }
            }
            File.Move(temp, output);
            created = false;
        }
        finally { if (created) File.Delete(temp); }
    }

    // 打开时整包核验，安装时使用同一份已核验的数据。压缩包不提供目标目录或安装命令。
    public static SkinPackage Open(string path)
    {
        using var input = File.OpenRead(SkinPaths.Plain(path));
        if (input.Length > SkinFiles.MaximumTotal + 2 * 1024 * 1024)
            throw new InvalidDataException("界面包过大。");
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, false, new UTF8Encoding(false, true));
        if (zip.Entries.Count is 0 or > 4096) throw new InvalidDataException("条目数不对。");
        SkinPackage? pack = null;
        foreach (var entry in zip.Entries)
        {
            string[] parts = entry.FullName.Split('/');
            int kind = (entry.ExternalAttributes >> 16) & 0xF000;
            if (parts.Length != 3 || kind is not (0 or 0x8000) || entry.IsEncrypted ||
                (entry.ExternalAttributes & (int)(FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                throw new InvalidDataException("包中只允许普通界面文件，不接受目录、链接或加密条目。");
            pack ??= new SkinPackage(parts[0]);
            string key = parts[1] + "/" + parts[2];
            if (parts[0] != pack.Name || !SkinFiles.Allowed(key) || pack.Files.ContainsKey(key))
                throw new InvalidDataException($"出现其他套名、重复项或不允许的文件「{entry.FullName}」。");
            using var stream = entry.Open();
            pack.Add(key, stream, entry.Length);
            if (Crc32(pack.Files[key]) != entry.Crc32)
                throw new InvalidDataException($"文件校验失败「{key}」。");
        }
        return pack!;
    }

    // .NET 8 的 ZipArchive 读取时不会替调用方核对内容的 CRC。
    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(index =>
    {
        uint value = (uint)index;
        for (int bit = 0; bit < 8; bit++)
            value = (value >> 1) ^ ((value & 1) != 0 ? 0xEDB88320u : 0u);
        return value;
    }).ToArray();

    private static uint Crc32(byte[] bytes)
    {
        uint value = uint.MaxValue;
        foreach (byte item in bytes) value = CrcTable[(value ^ item) & 255] ^ (value >> 8);
        return ~value;
    }
}
