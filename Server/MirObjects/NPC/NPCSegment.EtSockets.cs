using System.Globalization;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private bool ParseEtSocketCheck(string[] parts, string command)
    {
        bool readGem = command == "CHECKSOCKETABLEITEM";
        if (parts.Length != (readGem ? 5 : 3) ||
            readGem && (!ReadSocketOutput(parts[3], false) || !ReadSocketOutput(parts[4], true) ||
                string.Equals(parts[3], parts[4], StringComparison.OrdinalIgnoreCase)))
            ScriptPoint.Reject(readGem ? "CHECKSOCKETABLEITEM 要写装备位置、孔号、编号变量、名称变量，两个变量须分开"
                : "CHECKDRILLHOLE 要写装备位置和孔号");
        parts[0] = command;
        CheckList.Add(new NPCChecks(CheckType.GomCheck, parts));
        return true;
    }

    private static bool ReadSocketOutput(string text, bool needsString)
    {
        if (IsEtTemporaryVar(text)) return !needsString || char.ToUpperInvariant(text[0]) == 'S';
        return ScriptVars.TryParseTarget(text, out var variable) && variable.Scope == ScriptVars.VarScope.Player &&
            (!needsString || variable.IsString);
    }

    private bool CheckEtSocket(PlayerObject player, List<string> parts)
    {
        bool readGem = parts[0].Equals("CHECKSOCKETABLEITEM", StringComparison.OrdinalIgnoreCase);
        if (parts.Count != (readGem ? 5 : 3)) return ScriptPoint.Reject("打孔或镶嵌判断的参数数量不正确");
        if (!int.TryParse(EtHumanValue(player, parts[2]), NumberStyles.None, CultureInfo.InvariantCulture, out int hole) || hole > 4)
            return ScriptPoint.Reject("孔号必须是 0–4 的整数");

        var item = EtSocketTarget(player, EtHumanValue(player, parts[1]), out _);
        if (item == null || !CanModifyEtSocketTarget(player, item))
            return ScriptPoint.Reject("这个位置没有可用的镶嵌装备");
        if (hole >= item.Slots.Length) return false;
        if (!readGem) return true;
        if (!ReadSocketOutput(parts[3], false) || !ReadSocketOutput(parts[4], true) ||
            string.Equals(parts[3], parts[4], StringComparison.OrdinalIgnoreCase))
            return ScriptPoint.Reject("镶嵌检测的回写变量不正确或重复");

        UserItem gem = item.Slots[hole];
        if (gem?.Info?.Type != ItemType.Socket) return false;
        var ids = GomServerInfo.ItemIds(gem.Info);
        if (ids.Count != 1)
            return ScriptPoint.Reject("孔内宝石没有唯一的编号对照");
        SetEtHumanValue(player, parts[3], ids[0].ToString(CultureInfo.InvariantCulture));
        SetEtHumanValue(player, parts[4], gem.Info.Name);
        return true;
    }

    private static UserItem EtSocketTarget(PlayerObject player, string position, out int slot)
    {
        bool inBox = ItemBoxSystem.TryGetBoxSlot(position, out int box);
        slot = inBox ? -1 : GomSlot(player, position);
        return inBox ? ItemBoxSystem.GetBoxItem(player, box) :
            slot >= 0 && !BagSlotTable.IsBagIndex(slot) ? player.Info.Equipment[slot] : null;
    }

    private void RunEtSockets(PlayerObject player, string command, IList<string> parts)
    {
        if (command == "ETGETSTONECOUNT")
        {
            string filter = EtHumanValue(player, parts[1]).Trim();
            long total = player.Info.Equipment.Select((item, slot) => BagSlotTable.IsBagIndex(slot)
                ? 0L : EtSocketCount(item, filter)).Sum();
            SetEtQueryNumber(player, parts[2], total);
            return;
        }

        string position = EtHumanValue(player, parts[command == "DRILLHOLE" ? 3 : 1]);
        var target = EtSocketTarget(player, position, out int slot);

        if (command == "ETGETITEMSTONECOUNT")
        {
            SetEtQueryNumber(player, parts[3], EtSocketCount(target, EtHumanValue(player, parts[2]).Trim()));
            return;
        }
        if (!CanModifyEtSocketTarget(player, target)) return;

        if (command == "CLEARSTONEUPGRADE")
        {
            target.AddedStats.Clear();
            target.GemCount = 0;
            player.Enqueue(new S.RefreshItem { Item = target });
            if (slot >= 0) player.RefreshStats();
            return;
        }

        string state = EtHumanValue(player, parts[8]);
        if (state is not ("0" or "1") ||
            !int.TryParse(EtHumanValue(player, parts[6]), NumberStyles.None, CultureInfo.InvariantCulture, out int hole) ||
            hole is < 0 or > 4) return;

        int count = target.Slots.Length;
        if (state == "1" && hole == count && target.Info.RandomStats?.SlotMaxStat > count)
            target.SetSlotSize(count + 1);
        else if (state == "0" && count > 0 && hole == count - 1 && target.Slots[hole] == null)
            target.SetSlotSize(count - 1);
        else return;

        player.Enqueue(new S.ItemSlotSizeChanged { UniqueID = target.UniqueID, SlotSize = target.Slots.Length });
    }

    private void MoveEtSocket(PlayerObject player, List<string> args)
    {
        void Reject(string reason) => ScriptPoint.RejectCost("ETSOCKETMOVE：" + reason);

        var target = EtSocketTarget(player, EtHumanValue(player, args[2]), out _);
        if (!CanModifyEtSocketTarget(player, target) || !PlayerObject.CanUseAsMaterial(target) ||
            PlayerObject.PastExpiry(target))
        {
            Reject("该装备不能镶嵌或拆除");
            return;
        }
        if (!int.TryParse(EtHumanValue(player, args[3]), NumberStyles.None, CultureInfo.InvariantCulture, out int hole) ||
            hole > 4 || hole >= target.Slots.Length)
        {
            Reject("孔未打开或孔号不正确");
            return;
        }

        string name = EtHumanValue(player, args[4]);
        var template = FindGomItemInfo(name);
        if (template?.Type != ItemType.Socket)
        {
            Reject("宝石没有唯一的镶嵌物品对照");
            return;
        }

        var current = target.Slots[hole];
        switch (args[1].ToUpperInvariant())
        {
            case "IN":
                if (current != null)
                {
                    Reject("这个孔已经有宝石");
                    return;
                }
                UserItem gem = player.Info.Inventory.FirstOrDefault(item => item?.Info?.Index == template.Index &&
                    item.Count == 1 && PlayerObject.CanUseAsMaterial(item) && !PlayerObject.PastExpiry(item) &&
                    !ItemInstanceStore.BoundElsewhere(item, player) &&
                    (item.SoulBoundId == -1 || item.SoulBoundId == player.Info.Index));
                if (gem == null)
                {
                    Reject("背包没有可用的对应单件宝石");
                    return;
                }
                player.EquipSlotItem(MirGridType.Inventory, gem.UniqueID, hole, MirGridType.Socket, target.UniqueID);
                if (target.Slots[hole] != gem) Reject("现有镶嵌规则不允许使用这件宝石");
                return;
            case "OUT":
                if (current?.Info?.Index != template.Index || current.Count != 1)
                {
                    Reject("孔内宝石与这次要拆下的宝石不符");
                    return;
                }
                int free = Array.FindIndex(player.Info.Inventory, item => item == null);
                if (free < 0)
                {
                    Reject("背包没有可用的空格");
                    return;
                }
                player.RemoveSlotItem(MirGridType.Socket, current.UniqueID, free, MirGridType.Inventory, target.UniqueID);
                if (target.Slots[hole] != null) Reject("现有镶嵌规则不允许拆下这件宝石");
                return;
            default:
                Reject("操作必须是 IN 或 OUT");
                return;
        }
    }

    private static bool CanModifyEtSocketTarget(PlayerObject player, UserItem item) =>
        item?.Info != null && (byte)item.Info.Type >= 1 && (byte)item.Info.Type <= (byte)ItemType.Torch &&
        !item.Info.IsFishingRod && item.Info.Unique == SpecialItemMode.None &&
        !item.Info.Bind.HasFlag(BindMode.DontUpgrade) &&
        item.RentalInformation?.BindingFlags.HasFlag(BindMode.DontUpgrade) != true &&
        (item.SoulBoundId == -1 || item.SoulBoundId == player.Info.Index) &&
        !ItemInstanceStore.BoundElsewhere(item, player);

    private static long EtSocketCount(UserItem item, string filter)
    {
        if (item?.Info == null || item.Info.IsFishingRod || item.Info.Type == ItemType.Mount || filter.Length == 0)
            return 0;

        bool anyName = filter == "*" || filter.Equals("all", StringComparison.OrdinalIgnoreCase);
        var template = anyName ? null : FindGomItemInfo(filter);
        return item.Slots.Where(gem => gem?.Info?.Type == ItemType.Socket && (anyName || gem.Info.Index == template?.Index))
            .Sum(gem => (long)gem.Count);
    }
}
