using System.Security.Cryptography;
using System.Text.Json;

namespace UiSkinPackage;

internal static class SkinInstall
{
    private sealed record Stamp(long Length, string Sha256);
    private sealed record Change(string Key, Stamp? Before, Stamp? After);
    private sealed record Batch(string Name, Change[] Changes);
    private const string Ready = "回退清单.json", Pending = "准备清单.json";

    private static Stamp? Mark(byte[]? data) => data == null ? null :
        new(data.LongLength, Convert.ToHexString(SHA256.HashData(data)));

    private static byte[]? Read(string root, string key, ref int remaining)
    {
        string path = SkinPaths.Inside(root, key);
        if (Directory.Exists(path)) throw new IOException($"文件位置已有同名目录「{path}」。");
        if (!File.Exists(path)) return null;
        using var stream = File.OpenRead(path);
        if (stream.Length > remaining || stream.Length > 16 * 1024 * 1024)
            throw new InvalidDataException($"原文件过大，未替换「{path}」。");
        byte[] data = new byte[(int)stream.Length];
        stream.ReadExactly(data);
        remaining -= data.Length;
        return data;
    }

    private static void WriteNew(string path, byte[] data)
    {
        Directory.CreateDirectory(SkinPaths.Plain(Path.GetDirectoryName(path)!));
        bool created = false;
        try
        {
            using var stream = new FileStream(SkinPaths.Plain(path), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            created = true;
            stream.Write(data);
            stream.Flush(true);
        }
        catch
        {
            if (created) File.Delete(SkinPaths.Plain(path));
            throw;
        }
    }

    private static void Replace(string root, string key, byte[]? current, byte[]? desired)
    {
        int limit = SkinFiles.MaximumTotal;
        string path = SkinPaths.Inside(root, key);
        if (Mark(Read(root, key, ref limit)) != Mark(current))
            throw new IOException($"文件已改动，停止替换「{path}」。");
        if (desired == null)
        {
            if (current != null) File.Delete(path);
            return;
        }
        string temp = Path.Combine(Path.GetDirectoryName(path)!, $".界面-{Guid.NewGuid():N}.tmp");
        WriteNew(temp, desired);
        try { File.Move(temp, SkinPaths.Inside(root, key), overwrite: current != null); }
        finally { if (File.Exists(temp)) File.Delete(SkinPaths.Plain(temp)); }
    }

    private sealed record Edit(string Key, byte[]? Old, byte[]? New);

    private static void Commit(string root, List<Edit> changes, string journal, string final)
    {
        int written = 0;
        try
        {
            foreach (var edit in changes)
            {
                Replace(root, edit.Key, edit.Old, edit.New);
                written++;
            }
            File.Move(journal, final);
        }
        catch (Exception failure)
        {
            var errors = new List<Exception> { failure };
            for (int i = written - 1; i >= 0; i--)
            {
                var edit = changes[i];
                try { Replace(root, edit.Key, edit.New, edit.Old); }
                catch (Exception error) { errors.Add(error); }
            }
            if (errors.Count > 1)
                throw new AggregateException($"恢复未完成，请按清单核对原文件「{journal}」。", errors);
            throw;
        }
    }

    private static string Backups(string client, string name) =>
        SkinPaths.Plain(Path.Combine(client, "界面回退", SkinPaths.Name(name)));

    private static FileStream Lock(string store)
    {
        Directory.CreateDirectory(store);
        string path = SkinPaths.Plain(Path.Combine(store, "安装中.lock"));
        try
        {
            // 断电可能留下文件，是否占用由独占句柄决定。
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite,
                FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException error) when ((error.HResult & 0xffff) is 32 or 33)
        {
            throw new InvalidOperationException("另一个界面包工具正在安装或退回这套界面，请等它完成后再试。", error);
        }
    }

    private static string? Latest(string store, string kind) =>
        Directory.EnumerateDirectories(store).OrderDescending(StringComparer.Ordinal)
            .Select(dir => SkinPaths.Plain(Path.Combine(dir, kind))).FirstOrDefault(File.Exists);

    private static void DiscardUnneeded(string batch, List<string> created)
    {
        foreach (string file in created.AsEnumerable().Reverse()) File.Delete(SkinPaths.Plain(file));
        if (!Directory.Exists(batch)) return;
        foreach (string dir in new[] { "图", "布局", "启动" }.Select(name => SkinPaths.Plain(Path.Combine(batch, name))))
            if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        if (!Directory.EnumerateFileSystemEntries(batch).Any()) Directory.Delete(batch);
    }

    public static string Apply(SkinPackage package, string client)
    {
        client = SkinPaths.Folder(client);
        string target = SkinPaths.Plain(Path.Combine(client, "界面", package.Name));
        string store = Backups(client, package.Name);
        using var busy = Lock(store);
        if (Latest(store, Pending) != null)
            throw new InvalidOperationException("上次安装中断，请先用「退回上次安装」恢复，再装新包。");
        var changes = new List<Edit>();
        int remaining = SkinFiles.MaximumTotal;
        // 同名整套替换。上一套独有的界面文件也要退下，不能让旧图遮住本应使用的自带图。
        var keys = SkinPaths.Members(target).Select(p => p.Key).Union(package.Files.Keys, StringComparer.OrdinalIgnoreCase);
        foreach (string key in keys)
        {
            byte[]? old = Read(target, key, ref remaining);
            byte[]? next = package.Files.GetValueOrDefault(key);
            if (old != null && next != null && old.AsSpan().SequenceEqual(next)) continue;
            changes.Add(new(key, old, next));
        }
        if (changes.Count == 0) return "这套界面已经是这一版，没有替换文件。";

        string batch = Path.Combine(store, $"{DateTime.UtcNow:yyyyMMddHHmmssfffffff}-{Guid.NewGuid():N}");
        var record = new Batch(package.Name, changes.Select(c => new Change(c.Key, Mark(c.Old), Mark(c.New))).ToArray());
        byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(record, new JsonSerializerOptions { WriteIndented = true });
        if (record.Changes.Length > 4096 || manifest.Length > 2 * 1024 * 1024)
            throw new InvalidDataException("回退清单过大，尚未开始安装。");

        var created = new List<string>();
        void Save(string path, byte[] data)
        {
            WriteNew(path, data);
            created.Add(path);
        }
        try
        {
            foreach (var edit in changes)
                if (edit.Old != null) Save(SkinPaths.Inside(batch, edit.Key), edit.Old);
            string journal = Path.Combine(batch, Pending);
            // 有了准备清单就当作装到一半，所以先写好临时文件，落盘后再改名。写到一半断电不会留下读不懂的清单。
            string draft = journal + ".tmp";
            Save(draft, manifest);
            File.Move(draft, journal);
            created.Add(journal);
            Commit(target, changes, journal, Path.Combine(batch, Ready));
        }
        catch (AggregateException) { throw; } // 未全部还原时保留清单和原件，供下次恢复。
        catch
        {
            DiscardUnneeded(batch, created);
            throw;
        }
        return $"已安装「{package.Name}」，共变更 {changes.Count} 份。回退清单在 {batch}。";
    }

    public static string Undo(string client, string name)
    {
        client = SkinPaths.Folder(client);
        string store = Backups(client, name);
        string target = SkinPaths.Plain(Path.Combine(client, "界面", name));
        if (!Directory.Exists(store)) throw new InvalidOperationException("这套界面没有可退回的安装记录。");
        using var busy = Lock(store);
        string? pending = Latest(store, Pending);
        string? journal = pending ?? Latest(store, Ready);
        if (journal == null) throw new InvalidOperationException("这套界面没有可退回的安装记录。");
        string batch = Path.GetDirectoryName(journal)!;
        using var stream = File.OpenRead(journal);
        if (stream.Length > 2 * 1024 * 1024) throw new InvalidDataException("回退清单过大。");
        var record = JsonSerializer.Deserialize<Batch>(stream);
        stream.Close();
        if (record?.Name != name || record.Changes is not { Length: > 0 and <= 4096 })
            throw new InvalidDataException("回退清单与套名不符。");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int original = SkinFiles.MaximumTotal, present = SkinFiles.MaximumTotal;
        var changes = new List<Edit>();
        foreach (var change in record.Changes)
        {
            if (!seen.Add(change.Key) || change.Before == null && change.After == null)
                throw new InvalidDataException("回退清单有重复或空项。");
            byte[]? old = Read(batch, change.Key, ref original);
            byte[]? current = Read(target, change.Key, ref present);
            if (pending != null && Mark(old) == change.Before && Mark(current) == change.Before) continue;
            if (Mark(old) != change.Before || Mark(current) != change.After)
                throw new InvalidDataException($"安装后文件或备份有改动，请先保留自己的修改「{change.Key}」。");
            changes.Add(new(change.Key, current, old));
        }
        string active = Path.Combine(batch, Pending);
        if (pending == null) File.Move(journal, active);
        Commit(target, changes, active, Path.Combine(batch, "已退回.json"));
        return $"已退回「{name}」上次安装前的文件，共 {changes.Count} 份。";
    }
}
