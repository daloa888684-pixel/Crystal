//装备栏扩展（feature: claude/extra-equip）：客户端和服务端共用的扩展装备位表。
//服务端从 Configs\ExtraEquip.ini 读出来，登录和重载后用 S.ExtraEquipInfo 发给客户端。
//
//扩展装备位直接接在人物原有 14 个装备位（EquipmentSlot 0-13）后面：
//  身上装备数组下标 14 = 扩展位 1，15 = 扩展位 2 …… 最多 MaxSlots 个。
//所以属性计算、耐久、强化、存档这些原来按整个装备数组走的逻辑都自动包含扩展位。
//英雄不开扩展位（英雄装备数组仍然是 14 个）。

/// <summary>一个扩展装备位的配置。</summary>
public sealed class ExtraEquipSlot
{
    /// <summary>界面上显示的名字，例：斗笠。</summary>
    public string Name = string.Empty;
    /// <summary>关掉的格子不能再穿东西；已经穿着的东西还在，属性照算，可以脱下来。</summary>
    public bool Enabled;
    /// <summary>允许放进这个格子的物品类型。</summary>
    public List<ItemType> Types = new List<ItemType>();

    public ExtraEquipSlot() { }

    public ExtraEquipSlot(BinaryReader reader)
    {
        Name = reader.ReadString();
        Enabled = reader.ReadBoolean();
        int count = reader.ReadByte();
        for (int i = 0; i < count; i++)
            Types.Add((ItemType)reader.ReadByte());
    }

    public void Save(BinaryWriter writer)
    {
        writer.Write(Name ?? string.Empty);
        writer.Write(Enabled);
        int count = Math.Min(Types.Count, byte.MaxValue);
        writer.Write((byte)count);
        for (int i = 0; i < count; i++)
            writer.Write((byte)Types[i]);
    }
}

/// <summary>扩展装备位表。</summary>
public sealed class ExtraEquipTable
{
    /// <summary>原有装备位个数（EquipmentSlot 0-13）。</summary>
    public const int BaseSlots = 14;
    /// <summary>最多几个扩展位。改这个数会改变人物装备数组长度，存档是带长度的，加大没问题；改小会丢掉多出来格子里的装备。</summary>
    public const int MaxSlots = 10;
    /// <summary>人物装备数组总长度。</summary>
    public const int TotalSlots = BaseSlots + MaxSlots;

    public static ExtraEquipTable Current = new ExtraEquipTable();

    /// <summary>总开关。关掉后人物面板不显示扩展按钮，扩展位不能穿；已经穿着的照样算属性。</summary>
    public bool Enabled;
    /// <summary>人物面板上打开扩展页的按钮文字。</summary>
    public string ButtonText = "扩展装备";
    /// <summary>扩展页标题。</summary>
    public string Title = "扩展装备";

    public ExtraEquipSlot[] Slots = new ExtraEquipSlot[MaxSlots];

    public ExtraEquipTable()
    {
        for (int i = 0; i < Slots.Length; i++)
            Slots[i] = new ExtraEquipSlot { Name = "扩展" + (i + 1) };
    }

    public ExtraEquipTable(BinaryReader reader) : this()
    {
        Enabled = reader.ReadBoolean();
        ButtonText = reader.ReadString();
        Title = reader.ReadString();
        int count = reader.ReadByte();
        for (int i = 0; i < count; i++)
        {
            ExtraEquipSlot slot = new ExtraEquipSlot(reader);
            if (i < Slots.Length) Slots[i] = slot;
        }
    }

    public void Save(BinaryWriter writer)
    {
        writer.Write(Enabled);
        writer.Write(ButtonText ?? string.Empty);
        writer.Write(Title ?? string.Empty);
        writer.Write((byte)Slots.Length);
        for (int i = 0; i < Slots.Length; i++)
            (Slots[i] ?? new ExtraEquipSlot()).Save(writer);
    }

    /// <summary>身上装备数组下标是不是扩展位。</summary>
    public static bool IsExtraIndex(int equipIndex)
    {
        return equipIndex >= BaseSlots && equipIndex < TotalSlots;
    }

    /// <summary>按身上装备数组下标取扩展位配置，不是扩展位返回 null。</summary>
    public ExtraEquipSlot GetSlot(int equipIndex)
    {
        if (!IsExtraIndex(equipIndex)) return null;
        return Slots[equipIndex - BaseSlots];
    }

    /// <summary>这个扩展位现在能不能穿东西（总开关和格子开关都开着）。</summary>
    public bool IsSlotOpen(int equipIndex)
    {
        ExtraEquipSlot slot = GetSlot(equipIndex);
        return Enabled && slot != null && slot.Enabled;
    }

    /// <summary>这种物品能不能放进这个扩展位。</summary>
    public bool CanEquip(int equipIndex, ItemType type)
    {
        if (!IsSlotOpen(equipIndex)) return false;
        return GetSlot(equipIndex).Types.Contains(type);
    }

    /// <summary>这种物品类型有没有任何开着的扩展位能放。</summary>
    public bool HasSlotFor(ItemType type) => FirstSlotFor(type) >= 0;

    public int FirstSlotFor(ItemType type)
    {
        for (int i = BaseSlots; i < TotalSlots; i++)
            if (CanEquip(i, type)) return i;
        return -1;
    }

    /// <summary>
    /// 脚本 / 命令里写的扩展位置 → 身上装备数组下标。认：格子名字（如 斗笠）、扩展1-扩展10、数字 1-10。
    /// 找不到返回 -1。
    /// </summary>
    public int FindSlot(string text)
    {
        text = (text ?? string.Empty).Trim();
        if (text.Length == 0) return -1;

        for (int i = 0; i < Slots.Length; i++)
            if (Slots[i] != null && string.Equals(Slots[i].Name, text, StringComparison.OrdinalIgnoreCase))
                return BaseSlots + i;

        string num = text;
        if (num.StartsWith("扩展")) num = num.Substring(2);
        else if (num.StartsWith("EXTRA", StringComparison.OrdinalIgnoreCase)) num = num.Substring(5);

        if (int.TryParse(num, out int n) && n >= 1 && n <= MaxSlots)
            return BaseSlots + n - 1;

        return -1;
    }

    /// <summary>物品类型的中文名（提示框、配置说明用）。不认识的返回 null。</summary>
    public static string TypeName(ItemType type)
    {
        switch (type)
        {
            case ItemType.Weapon: return "武器";
            case ItemType.Armour: return "衣服";
            case ItemType.Helmet: return "头盔";
            case ItemType.Necklace: return "项链";
            case ItemType.Bracelet: return "手镯";
            case ItemType.Ring: return "戒指";
            case ItemType.Amulet: return "护身符";
            case ItemType.Belt: return "腰带";
            case ItemType.Boots: return "靴子";
            case ItemType.Stone: return "宝石";
            case ItemType.Torch: return "火把";
            case ItemType.Hat: return "斗笠";
            case ItemType.Veil: return "面巾";
            case ItemType.Shield: return "盾牌";
            case ItemType.SoulOrb: return "魂珠";
            case ItemType.BloodStone: return "血石";
            case ItemType.Medal: return "勋章";
            case ItemType.FashionArmour: return "时装衣服";
            case ItemType.FashionWeapon: return "时装武器";
            default: return null;
        }
    }

    /// <summary>配置里写的类型名 → 物品类型。认中文名（见 TypeName）和英文枚举名，例：斗笠 / Hat。</summary>
    public static bool TryParseType(string text, out ItemType type)
    {
        text = (text ?? string.Empty).Trim();
        type = ItemType.Nothing;
        if (text.Length == 0) return false;

        foreach (ItemType t in Enum.GetValues(typeof(ItemType)))
        {
            if (t == ItemType.Nothing) continue;
            if (text == TypeName(t) || string.Equals(text, t.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                type = t;
                return true;
            }
        }

        if (text == "盔甲") { type = ItemType.Armour; return true; }
        if (text == "鞋子") { type = ItemType.Boots; return true; }
        if (text == "照明物") { type = ItemType.Torch; return true; }

        return false;
    }

    /// <summary>扩展装备用的新物品类型（装备栏扩展新加的那几种）。</summary>
    public static bool IsNewType(ItemType type)
    {
        switch (type)
        {
            case ItemType.Hat:
            case ItemType.Veil:
            case ItemType.Shield:
            case ItemType.SoulOrb:
            case ItemType.BloodStone:
            case ItemType.Medal:
            case ItemType.FashionArmour:
            case ItemType.FashionWeapon:
                return true;
            default:
                return false;
        }
    }
}
