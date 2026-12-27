// SPDX-License-Identifier: GPL-3.0-only
using Server.MirDatabase;
using Server.MirEnvir;

namespace StatTool;

/// <summary>引擎里的英文选项和表格里中文写法的对照。</summary>
public static class Names
{
    public static string Item(ItemInfo info) => Pick(info.FriendlyName, info.Name);
    public static string Monster(MonsterInfo info) => Pick(info.GameName, info.Name);
    public static string Magic(MagicInfo info) => Pick(DisplayNames.Magic(info.Name), info.Name);
    public static string Map(MapInfo info) => Pick(DisplayNames.Map(info.FileName, info.Title), info.FileName);
    private static string Pick(string shown, string inner) => string.IsNullOrWhiteSpace(shown) ? inner : shown;

    public static readonly Dictionary<ItemType, string> Types = new()
    {
        [ItemType.Nothing] = "其他", [ItemType.Weapon] = "武器", [ItemType.Armour] = "衣服", [ItemType.Helmet] = "头盔", [ItemType.Necklace] = "项链", [ItemType.Bracelet] = "手镯",
        [ItemType.Ring] = "戒指", [ItemType.Amulet] = "护身符", [ItemType.Belt] = "腰带", [ItemType.Boots] = "鞋子", [ItemType.Stone] = "守护石", [ItemType.Torch] = "火把",
        [ItemType.Potion] = "药水", [ItemType.Ore] = "矿石", [ItemType.Meat] = "肉", [ItemType.CraftingMaterial] = "材料", [ItemType.Scroll] = "卷轴", [ItemType.Gem] = "宝石",
        [ItemType.Mount] = "坐骑", [ItemType.Book] = "技能书", [ItemType.Script] = "脚本物品", [ItemType.Reins] = "缰绳", [ItemType.Bells] = "铃铛", [ItemType.Saddle] = "马鞍",
        [ItemType.Ribbon] = "丝带", [ItemType.Mask] = "面具", [ItemType.Food] = "食物", [ItemType.Hook] = "鱼钩", [ItemType.Float] = "鱼漂", [ItemType.Bait] = "鱼饵",
        [ItemType.Finder] = "探鱼器", [ItemType.Reel] = "渔线轮", [ItemType.Fish] = "鱼", [ItemType.Quest] = "任务物品", [ItemType.Awakening] = "觉醒材料", [ItemType.Pets] = "宠物",
        [ItemType.Transform] = "变身", [ItemType.Deco] = "装饰", [ItemType.Socket] = "镶嵌", [ItemType.MonsterSpawn] = "召唤物", [ItemType.SiegeAmmo] = "攻城弹药", [ItemType.SealedHero] = "封印英雄",
        [ItemType.Hat] = "斗笠", [ItemType.Veil] = "面巾", [ItemType.Shield] = "盾牌", [ItemType.SoulOrb] = "魂珠", [ItemType.BloodStone] = "血石", [ItemType.Medal] = "勋章",
    };

    public static readonly Dictionary<ItemGrade, string> Grades = new()
    {
        [ItemGrade.None] = "没分", [ItemGrade.Common] = "普通", [ItemGrade.Rare] = "稀有", [ItemGrade.Legendary] = "传说", [ItemGrade.Mythical] = "神话", [ItemGrade.Heroic] = "英雄",
    };

    public static readonly Dictionary<RequiredType, string> Needs = new()
    {
        [RequiredType.Level] = "等级", [RequiredType.MaxAC] = "防御上限", [RequiredType.MaxMAC] = "魔御上限", [RequiredType.MaxDC] = "攻击上限", [RequiredType.MaxMC] = "魔法上限", [RequiredType.MaxSC] = "道术上限",
        [RequiredType.MaxLevel] = "等级不超过", [RequiredType.MinAC] = "防御下限", [RequiredType.MinMAC] = "魔御下限", [RequiredType.MinDC] = "攻击下限", [RequiredType.MinMC] = "魔法下限", [RequiredType.MinSC] = "道术下限",
    };

    public static readonly Dictionary<RequiredGender, string> Genders = new() { [RequiredGender.None] = "男女都行", [RequiredGender.Male] = "男", [RequiredGender.Female] = "女" };

    public static readonly (RequiredClass, string)[] Classes = [(RequiredClass.Warrior, "战士"), (RequiredClass.Wizard, "法师"), (RequiredClass.Taoist, "道士"), (RequiredClass.Assassin, "刺客"), (RequiredClass.Archer, "弓箭手")];

    public static string Class(MirClass job) => job switch { MirClass.Warrior => "战士", MirClass.Wizard => "法师", MirClass.Taoist => "道士", MirClass.Assassin => "刺客", MirClass.Archer => "弓箭手", _ => job.ToString() };

    public static readonly (BindMode, string)[] Binds =
    [
        (BindMode.DontDeathdrop, "死亡不掉"), (BindMode.DontDrop, "不能丢"), (BindMode.DontSell, "不能卖"), (BindMode.DontStore, "不能存仓库"), (BindMode.DontTrade, "不能交易"), (BindMode.DontRepair, "不能修理"),
        (BindMode.DontUpgrade, "不能升级"), (BindMode.DestroyOnDrop, "丢了就消失"), (BindMode.BreakOnDeath, "死亡破碎"), (BindMode.BindOnEquip, "穿上绑定"), (BindMode.NoSRepair, "不能特修"), (BindMode.NoWeddingRing, "不能当婚戒"),
        (BindMode.UnableToRent, "不能出租"), (BindMode.UnableToDisassemble, "不能分解"), (BindMode.NoMail, "不能邮寄"), (BindMode.NoHero, "英雄不能用"),
    ];

    public static readonly (SpecialItemMode, string)[] Specials =
    [
        (SpecialItemMode.Paralize, "麻痹"), (SpecialItemMode.Teleport, "传送"), (SpecialItemMode.ClearRing, "隐身"), (SpecialItemMode.Protection, "护身"), (SpecialItemMode.Revival, "复活"), (SpecialItemMode.Muscle, "负重"),
        (SpecialItemMode.Flame, "火焰"), (SpecialItemMode.Healing, "治疗"), (SpecialItemMode.Probe, "探测"), (SpecialItemMode.Skill, "技巧"), (SpecialItemMode.NoDuraLoss, "不掉持久"), (SpecialItemMode.Blink, "瞬移"),
    ];

    /// <summary>常用的属性，排在前面；其余的跟在后面。</summary>
    public static readonly (Stat Stat, string Name)[] Common =
    [
        (Stat.MinAC, "防御下限"), (Stat.MaxAC, "防御上限"), (Stat.MinMAC, "魔御下限"), (Stat.MaxMAC, "魔御上限"), (Stat.MinDC, "攻击下限"), (Stat.MaxDC, "攻击上限"),
        (Stat.MinMC, "魔法下限"), (Stat.MaxMC, "魔法上限"), (Stat.MinSC, "道术下限"), (Stat.MaxSC, "道术上限"), (Stat.Accuracy, "准确"), (Stat.Agility, "敏捷"), (Stat.HP, "生命"), (Stat.MP, "魔力"),
        (Stat.AttackSpeed, "攻速"), (Stat.Luck, "幸运"),
    ];

    private static readonly Dictionary<Stat, string> Others = new()
    {
        [Stat.BagWeight] = "背包负重", [Stat.HandWeight] = "手持负重", [Stat.WearWeight] = "穿戴负重", [Stat.Reflect] = "反弹几率", [Stat.Strong] = "强度", [Stat.Holy] = "神圣", [Stat.Freezing] = "冰冻", [Stat.PoisonAttack] = "毒攻击",
        [Stat.MagicResist] = "魔法躲避", [Stat.PoisonResist] = "毒物躲避", [Stat.HealthRecovery] = "生命恢复", [Stat.SpellRecovery] = "魔力恢复", [Stat.PoisonRecovery] = "中毒恢复", [Stat.CriticalRate] = "暴击几率", [Stat.CriticalDamage] = "暴击伤害",
        [Stat.MaxACRatePercent] = "防御上限%", [Stat.MaxMACRatePercent] = "魔御上限%", [Stat.MaxDCRatePercent] = "攻击上限%", [Stat.MaxMCRatePercent] = "魔法上限%", [Stat.MaxSCRatePercent] = "道术上限%", [Stat.AttackSpeedRatePercent] = "攻速%",
        [Stat.HPRatePercent] = "生命%", [Stat.MPRatePercent] = "魔力%", [Stat.HPDrainRatePercent] = "吸血%", [Stat.ExpRatePercent] = "经验%", [Stat.ItemDropRatePercent] = "爆率%", [Stat.GoldDropRatePercent] = "金币%",
        [Stat.MineRatePercent] = "挖矿%", [Stat.GemRatePercent] = "宝石成功率%", [Stat.FishRatePercent] = "钓鱼%", [Stat.CraftRatePercent] = "合成%", [Stat.SkillGainMultiplier] = "技能熟练倍数", [Stat.AttackBonus] = "攻击附加",
        [Stat.LoverExpRatePercent] = "夫妻经验%", [Stat.MentorDamageRatePercent] = "师徒伤害%", [Stat.MentorExpRatePercent] = "师徒经验%", [Stat.DamageReductionPercent] = "减伤%", [Stat.EnergyShieldPercent] = "能量盾几率%",
        [Stat.EnergyShieldHPGain] = "能量盾回血", [Stat.ManaPenaltyPercent] = "耗蓝增加%", [Stat.TeleportManaPenaltyPercent] = "瞬移耗蓝增加%", [Stat.Hero] = "英雄",
    };

    public static string Of(Stat stat) => Common.FirstOrDefault(c => c.Stat == stat).Name ?? Others.GetValueOrDefault(stat) ?? NewStatInfo.GetName(stat) ?? stat.ToString();

    /// <summary>引擎有的全部属性，常用的在前。</summary>
    public static readonly Stat[] AllStats = [.. Common.Select(c => c.Stat), .. Enum.GetValues<Stat>().Distinct().Except(Common.Select(c => c.Stat)).Where(s => s != Stat.Unknown)];
}
