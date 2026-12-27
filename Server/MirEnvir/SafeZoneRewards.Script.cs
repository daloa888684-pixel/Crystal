using Server.MirNetwork;
using Server.MirObjects;

namespace Server.MirEnvir;

/// <summary>脚本 SETAUTOGETEXP 设的在线泡经验（claude/gom-cmd2-maps）。只在内存里，下线就没了。</summary>
internal static partial class SafeZoneRewards
{
    private sealed record ScriptRule(int Seconds, uint Experience, bool SafeOnly, string MapFile);

    private sealed class ScriptSession(PlayerObject player, ScriptRule rule)
    {
        public PlayerObject Player { get; } = player;
        public ScriptRule Rule { get; } = rule;
        public long? NextReward { get; set; }
    }

    private static readonly List<ScriptSession> Scripted = [];

    internal static void SetScript(PlayerObject player, int seconds, uint experience, bool safeOnly, string mapFile)
    {
        var rule = new ScriptRule(seconds, experience, safeOnly, mapFile);
        int index = Scripted.FindIndex(session => session.Player == player);
        if (index < 0) Scripted.Add(new ScriptSession(player, rule));
        else if (Scripted[index].Rule != rule) Scripted[index] = new ScriptSession(player, rule); // 一样的再设一次不重新计时
    }

    internal static void ClearScript(PlayerObject player) => Scripted.RemoveAll(session => session.Player == player);

    private static bool ScriptApplies(PlayerObject player) => Scripted.Count > 0 && Scripted.Any(session => session.Player == player && Applies(session));

    private static bool Applies(ScriptSession session)
    {
        var (player, rule) = (session.Player, session.Rule);
        return player.Connection is { Connected: true, Stage: GameStage.Game } && !player.Dead && player.CurrentMap?.Info is { } map &&
            (!rule.SafeOnly || player.InSafeZone) &&
            (rule.MapFile == null || string.Equals(rule.MapFile, map.ScriptMirrorAlias ?? map.FileName, StringComparison.OrdinalIgnoreCase));
    }

    private static void ProcessScripts(Envir world)
    {
        if (Scripted.Count == 0) return;
        Scripted.RemoveAll(session => session.Player.Node == null);
        // 加经验可能跑升级脚本，脚本里又会改这个列表。
        foreach (var session in Scripted.ToArray())
        {
            if (!Applies(session))
            {
                session.NextReward = null;
                continue;
            }
            long interval = session.Rule.Seconds * 1000L;
            session.NextReward ??= world.Time + interval;
            if (world.Time < session.NextReward) continue;
            session.NextReward = world.Time + interval;
            session.Player.GainExp(session.Rule.Experience);
        }
    }
}
