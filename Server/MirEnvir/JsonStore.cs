using System.Text;
using System.Text.Json;

namespace Server.MirEnvir;

// 每个存档的调用者持有自己的数据锁。先在局部对象上完成解析和归一化，最后才能换入运行数据。
internal sealed class JsonStore<T>(string path, Envir.Area area, Action<T> normalize) where T : class, new()
{
    private bool? loaded;
    private string Backup => path + ".bak";

    private bool fromBackup;
    private static readonly HashSet<string> Keys = typeof(T).GetProperties().Select(property => property.Name).ToHashSet();

    private T Decode(byte[] bytes)
    {
        // 保留旧版带字节序标记的文本读取能力，成功备份时仍写原始字节。
        using var input = new StreamReader(new MemoryStream(bytes, false), new UTF8Encoding(false, true), true);
        using var document = JsonDocument.Parse(input.ReadToEnd());
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("主记录应为对象");
        if (!typeof(System.Collections.IDictionary).IsAssignableFrom(typeof(T)) &&
            root.EnumerateObject().Any() && !root.EnumerateObject().Any(entry => Keys.Contains(entry.Name)))
            throw new InvalidDataException("未找到此类存档的字段");
        var value = root.Deserialize<T>() ?? throw new InvalidDataException("内容为空值");
        normalize(value);
        return value;
    }

    private static byte[] Read(string file)
    {
        try { return File.ReadAllBytes(file); }
        catch (FileNotFoundException) { return null; }
    }

    private bool TryRead(string file, out T value, out string reason)
    {
        value = null;
        reason = null;
        var bytes = DurableStore.ReadOptional(file, () => File.ReadAllBytes(file));
        if (bytes == null) return false;
        try
        {
            value = Decode(bytes);
            return true;
        }
        catch (Exception error) when (error is JsonException or InvalidDataException or ArgumentException)
        {
            reason = error.Message;
            return false;
        }
    }

    internal T Load()
    {
        loaded = false;
        fromBackup = false;
        if (!TryRead(path, out var result, out string original))
        {
            if (TryRead(Backup, out result, out string copy))
            {
                fromBackup = true;
                MessageQueue.Instance.Enqueue($"存档读取｜{path}｜{original ?? "文件不存在"}，已改用 {Backup}，请核对恢复结果。");
            }
            else if (original == null && copy == null) result = new T();
            else
            {
                string problem = $"{path}（{original ?? "缺失"}）和 {Backup}（{copy ?? "缺失"}）均无法读取，请恢复同批备份。";
                Envir.Main.Alarm(area, problem);
                throw new InvalidDataException(problem);
            }
        }
        loaded = true;
        Envir.Main.Recovered(area);
        return result;
    }

    private const string PrimaryRestored = "使用备用档后主档重新可读，已暂停整批保存。请停服核对主档、备用档和同批账号，再重新开服。";

    private byte[] Encode(Func<string> serialize)
    {
        byte[] next = Encoding.UTF8.GetBytes(serialize());
        Decode(next);
        return next;
    }

    private (byte[] Next, byte[] Old) Prepare(Func<string> serialize)
    {
        if (loaded == false || loaded == null && (Read(path) != null || Read(Backup) != null))
            throw new InvalidOperationException(fromBackup ? PrimaryRestored : "尚未完整读入，保留原档，请恢复并重新读取。");
        byte[] next = Encode(serialize);
        byte[] old = Read(path);
        if (old == null || !fromBackup && old.AsSpan().SequenceEqual(next)) return (next, old);
        try { Decode(old); }
        catch (Exception error) when (error is JsonException or InvalidDataException or ArgumentException)
        {
            MessageQueue.Instance.Enqueue($"存档读取｜{path}｜原文件无效，已保留 {Backup}｜{error.Message}");
            return (next, null);
        }
        if (fromBackup)
        {
            loaded = false;
            throw new InvalidOperationException(PrimaryRestored);
        }
        return (next, old);
    }

    private void Published()
    {
        fromBackup = false;
        loaded = true;
        Envir.Main.Recovered(area);
    }

    /// <summary>只有确认没有变化才返回 null。取不出来时让账号一起停存，保留上次未提交的内容。</summary>
    internal DurableStore.Extra Capture(Func<string> serialize, bool recovery)
    {
        // 应急另存只用当前内存，不依赖被占用的主档，不确认提交也不清报警。
        if (recovery)
        {
            if (loaded == false && !fromBackup)
                throw new InvalidOperationException($"{path} 尚未完整读入，不能另存。");
            return new DurableStore.Extra(Path.GetFileName(path), Encode(serialize));
        }

        try
        {
            var (next, old) = Prepare(serialize);
            if (old == null || !old.AsSpan().SequenceEqual(next))
                return new DurableStore.Extra(Path.GetFileName(path), next, old != null, Published);
            Published();
            return null;
        }
        catch (Exception error)
        {
            Envir.Main.Alarm(area, $"{path}，本批账号未保存", error, retry: loaded != false);
            throw new DurableStore.BlockedFileException(path, error);
        }
    }

    // 整批提交后才轮换 .bak。保留 M2 原有的保护，已有备份不可替换时先拒绝修改。
    internal void CheckEditorBackup()
    {
        if (!File.Exists(path)) return;
        try
        {
            using var file = File.Open(Backup, FileMode.Open, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete);
        }
        catch (FileNotFoundException) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Envir.Main.Alarm(area, Backup, error, retry: loaded != false);
            throw;
        }
    }

    internal bool Save(Func<string> serialize)
    {
        try
        {
            var (next, old) = Prepare(serialize);
            if (old != null) DurableStore.Write(Backup, writer => writer.Write(old));
            DurableStore.Write(path, writer => writer.Write(next));
            Published();
            Envir.Main.SaveAccountsSoon();
            return true;
        }
        catch (Exception error)
        {
            Envir.Main.Alarm(area, path, error, retry: loaded != false);
            return false;
        }
    }
}
