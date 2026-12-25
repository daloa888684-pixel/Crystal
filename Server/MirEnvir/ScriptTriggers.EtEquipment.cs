using System.Globalization;
using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class ScriptTriggers
{
    internal const string EtWearCheckMark = "ETWEARCHECK";
    internal const string EtWearBlockMark = "ETWEARBLOCK";

    internal static bool IsEtTakeOnPage(string name)
    {
        if (name.Equals("ET穿戴前触发", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("ETTAKEON", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("TakeOn", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("TakeOnALL", StringComparison.OrdinalIgnoreCase)) return true;

        return name.StartsWith("TakeOn", StringComparison.OrdinalIgnoreCase) &&
            byte.TryParse(name.AsSpan(6), NumberStyles.None, CultureInfo.InvariantCulture, out byte slot) && slot <= 18;
    }

    private static int EtEquipmentPosition(PlayerObject player, int slot)
    {
        for (int position = 0; position <= 16; position++)
            if (NPCSegment.GomSlot(player, position.ToString(CultureInfo.InvariantCulture)) == slot) return position;
        return -1;
    }

    private static int EtWearStdMode(ItemInfo item) => item.Type switch
    {
        ItemType.Weapon => 5,
        ItemType.Armour => item.RequiredGender == RequiredGender.Female ? 11 : 10,
        ItemType.Helmet => 15,
        ItemType.Necklace => 19,
        ItemType.Ring => 22,
        ItemType.Bracelet => 24,
        ItemType.Amulet => 25,
        ItemType.Mount => 28,
        ItemType.Torch => 30,
        ItemType.Boots => 52,
        ItemType.Stone => 53,
        ItemType.Belt => 54,
        _ => -1
    };
}
