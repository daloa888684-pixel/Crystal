using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private void RunEtItemAppearance(PlayerObject player, string command, IList<string> args)
    {
        string position = EtHumanValue(player, args[1]).Trim();
        bool directShape = command == "ETSETITEMSHAPE";
        bool icon = command == "CHANGEITEMLOOKS";
        if (directShape && position is not ("0" or "1"))
        {
            GomParseError("ETSETITEMSHAPE 支持有原生模型的衣服 0 和武器 1");
            return;
        }

        bool isBox = ItemBoxSystem.TryGetBoxSlot(position, out int box);
        if (!directShape && !isBox && int.TryParse(position, NumberStyles.None, CultureInfo.InvariantCulture, out int encoded) &&
            encoded >= 100 && encoded < 100 + ItemBoxSlotLimits.MaxSlots)
        {
            isBox = true;
            box = encoded - 100;
        }
        int slot = isBox ? -1 : GomSlot(player, position);
        UserItem item = isBox ? ItemBoxSystem.GetBoxItem(player, box) :
            slot >= 0 ? player.Info.Equipment[slot] : null;
        if (item?.Info == null || ItemInstanceStore.BoundElsewhere(item, player)) return;

        string raw = EtHumanValue(player, args[directShape ? 2 : 3]);
        int value;
        if (icon && raw.StartsWith("SD:", StringComparison.OrdinalIgnoreCase))
        {
            if (EtHumanValue(player, args[2]) != "=")
            {
                ScriptPoint.Reject("设置盛大物品图标请使用等号。");
                return;
            }
            if (!int.TryParse(raw.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ||
                !ShandaLooks.TryEncode(number, out ushort image))
            {
                ScriptPoint.Reject($"盛大物品图标 {raw} 无效，SD: 后面须写 0 至 45535 的原编号。");
                return;
            }
            value = image;
        }
        else if ((!directShape && EtHumanValue(player, args[2]) != "=") ||
                 !int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out value) ||
                 value > (icon ? ushort.MaxValue : short.MaxValue))
        {
            if (icon) ScriptPoint.Reject($"物品图标 {raw} 无效，请用等号和 0 至 65535 的编号，0 恢复数据库图标。");
            else GomParseError($"{command} 需要使用等号和有效的外观编号，0 恢复数据库外观");
            return;
        }
        if (!icon && item.Info.Type is not (ItemType.Armour or ItemType.Weapon)) return;
        if (!icon && item.Info.Type == ItemType.Weapon && value != 0 &&
            (item.Info.IsFishingRod || Globals.FishingRodShapes.Contains((short)value))) return;

        var details = ItemInstanceStore.Read(item);
        var updated = icon ? details with { LooksOverride = (ushort)value } : details with { ShapeOverride = (short)value };
        if (updated == details) return;
        ItemInstanceStore.Set(item, updated);
        player.Connection?.SendItemInstanceDetails(item, force: true);
        if (!icon && slot >= 0) player.RefreshEtItemAppearance();
    }
}
