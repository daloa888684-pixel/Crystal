using System.Security.Cryptography;
using System.Text.Json;

namespace Server.MirEnvir;

internal sealed record CrossSiegeVisit(
    string Zone, int Character, string Secret, DateTimeOffset Expires, bool Entered,
    string Catalog, string Name, string GuildName, int GuildIndex, uint Gold, uint Credit,
    byte[] CharacterData, string SourceIp, string ReturnSecret = null, DateTimeOffset ReturnUntil = default);

// An open lease owns the visiting character. An abandoned process cannot leave an open lease.
internal sealed class CrossSiegeStore(string directory)
{
    private const int MaxFileSize = 6 * 1024 * 1024;

    internal static bool ValidZone(string zone) =>
        zone is { Length: > 0 and <= 12 } && zone.All(char.IsAsciiLetterOrDigit);

    private const string CenterFile = "center.json";
    private sealed record CenterState(string Zone, string Catalog);

    internal static FileStream HoldNode(string directory, string zone)
    {
        for (int attempt = 0; ; attempt++)
            try { return OpenNode(directory, zone, FileMode.OpenOrCreate); }
            catch (IOException) when (attempt < 5) { Thread.Sleep(50); } // 本区查看中心服状态时会短暂打开这个文件。
    }

    private static FileStream OpenNode(string directory, string zone, FileMode mode) =>
        new(Path.Combine(directory, $"{zone}.node"), mode, FileAccess.ReadWrite, FileShare.None);

    internal void PublishCenter(string zone, string catalog)
    {
        string path = Path.Combine(directory, CenterFile), pending = path + ".tmp";
        File.WriteAllBytes(pending, JsonSerializer.SerializeToUtf8Bytes(new CenterState(zone, catalog)));
        File.Move(pending, path, overwrite: true);
    }

    // 返回不能进入的原因，可以进入时返回 null。
    internal string CenterProblem(string catalog)
    {
        const string closed = "跨服中心服还没有开，请稍后再来。";
        CenterState center;
        try
        {
            center = JsonSerializer.Deserialize<CenterState>(File.ReadAllBytes(Path.Combine(directory, CenterFile)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return closed;
        }
        if (!ValidZone(center?.Zone)) return closed;
        try
        {
            using (OpenNode(directory, center.Zone, FileMode.Open)) return closed;
        }
        catch (FileNotFoundException) { return closed; }
        catch (UnauthorizedAccessException) { return closed; }
        catch (IOException) { } // 节点锁由运行中的中心服占着。
        return center.Catalog == catalog ? null : "跨服中心服的底板与本区不一致，请联系管理员。";
    }

    internal static string NewSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    internal static string Passport(CrossSiegeVisit visit) => $"{visit.Zone}:{visit.Character}:{visit.Secret}";

    internal bool OriginCanPlay(string zone, int character)
    {
        try
        {
            using FileStream file = Open(zone, character);
            return !ReadPending(file);
        }
        catch (FileNotFoundException)
        {
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal bool Publish(CrossSiegeVisit visit)
    {
        using FileStream file = Open(visit.Zone, visit.Character, FileMode.OpenOrCreate);
        if (ReadPending(file)) return false;
        Write(file, visit);
        return true;
    }

    internal CrossSiegeSession Claim(string passport, string catalog, string remoteIp, IReadOnlySet<string> allowedZones)
    {
        if (!TryParse(passport, out string zone, out int character, out string secret) || !allowedZones.Contains(zone))
            return null;

        FileStream file = null;
        try
        {
            file = Open(zone, character);
            CrossSiegeVisit visit = Read(file);
            if (visit == null || visit.Zone != zone || visit.Character != character || visit.Entered ||
                visit.Expires <= DateTimeOffset.UtcNow || visit.Catalog != catalog || visit.SourceIp != remoteIp ||
                !SecretMatches(visit.Secret, secret))
                return null;

            Write(file, visit with { Entered = true, CharacterData = Array.Empty<byte>() });
            var session = new CrossSiegeSession(visit, file);
            file = null; // The connection now owns the lease until it has removed the visitor.
            return session;
        }
        catch (IOException)
        {
            return null;
        }
        finally
        {
            file?.Dispose();
        }
    }

    internal int ClaimReturn(string passport, string localZone, string remoteIp)
    {
        if (!TryParse(passport, out string zone, out int character, out string secret) || zone != localZone)
            return 0;
        using FileStream file = Open(zone, character);
        CrossSiegeVisit visit = Read(file);
        if (visit is not { Entered: true } || visit.Zone != zone || visit.Character != character ||
            visit.ReturnUntil <= DateTimeOffset.UtcNow || visit.SourceIp != remoteIp ||
            !SecretMatches(visit.ReturnSecret, secret))
            return 0;
        Write(file, visit with { ReturnSecret = null, CharacterData = Array.Empty<byte>() });
        return character;
    }

    private static bool TryParse(string passport, out string zone, out int character, out string secret)
    {
        zone = secret = null;
        character = 0;
        if (passport is not { Length: >= 68 and <= 88 } || passport.Split(':') is not [var zoneId, var id, var token] ||
            !ValidZone(zoneId) || !int.TryParse(id, out character) || character < 1 ||
            token.Length != 64 || !token.All(char.IsAsciiHexDigit)) return false;
        zone = zoneId;
        secret = token;
        return true;
    }

    private FileStream Open(string zone, int character, FileMode mode = FileMode.Open) =>
        new(Path.Combine(directory, $"{zone}-{character}.json"), mode, FileAccess.ReadWrite, FileShare.None);

    private static bool ReadPending(FileStream file)
    {
        CrossSiegeVisit visit = Read(file);
        return visit is { Entered: false } && visit.Expires > DateTimeOffset.UtcNow;
    }

    private static CrossSiegeVisit Read(FileStream file)
    {
        if (file.Length is 0 or > MaxFileSize) return null;
        try
        {
            return JsonSerializer.Deserialize<CrossSiegeVisit>(file);
        }
        catch (JsonException)
        {
            // An incomplete record cannot grant entry. The exclusive handle still protects an active visit.
            return null;
        }
    }

    internal static void Write(FileStream file, CrossSiegeVisit visit)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(visit);
        if (json.Length > MaxFileSize) throw new InvalidDataException("角色跨服数据超过大小限制。");
        file.Position = 0;
        file.Write(json);
        file.SetLength(json.Length);
        file.Flush(true);
    }

    private static bool SecretMatches(string expected, string supplied) =>
        expected?.Length == 64 && expected.All(char.IsAsciiHexDigit) &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(expected), Convert.FromHexString(supplied));
}

internal sealed class CrossSiegeSession(CrossSiegeVisit visit, FileStream lease) : IDisposable
{
    internal CrossSiegeVisit Visit { get; } = visit;

    internal string PrepareReturn()
    {
        string secret = CrossSiegeStore.NewSecret();
        CrossSiegeStore.Write(lease, Visit with
        {
            Entered = true, ReturnSecret = secret, ReturnUntil = DateTimeOffset.UtcNow.AddSeconds(35),
            CharacterData = Array.Empty<byte>()
        });
        return $"{Visit.Zone}:{Visit.Character}:{secret}";
    }

    public void Dispose() => lease.Dispose();
}
