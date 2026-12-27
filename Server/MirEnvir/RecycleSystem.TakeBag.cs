using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir;

public static partial class RecycleSystem
{
    internal readonly record struct BagReward(long Credit, long Gold, long Points, long Diamonds, long Tokens, long Honour, long Experience);
    // 明确点名的 NPC 手工回收仍走全服回收开关、允许类型、禁收名单、绑定、强化和镶嵌保护。
    private static readonly RecycleOptions ScriptOptions = new()
    {
        GradeMask = byte.MaxValue, TypeMask = ushort.MaxValue, IncludeAdded = true
    };

    private static bool IsAddedRewardItem(UserItem item) =>
        item.AddedStats.Values.Values.Any(value => value != 0) || item.Slots.Length > item.Info.Slots || item.RefineAdded > 0;

    internal static int TakeFromBag(PlayerObject player, HashSet<int> indices, int limit, int rule, BagReward unit, Func<UserItem, bool> filter = null)
    {
        if (!Enabled || player.Dead || player.Account == null) return 0;

        var bag = player.Info.Inventory;
        List<(int Slot, UserItem Item, ushort Count)> plan = [];
        int count = 0;
        bool Eligible(UserItem item)
        {
            if (!PlayerObject.CanUseAsMaterial(item) || !indices.Contains(item.Info.Index) ||
                !CanRecycle(player, item, ScriptOptions) || filter?.Invoke(item) == false) return false;
            bool added = IsAddedRewardItem(item);
            return !(rule == 2 && added || rule == 3 && !added ||
                rule == 1 && ProtectImprovement(player, item));
        }
        foreach (var (i, item) in bag.Select((item, slot) => (slot, item))
            .Where(x => Eligible(x.item)).OrderBy(x => PlayerObject.IsEnhancedMaterial(x.item)))
        {
            if (count >= limit) break;
            ushort take = (ushort)Math.Min(item.Count, limit - count);
            plan.Add((i, item, take));
            count += take;
        }
        if (count == 0) return 0;

        // 先按实际数量校验每种奖励与余额，任意一种超限均不扣物品。按除法预检，避免乘法绕回。
        if (!Fits(unit.Credit, player.Account.Credit, uint.MaxValue) ||
            !Fits(unit.Gold, player.Account.Gold, uint.MaxValue) ||
            !Fits(unit.Experience, player.Experience, long.MaxValue) ||
            unit.Experience != 0 && (!player.CanGainExp || LevelLimits.Current.LimitChangeExp && LevelLimits.Current.AtLimit(player.Level)))
            return -1;

        var rules = CurrencySystem.Rules;
        long[] bonuses = [0, unit.Points, unit.Tokens, unit.Diamonds, unit.Honour];
        for (int i = 1; i < bonuses.Length; i++)
        {
            if (bonuses[i] == 0) continue;
            if (!rules[i].ScriptCredit || !Fits(bonuses[i], CurrencySystem.Balance(player, i), rules[i].Maximum))
                return -1;
            bonuses[i] *= count;
        }

        List<string> log = LogEnabled ? [] : null;
        foreach (var (slot, item, take) in plan)
        {
            if (take == item.Count)
            {
                bag[slot] = null;
                ItemInstanceStore.RemoveLostDrop(item);
            }
            else item.Count -= take;
            player.Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = take });
            player.Report?.ItemChanged(item, take, 1, "TakeBagItem");
            log?.Add($"脚本回收 {item.Info.Name} x{take} uid={item.UniqueID}");
        }
        player.RefreshBagWeight();
        uint gold = (uint)(unit.Gold * count);
        uint credit = (uint)(unit.Credit * count);
        long exp = unit.Experience * count;
        if (gold != 0) { player.GainGold(gold); player.Report?.GoldChanged(gold, false, "TakeBagItem"); }
        if (credit != 0) { player.GainCredit(credit); player.Report?.CreditChanged(credit, false, "TakeBagItem"); }
        for (int i = 1; i < bonuses.Length; i++)
        {
            if (bonuses[i] == 0) continue;
            log?.Add($"货币槽{i + 1} +{bonuses[i]}");
        }
        CurrencySystem.CommitBalanceDeltas(player, bonuses);
        if (log != null) WriteLog(player, false, log, gold, credit, (ulong)exp, count);
        if (exp != 0) player.GomChangeExperience("+", exp);
        return count;

        bool Fits(long amount, long current, long maximum) => amount == 0 ||
            amount > 0 && current >= 0 && current <= maximum && amount <= (maximum - current) / count;
    }

    // 沿用客户端的实物属性口径。缺少对照、任一同类位置可提升，均给玩家留下。
    private static bool ProtectImprovement(PlayerObject player, UserItem candidate)
    {
        Stats incoming = Comparison(candidate);
        bool found = false;
        for (int i = 0; i < player.Info.Equipment.Length; i++)
        {
            UserItem other = player.Info.Equipment[i];
            if (BagSlotTable.IsBagIndex(i) || other?.Info?.Type != candidate.Info.Type ||
                other.Info.Durability > 0 && other.CurrentDura == 0) continue;
            found = true;
            Stats current = Comparison(other);
            if (incoming.Values.Keys.Concat(current.Values.Keys).Any(stat => incoming[stat] > current[stat]))
                return true;
        }
        return !found;

        Stats Comparison(UserItem item)
        {
            ItemInfo info = Functions.GetRealItem(item.Info, player.Level, player.Info.Class, Envir.ItemInfoList);
            var total = new Stats(info.Stats);
            total.Add(item.AddedStats);
            total.Add(StrengthenTable.Current.GetBonus(item));
            ItemTooltipStore.Find(item)?.AddStats(total);
            return total;
        }
    }
}
