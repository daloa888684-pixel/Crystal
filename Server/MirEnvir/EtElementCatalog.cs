namespace Server.MirEnvir;

// 脚本属性从 0 编号，VALUE 常量从 1 编号。没有对应的元素继续保持未映射。
internal static class EtElementCatalog
{
    internal static Stat Resolve(int id) => id switch
    {
        0 => Stat.EtCriticalChance,
        1 => Stat.EtDamageBoost,
        2 => Stat.EtPhysicalAbsorb,
        3 => Stat.EtMagicAbsorb,
        4 => Stat.EtIgnoreDefenceChance,
        5 => Stat.EtReflectChance,
        6 => Stat.EtPlayerDropChance,
        7 => Stat.HPRatePercent,
        8 => Stat.MPRatePercent,
        >= 11 and <= 19 => (Stat)((int)Stat.EtCustom11 + id - 11),
        20 => Stat.ItemDropRatePercent,
        21 => Stat.EtItemProtection,
        22 => Stat.EtResistParalysis,
        23 => Stat.EtPierceProtection,
        24 => Stat.EtPreventRevival,
        25 => Stat.EtResistToxins,
        26 => Stat.EtResistTame,
        27 => Stat.EtResistFireWall,
        28 => Stat.EtResistFreeze,
        29 => Stat.EtResistWeb,
        30 => Stat.EtFatalChance,
        31 => Stat.EtFatalBonus,
        32 => Stat.EtFatalDefence,
        33 => Stat.EtCriticalResistance,
        34 => Stat.EtDamageResistance,
        35 => Stat.EtKillExpBonus,
        _ => Stat.Unknown
    };

    internal static int PermanentLimit(Stat stat) => stat == Stat.EtKillExpBonus ? 100000 : 100;

    internal static bool Roll(int chance) =>
        chance >= 100 || (chance > 0 && Envir.Main.Random.Next(100) < chance);

    internal static bool Resist(Server.MirObjects.MapObject target, Stat element)
    {
        if (target.Race is not (ObjectType.Player or ObjectType.Monster) || !Roll(target.Stats[element])) return false;
        target.BroadcastDamageIndicator(DamageType.Miss);
        return true;
    }

    internal static int TimedLimit(Stat stat) => stat is >= Stat.EtCustom11 and <= Stat.EtCustom19
        ? 255 : PermanentLimit(stat);
}
