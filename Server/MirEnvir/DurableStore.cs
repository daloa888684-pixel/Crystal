using System.Security.Cryptography;
using System.Text.Json;

namespace Server.MirEnvir;

/// <summary>所有新文件在目标目录落盘。账号、实例属性及重排后的行会使用同一提交记录。</summary>
internal static class DurableStore
{
    private static readonly string Marker = Envir.AccountPath + ".pending";
    private sealed record Record(Guid Batch, int Guilds, bool Details, string[] Created);
    private sealed record Entry(string Target, string Suffix)
    {
        internal string Temp => Target + Suffix + ".tmp";
        internal string Previous => Target + Suffix + ".old";
    }

    internal static void Write(string path, Action<BinaryWriter> encode)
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
            File.Move(temp, path, true);
        }
        finally { RemoveTemp(temp); }
    }

    private static void RemoveTemp(string file)
    {
        try { File.Delete(file); }
        catch (Exception error) { RuntimeGuard.Report("清理存盘临时文件 " + file, error); }
    }

    private static Entry[] Targets(Guid id, int guilds, bool details)
    {
        // 清单里不存也不信任外部文件路径，账号主档始终最后提交。
        string suffix = "." + id.ToString("N");
        var items = new List<Entry>();
        for (int i = 0; i < guilds; ++i)
            items.Add(new Entry(Path.Combine(Settings.GuildPath, i + ".mgd"), suffix));
        if (details) items.Add(new Entry(ItemInstanceStore.PathName, suffix));
        items.Add(new Entry(Envir.AccountPath, suffix));
        return items.ToArray();
    }

    internal static void Commit(byte[] account, byte[] details, IReadOnlyList<byte[]> guilds)
    {
        if (guilds.Count == 0 && details == null)
        {
            Write(Envir.AccountPath, w => w.Write(account));
            return;
        }
        var id = Guid.NewGuid();
        var entries = Targets(id, guilds.Count, details != null);
        var created = new string[entries.Length];
        var record = new Record(id, guilds.Count, details != null, created);
        string markerTemp = Marker + "." + id.ToString("N");
        bool pending = false;
        try
        {
            for (int i = 0; i < entries.Length; ++i)
            {
                var entry = entries[i];
                byte[] bytes = i < guilds.Count ? guilds[i] : i == entries.Length - 1 ? account : details;
                if (Directory.Exists(entry.Target)) throw new IOException("目标是目录 " + entry.Target);
                if (!File.Exists(entry.Target)) created[i] = Convert.ToHexString(SHA256.HashData(bytes));
                Stage(entry.Temp, bytes);
            }
            Stage(markerTemp, JsonSerializer.SerializeToUtf8Bytes(record));
            File.Move(markerTemp, Marker);
            pending = true;
            for (int i = 0; i < entries.Length; ++i)
            {
                var entry = entries[i];
                if (created[i] != null) File.Move(entry.Temp, entry.Target);
                else File.Replace(entry.Temp, entry.Target, entry.Previous);
            }
            File.Delete(Marker);
            pending = false;
        }
        catch
        {
            if (pending)
            {
                RollBack(entries, record);
                pending = false;
            }
            throw;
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
        var record = JsonSerializer.Deserialize<Record>(File.ReadAllBytes(Marker));
        if (record == null || record.Batch == Guid.Empty || record.Guilds < 0 ||
            record.Created == null || record.Created.LongLength != (long)record.Guilds + (record.Details ? 2 : 1))
            throw new InvalidDataException("未完成的存档记录无法识别，保留原文件并停止读写。");
        var entries = Targets(record.Batch, record.Guilds, record.Details);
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
        File.Delete(Marker);
    }
}
