using Server.MirObjects;

namespace Server.MirEnvir;

internal sealed class ScriptCombatState
{
    private readonly Dictionary<Spell, SkillPower> powers = new();
    private readonly (int Adjustment, long Until)[] speeds = new (int, long)[3];
    private readonly Dictionary<MapObject, Drain> drains = new();
    private long nextDrainCheck;

    [ThreadStatic]
    private static (HumanObject Attacker, Spell Spell) activeSkill;

    internal readonly record struct SkillPower(int PlayerPercent, int PlayerPoints, int MonsterPercent, int MonsterPoints,
        int DefencePercent, int DefencePoints, long Until)
    {
        internal int[] Values(long now) => new[] { PlayerPercent, PlayerPoints, MonsterPercent, MonsterPoints,
            DefencePercent, DefencePoints, Until == long.MaxValue ? 0 : (int)Math.Max(0, (Until - now + 999) / 1000) };
    }

    private sealed record Drain(int Power, long NextTick, int Ticks);

    private static long Now => Envir.Main.Time;

    internal void SetPower(Spell spell, string operation, int[] values, int seconds)
    {
        int[] previous = GetPower(spell).Values(Now);
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = operation switch
            {
                "+" => Math.Clamp(previous[i] + values[i], short.MinValue, short.MaxValue),
                "-" => Math.Clamp(previous[i] - values[i], short.MinValue, short.MaxValue),
                _ => values[i]
            };
        }
        powers[spell] = new SkillPower(values[0], values[1], values[2], values[3], values[4], values[5], EndTime(seconds));
    }

    internal SkillPower GetPower(Spell spell)
    {
        if (!powers.TryGetValue(spell, out SkillPower power)) return default;
        if (power.Until > Now) return power;
        powers.Remove(spell);
        return default;
    }

    internal void SetSpeed(int type, int adjustment, int seconds)
    {
        speeds[type - 1] = (adjustment, EndTime(seconds));
    }

    internal long GetDelay(int type, long delay)
    {
        (int adjustment, long until) = speeds[type - 1];
        if (adjustment == 0 || until <= Now || delay <= 0) return delay;
        return Math.Max(1, delay * (100 - adjustment * 5) / 100);
    }

    internal void ApplyDrain(MapObject target, int power, int seconds)
    {
        drains[target] = new Drain(power, Now + 1000, seconds);
    }

    internal void Process(HumanObject caster)
    {
        if (drains.Count == 0 || nextDrainCheck > Now) return;
        nextDrainCheck = Now + 100;
        if (caster.Dead)
        {
            drains.Clear();
            return;
        }
        foreach (var pair in drains.ToArray())
        {
            (MapObject target, Drain drain) = pair;
            if (target.Dead || target.Node == null || target.CurrentMap != caster.CurrentMap || !target.IsAttackTarget(caster) ||
                !Functions.InRange(target.CurrentLocation, caster.CurrentLocation, Globals.DataRange))
            {
                drains.Remove(target);
                continue;
            }
            if (drain.NextTick > Now) continue;

            int before = target.Health;
            using (EnterSkill(caster, Spell.Vampirism))
                target.Attacked(caster, drain.Power, DefenceType.MAC, false);
            int drained = Math.Max(0, before - target.Health);
            if (drained > 0) caster.ChangeHP(drained);
            if (drain.Ticks <= 1 || target.Dead) drains.Remove(target);
            else drains[target] = drain with { NextTick = Now + 1000, Ticks = drain.Ticks - 1 };
        }
    }

    /// <summary>这个人正在结算的技能；普通攻击是 None（claude/gom-cmd3-combat）。</summary>
    internal static Spell ActiveSpell(HumanObject attacker) => activeSkill.Attacker == attacker ? activeSkill.Spell : Spell.None;

    internal static SkillScope EnterSkill(HumanObject caster, Spell spell)
    {
        return new SkillScope(caster, spell);
    }

    internal readonly struct SkillScope : IDisposable
    {
        private readonly (HumanObject Attacker, Spell Spell) previous;

        internal SkillScope(HumanObject caster, Spell spell)
        {
            previous = activeSkill;
            activeSkill = (caster, spell);
        }

        public void Dispose() => activeSkill = previous;
    }

    internal static void AdjustHit(HumanObject attacker, MapObject victim, ref int damage, ref int armour)
    {
        if (activeSkill.Attacker != attacker || activeSkill.Spell == Spell.None) return;
        Spell spell = activeSkill.Spell;
        if (attacker.ScriptCombat is { } offense)
        {
            SkillPower power = offense.GetPower(spell);
            damage = victim is MonsterObject
                ? Scale(damage, power.MonsterPercent, power.MonsterPoints)
                : Scale(damage, power.PlayerPercent, power.PlayerPoints);
        }
        if (victim is HumanObject { ScriptCombat: { } defense })
        {
            SkillPower power = defense.GetPower(spell);
            armour = Scale(armour, power.DefencePercent, power.DefencePoints);
        }
    }

    private static int Scale(int input, int percent, int points)
    {
        if (percent == 0 && points == 0) return input;
        return (int)Math.Clamp(input + (long)input * percent / 100 + points, 0, int.MaxValue);
    }

    private static long EndTime(int seconds) => seconds == 0 ? long.MaxValue : Now + seconds * 1000L;
}
