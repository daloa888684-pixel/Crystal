using S = ServerPackets;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private static bool TryPayCastleRepair(PlayerObject player, ConquestObject castle, long cost, Action repair, Func<bool> repaired)
    {
        var guild = player.MyGuild;
        if (guild == null || guild.Guildindex != castle.GuildInfo.Owner || cost < 0 || cost > guild.Gold) return false;
        if (!castle.GuildInfo.CanUseRepairEnergy(guild.Guildindex))
        {
            player.ReceiveChat("城堡能源不足，或本行会没有这座城堡的维修权限。", ChatType.System);
            return false;
        }
        repair();
        // 未能放回原位时，单位仍旧缺失。不扣能源，也不发会金变动。
        if (!repaired()) return false;
        castle.GuildInfo.TryUseRepairEnergy(guild.Guildindex);
        if (cost == 0) return true;

        guild.Gold -= (uint)cost;
        guild.NeedSave = true;
        guild.SendServerPacket(new S.GuildStorageGoldChange { Type = 2, Amount = (uint)cost });
        return true;
    }
}
