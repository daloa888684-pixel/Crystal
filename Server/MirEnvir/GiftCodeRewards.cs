using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Server.MirNetwork;
using Server.MirObjects;

namespace Server.MirEnvir;

internal static class GiftCodeRewards
{
    private const int ClaimMarker = 0x31434447;
    private const int DigestSize = 32;

    private sealed record Reward(string Item, ushort Count);
    private static Dictionary<string, Reward> _rewards = new(StringComparer.Ordinal);
    private static readonly HashSet<string> Claims = new(StringComparer.Ordinal);

    internal enum Result
    {
        Unavailable = 0,
        Redeemed = 1,
        AlreadyRedeemed = 2,
        InventoryFull = 3,
        InvalidReward = 4
    }

    internal static void Load()
    {
        _rewards.Clear();
        string path = Path.Combine(Settings.ConfigPath, "GiftCodes.json");
        if (!File.Exists(path)) return;

        try
        {
            using var file = File.OpenRead(path);
            using var json = JsonDocument.Parse(file);
            if (json.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("礼包码配置应为以兑换码为键的对象。");

            var rewards = new Dictionary<string, Reward>(StringComparer.Ordinal);
            foreach (JsonProperty entry in json.RootElement.EnumerateObject())
            {
                string code = Normalize(entry.Name);
                Reward reward = entry.Value.Deserialize<Reward>();
                if (code == null || reward == null || reward.Count == 0 ||
                    string.IsNullOrWhiteSpace(reward.Item) || !rewards.TryAdd(Digest(code), reward))
                    throw new InvalidDataException("有礼包码或奖励格式无效，或有重复的兑换码。");
            }

            _rewards = rewards;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or InvalidDataException)
        {
            MessageQueue.Instance.Enqueue($"礼包码配置读取失败：{ex.Message}");
        }
    }

    internal static Result TryRedeem(PlayerObject player, string input)
    {
        string code = Normalize(input);
        if (code == null || _rewards.Count == 0) return Result.Unavailable;
        string digest = Digest(code);
        if (!_rewards.TryGetValue(digest, out Reward reward)) return Result.Unavailable;
        if (Claims.Contains(digest)) return Result.AlreadyRedeemed;

        ItemInfo info = Envir.Main.GetItemInfo(reward.Item.Trim().Replace(" ", string.Empty));
        if (info == null || reward.Count > info.StackSize) return Result.InvalidReward;

        UserItem item = Envir.Main.CreateFreshItem(info);
        item.Count = reward.Count;

        // Bag insertion can run NPC callbacks. Reserve the code before delivery.
        Claims.Add(digest);
        if (player.ReceiveDelivery(new[] { item })) return Result.Redeemed;
        Claims.Remove(digest);
        return Result.InventoryFull;
    }

    private static string Normalize(string input)
    {
        string code = input?.Trim();
        if (code == null || code.Length is < 1 or > 64) return null;
        foreach (char c in code)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-')) return null;
        }
        return code.ToUpperInvariant();
    }

    private static string Digest(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(code)));

    internal static void ClearClaims() => Claims.Clear();

    // External receipts use a namespace that is outside the accepted gift-code alphabet.
    internal static bool ReserveExternalClaim(string key) => Claims.Add(Digest(key));

    internal static void ReleaseExternalClaim(string key) => Claims.Remove(Digest(key));

    internal static void WriteClaims(BinaryWriter writer) => WriteClaims(writer, Claims);

    internal static void WriteClaims(BinaryWriter writer, IReadOnlyCollection<string> claims)
    {
        if (claims.Count == 0) return;
        writer.Write(ClaimMarker);
        writer.Write(claims.Count);
        foreach (string digest in claims)
            writer.Write(Convert.FromHexString(digest));
    }

    internal static void ReadClaims(BinaryReader reader) => ReadClaims(reader, Claims);

    internal static void ReadClaims(BinaryReader reader, HashSet<string> claims)
    {
        Stream stream = reader.BaseStream;
        long start = stream.Position;
        if (stream.Length - start < sizeof(int)) return;
        if (reader.ReadInt32() != ClaimMarker)
        {
            stream.Position = start;
            return;
        }

        int count = reader.ReadInt32();
        if (count < 0 || count > (stream.Length - stream.Position) / DigestSize)
            throw new InvalidDataException("账号数据库中的礼包码兑换记录不完整。");

        for (int i = 0; i < count; i++)
        {
            if (!claims.Add(Convert.ToHexString(reader.ReadBytes(DigestSize))))
                throw new InvalidDataException("账号数据库中的礼包码兑换记录重复。");
        }
    }
}
