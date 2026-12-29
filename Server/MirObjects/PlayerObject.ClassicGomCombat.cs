using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>老 GOM 有时间的倍攻、吸收伤害、防秒杀（claude/gom-cmd4-combat）。只在内存里，下线就没了。</summary>
public partial class PlayerObject
{
    internal const int ClassicElementSource = -3;

    private sealed class ClassicGomEdge
    {
        public readonly (int Rate, long Until)[] Damage = [(100, 0), (100, 0), (100, 0)]; // 0 全部 1 玩家 2 怪物
        public readonly Dictionary<string, (int Percent, long Until)> Absorb = new(StringComparer.OrdinalIgnoreCase);
        public (long Least, long Left, bool Percent, long Until) Guard;
        public long FullExp; // HIGHLEVELKILLMONFIXEXP 到什么时候
        public long Next = long.MaxValue;
    }

    private ClassicGomEdge _classicGomEdge;

    private static long ClassicGomUntil(long seconds) => seconds < 0 ? long.MaxValue : Envir.Time + seconds * 1000;

    private void ClassicGomEdgeUntil(long until) => _classicGomEdge.Next = Math.Min(_classicGomEdge.Next, until);

    internal void SetClassicGomDamage(int target, int rate, long seconds)
    {
        long until = ClassicGomUntil(seconds);
        (_classicGomEdge ??= new()).Damage[target] = (rate, until);
        ClassicGomEdgeUntil(until);
    }

    /// <param name="monster">* = 所有怪。</param>
    internal void SetClassicGomAbsorb(string monster, int percent, long seconds)
    {
        long until = ClassicGomUntil(seconds);
        (_classicGomEdge ??= new()).Absorb[monster] = (percent, until);
        ClassicGomEdgeUntil(until);
    }

    internal void SetClassicGomGuard(long least, long left, bool percent, long seconds) =>
        (_classicGomEdge ??= new()).Guard = (least, left, percent, ClassicGomUntil(seconds));

    /// <summary>等级高了打怪经验不减，管这么多秒。0 = 马上停。</summary>
    internal void SetClassicGomFullExp(long seconds)
    {
        GomFullMonsterExp = seconds > 0;
        (_classicGomEdge ??= new()).FullExp = seconds > 0 ? ClassicGomUntil(seconds) : 0;
        if (seconds > 0) ClassicGomEdgeUntil(_classicGomEdge.FullExp);
    }

    /// <summary>CHANGEDAMAGE：这个人打出去的。</summary>
    internal int ClassicGomOutgoing(MapObject target, int damage)
    {
        if (_classicGomEdge is not { } edge) return damage;
        long result = damage;
        foreach (int kind in new[] { 0, target is MonsterObject ? 2 : 1 })
            if (edge.Damage[kind] is var boost && boost.Until > Envir.Time) result = result * boost.Rate / 100;
        return (int)Math.Min(int.MaxValue, result);
    }

    /// <summary>STRUCKDAMAGEABSORB 和 PROTECTHP：这个人挨的。</summary>
    internal int ClassicGomIncoming(MapObject attacker, int damage)
    {
        if (_classicGomEdge is not { } edge) return damage;
        if (attacker is MonsterObject monster && edge.Absorb.Count > 0)
        {
            int percent = new[] { "*", monster.Info.Name, monster.Info.GameName, monster.Info.LegacyGameName }.Max(name => name != null && edge.Absorb.TryGetValue(name, out var absorb) && absorb.Until > Envir.Time ? absorb.Percent : 0);
            damage = (int)((long)damage * (100 - percent) / 100);
        }

        var guard = edge.Guard;
        if (guard.Until <= Envir.Time || damage < HP) return damage;
        int most = Stats[Stat.HP];
        long least = guard.Percent ? most * guard.Least / 100 : guard.Least, left = Math.Max(1, guard.Percent ? most * guard.Left / 100 : guard.Left);
        if (HP < least || left >= HP) return damage;
        ScriptTriggers.ClassicGomEvent(this, "ProtectHP");
        return (int)(HP - left);
    }

    /// <summary>到时间的倍攻，跑 [@ChangePowerTimeOut编号]。</summary>
    internal void ProcessClassicGomEdge()
    {
        if (_classicGomEdge is not { } edge || Envir.Time < edge.Next) return;
        edge.Next = long.MaxValue;
        for (int kind = 0; kind < edge.Damage.Length; kind++)
        {
            long until = edge.Damage[kind].Until;
            if (until == 0) continue;
            if (until > Envir.Time) { ClassicGomEdgeUntil(until); continue; }
            edge.Damage[kind] = (100, 0);
            ScriptTriggers.ClassicGomEvent(this, "ChangePowerTimeOut" + kind.ToString(CultureInfo.InvariantCulture));
        }
        if (edge.FullExp != 0)
        {
            if (edge.FullExp > Envir.Time) ClassicGomEdgeUntil(edge.FullExp);
            else (edge.FullExp, GomFullMonsterExp) = (0, false);
        }
        foreach (var (monster, absorb) in edge.Absorb.ToArray())
        {
            if (absorb.Until <= Envir.Time) edge.Absorb.Remove(monster);
            else ClassicGomEdgeUntil(absorb.Until);
        }
    }
}
