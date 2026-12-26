namespace Server.MirEnvir;

// 脚本属性从 0 编号，VALUE 常量从 1 编号。没有对应的元素继续保持未映射。
internal static class EtElementCatalog
{
    internal static Stat Resolve(int id) => id switch
    {
        7 => Stat.HPRatePercent,
        8 => Stat.MPRatePercent,
        >= 11 and <= 19 => (Stat)((int)Stat.EtCustom11 + id - 11),
        20 => Stat.ItemDropRatePercent,
        21 => Stat.EtItemProtection,
        22 => Stat.EtResistParalysis,
        25 => Stat.EtResistToxins,
        28 => Stat.EtResistFreeze,
        _ => Stat.Unknown
    };

    internal static int TimedLimit(Stat stat) => stat is >= Stat.EtCustom11 and <= Stat.EtCustom19 ? 255 : 100;
}
