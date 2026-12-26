/// <summary>
/// 新属性（倍攻、切割、反伤……）的名字表，服务端和客户端共用（claude/new-stats）。
/// 也负责“按属性名找属性”：脚本、配置里写中文名或 Stat 英文名都认。
/// 算法和参数在服务端 Server/MirEnvir/NewStatSystem.cs 和 Configs/NewStats.ini。
/// </summary>
public static class NewStatInfo
{
    public sealed class Entry
    {
        public Stat Stat;
        public string Name;     //显示名
        public bool Percent;    //数值带不带 %
        public string[] Alias;  //脚本/配置里还能这么写
    }

    /// <summary>所有新属性，按物品提示里显示的顺序。</summary>
    public static readonly Entry[] All =
    {
        new Entry { Stat = Stat.DoubleAttackPercent,     Name = "倍攻",     Percent = true,  Alias = new[] { "倍攻伤害", "倍攻百分比" } },
        new Entry { Stat = Stat.DoubleAttackRatePercent, Name = "倍攻几率", Percent = true,  Alias = new[] { "倍攻概率" } },
        new Entry { Stat = Stat.CutDamage,               Name = "切割",     Percent = false, Alias = new[] { "切割伤害" } },
        new Entry { Stat = Stat.ReflectDamagePercent,    Name = "反伤",     Percent = true,  Alias = new[] { "伤害反弹", "反伤百分比" } },
        new Entry { Stat = Stat.DamageReduceValue,       Name = "固定减伤", Percent = false, Alias = new[] { "减伤值" } },
        new Entry { Stat = Stat.PvPDamagePercent,        Name = "对人增伤", Percent = true,  Alias = new[] { "人物增伤", "PK增伤" } },
        new Entry { Stat = Stat.PvEDamagePercent,        Name = "对怪增伤", Percent = true,  Alias = new[] { "怪物增伤", "打怪增伤" } },
        new Entry { Stat = Stat.BossDamagePercent,       Name = "BOSS增伤", Percent = true,  Alias = new[] { "对BOSS增伤", "首领增伤" } },
        new Entry { Stat = Stat.PvPReducePercent,        Name = "对人减伤", Percent = true,  Alias = new[] { "人物减伤", "PK减伤" } },
        new Entry { Stat = Stat.PvEReducePercent,        Name = "对怪减伤", Percent = true,  Alias = new[] { "怪物减伤" } },
        new Entry { Stat = Stat.IgnoreDefencePercent,    Name = "破防",     Percent = true,  Alias = new[] { "无视防御" } },
        new Entry { Stat = Stat.EtDamageBoost, Name = "攻击伤害加成", Percent = true, Alias = new[] { "元素1", "VALUE2" } },
        new Entry { Stat = Stat.EtPhysicalAbsorb, Name = "物理伤害吸收", Percent = true, Alias = new[] { "元素2", "VALUE3" } },
        new Entry { Stat = Stat.EtMagicAbsorb, Name = "魔法伤害吸收", Percent = true, Alias = new[] { "元素3", "VALUE4" } },
        new Entry { Stat = Stat.EtIgnoreDefenceChance, Name = "忽视防御几率", Percent = true, Alias = new[] { "元素4", "VALUE5" } },
        new Entry { Stat = Stat.EtDamageResistance, Name = "攻击伤害抗性", Percent = true, Alias = new[] { "元素34", "VALUE35" } },
        new Entry { Stat = Stat.EtKillExpBonus, Name = "杀怪经验倍率", Percent = true, Alias = new[] { "元素35", "VALUE36" } },
        new Entry { Stat = Stat.EtPlayerDropChance, Name = "人物爆率", Percent = true, Alias = new[] { "元素6", "VALUE7" } },
        new Entry { Stat = Stat.EtCriticalChance, Name = "暴击几率增加", Percent = true, Alias = new[] { "元素0", "VALUE1" } },
        new Entry { Stat = Stat.EtReflectChance, Name = "伤害反弹几率", Percent = true, Alias = new[] { "元素5", "VALUE6" } },
        new Entry { Stat = Stat.EtCriticalResistance, Name = "暴击抗性", Percent = true, Alias = new[] { "元素33", "VALUE34" } },
        new Entry { Stat = Stat.EtFatalChance, Name = "致命一击几率", Percent = true, Alias = new[] { "元素30", "VALUE31" } },
        new Entry { Stat = Stat.EtFatalBonus, Name = "致命一击伤害增加", Percent = true, Alias = new[] { "元素31", "VALUE32" } },
        new Entry { Stat = Stat.EtFatalDefence, Name = "致命一击防御", Percent = true, Alias = new[] { "元素32", "VALUE33" } },
        new Entry { Stat = Stat.EtItemProtection, Name = "物品防爆", Percent = true, Alias = new[] { "防爆几率", "元素21", "VALUE22" } },
        new Entry { Stat = Stat.EtResistParalysis, Name = "防止麻痹", Percent = true, Alias = new[] { "元素22", "VALUE23" } },
        new Entry { Stat = Stat.EtPierceProtection, Name = "防止护身", Percent = true, Alias = new[] { "元素23", "VALUE24" } },
        new Entry { Stat = Stat.EtPreventRevival, Name = "防止复活", Percent = true, Alias = new[] { "元素24", "VALUE25" } },
        new Entry { Stat = Stat.EtResistToxins, Name = "防止全毒", Percent = true, Alias = new[] { "元素25", "VALUE26" } },
        new Entry { Stat = Stat.EtResistTame, Name = "防止诱惑", Percent = true, Alias = new[] { "元素26", "VALUE27" } },
        new Entry { Stat = Stat.EtResistFireWall, Name = "防止火墙", Percent = true, Alias = new[] { "元素27", "VALUE28" } },
        new Entry { Stat = Stat.EtResistWeb, Name = "防止蛛网", Percent = true, Alias = new[] { "元素29", "VALUE30" } },
        new Entry { Stat = Stat.EtResistFreeze, Name = "防止冰冻", Percent = true, Alias = new[] { "元素28", "VALUE29" } },
        new Entry { Stat = Stat.EtCustom11, Name = "自定义元素11", Alias = new[] { "元素11", "VALUE12" } },
        new Entry { Stat = Stat.EtCustom12, Name = "自定义元素12", Alias = new[] { "元素12", "VALUE13" } },
        new Entry { Stat = Stat.EtCustom13, Name = "自定义元素13", Alias = new[] { "元素13", "VALUE14" } },
        new Entry { Stat = Stat.EtCustom14, Name = "自定义元素14", Alias = new[] { "元素14", "VALUE15" } },
        new Entry { Stat = Stat.EtCustom15, Name = "自定义元素15", Alias = new[] { "元素15", "VALUE16" } },
        new Entry { Stat = Stat.EtCustom16, Name = "自定义元素16", Alias = new[] { "元素16", "VALUE17" } },
        new Entry { Stat = Stat.EtCustom17, Name = "自定义元素17", Alias = new[] { "元素17", "VALUE18" } },
        new Entry { Stat = Stat.EtCustom18, Name = "自定义元素18", Alias = new[] { "元素18", "VALUE19" } },
        new Entry { Stat = Stat.EtCustom19, Name = "自定义元素19", Alias = new[] { "元素19", "VALUE20" } },
    };

    /// <summary>引擎原有属性的中文名（只用来按名字找属性，物品提示原版已有）。</summary>
    private static readonly (string Name, Stat Stat)[] OldNames =
    {
        ("防御下限", Stat.MinAC), ("防御上限", Stat.MaxAC), ("防御", Stat.MaxAC),
        ("魔御下限", Stat.MinMAC), ("魔御上限", Stat.MaxMAC), ("魔御", Stat.MaxMAC),
        ("攻击下限", Stat.MinDC), ("攻击上限", Stat.MaxDC), ("攻击", Stat.MaxDC),
        ("魔法下限", Stat.MinMC), ("魔法上限", Stat.MaxMC), ("魔法", Stat.MaxMC),
        ("道术下限", Stat.MinSC), ("道术上限", Stat.MaxSC), ("道术", Stat.MaxSC),
        ("准确", Stat.Accuracy), ("敏捷", Stat.Agility), ("生命", Stat.HP), ("血", Stat.HP), ("魔力", Stat.MP), ("蓝", Stat.MP),
        ("攻速", Stat.AttackSpeed), ("攻击速度", Stat.AttackSpeed), ("幸运", Stat.Luck),
        ("反弹", Stat.Reflect), ("反弹几率", Stat.Reflect), ("强度", Stat.Strong), ("神圣", Stat.Holy),
        ("魔法躲避", Stat.MagicResist), ("毒物躲避", Stat.PoisonResist), ("生命恢复", Stat.HealthRecovery), ("魔法恢复", Stat.SpellRecovery),
        ("暴击", Stat.CriticalRate), ("暴击几率", Stat.CriticalRate), ("暴伤", Stat.CriticalDamage), ("暴击伤害", Stat.CriticalDamage),
        ("吸血", Stat.HPDrainRatePercent), ("减伤", Stat.DamageReductionPercent), ("百分比减伤", Stat.DamageReductionPercent),
        ("经验", Stat.ExpRatePercent), ("经验加成", Stat.ExpRatePercent), ("爆率", Stat.ItemDropRatePercent), ("爆率加成", Stat.ItemDropRatePercent),
        ("金币", Stat.GoldDropRatePercent), ("金币加成", Stat.GoldDropRatePercent),
        ("生命百分比", Stat.HPRatePercent), ("魔力百分比", Stat.MPRatePercent), ("攻击加成", Stat.AttackBonus),
    };

    private static readonly Dictionary<Stat, Entry> ByStat = new Dictionary<Stat, Entry>();
    private static readonly Dictionary<string, Stat> ByName = new Dictionary<string, Stat>(StringComparer.OrdinalIgnoreCase);

    static NewStatInfo()
    {
        foreach (var pair in OldNames) ByName[pair.Name] = pair.Stat;

        foreach (Entry e in All)
        {
            ByStat[e.Stat] = e;
            ByName[e.Name] = e.Stat;
            foreach (string a in e.Alias) ByName[a] = e.Stat;
        }
    }

    public static bool IsNewStat(Stat stat) => ByStat.ContainsKey(stat);

    /// <summary>新属性的中文名，不是新属性返回 null。</summary>
    public static string GetName(Stat stat) => ByStat.TryGetValue(stat, out Entry e) ? e.Name : null;

    public static bool IsPercent(Stat stat) => ByStat.TryGetValue(stat, out Entry e) && e.Percent;

    /// <summary>"倍攻 +10%" / "切割 +50"。</summary>
    public static string Format(Stat stat, int value)
    {
        string name = GetName(stat) ?? stat.ToString();
        return string.Format("{0} {1}{2}{3}", name, value >= 0 ? "+" : "", value, IsPercent(stat) ? "%" : "");
    }

    /// <summary>按名字找属性：新属性中文名/别名、原有属性中文名、Stat 英文名（不分大小写）。</summary>
    public static bool TryParse(string name, out Stat stat)
    {
        stat = Stat.Unknown;
        if (string.IsNullOrWhiteSpace(name)) return false;
        name = name.Trim();

        if (ByName.TryGetValue(name, out stat)) return true;

        if (Enum.TryParse(name, true, out stat) && Enum.IsDefined(typeof(Stat), stat) && stat != Stat.Unknown) return true;

        stat = Stat.Unknown;
        return false;
    }
}
