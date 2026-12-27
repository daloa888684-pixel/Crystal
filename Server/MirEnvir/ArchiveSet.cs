using System.Security.Cryptography;
using System.Text.Json;

namespace Server.MirEnvir;

// 在本轮修改第一个文件之前固定上一批的所有来源。备份线程只接触冻结的数据。
internal sealed class ArchiveSet(DateTime stamp) : IDisposable
{
    private const string Inventory = "存档清单.json";
    private sealed record Item(string Relative, long Bytes, string SHA256);
    private sealed record Manifest(int Format, string DirectoryName, Item[] Files);
    private readonly List<(string Relative, byte[] Data)> sources = new();
    internal DateTime Stamp { get; } = stamp;

    internal static ArchiveSet Capture(DateTime now)
    {
        if (!File.Exists(Envir.AccountPath)) return null;
        var batch = new ArchiveSet(now);
        try
        {
            batch.Freeze(Envir.AccountPath);
            batch.Freeze(Envir.DatabasePath);
            batch.AddFiles(".", DurableStore.KnownSidecar);
            batch.AddFiles(Settings.GuildPath, name => DurableStore.Numbered(name, ".mgd"));
            batch.AddFiles(Settings.ConquestsPath, name =>
                DurableStore.Numbered(name, ".mcd") || DurableStore.Numbered(name, ".script-war.json"));
            batch.AddFiles(Settings.GoodsPath, name => DurableStore.Numbered(name, ".msd"));
            batch.CheckRoster();
            return batch;
        }
        catch { batch.Dispose(); throw; }
    }

    private void CheckRoster()
    {
        // 依据冻结的账号头检查旧的行会编号，不能使用正在重排的新列表。
        using var archive = new BinaryReader(new MemoryStream(sources[0].Data, false));
        int version = archive.ReadInt32();
        DurableStore.CheckVersion(version, archive.ReadInt32());
        archive.BaseStream.Position = version > 98 ? 28 : 24;
        int count = archive.ReadInt32();
        if (count < 0) throw new InvalidDataException("行会数量不正确");
        var paths = sources.Select(pair => pair.Relative).ToHashSet(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            string relative = Path.GetRelativePath(".", Path.Combine(Settings.GuildPath, i + ".mgd"));
            if (!paths.Contains(relative)) throw new InvalidDataException($"缺少同批行会文件 {relative}");
        }
    }

    private void AddFiles(string path, Func<string, bool> include)
    {
        if (!Directory.Exists(path)) return;
        BackupRotation.CheckLocation(path);
        foreach (var file in Directory.EnumerateFiles(path))
            if (include(Path.GetFileName(file))) Freeze(file);
    }

    private void Freeze(string path)
    {
        string relative = Path.GetRelativePath(".", path);
        if (Path.IsPathRooted(relative) || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException($"存档路径不在当前区内或是链接 {path}");
        // Windows 在原子替换目标时也可能被本进程的读取句柄挡住。不要把句柄带给后台任务。
        sources.Add((relative, File.ReadAllBytes(path)));
    }

    public void Dispose() => sources.Clear();

    internal string Publish()
    {
        string parent = Envir.AccountsBackUpPath;
        BackupRotation.CheckLocation(parent);
        Directory.CreateDirectory(parent);
        string target = BackupRotation.NewPath(true, Stamp);
        string staging = Path.Combine(parent, ".building-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        var files = new List<Item>();
        var created = new List<string>();
        try
        {
            foreach (var (relative, bytes) in sources)
            {
                string path = Path.Combine(staging, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using var output = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                created.Add(path);
                output.Write(bytes);
                output.Flush(true);
                if (output.Length != bytes.Length) throw new IOException($"存档备份长度不符 {relative}");
                output.Position = 0;
                var digest = SHA256.HashData(output);
                if (!digest.AsSpan().SequenceEqual(SHA256.HashData(bytes))) throw new IOException($"存档备份校验失败 {relative}");
                files.Add(new Item(relative, output.Length, Convert.ToHexString(digest)));
            }
            string inventory = Path.Combine(staging, Inventory);
            var manifest = new Manifest(1, Path.GetFileName(target), files.ToArray());
            DurableStore.Write(inventory, writer => writer.Write(JsonSerializer.SerializeToUtf8Bytes(manifest)), overwrite: false);
            created.Add(inventory);
            Directory.Move(staging, target);
            return target;
        }
        catch
        {
            try
            {
                foreach (string path in created) File.Delete(path);
                RemoveEmptyFolders(staging);
            }
            catch (Exception cleanup) { RuntimeGuard.Report("清理本次未完成的自动备份 " + staging, cleanup); }
            throw;
        }
    }

    private static void RemoveEmptyFolders(string directory)
    {
        foreach (string child in Directory.EnumerateDirectories(directory))
        {
            BackupRotation.CheckLocation(child);
            RemoveEmptyFolders(child);
        }
        Directory.Delete(directory, false);
    }

    // 只轮换引擎生成且内容没有变化的目录。清单仅供比对，不将其中的路径用于删除。
    internal static bool Unchanged(string directory, bool remove)
    {
        BackupRotation.CheckLocation(directory);
        string path = Path.Combine(directory, Inventory);
        if (!File.Exists(path) || IsProtected(path)) return false;
        Manifest manifest;
        try { manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(path)); }
        catch (JsonException) { return false; }
        if (manifest?.Format != 1 || manifest.DirectoryName != Path.GetFileName(directory) || manifest.Files == null) return false;
        var saved = new Dictionary<string, Item>(StringComparer.Ordinal);
        foreach (var item in manifest.Files)
            if (item?.Relative == null || !Managed(item.Relative) || !saved.TryAdd(item.Relative, item)) return false;
        if (!saved.ContainsKey(Path.GetFileName(Envir.AccountPath))) return false;
        var files = new List<string>();
        var folders = new Queue<string>();
        folders.Enqueue(directory);
        while (folders.TryDequeue(out string folder))
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
            {
                if (IsProtected(entry)) return false;
                string relative = Path.GetRelativePath(directory, entry);
                if (Directory.Exists(entry))
                {
                    if (!saved.Keys.Any(key => key.StartsWith(relative + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
                        return false;
                    folders.Enqueue(entry);
                    continue;
                }
                if (relative == Inventory) continue;
                if (!saved.Remove(relative, out var item)) return false;
                using var stream = File.OpenRead(entry);
                if (stream.Length != item.Bytes || Convert.ToHexString(SHA256.HashData(stream)) != item.SHA256) return false;
                files.Add(entry);
            }
        }
        if (saved.Count != 0) return false;
        if (!remove) return true;
        foreach (string file in files) File.Delete(file);
        File.Delete(path);
        RemoveEmptyFolders(directory);
        return true;
    }

    private static bool Managed(string relative)
    {
        string parent = Path.GetDirectoryName(relative);
        if (parent == "") return relative == Path.GetFileName(Envir.AccountPath) ||
            relative == Path.GetFileName(Envir.DatabasePath) || DurableStore.KnownSidecar(relative);
        if (parent == Path.GetRelativePath(".", Settings.GuildPath)) return DurableStore.Numbered(relative, ".mgd");
        if (parent == Path.GetRelativePath(".", Settings.ConquestsPath))
            return DurableStore.Numbered(relative, ".mcd") || DurableStore.Numbered(relative, ".script-war.json");
        return parent == Path.GetRelativePath(".", Settings.GoodsPath) && DurableStore.Numbered(relative, ".msd");
    }

    private static bool IsProtected(string path) =>
        (File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.ReadOnly)) != 0;
}
