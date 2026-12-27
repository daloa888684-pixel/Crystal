using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace EngineConsole;

internal sealed class ConsoleData(string root)
{
    private const string ManifestName = "SHA256.json";
    private const string AccountFile = "Server.MirADB";
    // 服务端存盘存到一半留下的标记，还在就说明账号、行会、沙城有新有旧，下次开服时引擎会照着它收拾好。
    private const string SaveMarker = AccountFile + ".pending";
    private const string RestoreNote = "控制台还原未完成.json";
    private const string DailyDateFile = "Server.MirDailyDate.txt";
    private const string BackupFolder = "控制台备份";
    private const string QuarantinePrefix = "清理暂存-";
    internal static readonly IReadOnlyList<(string Directory, string Caption)> LogCategories =
    [
        ("Server", "服务端"), ("Chat", "聊天"), ("Spawn", "刷怪"), ("Player", "玩家"), ("Debug", "调试")
    ];
    // 开区以后一起变的那些文件。账号和行会、沙城、二手货、绑定记录互相引用，要备一起备，要还一起还。
    private static readonly (string Folder, string Tail)[] RuntimeFolders =
    [
        ("Guilds", ".mgd"), ("Conquests", ".mcd"), ("Conquests", ".script-war.json"),
        ("Envir/Goods", ".msd"), ("Envir/RecyclePlayers", ".ini")
    ];
    private sealed record Entry(string Path, long Size, string SHA256);
    private sealed record Manifest(bool Full, List<Entry> Files);
    private sealed record Unfinished(string Archive, string? Rollback);

    /// <summary>上次存盘没有存完，要先正常开一次服再停。</summary>
    public bool SaveInterrupted => File.Exists(LocalPath(SaveMarker));

    /// <summary>上次还原没有换完时的提示，正常时为空。</summary>
    public string? RestoreWarning
    {
        get
        {
            if (!File.Exists(LocalPath(RestoreNote))) return null;
            var note = ReadNote();
            return note is null
                ? $"上次还原备份没有做完，文件有新有旧，先不要开服。记录 {RestoreNote} 读不出来，请重新还原一次整套备份。"
                : $"上次还原备份没有做完，文件有新有旧，先不要开服。请重新还原一次：{note.Archive}" +
                  (note.Rollback is null ? "。" : $"；想回到还原以前，就还原：{note.Rollback}。");
        }
    }

    public string ArchiveDirectory => LocalPath(BackupFolder);

    public IReadOnlyList<string> SelectBackupFiles(bool basic, bool features, bool accounts, bool world, bool runtime)
    {
        var files = new List<string>();
        if (basic) files.Add("Configs/Setup.ini");
        if (features)
            files.AddRange(RegularFiles("Configs", "*.ini").Concat(RegularFiles("Configs", "*.json"))
                .Where(file => !file.Equals("Configs/Setup.ini", StringComparison.OrdinalIgnoreCase)));
        if (accounts || runtime) files.AddRange(RunningFiles());
        if (world) files.Add("Server.MirDB");
        return files.Where(file => File.Exists(LocalPath(file))).ToArray();
    }

    private string[] RunningFiles() => RootFiles("Server.Mir*")
        .Concat(RuntimeFolders.SelectMany(group => RegularFiles(group.Folder, "*" + group.Tail)))
        .Where(IsRunningFile).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    // 存到一半留下的标记和同一批的新旧文件。平时不备份，整套还原时要一起拿走，不然开服时引擎会照着它把旧的换回来。
    private string[] SaveLeftovers() => RuntimeFolders.Select(group => group.Folder).Distinct()
        .SelectMany(folder => RegularFiles(folder, "*.*")).Concat(RootFiles("Server.Mir*")).Where(IsSaveLeftover).ToArray();

    private static bool IsSaveLeftover(string path) => path.Equals(SaveMarker, StringComparison.OrdinalIgnoreCase) ||
        Batched(path, ".tmp") is { } fresh && IsRunningFile(fresh) || Batched(path, ".old") is { } previous && IsRunningFile(previous);

    // 去掉「.32 位编号.后缀」，不是这种名字就返回空。
    private static string? Batched(string path, string tail)
    {
        int cut = path.Length - tail.Length - 33;
        return cut > 0 && path[cut] == '.' && path.EndsWith(tail, StringComparison.OrdinalIgnoreCase) &&
            Guid.TryParseExact(path.AsSpan(cut + 1, 32), "N", out _) ? path[..cut] : null;
    }

    private IEnumerable<string> RootFiles(string pattern) => Directory.EnumerateFiles(root, pattern)
        .Where(file => (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0).Select(file => Path.GetFileName(file));

    private static bool IsRunningFile(string path)
    {
        if (!path.Contains('/'))
            return path.Equals(AccountFile, StringComparison.OrdinalIgnoreCase) || path.Equals(DailyDateFile, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("Server.Mir", StringComparison.OrdinalIgnoreCase) &&
                (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".json.bak", StringComparison.OrdinalIgnoreCase)) &&
                path.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        return RuntimeFolders.Any(group => path.StartsWith(group.Folder + "/", StringComparison.OrdinalIgnoreCase) &&
            path.EndsWith(group.Tail, StringComparison.OrdinalIgnoreCase) && path.Length > group.Folder.Length + 1 + group.Tail.Length &&
            path[(group.Folder.Length + 1)..^group.Tail.Length].All(char.IsAsciiDigit));
    }

    public string CreateArchive(IReadOnlyList<string> files)
    {
        if (RestoreWarning is { } warning) throw new InvalidOperationException(warning);
        if (SaveInterrupted && files.Any(IsRunningFile))
            throw new InvalidOperationException("上次存盘没存完，现在备份会有新有旧。请先正常开一次服再停，然后备份。");
        return WriteArchive(files, false);
    }

    private string WriteArchive(IReadOnlyList<string> files, bool full)
    {
        if (files.Count == 0) throw new InvalidOperationException("选中的项目没有可备份的文件。");
        Directory.CreateDirectory(ArchiveDirectory);
        string archive = Path.Combine(ArchiveDirectory, $"备份-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.zip");
        string temporary = archive + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                var manifest = new List<Entry>(files.Count);
                foreach (string file in files)
                {
                    using var source = File.OpenRead(LocalPath(file));
                    manifest.Add(new Entry(file, source.Length, Convert.ToHexString(SHA256.HashData(source))));
                    source.Position = 0;
                    using var target = zip.CreateEntry(file, CompressionLevel.Optimal).Open();
                    source.CopyTo(target);
                }

                using var output = zip.CreateEntry(ManifestName).Open();
                JsonSerializer.Serialize(output, new Manifest(full || files.Contains(AccountFile, StringComparer.OrdinalIgnoreCase), manifest));
            }
            using (var written = new FileStream(temporary, FileMode.Open, FileAccess.ReadWrite)) written.Flush(true);
            File.Move(temporary, archive);
            return archive;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    public IReadOnlyList<string> ReadArchivePaths(string archive)
    {
        using var zip = ZipFile.OpenRead(archive);
        return ReadManifest(zip).Files.Select(file => file.Path).ToArray();
    }

    public string? RestoreArchive(string archive)
    {
        using var zip = ZipFile.OpenRead(archive);
        var (full, files) = ReadManifest(zip);
        // 上次还原没换完，只能接着还原同一份，或者退回还原以前那一份。
        bool resumed = File.Exists(LocalPath(RestoreNote));
        var unfinished = resumed ? ReadNote() : null;
        if (resumed && (unfinished is null ? !full : !SameArchive(archive, unfinished.Archive) && !SameArchive(archive, unfinished.Rollback)))
            throw new InvalidOperationException(RestoreWarning);
        if (!full && SaveInterrupted && files.Any(file => IsRunningFile(file.Path)))
            throw new InvalidOperationException("上次存盘没存完。这份备份是旧版做的，请先正常开一次服再停，然后还原。");
        RemoveRestoreTemps();
        // 整套还原时，备份之后才有的行会、二手货等文件要一起拿走，否则和还原回来的账号对不上。它们先进还原前备份。
        var names = files.Select(file => file.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string[] extras = full ? RunningFiles().Concat(SaveLeftovers()).Where(file => !names.Contains(file)).ToArray() : [];
        var changes = new List<(Entry Entry, string Target, string Temp)>();
        string? rollback = null;
        try
        {
            foreach (var file in files)
            {
                string target = LocalPath(file.Path);
                string temporary = target + "." + Guid.NewGuid().ToString("N") + ".restore";
                if (IsRunningFile(file.Path) || IsSaveLeftover(file.Path)) Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (!Directory.Exists(Path.GetDirectoryName(target))) throw new IOException($"找不到还原目录：{file.Path}");
                changes.Add((file, target, temporary));
                using (var source = zip.GetEntry(file.Path)!.Open())
                using (var destination = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                {
                    source.CopyTo(destination);
                    destination.Flush(true);
                }
                using var verified = File.OpenRead(temporary);
                if (verified.Length != file.Size || Convert.ToHexString(SHA256.HashData(verified)) != file.SHA256)
                    throw new IOException($"备份校验失败：{file.Path}");
            }

            rollback = CreateRollback(changes.Where(change => File.Exists(change.Target)).Select(change => change.Entry.Path).Concat(extras).ToArray(), full);
            if (!resumed || unfinished is null) WriteNote(new Unfinished(Path.GetFullPath(archive), rollback));
            var replaced = new List<(string Path, string Target, bool Existed)>();
            try
            {
                foreach (var change in changes)
                {
                    bool existed = File.Exists(change.Target);
                    File.Move(change.Temp, change.Target, true);
                    replaced.Add((change.Entry.Path, change.Target, existed));
                }
                foreach (string extra in extras)
                {
                    File.Delete(LocalPath(extra));
                    replaced.Add((extra, LocalPath(extra), true));
                }
            }
            catch (Exception error)
            {
                try
                {
                    using var before = rollback is null ? null : ZipFile.OpenRead(rollback);
                    foreach (var change in replaced.AsEnumerable().Reverse())
                    {
                        if (!change.Existed)
                            File.Delete(change.Target);
                        else
                            before!.GetEntry(change.Path)!.ExtractToFile(change.Target, true);
                    }
                    if (!resumed) File.Delete(LocalPath(RestoreNote));
                }
                catch (Exception rollbackError)
                {
                    throw new IOException($"还原中断，自动回滚遇到错误。还原前备份：{rollback}", new AggregateException(error, rollbackError));
                }
                throw new IOException($"还原中断，已撤回本次写入。还原前备份：{rollback}", error);
            }
            File.Delete(LocalPath(RestoreNote));
            return unfinished?.Rollback ?? rollback;
        }
        finally
        {
            foreach (var change in changes) File.Delete(change.Temp);
        }
    }

    public IReadOnlyList<string> ListOldLogs(int days, IReadOnlyCollection<string>? categories = null)
    {
        DateTime cutoff = DateTime.Today.AddDays(-days);
        return LogCategories.Where(group => categories == null || categories.Contains(group.Directory))
            .SelectMany(group => RegularFiles($"Logs/{group.Directory}", "*.log"))
            .Where(file => File.GetLastWriteTime(LocalPath(file)) < cutoff)
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public IReadOnlyList<string> ListQuarantineBatches()
    {
        if (!Directory.Exists(ArchiveDirectory)) return [];
        return Directory.EnumerateDirectories(ArchiveDirectory, QuarantinePrefix + "*")
            .Where(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
            .Select(Path.GetFileName).OfType<string>()
            .Where(batch => ListQuarantinedLogs(batch).Count > 0)
            .OrderDescending(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public IReadOnlyList<string> ListQuarantinedLogs(string batch)
    {
        string root = QuarantinePath(batch);
        return LogCategories.SelectMany(group => RegularFiles($"{root}/Logs/{group.Directory}", "*.log"))
            .Select(path => path[(root.Length + 1)..]).Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public string QuarantineLogs(IReadOnlyList<string> files)
    {
        if (files.Count == 0) return string.Empty;
        string batch = QuarantinePrefix + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N");
        string relative = QuarantinePath(batch);
        MoveLogs(files.Select(file => (LogPath(file), LocalPath(relative + "/" + file))));
        return LocalPath(relative);
    }

    public int RestoreLogs(string batch)
    {
        string root = QuarantinePath(batch);
        var files = ListQuarantinedLogs(batch);
        MoveLogs(files.Select(file => (LocalPath(root + "/" + file), LogPath(file))));
        return files.Count;
    }

    private static string QuarantinePath(string batch)
    {
        if (!batch.StartsWith(QuarantinePrefix, StringComparison.Ordinal) ||
            batch.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new IOException("无效的日志暂存批次。");
        return BackupFolder + "/" + batch;
    }

    private string LogPath(string relative)
    {
        string[] parts = relative.Split('/');
        if (parts.Length != 3 || parts[0] != "Logs" ||
            !LogCategories.Any(group => group.Directory == parts[1]) ||
            !parts[2].EndsWith(".log", StringComparison.OrdinalIgnoreCase))
            throw new IOException($"无效的日志路径：{relative}");
        return LocalPath(relative);
    }

    private static void MoveLogs(IEnumerable<(string Source, string Target)> paths)
    {
        var moves = paths.ToArray();
        foreach (var (source, target) in moves)
        {
            if (!File.Exists(source)) throw new IOException($"找不到日志：{source}");
            if (File.Exists(target) || Directory.Exists(target)) throw new IOException($"目标已存在，未覆盖：{target}");
        }

        var completed = new List<(string Source, string Target)>();
        try
        {
            foreach (var (source, target) in moves)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(source, target);
                completed.Add((source, target));
            }
        }
        catch (Exception error)
        {
            try
            {
                foreach (var (source, target) in completed.AsEnumerable().Reverse())
                    File.Move(target, source);
            }
            catch (Exception rollbackError)
            {
                throw new IOException("移动日志中断，自动回移失败。", new AggregateException(error, rollbackError));
            }
            throw new IOException("移动日志中断，已回移本次移动的文件。", error);
        }
    }

    private string? CreateRollback(IReadOnlyList<string> files, bool full) => files.Count == 0 ? null : WriteArchive(files, full);

    private static bool SameArchive(string archive, string? noted) =>
        noted is not null && Path.GetFileName(archive).Equals(Path.GetFileName(noted), StringComparison.OrdinalIgnoreCase);

    private Unfinished? ReadNote()
    {
        try { return JsonSerializer.Deserialize<Unfinished>(File.ReadAllBytes(LocalPath(RestoreNote))) is { Archive.Length: > 0 } note ? note : null; }
        catch (JsonException) { return null; }
    }

    private void WriteNote(Unfinished note)
    {
        string target = LocalPath(RestoreNote), pending = target + ".tmp";
        using (var output = new FileStream(pending, FileMode.Create, FileAccess.Write))
        {
            JsonSerializer.Serialize(output, note);
            output.Flush(true);
        }
        File.Move(pending, target, true);
    }

    // 上次还原断在半路时留下的临时文件。
    private void RemoveRestoreTemps()
    {
        foreach (string file in RuntimeFolders.Select(group => group.Folder).Append("Configs").Distinct()
                     .SelectMany(folder => RegularFiles(folder, "*.restore")).Concat(RootFiles("*.restore")).ToArray())
            if (Batched(file, ".restore") is { } target && (IsBackupPath(target) || IsSaveLeftover(target))) File.Delete(LocalPath(file));
    }

    private static Manifest ReadManifest(ZipArchive zip)
    {
        var manifest = zip.GetEntry(ManifestName);
        if (manifest is null || manifest.Length > 1024 * 1024) throw new IOException("无法读取备份清单。");
        using var stream = manifest.Open();
        using var json = JsonDocument.Parse(stream);
        // 旧版控制台的备份只有文件列表，按原来的办法逐个还原。
        bool old = json.RootElement.ValueKind == JsonValueKind.Array;
        var files = (old ? json.RootElement.Deserialize<List<Entry>>() : json.RootElement.Deserialize<Manifest>()?.Files) ?? [];
        bool full = !old && json.RootElement.Deserialize<Manifest>()!.Full;
        if (files.Count == 0 || zip.Entries.Count != files.Count + 1 ||
            files.DistinctBy(file => file.Path, StringComparer.OrdinalIgnoreCase).Count() != files.Count)
            throw new IOException("备份清单与文件数量不一致。");
        foreach (var file in files)
        {
            if (!IsBackupPath(file.Path) && !(full && IsSaveLeftover(file.Path)) || file.Size < 0 || file.SHA256 is not { Length: 64 } ||
                zip.GetEntry(file.Path)?.Length != file.Size)
                throw new IOException($"备份含无效文件：{file.Path}");
        }
        return new Manifest(full, files);
    }

    private static bool IsBackupPath(string? path)
    {
        if (path is null) return false;
        if (path.Equals("Server.MirDB", StringComparison.OrdinalIgnoreCase) || IsRunningFile(path)) return true;
        if (!path.StartsWith("Configs/", StringComparison.OrdinalIgnoreCase)) return false;
        string name = path["Configs/".Length..];
        return (name.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }

    private IEnumerable<string> RegularFiles(string folder, string pattern)
    {
        string directory = LocalPath(folder);
        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, pattern).Where(file => (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0)
                .Select(file => folder + "/" + Path.GetFileName(file))
            : [];
    }

    private string LocalPath(string relative)
    {
        string path = root;
        foreach (string part in relative.Split('/'))
        {
            if (part is "" or "." or ".." || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new IOException("无效的服务端相对路径：" + relative);
            path = Path.Combine(path, part);
            if ((File.Exists(path) || Directory.Exists(path)) &&
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("控制台不操作链接文件：" + relative);
        }
        return path;
    }
}
