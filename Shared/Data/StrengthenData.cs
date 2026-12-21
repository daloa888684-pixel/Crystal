//全部位强化：客户端和服务端共用的强化规则表（feature: claude/strengthen）
//服务端从 Configs\Strengthen.ini 读出来，登录和重载后用 S.StrengthenInfo 发给客户端，
//两边用同一张表算装备的强化加成，保证人物属性和提示框一致。

/// <summary>强化分类。每一类在 Strengthen.ini 里有自己的一节，写每级加什么属性。</summary>
public enum StrengthenCategory : byte
{
    Weapon = 0,     //武器
    Armour = 1,     //衣服
    Helmet = 2,     //头盔
    Necklace = 3,   //项链
    Bracelet = 4,   //手镯
    Ring = 5,       //戒指
    Belt = 6,       //腰带
    Boots = 7,      //靴子
    Other = 8,      //其他：护身符、宝石、火把、坐骑等（默认不开）
}

/// <summary>强化失败后的处理。</summary>
public enum StrengthenFail : byte
{
    Keep = 0,   //不变
    Drop = 1,   //掉级（掉 FailDrop 级）
    Reset = 2,  //归零
    Break = 3,  //装备碎掉（消失）
}

/// <summary>强化结果（S.StrengthenResult.Result）。</summary>
public enum StrengthenResultType : byte
{
    Success = 0,
    FailKeep = 1,
    FailDrop = 2,
    FailReset = 3,
    FailBreak = 4,
    Protected = 5,  //失败了，但保护符挡住了掉级/碎
    Error = 6,      //条件不够，没扣东西
}

/// <summary>强化到某一级（从上一级升到这一级）的规则。</summary>
public class StrengthenLevelRule
{
    public byte Rate = 100;                     //成功率 %
    public uint Gold;                           //金币
    public uint Credit;                         //元宝（账号点券 Credit）
    public string ItemName = string.Empty;      //材料名（内部名或中文显示名都行），空 = 不要材料
    public ushort ItemCount;                    //材料数量
    public StrengthenFail Fail = StrengthenFail.Keep;
    public byte FailDrop = 1;                   //Fail=掉级 时掉几级
    public bool Announce;                       //成功后全服公告

    public StrengthenLevelRule() { }

    public StrengthenLevelRule(BinaryReader reader)
    {
        Rate = reader.ReadByte();
        Gold = reader.ReadUInt32();
        Credit = reader.ReadUInt32();
        ItemName = reader.ReadString();
        ItemCount = reader.ReadUInt16();
        Fail = (StrengthenFail)reader.ReadByte();
        FailDrop = reader.ReadByte();
        Announce = reader.ReadBoolean();
    }

    public void Save(BinaryWriter writer)
    {
        writer.Write(Rate);
        writer.Write(Gold);
        writer.Write(Credit);
        writer.Write(ItemName ?? string.Empty);
        writer.Write(ItemCount);
        writer.Write((byte)Fail);
        writer.Write(FailDrop);
        writer.Write(Announce);
    }
}

public class StrengthenTable
{
    public const int CategoryCount = 9;
    public const byte HardMaxLevel = 250;

    /// <summary>当前生效的规则表。服务端读配置后替换，客户端收到 S.StrengthenInfo 后替换。</summary>
    public static StrengthenTable Current = new StrengthenTable();

    public bool Enabled;
    public byte MaxLevel;
    public bool PlayerCommand;
    public bool ShowLevelInName = true;
    public string NameFormat = "+{0}";  //名字后面的强化等级写法，前面自动加一个空格
    public ushort AllowedMask;                  //第 i 位 = 第 i 类允许强化
    public string ProtectItemName = string.Empty;
    public ushort ProtectCount = 1;

    /// <summary>Levels[n] = 从 n-1 升到 n 的规则，Levels[0] 不用。</summary>
    public StrengthenLevelRule[] Levels = new StrengthenLevelRule[1];

    /// <summary>PerLevel[类][n] = 第 n 级这一级加的属性（不是累计）。</summary>
    public Stats[][] PerLevel;

    //累计加成缓存：Cumulative[类][n] = 1..n 级加起来。只读，别改里面的值。
    private Stats[][] _cumulative;
    private static readonly Stats Empty = new Stats();

    public StrengthenTable()
    {
        PerLevel = new Stats[CategoryCount][];
        for (int c = 0; c < CategoryCount; c++)
            PerLevel[c] = new Stats[1] { new Stats() };
    }

    public StrengthenTable(BinaryReader reader)
    {
        Enabled = reader.ReadBoolean();
        MaxLevel = reader.ReadByte();
        PlayerCommand = reader.ReadBoolean();
        ShowLevelInName = reader.ReadBoolean();
        NameFormat = reader.ReadString();
        AllowedMask = reader.ReadUInt16();
        ProtectItemName = reader.ReadString();
        ProtectCount = reader.ReadUInt16();

        Levels = new StrengthenLevelRule[MaxLevel + 1];
        Levels[0] = new StrengthenLevelRule();
        for (int i = 1; i <= MaxLevel; i++)
            Levels[i] = new StrengthenLevelRule(reader);

        int categories = reader.ReadByte();
        PerLevel = new Stats[CategoryCount][];
        for (int c = 0; c < categories; c++)
        {
            Stats[] row = new Stats[MaxLevel + 1];
            row[0] = new Stats();
            for (int i = 1; i <= MaxLevel; i++)
                row[i] = new Stats(reader);
            if (c < CategoryCount) PerLevel[c] = row;
        }
        for (int c = 0; c < CategoryCount; c++)
        {
            if (PerLevel[c] != null) continue;
            PerLevel[c] = new Stats[MaxLevel + 1];
            for (int i = 0; i <= MaxLevel; i++) PerLevel[c][i] = new Stats();
        }

        BuildCache();
    }

    public void Save(BinaryWriter writer)
    {
        writer.Write(Enabled);
        writer.Write(MaxLevel);
        writer.Write(PlayerCommand);
        writer.Write(ShowLevelInName);
        writer.Write(NameFormat ?? string.Empty);
        writer.Write(AllowedMask);
        writer.Write(ProtectItemName ?? string.Empty);
        writer.Write(ProtectCount);

        for (int i = 1; i <= MaxLevel; i++)
            (Levels[i] ?? new StrengthenLevelRule()).Save(writer);

        writer.Write((byte)CategoryCount);
        for (int c = 0; c < CategoryCount; c++)
            for (int i = 1; i <= MaxLevel; i++)
                GetLevelStats((StrengthenCategory)c, i).Save(writer);
    }

    /// <summary>改完 PerLevel 后调用，重新算累计加成。</summary>
    public void BuildCache()
    {
        _cumulative = new Stats[CategoryCount][];
        for (int c = 0; c < CategoryCount; c++)
        {
            Stats[] row = new Stats[MaxLevel + 1];
            Stats running = new Stats();
            row[0] = new Stats();
            for (int i = 1; i <= MaxLevel; i++)
            {
                running.Add(GetLevelStats((StrengthenCategory)c, i));
                row[i] = new Stats(running);
            }
            _cumulative[c] = row;
        }
    }

    public Stats GetLevelStats(StrengthenCategory category, int level)
    {
        Stats[] row = PerLevel != null && (int)category < PerLevel.Length ? PerLevel[(int)category] : null;
        if (row == null || level <= 0 || level >= row.Length || row[level] == null) return Empty;
        return row[level];
    }

    /// <summary>某一类装备强化到 level 级的累计加成（只读）。</summary>
    public Stats GetCumulative(StrengthenCategory category, int level)
    {
        if (_cumulative == null || level <= 0) return Empty;
        Stats[] row = _cumulative[(int)category];
        if (level >= row.Length) level = row.Length - 1;
        return level <= 0 ? Empty : row[level];
    }

    /// <summary>这件装备的强化加成（只读，别改返回值）。没强化或不是装备返回空表。</summary>
    public Stats GetBonus(UserItem item)
    {
        if (item == null || item.StrengthenLevel == 0 || item.Info == null) return Empty;
        if (!TryGetCategory(item.Info.Type, out StrengthenCategory category)) return Empty;
        return GetCumulative(category, item.StrengthenLevel);
    }

    public StrengthenLevelRule GetRule(int level)
    {
        if (level <= 0 || level >= Levels.Length) return null;
        return Levels[level];
    }

    public bool IsAllowed(StrengthenCategory category)
    {
        return (AllowedMask & (1 << (int)category)) != 0;
    }

    public bool CanStrengthen(ItemInfo info)
    {
        if (info == null || !Enabled || MaxLevel == 0) return false;
        if (!TryGetCategory(info.Type, out StrengthenCategory category)) return false;
        return IsAllowed(category);
    }

    public string NameSuffix(int level)
    {
        if (level <= 0 || !ShowLevelInName) return string.Empty;
        try { return " " + string.Format(string.IsNullOrEmpty(NameFormat) ? "+{0}" : NameFormat, level); }
        catch (FormatException) { return " +" + level; }
    }

    public string DisplayName(UserItem item)
    {
        if (item == null || item.Info == null) return string.Empty;
        return item.Info.FriendlyName + NameSuffix(item.StrengthenLevel);
    }

    public static bool TryGetCategory(ItemType type, out StrengthenCategory category)
    {
        switch (type)
        {
            case ItemType.Weapon: category = StrengthenCategory.Weapon; return true;
            case ItemType.Armour: category = StrengthenCategory.Armour; return true;
            case ItemType.Helmet: category = StrengthenCategory.Helmet; return true;
            case ItemType.Necklace: category = StrengthenCategory.Necklace; return true;
            case ItemType.Bracelet: category = StrengthenCategory.Bracelet; return true;
            case ItemType.Ring: category = StrengthenCategory.Ring; return true;
            case ItemType.Belt: category = StrengthenCategory.Belt; return true;
            case ItemType.Boots: category = StrengthenCategory.Boots; return true;
            case ItemType.Amulet:
            case ItemType.Stone:
            case ItemType.Torch:
            case ItemType.Mount:
            //装备栏扩展（claude/extra-equip）的新类型也算“其他”
            case ItemType.Hat:
            case ItemType.Veil:
            case ItemType.Shield:
            case ItemType.SoulOrb:
            case ItemType.BloodStone:
            case ItemType.Medal:
            case ItemType.Exclusive: //背包专属格的专属物品也算“其他”（claude/bag-side-slots）
                category = StrengthenCategory.Other; return true;
            default:
                category = StrengthenCategory.Other; return false;
        }
    }

    public static string CategoryName(StrengthenCategory category)
    {
        switch (category)
        {
            case StrengthenCategory.Weapon: return "武器";
            case StrengthenCategory.Armour: return "衣服";
            case StrengthenCategory.Helmet: return "头盔";
            case StrengthenCategory.Necklace: return "项链";
            case StrengthenCategory.Bracelet: return "手镯";
            case StrengthenCategory.Ring: return "戒指";
            case StrengthenCategory.Belt: return "腰带";
            case StrengthenCategory.Boots: return "靴子";
            default: return "其他";
        }
    }

    public static string FailName(StrengthenFail fail, byte drop)
    {
        switch (fail)
        {
            case StrengthenFail.Drop: return drop > 1 ? string.Format("掉 {0} 级", drop) : "掉 1 级";
            case StrengthenFail.Reset: return "归零";
            case StrengthenFail.Break: return "装备破碎";
            default: return "等级不变";
        }
    }

    private static readonly Dictionary<Stat, string> StatNames = new Dictionary<Stat, string>
    {
        { Stat.MinDC, "攻击下限" }, { Stat.MaxDC, "攻击" }, { Stat.MinMC, "魔法下限" }, { Stat.MaxMC, "魔法" },
        { Stat.MinSC, "道术下限" }, { Stat.MaxSC, "道术" }, { Stat.MinAC, "防御下限" }, { Stat.MaxAC, "防御" },
        { Stat.MinMAC, "魔御下限" }, { Stat.MaxMAC, "魔御" }, { Stat.HP, "生命" }, { Stat.MP, "魔力" },
        { Stat.Accuracy, "准确" }, { Stat.Agility, "敏捷" }, { Stat.AttackSpeed, "攻速" }, { Stat.Luck, "幸运" },
        { Stat.CriticalRate, "暴击" }, { Stat.CriticalDamage, "暴伤" }, { Stat.ExpRatePercent, "经验%" },
        { Stat.ItemDropRatePercent, "爆率%" }, { Stat.GoldDropRatePercent, "金币%" }, { Stat.HPDrainRatePercent, "吸血%" },
        { Stat.DamageReductionPercent, "减伤%" }, { Stat.HPRatePercent, "生命%" }, { Stat.MPRatePercent, "魔力%" },
        { Stat.MagicResist, "魔法躲避" }, { Stat.PoisonResist, "毒物躲避" }, { Stat.Strong, "强度" },
    };

    /// <summary>属性写成中文：攻击+3 魔法+3。</summary>
    public static string Describe(Stats stats)
    {
        if (stats == null || stats.Values.Count == 0) return string.Empty;
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        foreach (KeyValuePair<Stat, int> pair in stats.Values)
        {
            if (pair.Value == 0) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(StatNames.TryGetValue(pair.Key, out string n) ? n : NewStatInfo.GetName(pair.Key) ?? pair.Key.ToString()); //新属性中文名（claude/new-stats）
            sb.Append(pair.Value > 0 ? "+" : "").Append(pair.Value);
        }
        return sb.ToString();
    }
}
