using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.WorldMerge;

public sealed record MergeRequest(string Main, string Secondary, string Output, string Suffix);
public sealed record MergePreview(MergeRequest Request, MergeReport Report, string MainFingerprint, string SecondaryFingerprint);

public static class ZoneMergeTool
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private const string AccountFile = "Server.MirADB";
    private const string WorldFile = "Server.MirDB";

    public static MergePreview Preflight(MergeRequest request)
    {
        var inputs = Resolve(request);
        var main = Inventory(inputs.Main);
        var secondary = Inventory(inputs.Secondary);
        using var context = new ReadContext();
        var (a, b, merger) = ReadPair(inputs.Main, inputs.Secondary, inputs.Suffix, main, secondary);
        Sidecars.Apply(inputs.Main, inputs.Secondary, null, a, b, merger);
        if (Fingerprint(Inventory(inputs.Main)) != Fingerprint(main) ||
            Fingerprint(Inventory(inputs.Secondary)) != Fingerprint(secondary))
            throw new IOException("预检时输入文件发生变化，请使用完整停服备份。");
        return new(inputs, merger.Report, Fingerprint(main), Fingerprint(secondary));
    }

    public static MergeReport Merge(MergePreview preview)
    {
        var inputs = Resolve(preview.Request);
        var main = Inventory(inputs.Main);
        var secondary = Inventory(inputs.Secondary);
        if (Fingerprint(main) != preview.MainFingerprint || Fingerprint(secondary) != preview.SecondaryFingerprint)
            throw new IOException("预检后备份内容发生变化，必须重新预检。");

        CheckSpace(inputs, main, secondary);
        string backupRoot = inputs.Output + "-合区备份-" + Guid.NewGuid().ToString("N")[..10];
        string aPath = Path.Combine(backupRoot, "主区");
        string bPath = Path.Combine(backupRoot, "副区");
        Copy(inputs.Main, aPath, main);
        Copy(inputs.Secondary, bPath, secondary);
        if (Fingerprint(Inventory(aPath)) != preview.MainFingerprint ||
            Fingerprint(Inventory(bPath)) != preview.SecondaryFingerprint ||
            Fingerprint(Inventory(inputs.Main)) != preview.MainFingerprint ||
            Fingerprint(Inventory(inputs.Secondary)) != preview.SecondaryFingerprint)
            throw new IOException("完整备份校验失败。输入与输出未被覆盖。");
        File.WriteAllText(Path.Combine(backupRoot, "SHA256.json"), JsonSerializer.Serialize(new { Main = main, Secondary = secondary }, Json));

        using var context = new ReadContext();
        var (a, b, merger) = ReadPair(aPath, bPath, inputs.Suffix, main, secondary);
        string staging = inputs.Output + "-合区暂存-" + Guid.NewGuid().ToString("N")[..10];
        Copy(aPath, staging, main, path => !IsRewritten(path));
        a.Write(staging);
        Sidecars.Apply(aPath, bPath, staging, a, b, merger);
        string secondaryArchive = "副区存档-" + Guid.NewGuid().ToString("N")[..10];
        Copy(bPath, Path.Combine(staging, "合区留档", secondaryArchive), secondary,
            path => ArchiveSecondary(path, main, secondary));
        var loaded = ZoneData.Read(staging);
        if (!ZoneMerge.CountRecords(a).SequenceEqual(ZoneMerge.CountRecords(loaded)))
            throw new InvalidDataException("写入后回读数据不一致，结果保留在暂存目录。");
        File.WriteAllText(Path.Combine(staging, "合区报告.json"),
            JsonSerializer.Serialize(new { Backup = backupRoot, SecondaryArchive = secondaryArchive, merger.Report }, Json));
        Directory.Move(staging, inputs.Output);
        return merger.Report;
    }

    private static (ZoneData Main, ZoneData Secondary, ZoneMerge Merge) ReadPair(string main, string secondary,
        string suffix, Dictionary<string, string> a, Dictionary<string, string> b)
    {
        string currencies = Path.Combine("Configs", "Currencies.ini");
        if (a.GetValueOrDefault(currencies) != b.GetValueOrDefault(currencies))
            throw new InvalidDataException($"两区的 {currencies} 不一致。请使用同一底板及币种配置。");
        if (!a.ContainsKey(AccountFile) || !b.ContainsKey(AccountFile) || !a.ContainsKey(WorldFile) || !b.ContainsKey(WorldFile))
            throw new InvalidDataException("两个输入都必须含 Server.MirADB 与 Server.MirDB。");
        if (a.Keys.Any(IsIncomplete) || b.Keys.Any(IsIncomplete))
            throw new InvalidDataException("输入含未完成的临时存档，请先在原区恢复并正常停服，再重新制作备份。");
        ZoneData left = ZoneData.Read(main);
        ZoneData right = ZoneData.Read(secondary);
        if (left.WorldTemplate != right.WorldTemplate)
            throw new InvalidDataException($"两区的 {WorldFile} 不一致。请使用同一底板及币种配置。");
        CheckSameZone(left, right);
        return (left, right, new ZoneMerge(left, right, suffix));
    }

    // 账号的创建时间在合区、改名、改密码后都不变，副区过半账号已在主区时按同一个区处理。
    private static void CheckSameZone(ZoneData main, ZoneData secondary)
    {
        static (long, string) Origin(AccountInfo account) => (account.CreationDate.Ticks, account.CreationIP);
        var known = main.Accounts.Where(account => account.CreationDate.Ticks != 0).Select(Origin).ToHashSet();
        int repeated = secondary.Accounts.Count(account => known.Contains(Origin(account)));
        if (repeated * 2 > secondary.Accounts.Count)
            throw new InvalidDataException($"副区 {secondary.Accounts.Count} 个账号中有 {repeated} 个已在主区里。" +
                "这份副区可能已经合过，或者选成了同一个区的两份备份，再合会让角色和物品多出一份。");
    }

    private static bool IsIncomplete(string path)
    {
        string name = Path.GetFileName(path);
        return new[] { "Server.MirADBn", "Server.MirADBo", "Server.MirADB.pending", ".mgdn", ".mgdo", ".mcdn", ".mcdo", ".msdn", ".msdo" }
            .Any(ext => name.EndsWith(ext, StringComparison.OrdinalIgnoreCase));
    }

    private static bool ArchiveSecondary(string path, Dictionary<string, string> main, Dictionary<string, string> secondary) =>
        IsRewritten(path) || Sidecars.IsManaged(path) || !main.TryGetValue(path, out string digest) || digest != secondary[path];

    private static void CheckSpace(MergeRequest request, Dictionary<string, string> main, Dictionary<string, string> secondary)
    {
        string volume = Path.GetPathRoot(request.Output);
        if (volume.StartsWith(@"\\", StringComparison.Ordinal)) return;
        var drive = new DriveInfo(volume);
        long mainSize = main.Keys.Sum(path => new FileInfo(Path.Combine(request.Main, path)).Length);
        long secondarySize = secondary.Keys.Sum(path => new FileInfo(Path.Combine(request.Secondary, path)).Length);
        long archiveSize = secondary.Keys.Where(path => ArchiveSecondary(path, main, secondary))
            .Sum(path => new FileInfo(Path.Combine(request.Secondary, path)).Length);
        long dataSize = secondary.Keys.Where(IsRewritten)
            .Sum(path => new FileInfo(Path.Combine(request.Secondary, path)).Length);
        long required = checked(mainSize + secondarySize + mainSize + archiveSize + dataSize);
        if (drive.AvailableFreeSpace < required)
            throw new IOException($"输出卷剩余空间不足以写入两份完整备份和结果。约需 {Math.Ceiling(required / 1048576d)} MiB。");
    }

    private static bool IsRewritten(string path)
    {
        if (Paths.Equals(path, AccountFile) || Sidecars.IsRecycleProfile(path)) return true;
        string ext = Path.GetExtension(path);
        string directory = Path.GetDirectoryName(path);
        return Paths.Equals(ext, ".mgd") && Paths.Equals(directory, "Guilds") ||
            Paths.Equals(ext, ".mcd") && Paths.Equals(directory, "Conquests") ||
            Paths.Equals(ext, ".msd") && Paths.Equals(directory, Path.Combine("Envir", "Goods"));
    }

    private static MergeRequest Resolve(MergeRequest request)
    {
        var result = request with
        {
            Main = FullPath(request.Main), Secondary = FullPath(request.Secondary), Output = FullPath(request.Output)
        };
        string[] roots = { result.Main, result.Secondary, result.Output };
        for (int i = 0; i < roots.Length; i++)
            for (int j = i + 1; j < roots.Length; j++)
                if (Inside(roots[i], roots[j]) || Inside(roots[j], roots[i]))
                    throw new ArgumentException("主区、副区、输出目录须互不包含。");
        if (!Directory.Exists(result.Main) || !Directory.Exists(result.Secondary))
            throw new DirectoryNotFoundException("两份输入都须为已存在的停服备份目录。");
        if (Directory.Exists(result.Output) || File.Exists(result.Output))
            throw new IOException("输出目录须使用一个新名称。");
        foreach (string root in roots)
            for (DirectoryInfo directory = new(root); directory != null; directory = directory.Parent)
                if (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException($"合区路径不能经过目录链接 {directory.FullName}。");
        foreach (Process process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    string image = process.MainModule?.FileName;
                    if (image != null && (Inside(image, result.Main) || Inside(image, result.Secondary)))
                        throw new IOException("检测到所选输入目录中的程序正在运行，请另取停服备份。");
                }
                catch (System.ComponentModel.Win32Exception) { }
                catch (InvalidOperationException) { }
            }
        }
        return result;
    }

    private static string FullPath(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    private static bool Inside(string path, string root) => Paths.Equals(path, root) ||
        path.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static Dictionary<string, string> Inventory(string root)
    {
        var files = new Dictionary<string, string>(Paths);
        void Scan(string directory)
        {
            foreach (FileSystemInfo entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
            {
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException($"完整备份中有目录链接或文件链接 {entry.FullName}。");
                if (entry is DirectoryInfo) Scan(entry.FullName);
                else
                {
                    using var input = File.OpenRead(entry.FullName);
                    files.Add(Path.GetRelativePath(root, entry.FullName), Convert.ToHexString(SHA256.HashData(input)));
                }
            }
        }
        Scan(root);
        return files;
    }

    private static string Fingerprint(Dictionary<string, string> files) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(files.OrderBy(pair => pair.Key, Paths)))));

    public static string ValidateReportPath(MergeRequest request, string path)
    {
        string full = FullPath(path);
        if (Inside(full, FullPath(request.Main)) || Inside(full, FullPath(request.Secondary)) ||
            Inside(full, FullPath(request.Output)))
            throw new IOException("报告须保存到三个区目录以外。");
        for (DirectoryInfo directory = new(Path.GetDirectoryName(full)); directory != null; directory = directory.Parent)
            if (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("报告目录不能经过链接。");
        if (File.Exists(full) && (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("报告文件不能使用链接。");
        return full;
    }

    private static void Copy(string root, string output, Dictionary<string, string> files, Func<string, bool> include = null)
    {
        Directory.CreateDirectory(output);
        foreach (string path in files.Keys)
        {
            if (include != null && !include(path)) continue;
            string target = Path.Combine(output, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(Path.Combine(root, path), target, false);
            File.SetAttributes(target, File.GetAttributes(target) & ~FileAttributes.ReadOnly);
        }
    }

    private sealed class ReadContext : IDisposable
    {
        private readonly List<HeroInfo> heroes;
        private readonly List<BuffInfo> buffs;
        private readonly int version, custom;

        internal ReadContext()
        {
            if (Envir.Main.Running) throw new InvalidOperationException("合区须使用独立进程。");
            var builtInBuffs = BuffInfo.Load();
            Monitor.Enter(Envir.LoadLock);
            heroes = Envir.Main.HeroList;
            buffs = Envir.Main.BuffInfoList;
            version = Envir.LoadVersion;
            custom = Envir.LoadCustomVersion;
            Envir.Main.BuffInfoList = builtInBuffs;
            Envir.ReadingMergeData = true;
        }

        public void Dispose()
        {
            Envir.Main.HeroList = heroes;
            Envir.Main.BuffInfoList = buffs;
            Envir.LoadVersion = version;
            Envir.LoadCustomVersion = custom;
            Envir.ReadingMergeData = false;
            Monitor.Exit(Envir.LoadLock);
        }
    }
}
