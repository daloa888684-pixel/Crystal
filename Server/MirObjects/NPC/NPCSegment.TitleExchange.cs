using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private static bool GivesTitle(NPCActions act) =>
        act is { Type: ActionType.GiveExtraLook, Params: ["0", _] };

    private static bool TakesTitle(NPCActions act) =>
        act is { Type: ActionType.TakeExtraLook, Params: ["0", _] } ||
        act is { Type: ActionType.GomPlayer, Params: [var command, _] } && command.Equals("DEPRIVETITLE", StringComparison.OrdinalIgnoreCase);

    // 同一分支可能先发新称号再撤旧称号、最后收款。只模拟归属，全部通过才执行脚本。
    private bool PromotionReady(PlayerObject player, IList<NPCActions> acts)
    {
        HashSet<short> owned = null;
        HashSet<short> granted = null;
        bool renewed = false;
        for (int i = 0; i < acts.Count; i++)
        {
            var act = acts[i];
            var p = act.Params;
            if (act.Type == ActionType.RenewLevel)
            {
                if (renewed || !RebirthTitleConfig.RebirthEnabled || p.Count != 2 || !ushort.TryParse(p[1], out _))
                    return Refuse(act, "转生功能未开启、转后等级不明或一次设置多次转生");
                renewed = true;
                int current = player.RebirthLevel;
                int limit = RebirthTitleConfig.MaxRebirth;
                if (p[0].Equals("<$STR(U9999)>", StringComparison.OrdinalIgnoreCase) && i >= 2 &&
                    acts[i - 2] is { Type: ActionType.ScriptVar, Params: ["=", "U9999", "<$REBIRTH>"] } &&
                    acts[i - 1] is { Type: ActionType.ScriptVar, Params: ["+", "U9999", var delta] })
                {
                    if (!int.TryParse(delta, out int step) || step <= 0 || step > limit - current)
                        return Refuse(act, $"转生增加次数「{delta}」不明、没有增加或超过上限 {limit}");
                }
                else if (!int.TryParse(p[0], out int target) || target <= current || target > limit)
                    return Refuse(act, $"转生目标「{p[0]}」不明、没有增加或超过上限 {limit}");
                continue;
            }
            if (act.Type == ActionType.SetRebirth || act.Type == ActionType.Rebirth ||
                act.Type == ActionType.VarsFetch && p[0].Equals("TAKESTORAGEITEM", StringComparison.OrdinalIgnoreCase))
                return Refuse(act, "本段另有转生或收取仓库物品，无法一起核对");
            if (!GivesTitle(act) && !TakesTitle(act) && act is not { Type: ActionType.WearExtraLook, Params: ["0", _] }) continue;
            if (!RebirthTitleConfig.TitleEnabled) return Refuse(act, "没有开启称号");
            string text = p[1];
            if (act.Type == ActionType.WearExtraLook && text == "0") continue;
            short index = PlayerObject.ResolveLook(0, text);
            if (index <= 0 || !RebirthTitleConfig.GetList(0).ContainsKey(index))
                return Refuse(act, $"找不到称号「{text}」，请核对称号表及编号");
            owned ??= new(player.Extra.Owned(0));
            if (GivesTitle(act))
            {
                if (player.HasLook(0, index) || !owned.Add(index)) return Refuse(act, $"已经有称号「{text}」");
                (granted ??= new()).Add(index);
            }
            else if (TakesTitle(act))
            {
                if (granted?.Contains(index) == true || !owned.Remove(index))
                    return Refuse(act, $"不能撤掉刚授予或未拥有的称号「{text}」");
            }
            else if (!owned.Contains(index)) return Refuse(act, $"尚未拥有要佩戴的称号「{text}」");
        }
        return true;

        bool Refuse(NPCActions act, string reason)
        {
            using var location = (act.Source with { Role = player.Name, Page = Page?.Key }).Enter();
            ScriptPoint.RejectCost(reason);
            player.ReceiveChat("晋升没有完成，原称号、材料和费用均保留。", ChatType.System);
            return false;
        }
    }

    // 只处理单段、用称号判断的称号卷。失败分支的“退同一卷”改为保留原件。
    // 多段、带别的奖励或跳页的使用脚本仍由原触发器处理。
    internal static bool? TryTitleScroll(PlayerObject player, UserItem item)
    {
        string key = $"[@_USEITEM({item.Info.Shape})]";
        var page = Envir.DefaultNPC?.NPCPages.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (page?.SegmentList is not [var segment] || segment.Say is { Count: > 0 } || segment.ElseSay is { Count: > 0 } ||
            !segment.ActList.Any(GivesTitle) && !segment.ElseActList.Any(GivesTitle) ||
            segment.CheckList.Any(c => c is not { Type: CheckType.CheckExtraLook, Params: ["0", _] }) ||
            !Simple(segment.ActList) || !Simple(segment.ElseActList)) return null;
        int passed = 0;
        foreach (var check in segment.CheckList)
        {
            using var location = (check.Source with { Role = player.Name, Page = key }).Enter();
            short id = PlayerObject.ResolveLook(0, check.Params[1]);
            if (check.Malformed || id <= 0 || !RebirthTitleConfig.GetList(0).ContainsKey(id))
            {
                ScriptPoint.Reject($"称号卷判断的称号「{check.Params[1]}」无效");
                player.ReceiveChat("称号卷设置有误，原卷已保留。", ChatType.System);
                return false;
            }
            if (player.HasLook(0, id) != check.Not) passed++;
        }
        int required = segment.CheckNeed > 0 ? segment.CheckNeed : segment.CheckList.Count;
        var acts = passed >= required ? segment.ActList : segment.ElseActList;
        if (!acts.Any(GivesTitle))
        {
            player.ReceiveChat("未满足领取条件，原卷已保留。", ChatType.System);
            return false;
        }
        if (!segment.PromotionReady(player, acts)) return false;
        using var run = ScriptRun.Begin();
        segment.Act(acts, player, out bool failed);
        return !failed && acts.Where(GivesTitle).All(a => player.HasLook(0, PlayerObject.ResolveLook(0, a.Params[1])));

        bool Simple(List<NPCActions> branch)
        {
            bool gives = branch.Any(GivesTitle);
            foreach (var act in branch)
            {
                if (GivesTitle(act) || act.Type is ActionType.LocalMessage or ActionType.Break or ActionType.SetRankLevelName ||
                    act is { Type: ActionType.ScriptVisual, Params: ["SETICON", ..] }) continue;
                if (!gives && act is { Type: ActionType.GiveItem, Params: [var name, "1"] } &&
                    name.Equals(item.Info.Name, StringComparison.OrdinalIgnoreCase)) continue;
                return false;
            }
            return true;
        }
    }
}
