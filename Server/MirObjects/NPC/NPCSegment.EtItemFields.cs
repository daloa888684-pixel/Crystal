using System.Globalization;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private static bool IsEtItemQuery(string command) =>
        command is "ETGETDBITEMFIELDVALUE" or "ETGETDBIDXITEMFIELDVALUE" or "ETGETITEMFIELDVALUE" or "ETGETITEMFIELDVALUEA";

    private static object ReadEtItemCommand(PlayerObject player, string command, string selector, string field)
    {
        string key = field.Trim().ToUpperInvariant();
        switch (command)
        {
            case "ETGETDBITEMFIELDVALUE":
                return ReadEtItemField(FindGomItemInfo(selector), key);
            case "ETGETDBIDXITEMFIELDVALUE":
                return int.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
                    ? ReadEtItemField(Envir.GetItemInfo(index), key) : null;
            case "ETGETITEMFIELDVALUEA":
                const string bag = "BAGITEM";
                if (!selector.StartsWith(bag, StringComparison.OrdinalIgnoreCase) ||
                    !int.TryParse(selector.AsSpan(bag.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int slot) ||
                    (uint)slot >= (uint)player.Info.Inventory.Length) return null;
                return ReadEtItemInstance(player.Info.Inventory[slot], key);
            default:
                if (ItemBoxSystem.TryGetBoxSlot(selector, out int box))
                    return ReadEtItemInstance(ItemBoxSystem.GetBoxItem(player, box), key);
                if (!int.TryParse(selector, NumberStyles.Integer, CultureInfo.InvariantCulture, out int position))
                    return ReadEtItemField(FindGomItemInfo(selector), key);
                if (position >= 100 && position < 100 + ItemBoxSlotLimits.MaxSlots)
                    return ReadEtItemInstance(ItemBoxSystem.GetBoxItem(player, position - 100), key);

                int equipment = GomSlot(player, selector);
                return equipment >= 0 ? ReadEtItemInstance(player.Info.Equipment[equipment], key) : null;
        }
    }

    private static object ReadEtItemField(ItemInfo info, string key)
    {
        if (info == null) return null;
        return key switch
        {
            "IDX" => info.Index,
            "STDMODE" => ScriptTriggers.EtWearStdMode(info),
            "LOOKS" => (ushort)ShandaLooks.ScriptNumber(info.Image),
            "DURA" or "DURAMAX" => info.Durability,
            "NEED" => (long)info.RequiredType,
            "NEEDLEVEL" => info.RequiredAmount,
            "NEWNAME" => info.FriendlyName,
            "AC" => info.Stats[Stat.MinAC],
            "AC2" => info.Stats[Stat.MaxAC],
            "MAC" => info.Stats[Stat.MinMAC],
            "MAC2" => info.Stats[Stat.MaxMAC],
            "DC" => info.Stats[Stat.MinDC],
            "DC2" => info.Stats[Stat.MaxDC],
            "MC" => info.Stats[Stat.MinMC],
            "MC2" => info.Stats[Stat.MaxMC],
            "SC" => info.Stats[Stat.MinSC],
            "SC2" => info.Stats[Stat.MaxSC],
            _ => ReadGomItemField(info, key)
        };
    }

    private static object ReadEtItemInstance(UserItem item, string key)
    {
        if (item?.Info == null) return null;
        var details = ItemInstanceStore.Read(item);
        ushort Icon() => details.LooksOverride != 0 ? details.LooksOverride : item.Image;
        return key switch
        {
            "NEWNAME" or "DISPLAYNAME" => string.IsNullOrEmpty(details.Name) ? item.FriendlyName : details.Name,
            "COLOR" => details.Color,
            "LOOKS" => (ushort)ShandaLooks.ScriptNumber(Icon()),
            "IMAGE" => Icon(),
            "SHAPE" => details.ShapeOverride != 0 ? details.ShapeOverride : item.Info.Shape,
            "DURA" or "CURRENTDURA" => item.CurrentDura,
            "DURAMAX" or "MAXDURA" => item.MaxDura,
            "COUNT" => item.Count,
            "MAKEINDEX" or "UNIQUEID" => item.UniqueID,
            "AC" => item.GetTotal(Stat.MinAC),
            "AC2" => item.GetTotal(Stat.MaxAC),
            "MAC" => item.GetTotal(Stat.MinMAC),
            "MAC2" => item.GetTotal(Stat.MaxMAC),
            "DC" => item.GetTotal(Stat.MinDC),
            "DC2" => item.GetTotal(Stat.MaxDC),
            "MC" => item.GetTotal(Stat.MinMC),
            "MC2" => item.GetTotal(Stat.MaxMC),
            "SC" => item.GetTotal(Stat.MinSC),
            "SC2" => item.GetTotal(Stat.MaxSC),
            _ => ReadEtItemField(item.Info, key)
        };
    }
}
