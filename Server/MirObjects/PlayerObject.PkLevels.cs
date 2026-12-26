using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    private bool OrdinaryPk(PlayerObject attacker) =>
        attacker != this && CurrentMap != null && attacker.CurrentMap == CurrentMap &&
        !InSafeZone && !attacker.InSafeZone && !CurrentMap.Info.NoFight && !CrossSiege.IsCenter &&
        !WarZone && !attacker.WarZone && !DuelArena.IsArena(CurrentMap) &&
        !MapParameters.FreeForAll(CurrentMap) && !AtWar(attacker);

    internal bool LevelProtected(PlayerObject attacker)
    {
        var policy = PKRules.Levels;
        return policy.Protects && attacker != null && OrdinaryPk(attacker) &&
            policy.Blocks(attacker.Level, Level, PKRules.IsRed(PKPoints));
    }

    private void SettleLevelPk(MapObject source)
    {
        var policy = PKRules.Levels;
        // 只认本次直接致死命中。不能从之前的攻击者回填毒伤、脚本或地图死亡。
        if (!policy.Settles || source is not PlayerObject killer || killer != LastHitter ||
            killer.Dead || killer.Node == null || killer.Account == null || Account == null ||
            killer.Account.Index == Account.Index || !OrdinaryPk(killer) || CurrentMap.Info.NoExperience)
            return;

        ushort before = Level;
        long beforeExp = Experience;
        if (policy.LoseLevel && policy.LoseLevels > 0)
            Level = (ushort)Math.Max(1, Level - policy.LoseLevels);
        if (policy.LoseExperience && policy.LoseExp > 0)
            Experience = Experience <= policy.LoseExp ? 0 : Experience - policy.LoseExp;
        if (before != Level)
        {
            // 此时人物已经死亡。降级只重算属性，不能调用会回血、触发升级脚本的 LevelUp。
            RefreshStats();
            if (MaxExperience > 0) Experience = Math.Min(Experience, MaxExperience - 1);
            if (!IsGM) Envir.CheckRankUpdate(Info);
        }
        if (before != Level || beforeExp != Experience) SendPkLevel();
        killer.GrantPkLevel(policy);
    }

    private void GrantPkLevel(PKRules.LevelPolicy policy)
    {
        int addLevels = policy.GainLevel ? policy.GainLevels : 0;
        int addExp = policy.GainExperience ? policy.GainExp : 0;
        if (!CanGainExp || (addLevels == 0 && addExp == 0)) return;

        var limits = LevelLimits.Current;
        int stop = limits.StopLevel(Level, script: false);
        if (Level >= stop) return;
        ushort before = Level;
        long start = Experience;
        if (addLevels > 0)
        {
            Level = (ushort)Math.Min(stop, Level + addLevels);
            RefreshLevelStats();
        }
        if (addExp > 0 && !limits.AtLimit(Level))
        {
            long amount = Experience > long.MaxValue - addExp ? long.MaxValue : Experience + addExp;
            while (Level < stop && MaxExperience > 0 && amount >= MaxExperience)
            {
                amount -= MaxExperience;
                Level++;
                RefreshLevelStats();
            }
            Experience = amount;
        }
        if (before != Level)
        {
            var result = Level;
            LevelUp();
            ScriptTriggers.OnEtPlayerLevelUp(this, before, result);
        }
        else if (Experience != start) SendPkLevel();
    }

    private void SendPkLevel() => Enqueue(new S.LevelChanged
        { Level = Level, Experience = Experience, MaxExperience = MaxExperience });
}
