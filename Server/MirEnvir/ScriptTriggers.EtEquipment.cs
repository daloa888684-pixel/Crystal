using System.Globalization;
using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class ScriptTriggers
{
    internal const string EtWearCheckMark = "ETWEARCHECK";
    internal const string EtWearBlockMark = "ETWEARBLOCK";
    internal const string EtTakeOffMark = "ETTAKEOFFITEM";

    internal static bool IsEtWearPage(string name)
    {
        if (name.Equals("ET穿戴前触发", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("ET脱下前触发", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("ETTAKEON", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("ETTAKEOFF", StringComparison.OrdinalIgnoreCase)) return true;

        int prefix = name.StartsWith("TakeOn", StringComparison.OrdinalIgnoreCase) ? 6 :
            name.StartsWith("TakeOff", StringComparison.OrdinalIgnoreCase) ? 7 : 0;
        if (prefix == 0) return false;

        var suffix = name.AsSpan(prefix);
        return suffix.IsEmpty || suffix.Equals("ALL", StringComparison.OrdinalIgnoreCase) ||
            byte.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out byte slot) && slot <= 18;
    }

    private static void QueueEtWearAfter(PlayerObject player, UserItem item, int slot, bool takingOn)
    {
        string native = takingOn ? "Equip" : "Unequip";
        string alias = takingOn ? "TakeOn" : "TakeOff";
        var keys = FindKeys(native, item.Info.Name, item.Info.FriendlyName)?.ToList() ?? new List<string>();
        int originalCount = keys.Count;
        int etSlot = EtEquipmentPosition(player, slot);
        foreach (string page in new[] { $"[@ET{alias}]", $"[@{alias}]", $"[@{alias}{etSlot}]", $"[@{alias}ALL]", $"[@{alias}Ex]" })
            if (HasPage(page)) keys.Add(page);
        if (keys.Count == 0) return;

        var args = ItemArgs(item, slot);
        if (!takingOn) args[EtTakeOffMark] = "1";
        if (keys.Count > originalCount)
        {
            string variable = takingOn ? "ETTAKEON" : "ETTAKEOFF";
            args[variable + "NAME"] = item.Info.FriendlyName;
            args[variable + "INDEX"] = etSlot.ToString(CultureInfo.InvariantCulture);
            args["DLGITEM.NAME"] = item.Info.FriendlyName;
            args["DLGITEM.STDMODE"] = EtWearStdMode(item.Info).ToString(CultureInfo.InvariantCulture);
        }
        Enqueue(player, keys.ToArray(), args);
    }

    /// <summary>穿脱触发里，这件装备在 GOM 的几号位置（claude/gom-cmd3-values）。</summary>
    internal static string CurrentWearPosition(PlayerObject player) =>
        TryGetArg(player, "EQUIPPOS", out string text) && int.TryParse(text, out int slot) ? EtEquipmentPosition(player, slot).ToString(CultureInfo.InvariantCulture) : "-1";

    private static int EtEquipmentPosition(PlayerObject player, int slot)
    {
        for (int position = 0; position <= 18; position++)
            if (NPCSegment.GomSlot(player, position.ToString(CultureInfo.InvariantCulture)) == slot) return position;
        return -1;
    }

    internal static int EtWearStdMode(ItemInfo item) => item.Type switch
    {
        ItemType.Weapon => 5,
        ItemType.Armour => item.RequiredGender == RequiredGender.Female ? 11 : 10,
        ItemType.FashionArmour => item.RequiredGender == RequiredGender.Female ? 67 : 66,
        ItemType.FashionWeapon => 68,
        ItemType.Helmet => 15,
        ItemType.Necklace => ItemBoxSystem.EtNecklaceMode(item) ?? 19,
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
