using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace Server.MirEnvir;

/// <summary>所有新文件在目标目录落盘。账号、实例属性、行会、城堡、脚本变量这类小文件和二手货使用同一提交记录。</summary>
internal static class DurableStore
{
    private static readonly string Marker = Envir.AccountPath + ".pending";
    /// <summary>和账号同一批提交的行会或城堡文件。Index 是文件名里的编号。</summary>
    internal readonly record struct Companion(bool Castle, int Index, byte[] Data);
    /// <summary>
    /// 同一批里的其他文件。Key 是小文件的文件名，或者 goods/编号（二手货）、siege/编号（攻城登记）。
    /// KeepOld 表示提交以后把换下来的那份留成 .bak。
    /// </summary>
    internal sealed record Extra(string Key, byte[] Data, bool KeepOld = false, Action Published = null);

    // Guilds 为旧记录里“0 起连续几个行会文件”。新记录写 -1 并逐个列出编号，旧程序遇到会停下而不是错误恢复。
    private sealed record Record(Guid Batch, int Guilds, bool Details, string[] Created, int[] GuildFiles = null, int[] CastleFiles = null, string[] Extras = null)
    {
        internal int[] GuildNumbers => GuildFiles ?? Enumerable.Range(0, Guilds).ToArray();
        internal int[] CastleNumbers => CastleFiles ?? Array.Empty<int>();
        internal bool Known => Batch != Guid.Empty && Created != null && (GuildFiles == null ? Guilds >= 0 && CastleFiles == null
                : Guilds == -1 && CastleFiles != null && Listed(GuildFiles) && Listed(CastleFiles)) &&
            (Extras == null || GuildFiles != null && Extras.All(key => ExtraFile(key) != null) && Extras.Distinct().Count() == Extras.Length) &&
            Created.LongLength == (GuildFiles?.LongLength ?? Guilds) + (CastleFiles?.LongLength ?? 0) + (Extras?.LongLength ?? 0) + (Details ? 2 : 1);

        private static bool Listed(int[] numbers) => numbers.All(n => n >= 0) && numbers.Distinct().Count() == numbers.Length;
    }

    private sealed record Entry(string Target, string Suffix)
    {
        internal string Temp => Target + Suffix + ".tmp";
        internal string Previous => Target + Suffix + ".old";
    }

    internal static void CheckVersion(int version, int custom)
    {
        if (version < Envir.MinVersion || version > Envir.Version || custom < 0 || custom > Envir.CustomVersion)
            throw new InvalidDataException($"存档版本不支持（{version}，扩展 {custom}）");
    }

    internal static int Count(BinaryReader reader)
    {
        int count = reader.ReadInt32();
        if (count < 0 || count > reader.BaseStream.Length - reader.BaseStream.Position)
            throw new InvalidDataException("记录数与文件长度不符");
        return count;
    }

    internal static void End(BinaryReader reader)
    {
        if (reader.BaseStream.Position != reader.BaseStream.Length)
            throw new InvalidDataException("存档存在未能识别的数据");
    }

    // 仅在开服读取时等候，不拖慢正常存盘。每个文件最多等一秒，开服线程共用八秒的等待额度。
    [ThreadStatic] private static int? remainingWaits;

    internal static void BeginStartupReads() => remainingWaits = 32;
    internal static void EndStartupReads() => remainingWaits = null;

    private static bool AccessError(Exception error) => error is UnauthorizedAccessException ||
        error is IOException and not (FileNotFoundException or DirectoryNotFoundException or EndOfStreamException or BlockedFileException);

    private static void WaitForRead(string path, Exception error, int attempt)
    {
        if (attempt >= 4 || remainingWaits == 0) throw new BlockedFileException(path, error);
        remainingWaits--;
        Thread.Sleep(250);
    }

    internal static T ReadOnStartup<T>(string path, Func<T> read)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return read(); }
            catch (Exception error) when (AccessError(error)) { WaitForRead(path, error, attempt); }
        }
    }

    // 缺文件和读不到分开。只有前者可以按旧档缺项处理。
    internal static T ReadOptional<T>(string path, Func<T> read) where T : class
    {
        try { return ReadOnStartup(path, read); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    internal static string OptionalText(string path) => ReadOptional(path, () => File.ReadAllText(path));

    // 大账号库仍按流读取。读到一半遇到 I/O 故障时只重读相同位置，不重新执行已读过的角色和物品逻辑。
    internal static Stream OpenAccounts() =>
        ReadOnStartup(Envir.AccountPath, () => new AccountInput(File.OpenRead(Envir.AccountPath)));

    private sealed class AccountInput(FileStream input) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => ReadOnStartup(input.Name, () => input.Length);
        public override long Position { get => input.Position; set => input.Position = value; }
        public override long Seek(long offset, SeekOrigin origin) => input.Seek(offset, origin);
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int ReadByte()
        {
            Span<byte> value = stackalloc byte[1];
            return Read(value) == 0 ? -1 : value[0];
        }
        public override int Read(Span<byte> buffer)
        {
            long position = input.Position;
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (attempt > 0) input.Position = position;
                    return input.Read(buffer);
                }
                catch (Exception error) when (AccessError(error)) { WaitForRead(input.Name, error, attempt); }
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) input.Dispose();
            base.Dispose(disposing);
        }
    }

    internal static T ReadFile<T>(string path, Func<BinaryReader, T> read)
    {
        try
        {
            return ReadOnStartup(path, () =>
            {
                using var reader = new BinaryReader(File.OpenRead(path));
                T result = read(reader);
                End(reader);
                return result;
            });
        }
        catch (BlockedFileException) { throw; }
        catch (Exception error) { throw new InvalidDataException($"无法完整读取 {path}，请恢复同批备份。{error.Message}", error); }
    }

    private static StringComparison FileComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    internal static bool Numbered(string path, string suffix)
    {
        string name = Path.GetFileName(path);
        return name.EndsWith(suffix, FileComparison) && name.Length > suffix.Length &&
            name.AsSpan(0, name.Length - suffix.Length).IndexOfAnyExceptInRange('0', '9') < 0;
    }

    internal static bool KnownSidecar(string name)
    {
        if (name.EndsWith(".bak", FileComparison)) name = name[..^4];
        return Sidecars.Contains(name);
    }

    private static readonly HashSet<string> Sidecars = new(OperatingSystem.IsWindows() ?
        StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
    {
        "Server.MirScriptVars.json", "Server.MirPlayerAttr.json", "Server.MirGomRates.json",
        "Server.MirExtra.json", "Server.MirItemDetails.json", "Server.MirItemTooltip.json",
        "Server.MirChatBans.json", "Server.MirMapVisits.json", "Server.MirMergeNames.json",
        "Server.MirDungeon.json", "Server.MirMonDropLimits.json", "Server.MirGuildWars.json"
    };

    // 只认这几种写法，提交记录里出现别的就不碰。
    internal static string ExtraFile(string key, string directory = null)
    {
        if (key == null) return null;
        if (Sidecars.Contains(key)) return directory == null ? key : Path.Combine(directory, key);
        foreach (var (kind, file) in new (string, Func<int, string>)[] { ("goods/", GoodsFile), ("siege/", SiegeFile) })
            if (key.StartsWith(kind, StringComparison.Ordinal) && int.TryParse(key.AsSpan(kind.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int index) &&
                key.Length == kind.Length + index.ToString(CultureInfo.InvariantCulture).Length)
                return directory == null ? file(index) :
                    Path.Combine(directory, kind == "goods/" ? "Goods" : "Conquests", Path.GetFileName(file(index)));
        return null;
    }

    internal static void CleanInterruptedWrites()
    {
        CleanFolder(".", name => KnownSidecar(name) || name == Path.GetFileName(Envir.AccountPath) ||
            name == Path.GetFileName(Envir.DatabasePath));
        CleanFolder(Settings.GuildPath, name => Numbered(name, ".mgd"));
        CleanFolder(Settings.ConquestsPath, name => Numbered(name, ".mcd") || Numbered(name, ".script-war.json"));
        CleanFolder(Settings.GoodsPath, name => Numbered(name, ".msd"));
        CleanFolder(Envir.AccountsBackUpPath, name => BackupRotation.FileStamp(name, "Accounts ", out _));
        CleanFolder(Envir.DatabaseBackUpPath, name => BackupRotation.FileStamp(name, "Database ", out _));

        static void CleanFolder(string directory, Func<string, bool> allowed)
        {
            try
            {
                if (!Directory.Exists(directory)) return;
                BackupRotation.CheckLocation(directory);
                // 提交记录已经没了，替换前留的旧文件也就不再用得上。
                var leftovers = Directory.EnumerateFiles(directory, "*.tmp", SearchOption.TopDirectoryOnly);
                if (!File.Exists(Marker))
                    leftovers = leftovers.Concat(Directory.EnumerateFiles(directory, "*.old", SearchOption.TopDirectoryOnly));
                foreach (var path in leftovers.ToArray())
                {
                    string name = Path.GetFileName(path);
                    if (name.Length <= 37 || !(name.EndsWith(".tmp", StringComparison.Ordinal) || name.EndsWith(".old", StringComparison.Ordinal)) || name[^37] != '.' ||
                        !Guid.TryParseExact(name.AsSpan(name.Length - 36, 32), "N", out _) ||
                        !allowed(name[..^37]) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) continue;
                    MessageQueue.Instance.Enqueue("清理中断的存档临时文件 " + path);
                    RemoveTemp(path);
                }
            }
            catch (Exception error) { RuntimeGuard.Report("检查未完成的存档 " + directory, error); }
        }
    }

    internal static void Write(string path, Action<BinaryWriter> encode, bool overwrite = true)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new BinaryWriter(stream))
            {
                encode(writer);
                writer.Flush();
                stream.Flush(true);
            }
            File.Move(temp, path, overwrite);
        }
        finally { RemoveTemp(temp); }
    }

    private static void RemoveTemp(string file)
    {
        try { File.Delete(file); }
        catch (Exception error) { RuntimeGuard.Report("清理存盘临时文件 " + file, error); }
    }

    internal static string GuildFile(int index) => Path.Combine(Settings.GuildPath, index + ".mgd");
    internal static string CastleFile(int index) => Path.Combine(Settings.ConquestsPath, index + ".mcd");
    internal static string GoodsFile(int index) => Path.Combine(Settings.GoodsPath, index + ".msd");
    internal static string SiegeFile(int index) => Path.Combine(Settings.ConquestsPath, index + ".script-war.json");

    private static Entry[] Targets(Record record)
    {
        // 清单里不存也不信任外部文件路径，账号主档始终最后提交。
        string suffix = "." + record.Batch.ToString("N");
        var items = new List<Entry>();
        foreach (int i in record.GuildNumbers) items.Add(new Entry(GuildFile(i), suffix));
        foreach (int i in record.CastleNumbers) items.Add(new Entry(CastleFile(i), suffix));
        foreach (string key in record.Extras ?? Array.Empty<string>()) items.Add(new Entry(ExtraFile(key), suffix));
        if (record.Details) items.Add(new Entry(ItemInstanceStore.PathName, suffix));
        items.Add(new Entry(Envir.AccountPath, suffix));
        return items.ToArray();
    }

    /// <summary>一批里哪个文件没写成。整批都会退回，报警时要说清楚是谁挡住的。</summary>
    internal sealed class BlockedFileException(string file, Exception error) : IOException($"{file}：{error.Message}", error)
    {
        internal string File { get; } = file;
    }

    internal static void Commit(byte[] account, byte[] details, IReadOnlyList<Companion> companions, bool firstWrite = false,
        IReadOnlyList<Extra> extras = null)
    {
        extras ??= Array.Empty<Extra>();
        if (companions.Count == 0 && extras.Count == 0 && details == null)
        {
            Write(Envir.AccountPath, w => w.Write(account), !firstWrite);
            return;
        }
        var id = Guid.NewGuid();
        var ordered = companions.OrderBy(file => file.Castle).ToArray();
        var contents = ordered.Select(file => file.Data).Concat(extras.Select(file => file.Data)).ToList();
        if (details != null) contents.Add(details);
        contents.Add(account);
        var created = new string[contents.Count];
        var record = new Record(id, -1, details != null, created,
            ordered.Where(file => !file.Castle).Select(file => file.Index).ToArray(),
            ordered.Where(file => file.Castle).Select(file => file.Index).ToArray(),
            extras.Count == 0 ? null : extras.Select(file => file.Key).ToArray());
        var entries = Targets(record);
        string markerTemp = Marker + "." + id.ToString("N");
        string current = Envir.AccountPath;
        bool pending = false;
        try
        {
            for (int i = 0; i < entries.Length; ++i)
            {
                var entry = entries[i];
                byte[] bytes = contents[i];
                current = entry.Target;
                if (Directory.Exists(entry.Target)) throw new IOException("目标是目录 " + entry.Target);
                if (firstWrite && entry.Target == Envir.AccountPath && File.Exists(entry.Target))
                    throw new IOException("初始化过程中出现已有账号库，已停止覆盖。");
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(entry.Target))!);
                if (!File.Exists(entry.Target)) created[i] = Convert.ToHexString(SHA256.HashData(bytes));
                Stage(entry.Temp, bytes);
            }
            current = Marker;
            Stage(markerTemp, JsonSerializer.SerializeToUtf8Bytes(record));
            File.Move(markerTemp, Marker);
            pending = true;
            for (int i = 0; i < entries.Length; ++i)
            {
                var entry = entries[i];
                current = entry.Target;
                if (created[i] != null) File.Move(entry.Temp, entry.Target);
                else File.Replace(entry.Temp, entry.Target, entry.Previous);
            }
            current = Marker;
            File.Delete(Marker);
            pending = false;
            for (int i = 0; i < extras.Count; ++i)
            {
                var entry = entries[ordered.Length + i];
                if (!extras[i].KeepOld || created[ordered.Length + i] != null) continue;
                try { File.Move(entry.Previous, entry.Target + ".bak", true); }
                catch (Exception error) { RuntimeGuard.Report("留上一份 " + entry.Target, error); }
            }
        }
        catch (Exception error)
        {
            if (pending)
            {
                RollBack(entries, record);
                pending = false;
            }
            throw new BlockedFileException(current, error);
        }
        finally
        {
            RemoveTemp(markerTemp);
            if (!pending) Clean(entries);
        }
    }

    private static void Stage(string path, byte[] data)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(data);
        stream.Flush(true);
    }

    private static void Clean(IEnumerable<Entry> entries)
    {
        foreach (var file in entries)
        {
            RemoveTemp(file.Temp);
            RemoveTemp(file.Previous);
        }
    }

    // 进程在多文件提交期间退出，下一次打开或重试前恢复原配对。恢复本身可以中断后再做。
    internal static void Recover()
    {
        if (!File.Exists(Marker)) return;
        byte[] data;
        try { data = File.ReadAllBytes(Marker); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new BlockedFileException(Marker, error);
        }
        var record = JsonSerializer.Deserialize<Record>(data);
        if (record?.Known != true)
            throw new InvalidDataException("未完成的存档记录无法识别，保留原文件并停止读写。");
        var entries = Targets(record);
        RollBack(entries, record);
        Clean(entries);
        MessageQueue.Instance.Enqueue("已恢复上次中途停止的账号存档。");
    }

    private static void RollBack(Entry[] entries, Record record)
    {
        for (int i = entries.Length - 1; i >= 0; --i)
        {
            var entry = entries[i];
            if (record.Created[i] == null)
            {
                if (File.Exists(entry.Previous)) File.Move(entry.Previous, entry.Target, true);
                continue;
            }
            if (File.Exists(entry.Temp) || !File.Exists(entry.Target)) continue;
            // 只撤回本批新建、且尚未被修改的文件。
            using (var stream = File.OpenRead(entry.Target))
                if (Convert.ToHexString(SHA256.HashData(stream)) != record.Created[i])
                    throw new IOException("恢复时遇到其他版本，已保留 " + entry.Target);
            File.Move(entry.Target, entry.Temp);
        }
        try { File.Delete(Marker); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new BlockedFileException(Marker, error);
        }
    }
}
