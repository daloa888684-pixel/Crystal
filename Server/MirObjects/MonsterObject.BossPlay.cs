using System.Drawing;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class MonsterObject
{
    // 不沿用战斗中会自动超时的 EXPOwner，也不把旧人物对象留到下次登录。
    private sealed class BossCorpse(int owner, Map map, Point place, byte[] tenths)
    {
        internal readonly int Owner = owner;
        internal readonly Map Map = map;
        internal readonly Point Place = place;
        internal readonly byte[] Tenths = tenths;
        internal int Used;
    }

    private BossCorpse _bossCorpse;

    private void PrepareBossCorpse()
    {
        if (_bossCorpse != null || _scriptCorpseRolled || !Dead || Node == null || Master != null ||
            Harvested || Envir.Time >= DeadTime || CurrentMap == null || CurrentMap.DungeonInstance ||
            CurrentMap.Info.NoDropMonster || Info.Drops.Count == 0 ||
            BossPlay.For(Info)?.Tenths is not { } rates || MapParameters.DropMultiplier(CurrentMap) <= 0 ||
            GetAttacker(EXPOwner) is not PlayerObject { Node: not null, Info.Index: > 0 } owner) return;
        _bossCorpse = new BossCorpse(owner.Info.Index, CurrentMap, CurrentLocation, rates);
    }

    internal bool CanStrikeCorpse(PlayerObject player) =>
        _bossCorpse is { } corpse && corpse.Used < corpse.Tenths.Length &&
        Dead && Node != null && !Harvested && Master == null && Envir.Time < DeadTime &&
        CurrentMap == corpse.Map && CurrentLocation == corpse.Place && !CurrentMap.DungeonInstance &&
        !CurrentMap.Info.NoDropMonster && MapParameters.DropMultiplier(CurrentMap) > 0 &&
        player is { Dead: false, Node: not null } && player.Info.Index == corpse.Owner &&
        player.CurrentMap == CurrentMap && player.Direction <= MirDirection.UpLeft && player.Front == CurrentLocation;

    internal void StrikeCorpse(PlayerObject player)
    {
        var corpse = _bossCorpse;
        if (corpse == null) return;
        lock (corpse)
        {
            if (corpse != _bossCorpse || !CanStrikeCorpse(player)) return;
            // 先占掉本刀。空掉、达到日限或地面放不下也不能补抽。
            int chance = corpse.Tenths[corpse.Used++];
            var prior = EXPOwner;
            try
            {
                EXPOwner = player;
                if (chance > 0) DropAtRate(1, chance);
            }
            finally { EXPOwner = prior; }
            player.ReceiveChat($"鞭尸第 {corpse.Used} 次，按 {chance} 折，剩余 {corpse.Tenths.Length - corpse.Used} 次。", ChatType.Hint);
        }
    }
}
