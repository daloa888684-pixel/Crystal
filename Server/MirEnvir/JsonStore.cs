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
        try
        {
            var bytes = Read(file);
            if (bytes == null) return false;
            value = Decode(bytes);
            return true;
        }
        catch (Exception error) when (error is JsonException or InvalidDataException or ArgumentException
            or IOException or UnauthorizedAccessException)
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

    private (byte[] Next, byte[] Old) Prepare(Func<string> serialize)
    {
        if (loaded == false || loaded == null && (Read(path) != null || Read(Backup) != null))
            throw new InvalidOperationException("尚未完整读入，保留原档，请恢复并重新读取。");
        byte[] next = Encoding.UTF8.GetBytes(serialize());
        Decode(next);
        byte[] old = Read(path);
        if (old == null || old.AsSpan().SequenceEqual(next)) return (next, old);
        try { Decode(old); }
        catch (Exception error) when (error is JsonException or InvalidDataException or ArgumentException)
        {
            MessageQueue.Instance.Enqueue($"存档读取｜{path}｜原文件无效，已保留 {Backup}｜{error.Message}");
            return (next, null);
        }
        if (fromBackup)
        {
            loaded = false;
            throw new InvalidOperationException("回退之后发现可用的主档，已保留两份文件，请核对后重新加载。");
        }
        return (next, old);
    }

    private void Published()
    {
        fromBackup = false;
        loaded = true;
        Envir.Main.Recovered(area);
    }

    /// <summary>取出这一刻的内容，和账号同一批提交。没有变化或者取不出来返回 null，取不出来会报警并保留原文件。</summary>
    internal DurableStore.Extra Capture(Func<string> serialize)
    {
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
            Envir.Main.Alarm(area, path, error, retry: loaded != false);
            return null;
        }
    }

    /// <summary>马上写进文件，给 M2 的修改用。写好以后请主循环尽快补存一次账号，让两边是同一刻的。</summary>
    internal bool Save(Func<string> serialize, bool editor = false)
    {
        try
        {
            if (editor && !Envir.Main.AllowSidecarEdit)
                throw new InvalidOperationException("账号存档尚未完整读入，已拒绝修改，请先正常开服。");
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
            // M2 提交失败必须通知编辑器，禁止把未提交的修改带入内存或重试任务。
            if (editor && error is not (IOException or UnauthorizedAccessException or InvalidOperationException))
                throw new InvalidOperationException($"无法保存 {path}，原值未改。{error.Message}", error);
            if (editor) throw;
            return false;
        }
    }
}
