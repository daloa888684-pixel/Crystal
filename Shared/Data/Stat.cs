public sealed class Stats : IEquatable<Stats>
{
    public SortedDictionary<Stat, int> Values { get; set; } = new SortedDictionary<Stat, int>();
    public int Count => Values.Sum(pair => Math.Abs(pair.Value));

    public int this[Stat stat]
    {
        get
        {
            return !Values.TryGetValue(stat, out int result) ? 0 : result;
        }
        set
        {
            if (value == 0)
            {
                if (Values.ContainsKey(stat))
                {
                    Values.Remove(stat);
                }

                return;
            }

            Values[stat] = value;
        }
    }

    public Stats() { }

    public Stats(Stats stats)
    {
        foreach (KeyValuePair<Stat, int> pair in stats.Values)
            this[pair.Key] = (int)Math.Clamp((long)this[pair.Key] + pair.Value, int.MinValue, int.MaxValue);
    }

    public Stats(BinaryReader reader, int version = int.MaxValue, int customVersion = int.MaxValue)
    {
        int count = reader.ReadInt32();

        for (int i = 0; i < count; i++)
            Values[(Stat)reader.ReadByte()] = reader.ReadInt32();
    }

    public void Add(Stats stats)
    {
        foreach (KeyValuePair<Stat, int> pair in stats.Values)
            this[pair.Key] = (int)Math.Clamp((long)this[pair.Key] + pair.Value, int.MinValue, int.MaxValue);
    }

    /// <summary>人物脚本来源和自定义 BUFF 使用，防止极端的正负属性相加后反号。</summary>
    public void AddCapped(Stats stats)
    {
        foreach (var pair in stats.Values)
            this[pair.Key] = (int)Math.Clamp((long)this[pair.Key] + pair.Value, int.MinValue, int.MaxValue);
    }

    public void Save(BinaryWriter writer)
    {
        writer.Write(Values.Count);

        foreach (KeyValuePair<Stat, int> pair in Values)
        {
            writer.Write((byte)pair.Key);
            writer.Write(pair.Value);
        }
    }

    public void Clear()
    {
        Values.Clear();
    }

    public bool Equals(Stats other)
    {
        if (Values.Count != other.Values.Count) return false;

        foreach (KeyValuePair<Stat, int> value in Values)
            if (other[value.Key] != value.Value) return false;

        return true;
    }
}

public enum StatFormula : byte
{
    Health,
    Mana,
    Weight,
    Stat
}

public enum Stat : byte
{
    MinAC = 0,
    MaxAC = 1,
    MinMAC = 2,
    MaxMAC = 3,
    MinDC = 4,
    MaxDC = 5,
    MinMC = 6,
    MaxMC = 7,
    MinSC = 8,
    MaxSC = 9,

    Accuracy = 10,
    Agility = 11,
    HP = 12,
    MP = 13,
    AttackSpeed = 14,
    Luck = 15,
    BagWeight = 16,
    HandWeight = 17,
    WearWeight = 18,
    Reflect = 19,
    Strong = 20,
    Holy = 21,
    Freezing = 22,
    PoisonAttack = 23,

    MagicResist = 30,
    PoisonResist = 31,
    HealthRecovery = 32,
    SpellRecovery = 33,
    PoisonRecovery = 34, //TODO - Should this be in seconds or milliseconds??
    CriticalRate = 35,
    CriticalDamage = 36,

    MaxACRatePercent = 40,
    MaxMACRatePercent = 41,
    MaxDCRatePercent = 42,
    MaxMCRatePercent = 43,
    MaxSCRatePercent = 44,
    AttackSpeedRatePercent = 45,
    HPRatePercent = 46,
    MPRatePercent = 47,
    HPDrainRatePercent = 48,

    ExpRatePercent = 100,
    ItemDropRatePercent = 101,
    GoldDropRatePercent = 102,
    MineRatePercent = 103,
    GemRatePercent = 104,
    FishRatePercent = 105,
    CraftRatePercent = 106,
    SkillGainMultiplier = 107,
    AttackBonus = 108,

    LoverExpRatePercent = 120,
    MentorDamageRatePercent = 121,
    MentorExpRatePercent = 123,
    DamageReductionPercent = 124,
    EnergyShieldPercent = 125,
    EnergyShieldHPGain = 126,
    ManaPenaltyPercent = 127,
    TeleportManaPenaltyPercent = 128,
    Hero = 129,

    //新属性（claude/new-stats，见 Shared/Data/NewStatData.cs 和 Configs/NewStats.ini）
    //接在上一个后面自动编号。上线有存档后不要在它们前面插新值，否则数据库里存的编号会对不上。
    DoubleAttackPercent,      //倍攻：伤害 +X%
    DoubleAttackRatePercent,  //倍攻几率：几率模式下每次攻击 X% 触发倍攻
    CutDamage,                //切割：无视防御的固定附加伤害
    ReflectDamagePercent,     //反伤：受到伤害的 X% 反给攻击者
    DamageReduceValue,        //固定减伤：每次受到的伤害减 X
    PvPDamagePercent,         //对人增伤 X%
    PvEDamagePercent,         //对怪增伤 X%
    BossDamagePercent,        //对 BOSS 增伤 X%
    PvPReducePercent,         //对人减伤 X%（受到玩家/英雄的伤害）
    PvEReducePercent,         //对怪减伤 X%（受到怪物的伤害）
    IgnoreDefencePercent,     //破防：无视目标 X% 防御

    // ET 自定义元素仅供脚本读写。明确指定存档号，保留已有 Stat 的编号。
    EtCustom11 = 141,
    EtCustom12 = 142,
    EtCustom13 = 143,
    EtCustom14 = 144,
    EtCustom15 = 145,
    EtCustom16 = 146,
    EtCustom17 = 147,
    EtCustom18 = 148,
    EtCustom19 = 149,

    EtResistParalysis = 150,
    EtResistToxins = 151,
    EtResistFreeze = 152,

    EtItemProtection = 153,

    EtKillExpBonus = 154,

    EtDamageBoost = 155,
    EtPhysicalAbsorb = 156,
    EtMagicAbsorb = 157,
    EtIgnoreDefenceChance = 158,
    EtDamageResistance = 159,

    EtPlayerDropChance = 160,

    EtCriticalChance = 161,
    EtReflectChance = 162,
    EtCriticalResistance = 163,

    EtFatalChance = 164,
    EtFatalBonus = 165,
    EtFatalDefence = 166,

    EtPierceProtection = 167,
    EtPreventRevival = 168,

    EtResistTame = 169,
    EtResistFireWall = 170,
    EtResistWeb = 171,

    Unknown = 255
}