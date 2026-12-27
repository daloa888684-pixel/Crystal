// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace StatTool;

/// <summary>找服务端文件夹，看它开着没有。</summary>
public static class ServerFolder
{
    /// <summary>选的可以是服务端文件夹，也可以是它里面的文件夹。</summary>
    public static string Find(string path)
    {
        path = path.Trim().Trim('"');
        if (path.Length == 0 || !Directory.Exists(path)) throw new UserException("找不到这个文件夹：" + path);
        path = Path.GetFullPath(path);
        for (string? up = path; up != null; up = Path.GetDirectoryName(up))
            if (File.Exists(Path.Combine(up, EngineHost.Database))) return up;
        var inside = Directory.EnumerateDirectories(path).Where(d => File.Exists(Path.Combine(d, EngineHost.Database))).Take(2).ToList();
        if (inside.Count == 1) return inside[0];
        throw new UserException("这个文件夹里没有 Server.MirDB。请选服务端程序所在的文件夹（里面有 Configs 和 Server.MirDB）。");
    }

    /// <summary>选的文件夹在别的服务端里面时，说清楚实际打开的是哪一个。选的就是它，或者它的 Envir、Configs，返回空。</summary>
    public static string Elsewhere(string picked, string server)
    {
        string inside = Path.GetRelativePath(server, Path.GetFullPath(picked.Trim().Trim('"'))).Replace('\\', '/');
        if (inside == "." || inside.Split('/')[0].ToUpperInvariant() is "ENVIR" or "CONFIGS") return "";
        return $"你选的文件夹里没有 Server.MirDB，打开的是{(inside.StartsWith("..") ? "它里面" : "它外面")}的这个服务端：\n{server}\n\n看清楚是不是你要改的那个。";
    }

    /// <summary>占住 M2 开服时占的那把锁。占着的时候 M2 打不开这个服务端，M2 开着的时候这里占不到。</summary>
    public static IDisposable Hold(string server)
    {
        try { return global::Server.ServerInstallLease.Acquire(server); }
        catch (InvalidOperationException) { throw new UserException(Open); }
    }

    private const string Open = "这个服务端正开着，没有写。\n服务端关的时候会把它内存里的旧数据存回去，把这次改的盖掉。先把服务端（M2）关了再来。";

    /// <summary>这个文件夹里的程序正开着没有，或者别处的 M2 正开着它。看不到路径、但是名字一样的，也当作开着。</summary>
    public static bool IsRunning(string server)
    {
        try { Hold(server).Dispose(); }
        catch (UserException) { return true; }
        string home = Path.GetFullPath(server).TrimEnd('\\', '/');
        var names = Directory.EnumerateFiles(home, "*.exe").Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
            using (process)
            {
                if (process.Id == Environment.ProcessId) continue;
                string? path = null, name = null;
                try { name = process.ProcessName; path = process.MainModule?.FileName; }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { }
                if (path == Environment.ProcessPath) continue;
                if (path != null ? home.Equals(Path.GetDirectoryName(path)?.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase) : name != null && names.Contains(name)) return true;
            }
        return false;
    }

    public static void MustBeClosed(string server)
    {
        if (IsRunning(server)) throw new UserException(Open);
    }
}

/// <summary>一次备份。Before 是空的表示那时候还没有这个文件。</summary>
public sealed record BackupFile(string Name, string? Before, string? After);
public sealed record Backup(DateTime Time, string Title, List<BackupFile> Files)
{
    [System.Text.Json.Serialization.JsonIgnore] public string Folder { get; init; } = "";
    /// <summary>写之前先记「正在写」，全部写完再去掉。打开时还是「正在写」，就是上次写到一半断了。</summary>
    public string State { get; init; } = "";
}

/// <summary>写文件：先备份，再一个个换。中途出错就全部换回来。</summary>
public static class Store
{
    public const string FolderName = "数值表工具备份";
    private const string ListName = "清单.json";
    private static readonly string[] Allowed = [EngineHost.Database, "Configs/" + ExpFile.Name];
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string HashOf(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static string PathOf(string server, string name) => Allowed.Contains(name) ? Path.Combine([server, .. name.Split('/')]) : throw new UserException("清单里的文件不对：" + name);

    private static byte[]? Now(string server, string name) => PathOf(server, name) is var path && File.Exists(path) ? EngineHost.ReadShared(path) : null;

    public static List<Backup> List(string server)
    {
        var list = new List<Backup>();
        string root = Path.Combine(server, FolderName);
        if (!Directory.Exists(root)) return list;
        foreach (string folder in Directory.EnumerateDirectories(root))
            try
            {
                string path = Path.Combine(folder, ListName);
                if (File.Exists(path) && JsonSerializer.Deserialize<Backup>(File.ReadAllText(path)) is { Files: not null } backup) list.Add(backup with { Folder = folder });
            }
            catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { }
        return list.OrderByDescending(b => b.Time).ThenByDescending(b => b.Folder, StringComparer.Ordinal).ToList();
    }

    /// <summary>最近一次是不是写到一半断了：清单还是「正在写」，而且有的文件换了、有的没换。</summary>
    public static Backup? Unfinished(string server)
    {
        if (List(server).FirstOrDefault() is not { State: Writing } last) return null;
        int left = ChangedSince(server, last).Count;
        return left > 0 && left < last.Files.Count ? last : null;
    }

    /// <summary>用户说不退，以后不再问。</summary>
    public static void Settle(Backup backup) => Mark(backup, "用户说不退");

    private const string Writing = "正在写";

    private static void Mark(Backup backup, string state)
    {
        try { Put(Path.Combine(backup.Folder, ListName), JsonSerializer.SerializeToUtf8Bytes(backup with { State = state }, Json)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // 记不上也没关系，打开时还会看文件本身换全了没有
    }

    /// <summary>那次改完以后又被动过的文件。</summary>
    public static List<string> ChangedSince(string server, Backup backup) =>
        backup.Files.Where(f => (Now(server, f.Name) is { } bytes ? HashOf(bytes) : null) != f.After).Select(f => f.Name).ToList();

    /// <summary>退回到那次改之前。退回本身也备份，所以退错了还能再退。</summary>
    public static Backup Undo(string server, Backup backup)
    {
        var files = new Dictionary<string, byte[]?>();
        foreach (var file in backup.Files)
        {
            byte[]? bytes = null;
            if (file.Before != null)
            {
                string path = Path.Combine([backup.Folder, .. file.Name.Split('/')]);
                if (!File.Exists(path) || HashOf(bytes = File.ReadAllBytes(path)) != file.Before) throw new UserException($"备份里的 {file.Name} 不见了或者被改过，没有退回。");
            }
            files[file.Name] = bytes;
        }
        return Write(server, $"退回 {backup.Time:MM-dd HH:mm:ss} 的「{backup.Title}」", files);
    }

    /// <summary>expected 是读的时候的样子，写之前再看一眼有没有被别人动过。</summary>
    public static Backup Write(string server, string title, Dictionary<string, byte[]?> files, IReadOnlyDictionary<string, byte[]>? expected = null)
    {
        ServerFolder.MustBeClosed(server);
        var before = files.Keys.ToDictionary(name => name, name => Now(server, name));
        if (expected != null)
            foreach (var (name, bytes) in expected)
                if (files.ContainsKey(name) && !(before[name] ?? []).AsSpan().SequenceEqual(bytes)) throw new UserException($"{name} 刚刚被别的程序改过，没有写。重新来一次。");

        var time = DateTime.Now;
        string folder = Path.Combine(server, FolderName, time.ToString("yyyy-MM-dd HH.mm.ss"));
        for (int n = 2; Directory.Exists(folder); n++) folder = Path.Combine(server, FolderName, $"{time:yyyy-MM-dd HH.mm.ss} ({n})");
        var backup = new Backup(time, title, files.Select(f => new BackupFile(f.Key, before[f.Key] is { } old ? HashOf(old) : null, f.Value == null ? null : HashOf(f.Value))).ToList()) { Folder = folder, State = Writing };
        try
        {
            Directory.CreateDirectory(folder);
            foreach (var (name, old) in before)
            {
                if (old == null) continue;
                string copy = Path.Combine([folder, .. name.Split('/')]);
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.WriteAllBytes(copy, old);
                if (HashOf(File.ReadAllBytes(copy)) != HashOf(old)) throw new IOException("备份写完读出来不一样");
            }
            File.WriteAllText(Path.Combine(folder, ListName), JsonSerializer.Serialize(backup, Json));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new UserException("备份没做成，所以没有写：" + error.Message); }

        var done = new List<string>();
        try
        {
            foreach (var (name, bytes) in files)
            {
                done.Add(name);
                Put(PathOf(server, name), bytes);
                if (!(Now(server, name) ?? []).AsSpan().SequenceEqual(bytes ?? [])) throw new IOException("写完读出来不一样");
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or UserException)
        {
            var stuck = new List<string>();
            foreach (string name in done)
                try { if (!(Now(server, name) ?? []).AsSpan().SequenceEqual(before[name] ?? [])) Put(PathOf(server, name), before[name]); }
                catch (Exception again) when (again is IOException or UnauthorizedAccessException or UserException) { stuck.Add(name); }
            if (stuck.Count == 0) Mark(backup, "没写成，换回来了");
            throw new UserException($"{done[^1]} 写不进去：{error.Message}\n" + (stuck.Count == 0 ? "已经写的都换回来了，等于没改。" : $"这几个没换回来，备份在 {folder}：{string.Join("、", stuck)}"));
        }
        Mark(backup, "");
        return backup with { State = "" };
    }

    /// <summary>先写到旁边的临时文件，再一下子换过去，中途断电也不会只剩半个文件。</summary>
    private static void Put(string path, byte[]? bytes)
    {
        if (bytes == null) { File.Delete(path); return; }
        string pending = Path.Combine(Path.GetDirectoryName(path)!, "~数值表工具" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllBytes(pending, bytes);
            File.Move(pending, path, true);
        }
        finally { if (File.Exists(pending)) File.Delete(pending); }
    }
}
