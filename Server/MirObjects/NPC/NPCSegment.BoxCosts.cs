using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    // 标签框本来在发对话时才开。载入时分开记录两支，先拦不支持的客户端，不能等扣完再看。
    internal int SayBoxSlots, ElseBoxSlots;

    private bool BoxActionsReady(PlayerObject player, IList<NPCActions> acts, out SkillRankChange rank)
    {
        rank = null;
        NPCActions rankAction = null;
        int size = ReferenceEquals(acts, ActList) ? SayBoxSlots : ElseBoxSlots;
        bool expanded = ItemBoxSystem.IsExtended(player);
        bool costs = false, changes = false, pays = false;
        foreach (var act in acts)
        {
            var p = act.Params;
            if (act.Type == ActionType.GomPlayer && p[0] is "ETSOCKETMOVE" or "SOCKETABLEITEM" &&
                (p[0] == "SOCKETABLEITEM" || acts.Any(other => !ReferenceEquals(other, act) &&
                    other.Type is not (ActionType.LocalMessage or ActionType.Break))))
            {
                using var here = (act.Source with { Role = player.Name, Page = Page?.Key }).Enter();
                ScriptPoint.RejectCost("镶嵌只接受独立的实物转移段，费用和其他收发未执行");
                return false;
            }
            if (IsRankAction(act)) rankAction ??= act;
            if (act.Type == ActionType.ClassicGom &&
                (p[0] == ClassicGomInvalid && p.Count == 2 && p[1] == EtBoxLuckChange ||
                p[0] == EtBoxLuckChange && acts.Any(other => !ReferenceEquals(other, act) &&
                    other.Type is not (ActionType.LocalMessage or ActionType.Break))))
            {
                using var here = (act.Source with { Role = player.Name, Page = Page?.Key }).Enter();
                ScriptPoint.RejectCost("项链改幸运自带费用，请单独放在一段，未执行其他收发或改动");
                return false;
            }
            changes |= act.Type is ActionType.RenewLevel or ActionType.SetRebirth || GivesTitle(act);
            // 免费授予、收回称号照常逐句执行。只有同时收款或收料时，才核对整笔晋升。
            pays |= BagOrCurrencyCost(act) || act.Type == ActionType.InvalidCost ||
                act.Type == ActionType.VarsFetch && p[0].Equals("TAKESTORAGEITEM", StringComparison.OrdinalIgnoreCase);
            if (act.Type == ActionType.ItemBox)
            {
                if (p[0] == "OPENMULTI" && int.TryParse(p[1], out int opened)) size = Math.Max(size, opened);
                if (p.Count > 1 && ItemBoxSystem.TryGetBoxSlot(p[1], out int slot)) size = Math.Max(size, slot + 1);
                costs |= p[0] == "TAKE";
            }
            else if (act.Type == ActionType.ClassicGom)
            {
                if (p.Count > 1 && p[0] is ("DELBOXITEM" or "SETUPGRADEITEM" or "RETURNBOXITEM" or "UPDATEBOXITEM" or "BAGITEMINTOBOX") &&
                    int.TryParse(p[p[0] == "BAGITEMINTOBOX" ? 2 : 1].Trim('"'), out int slot))
                    size = Math.Max(size, slot + 1);
                costs |= p[0] is "DELBOXITEM" or "TAKEDLGITEM" or "DELLINKITEM";
            }
            else if (act.Type == ActionType.VarsFetch && p[0].Equals("TAKEDLGITEM", StringComparison.OrdinalIgnoreCase)) costs = true;
        }

        foreach (var check in CheckList)
        {
            if (check.Type == CheckType.ClassicGom && check.Params[0] == "CHECKBOXITEMCOUNT" &&
                int.TryParse(check.Params[1].Trim('"'), out int slot)) size = Math.Max(size, slot + 1);
            if (check.Type == CheckType.ItemBox && check.Params.Count > 1 && ItemBoxSystem.TryGetBoxSlot(check.Params[1], out int index))
                size = Math.Max(size, index + 1);
        }
        if (size > ItemBoxSlotLimits.MaxSlots)
        {
            // 纯显示的旧页仍可显示其余合法格。坏标签已在读入时记下原文件和行号。
            if (acts.Count == 0) return true;
            ItemBoxSystem.Close(player);
            player.ReceiveChat("物品框格数超限，请联系管理员。", ChatType.System);
            return false;
        }
        bool extended = expanded || size > ItemBoxSlotLimits.LegacySlots;
        if (extended && !ItemBoxSystem.CanOpenExtended(player)) return false;
        bool paid = pays || costs;
        bool promotion = changes && paid;
        if (promotion && !PromotionReady(player, acts)) return false;
        if (rankAction != null && !PrepareSkillRank(player, acts, rankAction, paid, out rank)) return false;
        if (!promotion && !(rank != null && paid) && !(extended && costs)) return true;
        return CheckBoxCosts(player, acts, promotion);
    }

    // 框内仍是背包中的原件。先按本次选中的 #ACT 或 #ELSEACT 顺序核对数量，
    // 普通扣物和按格收取共用同一份余量，全部通过才由原命令实际扣发。
    private bool CheckBoxCosts(PlayerObject player, IList<NPCActions> acts, bool promotion)
    {
        var left = new Dictionary<ulong, int>();
        var money = new Dictionary<ActionType, long>();
        var currency = new Dictionary<int, long>();
        var returned = new HashSet<int>();
        bool closed = false, unknownWrite = false;
        HashSet<string> changed = null;
        UserItem linked = ScriptTriggers.LinkedByScript(player, out _);
        foreach (var act in acts)
        {
            using var here = (act.Source with { Role = player.Name, Page = Page?.Key }).Enter();
            string error = Check(act);
            if (error == null) continue;
            ScriptPoint.RejectCost(error);
            if (!promotion) ItemBoxSystem.Close(player);
            player.ReceiveChat(promotion ? "晋升没有完成，原称号、材料和费用均保留。" :
                "强化没有完成，未收取材料和费用。请核对材料、数量和余额。", ChatType.System);
            return false;
        }
        return true;

        int Left(UserItem item) => left.GetValueOrDefault(item.UniqueID, item.Count);
        UserItem InBox(int slot) => closed || returned.Contains(slot) ? null : ItemBoxSystem.GetBoxItem(player, slot);

        string Take(UserItem item, long count, string where)
        {
            if (!PlayerObject.CanUseAsMaterial(item) || PlayerObject.PastExpiry(item) ||
                !player.Info.Inventory.Contains(item)) return where + "缺少可用材料";
            int have = Left(item);
            if (have == 0 || count > have) return where + "的材料数量不足或已被收取";
            left[item.UniqueID] = count == 0 ? 0 : have - (int)count;
            return null;
        }

        string Check(NPCActions act)
        {
            var raw = act.Params;
            switch (act.Type)
            {
                // 收料参数依赖本段刚写的变量时，不能拿执行前的旧值当成实际数量。
                case ActionType.Mov or ActionType.Calc or ActionType.ScriptVar:
                    string target = act.Type == ActionType.ScriptVar ? raw[1] : raw[0].TrimStart('%');
                    if (SLTarget(player, target, out var write))
                        (changed ??= new(StringComparer.OrdinalIgnoreCase)).Add(write.Key);
                    else unknownWrite = true;
                    return null;
                case ActionType.InvalidCost: return "强化收取参数有误";
                case ActionType.ItemBox:
                    if (raw[0] == "CLOSE") closed = true;
                    if (raw[0] is not ("TAKE" or "RETURN")) return null;
                    if (!ItemBoxSystem.TryGetBoxSlot(raw[1], out int box)) return "物品框位置无效";
                    if (raw[0] == "TAKE") return Take(InBox(box), 0, $"第 {box + 1} 格");
                    returned.Add(box);
                    return null;
                case ActionType.ClassicGom when raw[0] == ClassicGomInvalid: return "物品框命令有误";
                case ActionType.ClassicGom when raw[0] is "DELBOXITEM" or "RETURNBOXITEM" or "SETUPGRADEITEM"
                    or "DELLINKITEM" or "CLEARLINKITEM" or "TAKEDLGITEM" or "UPDATEBOXITEM" or "SENDUPGRADEITEM":
                case ActionType.VarsFetch when raw[0].ToUpperInvariant() is "TAKE" or "TAKEITEM" or "TAKEDLGITEM":
                case ActionType.GiveItem or ActionType.TakeItem:
                case ActionType.TakeGold or ActionType.TakeCredit or ActionType.TakePearls or ActionType.TakeGuildGold:
                case ActionType.CustomCurrency when raw[1] == "-":
                    break;
                case ActionType.ScriptLang or ActionType.VarsFetch:
                    unknownWrite = true;
                    return null;
                default: return null;
            }

            var p = new List<string>(raw.Count);
            foreach (string arg in raw)
            {
                string value = arg;
                if (!TryTradeValue(player, ref value, changed, unknownWrite) ||
                    act.Type is (ActionType.ClassicGom or ActionType.VarsFetch) &&
                    ScriptVars.TryParseTarget(arg, out var read) && (unknownWrite || changed?.Contains(read.Key) == true))
                    return $"不能提前核对强化参数 {arg}，请先算好再放进收取段";
                p.Add(value);
            }

            if (act.Type is (ActionType.ClassicGom or ActionType.VarsFetch) && p[0].Equals("TAKEDLGITEM", StringComparison.OrdinalIgnoreCase))
                return Take(InBox(0), 0, "第 1 格");
            if (act.Type == ActionType.ClassicGom)
            {
                var call = new ClassicGomCall(this, player, p, raw);
                long count = 0;
                if (p[0] == "DELLINKITEM")
                {
                    if (call.Count > 0 && !call.Number(0, 0, ushort.MaxValue, "数量", out count)) return "关联收取数量有误";
                    return Take(linked, count, "关联物品");
                }
                if (p[0] is "CLEARLINKITEM" or "UPDATEBOXITEM" or "SENDUPGRADEITEM") { linked = null; return null; }
                if (!call.Number(0, 0, ClassicGomLastBox, "格子", out long number)) return "物品框格号有误";
                int slot = (int)number;
                if (p[0] == "RETURNBOXITEM") { returned.Add(slot); return null; }
                if (p[0] == "SETUPGRADEITEM")
                {
                    linked = InBox(slot);
                    return linked == null || Left(linked) == 0 ? $"第 {slot + 1} 格没有可关联的物品" : null;
                }
                if (call.Count > 1 && !call.Number(1, 0, ushort.MaxValue, "数量", out count)) return "物品框收取数量有误";
                return Take(InBox(slot), count, $"第 {slot + 1} 格");
            }

            if (act.Type is ActionType.TakeItem or ActionType.VarsFetch)
            {
                int count = 1, dura = 0;
                Func<UserItem, bool> filter;
                if (act.Type == ActionType.TakeItem)
                {
                    var info = FindGomItemInfo(p[0]);
                    if (info == null) return "扣料物品名有误";
                    if (NoItemNeeded(p[1])) return null;
                    if (!TryItemAmount(p, out ushort wanted, out ushort durability)) return "扣料数量或持久有误";
                    filter = item => item.Info.Index == info.Index;
                    count = wanted;
                    dura = durability;
                }
                else if (!TryGomItemFilter(SLValue(player, p[1]).Trim(), true, out filter) ||
                    p.Count > 2 && !GomItemNumber(player, p[2], 0, int.MaxValue, out count) ||
                    p.Count > 3 && !GomItemNumber(player, p[3], 0, ushort.MaxValue / 1000, out dura)) return "扣料参数有误";
                foreach (var item in player.Info.Inventory.Where(item => PlayerObject.CanUseAsMaterial(item) &&
                    (!promotion || !PlayerObject.PastExpiry(item)) && filter(item) && item.CurrentDura >= dura * 1000).OrderBy(PlayerObject.IsEnhancedMaterial))
                {
                    int take = Math.Min(count, Left(item));
                    left[item.UniqueID] = Left(item) - take;
                    count -= take;
                    if (count == 0) break;
                }
                return count > 0 ? "背包中符合条件的材料不足" : null;
            }

            if (act.Type == ActionType.GiveItem)
            {
                string error = TradeGiftError(act.Type, p[0].Trim().Trim('"'), p.ElementAtOrDefault(1));
                if (error != null) return $"奖励「{p[0]}」{error}";
                for (int i = p.Count > 1 && p[1].Contains('=') ? 1 : 2; i < p.Count; i++)
                    if (GiveOptionError(p[i], out _, out _, out _) is { } why) return why;
                return null;
            }
            if (act.Type == ActionType.CustomCurrency)
            {
                if (!TryScriptCurrencySlot(p[0], out int slot) ||
                    !long.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out long cost))
                    return "强化货币名或数额有误";
                long balance = currency.GetValueOrDefault(slot, CurrencySystem.Balance(player, slot));
                if (balance < cost) return "强化所需货币余额不足";
                currency[slot] = balance - cost;
                return null;
            }
            long before = act.Type switch
            {
                ActionType.TakeGold => player.Account.Gold,
                ActionType.TakeCredit => player.Account.Credit,
                ActionType.TakePearls => player.Info.PearlCount,
                _ => player.MyGuild?.Gold ?? 0,
            };
            long available = money.GetValueOrDefault(act.Type, before);
            if (!uint.TryParse(p[0], out uint amount) || amount > available) return "强化费用数额有误或可用余额不足";
            money[act.Type] = available - amount;
            return null;
        }
    }
}