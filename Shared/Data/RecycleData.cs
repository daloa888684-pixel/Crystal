//一键回收：客户端和服务端共用的回收选项

public enum RecycleCategory : byte
{
    Weapon = 0,     //武器
    Armour = 1,     //衣服
    Helmet = 2,     //头盔
    Necklace = 3,   //项链
    Bracelet = 4,   //手镯
    Ring = 5,       //戒指
    Belt = 6,       //腰带
    Boots = 7,      //鞋子
    Other = 8,      //其他（宝石、护身符、坐骑装备等，服务端允许才会回收）
}

public class RecycleOptions
{
    public const int CategoryCount = 9;
    public const int GradeCount = 6; //ItemGrade: None, Common, Rare, Legendary, Mythical, Heroic

    public byte GradeMask = 0x03;       //默认勾选 无品质 + 普通
    public ushort TypeMask = 0x00FF;    //默认勾选 8 类装备
    public ushort MinLevel = 0;
    public ushort MaxLevel = 0;         //0 = 不限
    public bool IncludeAdded = false;   //是否回收极品（带附加属性）装备
    public bool Auto = false;           //拾取后自动回收

    public RecycleOptions() { }

    public RecycleOptions(BinaryReader reader)
    {
        GradeMask = reader.ReadByte();
        TypeMask = reader.ReadUInt16();
        MinLevel = reader.ReadUInt16();
        MaxLevel = reader.ReadUInt16();
        IncludeAdded = reader.ReadBoolean();
        Auto = reader.ReadBoolean();
    }

    public void Save(BinaryWriter writer)
    {
        writer.Write(GradeMask);
        writer.Write(TypeMask);
        writer.Write(MinLevel);
        writer.Write(MaxLevel);
        writer.Write(IncludeAdded);
        writer.Write(Auto);
    }

    public bool HasGrade(ItemGrade grade)
    {
        int bit = (int)grade;
        return bit >= 0 && bit < GradeCount && (GradeMask & (1 << bit)) != 0;
    }

    public void SetGrade(ItemGrade grade, bool value)
    {
        int bit = (int)grade;
        if (bit < 0 || bit >= GradeCount) return;
        if (value) GradeMask |= (byte)(1 << bit);
        else GradeMask &= (byte)~(1 << bit);
    }

    public bool HasCategory(RecycleCategory category)
    {
        int bit = (int)category;
        return bit >= 0 && bit < CategoryCount && (TypeMask & (1 << bit)) != 0;
    }

    public void SetCategory(RecycleCategory category, bool value)
    {
        int bit = (int)category;
        if (bit < 0 || bit >= CategoryCount) return;
        if (value) TypeMask |= (ushort)(1 << bit);
        else TypeMask &= (ushort)~(1 << bit);
    }

    public RecycleOptions Clone()
    {
        return new RecycleOptions
        {
            GradeMask = GradeMask,
            TypeMask = TypeMask,
            MinLevel = MinLevel,
            MaxLevel = MaxLevel,
            IncludeAdded = IncludeAdded,
            Auto = Auto,
        };
    }

    public static RecycleCategory GetCategory(ItemType type)
    {
        switch (type)
        {
            case ItemType.Weapon: return RecycleCategory.Weapon;
            case ItemType.Armour: return RecycleCategory.Armour;
            case ItemType.Helmet: return RecycleCategory.Helmet;
            case ItemType.Necklace: return RecycleCategory.Necklace;
            case ItemType.Bracelet: return RecycleCategory.Bracelet;
            case ItemType.Ring: return RecycleCategory.Ring;
            case ItemType.Belt: return RecycleCategory.Belt;
            case ItemType.Boots: return RecycleCategory.Boots;
            default: return RecycleCategory.Other;
        }
    }
}
