using Server.MirDatabase;

namespace GomImportCheck.Import;

/// <summary>对照表里能写的引擎字段，以及怎么放进去。属性名就是引擎的 Stat 名。</summary>
internal static class Targets
{
    /// <summary>放不下时由调用的人截到范围内并记下来：字段、数值、下限、上限。</summary>
    public delegate long Fit(string field, double value, long low, long high);

    private static readonly string[] ItemFields = ["Weight", "Durability", "Price", "RequiredAmount", "Light", "Effect", "StackSize"];
    private static readonly string[] MonsterFields = ["Level", "Undead", "CoolEye", "Experience", "MoveSpeed", "AttackSpeed", "ViewRange", "Light", "Effect"];
    private static readonly string[] MagicFields = ["Level1", "Level2", "Level3", "Need1", "Need2", "Need3", "BaseCost", "LevelCost", "Range", "DelayBase", "DelayReduction", "PowerBase", "PowerBonus", "MPowerBase", "MPowerBonus"];

    public static bool Known(string table, string field)
    {
        if (table == "分类") return Enum.TryParse(field, true, out ItemType type) && Enum.IsDefined(type);
        if (field.StartsWith('〔')) return Tables.Handled.Contains(field);
        return table switch
        {
            "物品" => ItemFields.Contains(field) || IsStat(field),
            "怪物" => MonsterFields.Contains(field) || IsStat(field),
            _ => MagicFields.Contains(field),
        };
    }

    private static bool IsStat(string field) => Enum.TryParse(field, out Stat stat) && Enum.IsDefined(stat) && !char.IsDigit(field[0]);

    public static void SetItem(ItemInfo item, string field, double value, Fit fit)
    {
        switch (field)
        {
            case "Weight": item.Weight = (byte)fit(field, value, 0, 255); break;
            case "Durability": item.Durability = (ushort)fit(field, value, 0, ushort.MaxValue); break;
            case "Price": item.Price = (uint)fit(field, value, 0, uint.MaxValue); break;
            case "RequiredAmount": item.RequiredAmount = (byte)fit(field, value, 0, 255); break;
            case "Light": item.Light = (byte)fit(field, value, 0, 255); break;
            case "Effect": item.Effect = (byte)fit(field, value, 0, 255); break;
            case "StackSize": item.StackSize = (ushort)fit(field, value, 1, ushort.MaxValue); break;
            default: item.Stats[Enum.Parse<Stat>(field)] = (int)fit(field, value, int.MinValue, int.MaxValue); break;
        }
    }

    public static void SetMonster(MonsterInfo monster, string field, double value, Fit fit)
    {
        switch (field)
        {
            case "Level": monster.Level = (ushort)fit(field, value, 0, ushort.MaxValue); break;
            case "Undead": monster.Undead = value != 0; break;
            case "CoolEye": monster.CoolEye = (byte)fit(field, value, 0, 100); break;
            case "Experience": monster.Experience = (uint)fit(field, value, 0, uint.MaxValue); break;
            case "MoveSpeed": monster.MoveSpeed = (ushort)fit(field, value, 0, ushort.MaxValue); break;
            case "AttackSpeed": monster.AttackSpeed = (ushort)fit(field, value, 0, ushort.MaxValue); break;
            case "ViewRange": monster.ViewRange = (byte)fit(field, value, 0, 255); break;
            case "Light": monster.Light = (byte)fit(field, value, 0, 255); break;
            case "Effect": monster.Effect = (byte)fit(field, value, 0, 255); break;
            default: monster.Stats[Enum.Parse<Stat>(field)] = (int)fit(field, value, int.MinValue, int.MaxValue); break;
        }
    }

    public static void SetMagic(MagicInfo magic, string field, double value, Fit fit)
    {
        byte Byte() => (byte)fit(field, value, 0, 255);
        ushort Short() => (ushort)fit(field, value, 0, ushort.MaxValue);
        switch (field)
        {
            case "Level1": magic.Level1 = Byte(); break;
            case "Level2": magic.Level2 = Byte(); break;
            case "Level3": magic.Level3 = Byte(); break;
            case "Need1": magic.Need1 = Short(); break;
            case "Need2": magic.Need2 = Short(); break;
            case "Need3": magic.Need3 = Short(); break;
            case "BaseCost": magic.BaseCost = Byte(); break;
            case "LevelCost": magic.LevelCost = Byte(); break;
            case "Range": magic.Range = Byte(); break;
            case "DelayBase": magic.DelayBase = (uint)fit(field, value, 0, uint.MaxValue); break;
            case "DelayReduction": magic.DelayReduction = (uint)fit(field, value, 0, uint.MaxValue); break;
            case "PowerBase": magic.PowerBase = Short(); break;
            case "PowerBonus": magic.PowerBonus = Short(); break;
            case "MPowerBase": magic.MPowerBase = Short(); break;
            case "MPowerBonus": magic.MPowerBonus = Short(); break;
        }
    }
}
