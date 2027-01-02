using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    // 标签框本来在发对话时才开。载入时分开记录两支，先拦不支持的客户端，不能等扣完再看。
    internal int SayBoxSlots, ElseBoxSlots;

    private static bool MayReferToWashBox(string position)
    {
        string spec = position.Trim().Trim('"');
        return ItemBoxSystem.IsBoxSlot(spec) || spec.IndexOfAny(['<', '$', '%']) >= 0 ||
            ScriptVars.TryParseTarget(spec, out _) || IsEtTemporaryVar(spec);
    }

    private bool BoxActionsReady(PlayerObject player, IList<NPCActions> acts, out Dictionary<NPCActions, long> wash)
    {
        wash = null;
        int size = ReferenceEquals(acts, ActList) ? SayBoxSlots : ElseBoxSlots;
        bool expanded = ItemBoxSystem.IsExtended(player);
        bool costs = false, changes = false, pays = false, upgrade = false;
        foreach (var act in acts)
        {
            var p = act.Params;
            changes |= act.Type is ActionType.RenewLevel or ActionType.SetRebirth || GivesTitle(act);
            // 免费授予、收回称号照常逐句执行。只有同时收款或收料时，才核对整笔晋升。
            pays |= act.Type is ActionType.InvalidCost or ActionType.TakeItem or ActionType.TakeCredit or ActionType.TakeGold
                or ActionType.TakePearls or ActionType.TakeGuildGold ||
                act.Type == ActionType.CustomCurrency && p.ElementAtOrDefault(1) == "-" ||
                act.Type == ActionType.VarsFetch && p[0].ToUpperInvariant() is ("TAKE" or "TAKEITEM" or "TAKESTORAGEITEM");
            if (act.Type == ActionType.ItemBox)
            {
                if (p[0] == "OPENMULTI" && int.TryParse(p[1], out int opened)) size = Math.Max(size, opened);
                if (p.Count > 1 && ItemBoxSystem.TryGetBoxSlot(p[1], out int slot)) size = Math.Max(size, slot + 1);
                costs |= p[0] == "TAKE";
                upgrade |= p[0] == "INVALIDUPGRADE" || p[0] == "SETNEWITEMVALUE" && MayReferToWashBox(p[1]);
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
        bool paidUpgrade = upgrade && paid;
        if (promotion && !PromotionReady(player, acts)) return false;
        if (!promotion && !paidUpgrade && !(extended && costs)) return true;
        // 只为本次确认预留洗炼结果。循环中同一行可能运行多次，不能共用一次抽值。
        if (paidUpgrade && acts.Any(a => a.Type == ActionType.ItemBox &&
                a.Params is ["SETNEWITEMVALUE", _, _, _, var amount] && !int.TryParse(amount, out _)) &&
            !acts.Any(a => a.Type == ActionType.GomFlow && a.Params[0] == "WHILE"))
            wash = new();
        return CheckBoxCosts(player, acts, promotion, paidUpgrade, wash);
    }

    // 框内仍是背包中的原件。先按本次选中的 #ACT 或 #ELSEACT 顺序核对数量，
    // 普通扣物和按格收取共用同一份余量，全部通过才由原命令实际扣发。
    private bool CheckBoxCosts(PlayerObject player, IList<NPCActions> acts, bool promotion, bool paidUpgrade,
        Dictionary<NPCActions, long> wash)
    {
        var left = new Dictionary<ulong, int>();
        var money = new Dictionary<ActionType, long>();
        var currency = new Dictionary<int, long>();
        var returned = new HashSet<int>();
        bool closed = false, unknownWrite = false;
        HashSet<string> changed = null;
        var values = wash == null ? null : new CostValues(player, wash);
        UserItem linked = ScriptTriggers.LinkedByScript(player, out bool hasLink);
        UserItem upgrading = null;
        foreach (var act in acts)
        {
            using var here = (act.Source with { Role = player.Name, Page = Page?.Key }).Enter();
            values?.Observe(act);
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
            if (item == upgrading) return "不能把本次要洗炼的装备再当成材料收走";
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
                case ActionType.ClassicGom or ActionType.ClassicGomWorld when paidUpgrade && raw is ["MOV" or "INC" or "DEC", _, ..]:
                case ActionType.ScriptLang when paidUpgrade && raw is ["MOVR", _, _, ..]:
                case ActionType.Mov or ActionType.Calc or ActionType.ScriptVar:
                    string target = act.Type is ActionType.Mov or ActionType.Calc ? raw[0].TrimStart('%') : raw[1];
                    if (SLTarget(player, target, out var write))
                        (changed ??= new(StringComparer.OrdinalIgnoreCase)).Add(write.Key);
                    else unknownWrite = true;
                    return null;
                case ActionType.InvalidCost: return "强化收取参数有误";
                case ActionType.ItemBox when paidUpgrade && raw[0] == "INVALIDUPGRADE":
                    return "SETNEWITEMVALUE 洗炼命令参数不完整或操作符有误";
                case ActionType.ItemBox when paidUpgrade && raw[0] == "SETNEWITEMVALUE" && MayReferToWashBox(raw[1]):
                    break;
                case ActionType.ClassicGom when paidUpgrade && raw[0] is "LINKGIVEITEM" or "LINKBAGITEM" or "BAGITEMINTOBOX":
                    return "请先放好装备，再单独确认洗炼";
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

            if (act.Type == ActionType.ItemBox && unknownWrite && IsEtTemporaryVar(raw[1].Trim().Trim('"')))
                return "不能在改写位置变量后预先确认洗炼装备";
            var p = new List<string>(raw.Count);
            foreach (string arg in raw)
            {
                // 只替换已算定的元素数值。费用、数量、装备位置都继续走原来的核对。
                if (values != null && act.Type == ActionType.ItemBox && p.Count == 4 &&
                    (arg.StartsWith('%') || ClassicGomWrapped.IsMatch(arg) || ScriptVars.TryParseVar(arg, out _)) &&
                    values.Read(arg, plainVariable: true) is { } prepared && prepared != arg)
                {
                    p.Add(prepared);
                    continue;
                }
                string value = arg;
                if (!TryTradeValue(player, ref value, changed, unknownWrite) ||
                    act.Type is (ActionType.ClassicGom or ActionType.VarsFetch or ActionType.ItemBox) &&
                    ScriptVars.TryParseTarget(arg, out var read) && (unknownWrite || changed?.Contains(read.Key) == true))
                    return $"不能提前核对强化参数 {arg}，请先算好再放进收取段";
                p.Add(value);
            }

            if (act.Type == ActionType.ItemBox)
            {
                // 和执行阶段一样，已经替换的值不能再当成另一个变量名。
                using var filled = new ScriptVars.FilledScope(raw, p);
                string position = EtElementSlot(player, p[1]);
                if (position == null) return "洗炼格号或装备位置有误";
                if (!ItemBoxSystem.TryGetBoxSlot(position, out int boxSlot)) return null;

                string error = ReadElementChange(player, p, out _, out _, out int washAmount);
                if (error != null) return error;
                if (wash != null && p[4] != raw[4]) wash[act] = washAmount;
                var target = boxSlot == 0 && hasLink ? linked : InBox(boxSlot);
                if (!CanChangeEtUpgradeCount(player, target) || !PlayerObject.CanUseAsMaterial(target) ||
                    PlayerObject.PastExpiry(target) || Left(target) <= 0 ||
                    !Enumerable.Range(0, ItemBoxSlotLimits.MaxSlots).Any(slot => InBox(slot) == target))
                    return "洗炼装备不在框内、已经被收取或不能强化";
                if (upgrading != null && target != upgrading) return "同一次洗炼选择了不同装备";
                upgrading = target;
                return null;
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
                if (p[0] is "CLEARLINKITEM" or "UPDATEBOXITEM" or "SENDUPGRADEITEM")
                {
                    if (p[0] != "CLEARLINKITEM")
                    {
                        if (call.Count == 0) return null;
                        if (!call.Number(0, -1, ClassicGomLastBox, "格子", out long refresh)) return "物品框刷新格号有误";
                        if (refresh < 0) return null;
                    }
                    hasLink = false;
                    linked = null;
                    return null;
                }
                if (!call.Number(0, 0, ClassicGomLastBox, "格子", out long number)) return "物品框格号有误";
                int slot = (int)number;
                if (p[0] == "RETURNBOXITEM") { returned.Add(slot); return null; }
                if (p[0] == "SETUPGRADEITEM")
                {
                    hasLink = true;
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
                    if (take != 0 && item == upgrading) return "扣料会拿走本次洗炼的装备";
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