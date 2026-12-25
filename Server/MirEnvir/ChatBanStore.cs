using System.Text.Json;

namespace Server.MirEnvir;

public static class ChatBanStore
{
    public sealed record Entry(int CharacterId, DateTime UntilUtc);

    internal const string FileName = "Server.MirChatBans.json";
    private static readonly object Gate = new();
    private static Dictionary<int, DateTime> _bans = new();

    internal static void Load()
    {
        lock (Gate)
        {
            _bans = File.Exists(FileName)
                ? JsonSerializer.Deserialize<Dictionary<int, DateTime>>(File.ReadAllText(FileName)) ??
                    throw new InvalidDataException("禁言列表缺少有效数据。")
                : new();
        }
    }

    public static DateTime GetExpiry(int characterId)
    {
        lock (Gate) return _bans.GetValueOrDefault(characterId);
    }

    public static IReadOnlyList<Entry> Preview()
    {
        lock (Gate)
        {
            DateTime now = DateTime.UtcNow;
            return _bans.Where(ban => ban.Value > now)
                .OrderBy(ban => ban.Value).ThenBy(ban => ban.Key)
                .Select(ban => new Entry(ban.Key, ban.Value)).ToArray();
        }
    }

    public static void Set(int characterId, DateTime untilUtc)
    {
        if (characterId <= 0 || untilUtc.Kind != DateTimeKind.Utc || untilUtc <= DateTime.UtcNow)
            throw new ArgumentException("禁言需填写有效角色和未来的 UTC 到期时间。");

        lock (Gate)
        {
            var next = ActiveBans();
            next[characterId] = untilUtc;
            Commit(next);
        }
    }

    internal static void SetFloodBan(int characterId)
    {
        DateTime untilUtc = DateTime.UtcNow.AddMinutes(5);
        lock (Gate)
        {
            if (_bans.GetValueOrDefault(characterId) >= untilUtc) return;
            try { Set(characterId, untilUtc); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                _bans[characterId] = untilUtc;
                MessageQueue.Instance.Enqueue($"保存自动禁言失败，本次运行中已生效：{error.Message}");
            }
        }
    }

    public static int Clear(IReadOnlyList<Entry> preview)
    {
        lock (Gate)
        {
            var next = ActiveBans();
            int count = 0;
            foreach (var entry in preview)
            {
                if (next.TryGetValue(entry.CharacterId, out DateTime until) && until == entry.UntilUtc)
                {
                    next.Remove(entry.CharacterId);
                    count++;
                }
            }
            if (count != 0) Commit(next);
            return count;
        }
    }

    internal static void ForgetExpired(int characterId, DateTime untilUtc)
    {
        lock (Gate)
        {
            if (_bans.GetValueOrDefault(characterId) == untilUtc && untilUtc <= DateTime.UtcNow)
                _bans.Remove(characterId);
        }
    }

    private static Dictionary<int, DateTime> ActiveBans()
    {
        DateTime now = DateTime.UtcNow;
        return _bans.Where(ban => ban.Value > now).ToDictionary(ban => ban.Key, ban => ban.Value);
    }

    private static void Commit(Dictionary<int, DateTime> next)
    {
        string temporary = FileName + ".tmp";
        try
        {
            using (var stream = File.Create(temporary))
            {
                JsonSerializer.Serialize(stream, next);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, FileName, overwrite: true);
            _bans = next;
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
