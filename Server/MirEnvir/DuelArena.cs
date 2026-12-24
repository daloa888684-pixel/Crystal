using System.Runtime.CompilerServices;
using System.Text.Json;
using Server.MirObjects;

namespace Server.MirEnvir;

internal static class DuelArena
{
    private const int InviteLifetime = 30_000;
    private const int InviteCooldown = 3_000;
    private static readonly ConditionalWeakTable<PlayerObject, State> States = new();
    private static HashSet<string> _maps = new(StringComparer.OrdinalIgnoreCase);

    private sealed class State
    {
        public Challenge PendingOrActive;
        public long NextInvite;
    }

    private sealed class Challenge(PlayerObject challenger, PlayerObject guest, long expires)
    {
        public PlayerObject Challenger { get; } = challenger;
        public PlayerObject Guest { get; } = guest;
        public long Expires { get; } = expires;
        public bool Accepted { get; set; }
    }

    internal static void Load()
    {
        States.Clear();
        _maps.Clear();
        string path = Path.Combine(Settings.ConfigPath, "DuelArenas.json");
        if (!File.Exists(path)) return;
        try
        {
            using var file = File.OpenRead(path);
            string[] configured = JsonSerializer.Deserialize<string[]>(file);
            if (configured == null || configured.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("请填写决斗地图文件名数组。");
            _maps = configured.Select(map => map.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or InvalidDataException)
        {
            MessageQueue.Instance.Enqueue($"决斗场配置读取失败：{ex.Message}");
        }
    }

    internal static bool IsArena(Map map) => map?.Info != null && _maps.Contains(map.Info.FileName);

    private static bool Ready(PlayerObject player) =>
        player?.Node != null && player.Connection?.Connected == true && !player.Dead && !player.InSafeZone;

    private static bool CanMeet(PlayerObject challenger, PlayerObject guest) =>
        Ready(challenger) && Ready(guest) && challenger != guest &&
        ReferenceEquals(challenger.CurrentMap, guest.CurrentMap) &&
        IsArena(challenger.CurrentMap) && !challenger.CurrentMap.Info.NoFight &&
        Functions.InRange(challenger.CurrentLocation, guest.CurrentLocation, Globals.DataRange);

    private static Challenge GetCurrent(PlayerObject player)
    {
        if (!States.TryGetValue(player, out State state)) return null;
        Challenge challenge = state.PendingOrActive;
        if (challenge is { Accepted: false } && Envir.Main.Time >= challenge.Expires)
        {
            Clear(challenge);
            return null;
        }
        return challenge;
    }

    private static void Clear(Challenge challenge)
    {
        if (States.TryGetValue(challenge.Challenger, out State active) && active.PendingOrActive == challenge)
            active.PendingOrActive = null;
        if (States.TryGetValue(challenge.Guest, out State waiting) && waiting.PendingOrActive == challenge)
            waiting.PendingOrActive = null;
    }

    internal static bool Invite(PlayerObject challenger, PlayerObject guest)
    {
        if (!CanMeet(challenger, guest) || GetCurrent(challenger) != null || GetCurrent(guest) != null)
            return false;
        State active = States.GetOrCreateValue(challenger);
        long now = Envir.Main.Time;
        if (active.NextInvite > now) return false;

        var challenge = new Challenge(challenger, guest, now + InviteLifetime);
        active.NextInvite = now + InviteCooldown;
        active.PendingOrActive = challenge;
        States.GetOrCreateValue(guest).PendingOrActive = challenge;
        challenger.ReceiveChat($"已向 {guest.Name} 发出决斗邀请。", ChatType.System);
        guest.ReceiveChat($"{challenger.Name} 邀请你决斗。请在 30 秒内回复。", ChatType.System);
        return true;
    }

    internal static bool Reply(PlayerObject guest, string challengerName, bool accept)
    {
        Challenge challenge = GetCurrent(guest);
        if (challenge == null || challenge.Accepted || challenge.Guest != guest ||
            !string.Equals(challenge.Challenger.Name, challengerName, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!accept || !CanMeet(challenge.Challenger, guest))
        {
            Clear(challenge);
            challenge.Challenger.ReceiveChat($"{guest.Name} 的决斗邀请未成立。", ChatType.System);
            return !accept;
        }

        challenge.Accepted = true;
        challenge.Challenger.ReceiveChat($"{guest.Name} 已接受，决斗开始。", ChatType.System);
        guest.ReceiveChat($"与 {challenge.Challenger.Name} 的决斗已开始。", ChatType.System);
        return true;
    }

    internal static bool End(PlayerObject player)
    {
        Challenge challenge = GetCurrent(player);
        if (challenge == null) return false;
        Clear(challenge);
        string message = challenge.Accepted ? "本场决斗结束。" : "决斗邀请已取消。";
        challenge.Challenger.ReceiveChat(message, ChatType.System);
        challenge.Guest.ReceiveChat(message, ChatType.System);
        return true;
    }

    internal static bool CanFight(MapObject attacker, PlayerObject target)
    {
        PlayerObject fighter = attacker as PlayerObject ?? (attacker as HeroObject)?.Owner;
        Challenge challenge = GetCurrent(target);
        if (fighter == null || challenge is not { Accepted: true } ||
            !Ready(fighter) || !Ready(target) || !ReferenceEquals(fighter.CurrentMap, target.CurrentMap))
            return false;
        return (challenge.Challenger == fighter && challenge.Guest == target) ||
               (challenge.Challenger == target && challenge.Guest == fighter);
    }
}
