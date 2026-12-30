using System.Globalization;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class NPCSegment
{
    // 只处理能在本次用物内完成的单一动作。其它条件、跳转和组合奖励仍走原脚本。
    private bool? TryUseAction(PlayerObject player, UserItem item)
    {
        if (Say is { Count: > 0 } || ElseSay is { Count: > 0 }) return null;

        static NPCActions SingleEffect(List<NPCActions> actions)
        {
            NPCActions effect = null;
            for (int i = 0; i < actions.Count; i++)
            {
                var act = actions[i];
                if (act.Type == ActionType.LocalMessage || act.Type == ActionType.Break && i == actions.Count - 1) continue;
                if (effect != null) return null;
                effect = act;
            }
            return effect;
        }

        void Notify(List<NPCActions> actions)
        {
            foreach (var act in actions)
            {
                if (act.Type != ActionType.LocalMessage || act.Params is not [var text, var channel]) continue;
                using var where = (act.Source with { Role = player.Name, Page = Page?.Key }).Enter();
                if (Enum.TryParse(channel, true, out ChatType type) && Enum.IsDefined(type))
                    player.ReceiveChat(FindVariable(player, text), type);
                else ScriptPoint.Reject($"提示类型“{channel}”无效");
            }
        }

        if (SingleEffect(ActList) is not { } action) return null;
        using var source = (action.Source with { Role = player.Name, Page = Page?.Key }).Enter();
        if (action is { Type: ActionType.GiveGold, Params: [var amount] } && CheckList.Count == 0 && ElseActList.Count == 0)
        {
            if (amount.Contains('<') || amount.Contains('%')) return null;
            if (!uint.TryParse(amount, NumberStyles.None, CultureInfo.InvariantCulture, out uint gold) || gold == 0)
            {
                ScriptPoint.Reject($"发放金币数量“{amount}”无效，原物已保留");
                return false;
            }
            if (!player.CanGainGold(gold))
            {
                player.ReceiveChat("携带的金币已放不下这笔钱，原物已保留。", ChatType.Hint);
                return false;
            }
            RememberUsedItem(player, item);
            player.GainGold(gold);
            Notify(ActList);
            return true;
        }

        if (CheckList is not [{ Type: CheckType.ItemBox, Not: false, Malformed: false,
                Params: ["ADDVALUE", "武器", "幸运", "<", var limit] }] ||
            action is not { Type: ActionType.ItemBox, Params: ["CHANGE", "武器", "幸运", "+", "1"] } ||
            !int.TryParse(limit, NumberStyles.None, CultureInfo.InvariantCulture, out int cap)) return null;
        // 失败分支原意为退回本次用物，直接保留原编号和绑定，不再新造一瓶。
        var fallback = SingleEffect(ElseActList);
        if (fallback is not { Type: ActionType.Intercept, Params: ["BEFOREEATSTOP"] })
        {
            if (fallback is not { Type: ActionType.GiveItem, Params: [var name, "1"] } ||
                !name.Equals("<$USEITEMNAME>", StringComparison.OrdinalIgnoreCase) &&
                !name.Equals(item.Info.Name, StringComparison.OrdinalIgnoreCase)) return null;
        }

        RememberUsedItem(player, item);
        var weapon = player.Info.Equipment[(int)EquipmentSlot.Weapon];
        if (weapon == null || weapon.AddedStats[Stat.Luck] >= cap)
        {
            Notify(ElseActList);
            return false;
        }
        if (weapon.Info.Bind.HasFlag(BindMode.DontUpgrade) ||
            weapon.RentalInformation?.BindingFlags.HasFlag(BindMode.DontUpgrade) == true ||
            ItemBoxSystem.MaxValue > 0 && weapon.AddedStats[Stat.Luck] >= ItemBoxSystem.MaxValue)
        {
            player.ReceiveChat("这件武器现在不能再增加幸运，原物已保留。", ChatType.Hint);
            return false;
        }
        // 负幸运也只增加一点，不能直接抬到物品框的最低值。
        weapon.AddedStats[Stat.Luck]++;
        player.Enqueue(new S.RefreshItem { Item = weapon });
        player.RefreshStats();
        Notify(ActList);
        return true;
    }
}
