//背包侧边专属格（feature: claude/bag-side-slots）：客户端和服务端共用的专属格表。
//服务端从 Configs\BagSlots.ini 读出来，登录和重载后用 S.BagSlotInfo 发给客户端。
//
//专属格接在人物装备数组的扩展装备位后面：
//  原有装备位 0-13，扩展装备位 14-23（装备栏扩展），专属格 24 起，最多 MaxSlots 个。
//所以属性、强化、附加属性、战斗力、存档这些原来按整个装备数组走的逻辑都自动包含专属格。
//专属格和普通装备不同的地方：不算负重、不掉耐久、骑马也能放、不会被当成护身符/毒药消耗，死亡掉不掉逐格配置。
//英雄没有专属格。

/// <summary>一个专属格的配置。</summary>
public sealed class BagSlot
{
    /// <summary>界面上显示的名字，脚本里也用这个名字找格子。</summary>
    public string Name = string.Empty;
    /// <summary>关掉的格子不能再放东西；已经放着的东西属性照算，可以取下来。</summary>
    public bool Enabled;
    /// <summary>格子类型号：物品数据库里 Shape（外形）填这个号的物品才能放。-1 = 不看 Shape。</summary>
    public short Shape = -1;
    /// <summary>认 Shape 时只认这些物品类型（默认只有 专属物品）。空 = 不按类型放，只认名单。</summary>
    public List<ItemType> Types = new List<ItemType>();
    /// <summary>名单里的物品（服务端把配置里的物品名换成物品编号）不看类型和 Shape，直接能放。</summary>
    public HashSet<int> ItemIndexes = new HashSet<int>();
    /// <summary>格子里有物品时额外加的属性（每格单独配，空 = 不加）。</summary>
    public Stats Bonus = new Stats();

    public BagSlot() { }

    public BagSlot(BinaryReader reader)
    {
        Name = reader.ReadString();
        Enabled = reader.ReadBoolean();
        Shape = reader.ReadInt16();
        int count = reader.ReadByte();
        for (int i = 0; i < count; i++)
            Types.Add((ItemType)reader.ReadByte());
        count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
            ItemIndexes.Add(reader.ReadInt32());
        Bonus = new Stats(reader);
    }

    public void Save(BinaryWriter writer)
    {
        writer.Write(Name ?? string.Empty);
        writer.Write(Enabled);
        writer.Write(Shape);
        int count = Math.Min(Types.Count, byte.MaxValue);
        writer.Write((byte)count);
        for (int i = 0; i < count; i++)
            writer.Write((byte)Types[i]);
        writer.Write(ItemIndexes.Count);
        foreach (int index in ItemIndexes)
            writer.Write(index);
        (Bonus ?? new Stats()).Save(writer);
    }

    /// <summary>这件物品符不符合这个格子（不看开关）。</summary>
    public bool Accepts(ItemInfo info)
    {
        if (info == null) return false;
        if (ItemIndexes.Contains(info.Index)) return true;
        if (Types.Count == 0 || !Types.Contains(info.Type)) return false;
        return Shape < 0 || info.Shape == Shape;
    }
}

/// <summary>专属格表。</summary>
public sealed class BagSlotTable
{
    /// <summary>专属格在人物装备数组里的起始下标（接在装备栏扩展后面）。</summary>
    public const int BaseIndex = ExtraEquipTable.TotalSlots;
    /// <summary>最多几个专属格。改这个数会改变人物装备数组长度：存档带长度，加大没问题；改小会丢掉多出来格子里的物品。</summary>
    public const int MaxSlots = 12;
    /// <summary>人物装备数组总长度（原有 14 + 扩展装备位 + 专属格）。</summary>
    public const int TotalSlots = BaseIndex + MaxSlots;

    public static BagSlotTable Current = new BagSlotTable();

    /// <summary>总开关。关掉后背包旁边不显示专属栏（格子里还有东西时照样显示，方便取下），不能再放东西；已经放着的照算属性。</summary>
    public bool Enabled;
    /// <summary>专属栏标题。</summary>
    public string Title = "专属栏";
    /// <summary>专属栏贴在背包哪一边：true 右边，false 左边（放不下会自动换边）。</summary>
    public bool RightSide = true;
    /// <summary>专属栏每行几个格子（1-4）。</summary>
    public byte Columns = 2;

    public BagSlot[] Slots = new BagSlot[MaxSlots];

    public BagSlotTable()
    {
        for (int i = 0; i < Slots.Length; i++)
            Slots[i] = new BagSlot { Name = "专属" + (i + 1) };
    }

    public BagSlotTable(BinaryReader reader) : this()
    {
        Enabled = reader.ReadBoolean();
        Title = reader.ReadString();
        RightSide = reader.ReadBoolean();
        Columns = reader.ReadByte();
        int count = reader.ReadByte();
        for (int i = 0; i < count; i++)
        {
            BagSlot slot = new BagSlot(reader);
            if (i < Slots.Length) Slots[i] = slot;
        }
    }

    public void Save(BinaryWriter writer)
    {
        writer.Write(Enabled);
        writer.Write(Title ?? string.Empty);
        writer.Write(RightSide);
        writer.Write(Columns);
        writer.Write((byte)Slots.Length);
        for (int i = 0; i < Slots.Length; i++)
            (Slots[i] ?? new BagSlot()).Save(writer);
    }

    /// <summary>身上装备数组下标是不是专属格。</summary>
    public static bool IsBagIndex(int equipIndex)
    {
        return equipIndex >= BaseIndex && equipIndex < TotalSlots;
    }

    /// <summary>按身上装备数组下标取专属格配置，不是专属格返回 null。</summary>
    public BagSlot GetSlot(int equipIndex)
    {
        if (!IsBagIndex(equipIndex)) return null;
        return Slots[equipIndex - BaseIndex];
    }

    /// <summary>这个专属格现在能不能放东西（总开关和格子开关都开着）。</summary>
    public bool IsSlotOpen(int equipIndex)
    {
        BagSlot slot = GetSlot(equipIndex);
        return Enabled && slot != null && slot.Enabled;
    }

    /// <summary>这件物品能不能放进这个专属格。</summary>
    public bool CanPut(int equipIndex, ItemInfo info)
    {
        if (!IsSlotOpen(equipIndex)) return false;
        return GetSlot(equipIndex).Accepts(info);
    }

    /// <summary>有没有任何开着的专属格能放这件物品。</summary>
    public bool HasSlotFor(ItemInfo info)
    {
        for (int i = BaseIndex; i < TotalSlots; i++)
            if (CanPut(i, info)) return true;
        return false;
    }

    /// <summary>
    /// 给这件物品找一个专属格（双击背包物品、脚本直接放用）：先找能放的空格子，都满了返回第一个能放的（换下来）。
    /// 一个都不能放返回 -1。equipment 为空时只按配置找第一个能放的。
    /// </summary>
    public int FindSlotFor(ItemInfo info, UserItem[] equipment)
    {
        int first = -1;
        for (int i = BaseIndex; i < TotalSlots; i++)
        {
            if (!CanPut(i, info)) continue;
            if (first < 0) first = i;
            if (equipment != null && i < equipment.Length && equipment[i] == null) return i;
        }
        return first;
    }

    /// <summary>这个专属格额外加的属性（格子里有物品时才加；不是专属格返回 null）。</summary>
    public Stats GetBonus(int equipIndex, UserItem item)
    {
        if (item == null) return null;
        BagSlot slot = GetSlot(equipIndex);
        if (slot == null || slot.Bonus == null || slot.Bonus.Count == 0) return null;
        return slot.Bonus;
    }

    /// <summary>
    /// 脚本 / 命令里写的专属格位置 → 身上装备数组下标。认：格子名字（如 灵符）、专属1-专属12。
    /// 找不到返回 -1。（纯数字留给 0-35 的装备数组下标，见 StrengthenSystem.ParseSlot。）
    /// </summary>
    public int FindSlot(string text)
    {
        text = (text ?? string.Empty).Trim();
        if (text.Length == 0) return -1;

        for (int i = 0; i < Slots.Length; i++)
            if (Slots[i] != null && string.Equals(Slots[i].Name, text, StringComparison.OrdinalIgnoreCase))
                return BaseIndex + i;

        string num = null;
        if (text.StartsWith("专属")) num = text.Substring(2);
        else if (text.StartsWith("BAGSLOT", StringComparison.OrdinalIgnoreCase)) num = text.Substring(7);

        if (num != null && int.TryParse(num, out int n) && n >= 1 && n <= MaxSlots)
            return BaseIndex + n - 1;

        return -1;
    }

    /// <summary>专属格用的新物品类型的中文名。</summary>
    public const string ExclusiveTypeName = "专属物品";

    /// <summary>配置里写的类型名 → 物品类型。认 专属物品，常用原有类型的中文名，和英文枚举名（例：Gem）。</summary>
    public static bool TryParseType(string text, out ItemType type)
    {
        text = (text ?? string.Empty).Trim();
        type = ItemType.Nothing;
        if (text.Length == 0) return false;

        switch (text)
        {
            case ExclusiveTypeName: case "专属": type = ItemType.Exclusive; return true;
            case "镶嵌宝石": case "宝石类": type = ItemType.Gem; return true;
            case "药水": case "药品": type = ItemType.Potion; return true;
            case "卷轴": type = ItemType.Scroll; return true;
            case "材料": type = ItemType.CraftingMaterial; return true;
            case "矿石": type = ItemType.Ore; return true;
            case "肉": type = ItemType.Meat; return true;
            case "书": case "技能书": type = ItemType.Book; return true;
            case "任务物品": type = ItemType.Quest; return true;
            case "特殊物品": case "脚本物品": type = ItemType.Script; return true;
        }

        return ExtraEquipTable.TryParseType(text, out type);
    }
}
