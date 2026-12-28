using Server.MirObjects;

namespace Server.MirEnvir;

/// <summary>一次离线挂机：从什么时候开始、最多算几分钟、一分钟几点经验。存在 Server.MirExtra.json 里。</summary>
public sealed class OfflinePlayRecord
{
    public DateTime FromUtc { get; set; }
    public int Minutes { get; set; }
    public long ExpPerMinute { get; set; }
}

/// <summary>
/// OFFLINEPLAY、OFFLINE（claude/gom-cmd5-life）。人直接下线，不站在地图上；下次上线按离开了几分钟一次给经验。
/// 只在上线时算一次，算完就清掉，所以反复上下线多拿不到。
/// </summary>
internal static class ClassicGomOffline
{
    internal const int MostMinutes = 7 * 24 * 60;

    internal static void Leave(PlayerObject player, int minutes, long expPerMinute)
    {
        player.Extra.OfflinePlay = new OfflinePlayRecord { FromUtc = DateTime.UtcNow, Minutes = minutes, ExpPerMinute = expPerMinute };
        GomAdminRates.LeaveOffline(player); // 等这一页跑完再断开
    }

    internal static void Claim(PlayerObject player)
    {
        if (player.Extra.OfflinePlay is not { } record) return;
        long away = Math.Clamp((long)(DateTime.UtcNow - record.FromUtc).TotalMinutes, 0, Math.Clamp(record.Minutes, 0, MostMinutes));
        if (away > 0 && record.ExpPerMinute > 0 && (!player.CanGainExp || player.CurrentMap?.Info.NoExperience == true))
        {
            record.Minutes = (int)away; // 分钟数到这里为止，后面在线的时间不算
            player.ReceiveChat($"离线挂机算了 {away} 分钟。这张地图不给经验，先留着，换张地图再上线就给你。", ChatType.System);
            return;
        }
        player.Extra.OfflinePlay = null;
        long exp = Math.Min(uint.MaxValue, away * Math.Clamp(record.ExpPerMinute, 0, int.MaxValue));
        if (exp == 0) { player.ReceiveChat("离线挂机不到一分钟，没有经验。", ChatType.System); return; }
        player.ReceiveChat($"离线挂机算了 {away} 分钟，得到 {exp:N0} 点经验。", ChatType.System);
        player.GainExp((uint)exp);
    }
}
