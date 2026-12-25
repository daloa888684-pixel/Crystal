using S = ServerPackets;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private static bool TryPayCastleRepair(PlayerObject player, ConquestObject castle, long cost, bool needsRepair, Action repair)
    {
        var guild = player.MyGuild;
        if (guild == null || cost < 0 || cost > guild.Gold) return false;
        if (needsRepair && !castle.GuildInfo.CanUseRepairEnergy(guild.Guildindex))
        {
            player.ReceiveChat("城堡能源不足，或本行会没有这座城堡的维修权限。", ChatType.System);
            return false;
        }
        repair();
        if (needsRepair) castle.GuildInfo.TryUseRepairEnergy(guild.Guildindex);
        if (cost == 0) return true;

        guild.Gold -= (uint)cost;
        guild.NeedSave = true;
        guild.SendServerPacket(new S.GuildStorageGoldChange { Type = 2, Amount = (uint)cost });
        return true;
    }
}
