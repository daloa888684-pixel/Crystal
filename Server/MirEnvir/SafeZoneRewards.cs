using System.Runtime.CompilerServices;
using System.Text.Json;
using Server.MirNetwork;
using Server.MirObjects;

namespace Server.MirEnvir;

internal static partial class SafeZoneRewards
{
    private sealed record Rule(int Seconds, uint Experience, long Points);

    private sealed class Session(Map map, long nextReward)
    {
        public Map Map { get; } = map;
        public long NextReward { get; set; } = nextReward;
    }

    private static readonly ConditionalWeakTable<PlayerObject, Session> Sessions = new();
    private static Dictionary<string, Rule> _rules = new(StringComparer.OrdinalIgnoreCase);

    internal static void Load()
    {
        Sessions.Clear();
        _rules.Clear();
        string path = Path.Combine(Settings.ConfigPath, "SafeZoneRewards.json");
        if (!File.Exists(path)) return;

        try
        {
            using var file = File.OpenRead(path);
            var config = JsonSerializer.Deserialize<Dictionary<string, Rule>>(file);
            if (config == null) throw new InvalidDataException("配置应包含以地图文件名为键的对象。");

            var rules = new Dictionary<string, Rule>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, rule) in config)
            {
                if (string.IsNullOrWhiteSpace(name) || rule == null || rule.Seconds < 1 || rule.Points < 0 ||
                    (rule.Experience == 0 && rule.Points == 0) || !rules.TryAdd(name.Trim(), rule))
                    throw new InvalidDataException($"地图 {name} 的安全区泡点规则无效或重复。");
            }

            _rules = rules;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or InvalidDataException)
        {
            MessageQueue.Instance.Enqueue($"安全区泡点配置读取失败：{ex.Message}");
        }
    }

    internal static void Reset(PlayerObject player)
    {
        if (_rules.Count != 0) Sessions.Remove(player);
    }

    internal static void Process(Envir world)
    {
        ProcessScripts(world); //脚本设的在线泡经验（claude/gom-cmd2-maps，见 SafeZoneRewards.Script.cs）
        if (_rules.Count == 0) return;

        // Receiving a reward may run a player script that changes the online list.
        foreach (PlayerObject player in world.Players.ToArray())
        {
            Map map = player.CurrentMap;
            if (player.Connection is not { Connected: true, Stage: GameStage.Game } ||
                player.Dead || !player.InSafeZone || map?.Info == null ||
                ScriptApplies(player) || //这时由脚本那份给，不给两份（claude/gom-cmd2-maps）
                !_rules.TryGetValue(map.Info.FileName, out Rule rule))
            {
                Sessions.Remove(player);
                continue;
            }

            long interval = rule.Seconds * 1000L;
            if (!Sessions.TryGetValue(player, out Session session) || session.Map != map)
            {
                Sessions.Remove(player);
                Sessions.Add(player, new Session(map, world.Time + interval));
                continue;
            }

            if (world.Time < session.NextReward) continue;
            session.NextReward = world.Time + interval;

            if (rule.Points > 0 && CurrencySystem.TrySlot("GAMEPOINT", out int slot))
                CurrencySystem.Change(player, slot, "+", rule.Points);
            if (rule.Experience > 0) player.GainExp(rule.Experience);
        }
    }
}
