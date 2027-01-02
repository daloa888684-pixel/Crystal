using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private static bool GivesTitle(NPCActions act) =>
        act is { Type: ActionType.GiveExtraLook, Params: ["0", _] or ["0", _, _] };

    private static bool TakesTitle(NPCActions act) =>
        act is { Type: ActionType.TakeExtraLook, Params: ["0", _] } ||
        act is { Type: ActionType.GomPlayer, Params: [var command, _] } && command.Equals("DEPRIVETITLE", StringComparison.OrdinalIgnoreCase);

    // 预检只看本段已经赋过的值，不执行脚本，也不修改玩家或全服变量。
    private sealed class PromotionValues(PlayerObject player)
    {
        private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
        public int? Rebirth = player.RebirthLevel;

        private static string Key(ScriptVars.VarRef v) => $"{v.Scope}:{v.Temporary}:{v.IsString}:{v.Key}";

        public string Read(string text, bool plainVariable = false)
        {
            if (text.Equals("<$REBIRTH>", StringComparison.OrdinalIgnoreCase) ||
                text.Equals("<$RELEVEL>", StringComparison.OrdinalIgnoreCase)) return Rebirth?.ToString();

            var wrapped = ClassicGomWrapped.Match(text);
            string name;
            if (wrapped.Success && wrapped.Groups[1].Length == 0)
            {
                name = wrapped.Groups[2].Value;
                string arg = name.ToUpperInvariant();
                if (arg is ("S0" or "S1" or "S2" or "N0" or "M0") &&
                    ScriptTriggers.TryGetArg(player, arg, out string value)) return value;
            }
            else if (text.StartsWith('%')) name = text[1..];
            else if (plainVariable && ScriptVars.TryParseVar(text, out var source)) return _values.GetValueOrDefault(Key(source));
            else return text.Contains("<$") || text.Contains('%') ? null : text;

            return SLTarget(player, name, out var v) ? _values.GetValueOrDefault(Key(v)) : null;
        }

        public void Observe(NPCActions act)
        {
            var p = act.Params;
            string name, op, rhs;
            switch (act.Type)
            {
                case ActionType.ScriptVar when p.Count == 3:
                    (op, name, rhs) = (p[0], p[1], p[2]);
                    break;
                case ActionType.Mov when p.Count == 2:
                    (op, name, rhs) = ("=", p[0], p[1]);
                    break;
                case ActionType.Calc when p.Count >= 3:
                    (op, name, rhs) = (p[1], p[0].TrimStart('%'), p[2]);
                    break;
                case ActionType.ClassicGom when p is ["MOV" or "INC" or "DEC", _, ..]:
                    var wrapped = ClassicGomWrapped.Match(p[1]);
                    if (wrapped.Groups[1].Length != 0) return;
                    name = wrapped.Success ? wrapped.Groups[2].Value : p[1];
                    op = p[0] == "INC" ? "+" : p[0] == "DEC" ? "-" : "=";
                    rhs = p.Count == 2 ? "1" : string.Join(" ", p.Skip(2));
                    break;
                case ActionType.ScriptLang or ActionType.VarsFetch or ActionType.ClassicGom:
                    _values.Clear(); // 可能改写同名变量，不拿之前的值当本次结果。
                    return;
                default:
                    return;
            }
            if (!SLTarget(player, name, out var variable)) return;
            string key = Key(variable);
            string value = Read(rhs, act.Type == ActionType.ScriptVar);
            _values.Remove(key, out string previous);
            if (value == null) return;
            if (op == "=") _values[key] = value;
            else if (op is "+" or "-" && long.TryParse(previous, out long left) && long.TryParse(value, out long right))
            {
                try { _values[key] = ScriptVars.Calculate(op, left, right).ToString(); }
                catch (OverflowException) { _values[key] = ScriptVars.TooLarge; }
            }
        }
    }

    // 同一分支可能先发新称号再撤旧称号、最后收款。只模拟归属，全部通过才执行脚本。
    private bool PromotionReady(PlayerObject player, IList<NPCActions> acts, bool scroll = false)
    {
        var values = new PromotionValues(player);
        HashSet<short> owned = null;
        HashSet<short> granted = null;
        bool renewed = false;
        for (int i = 0; i < acts.Count; i++)
        {
            var act = acts[i];
            var p = act.Params;
            if (act.Type is ActionType.RenewLevel or ActionType.SetRebirth)
            {
                bool renew = act.Type == ActionType.RenewLevel;
                if (renewed || !RebirthTitleConfig.RebirthEnabled || p.Count != (renew ? 2 : 1))
                    return Refuse(act, "转生功能未开启、转生参数不全或一次设置多次转生");
                renewed = true;
                int current = player.RebirthLevel;
                int limit = RebirthTitleConfig.MaxRebirth;
                if (current >= limit) return Refuse(act, $"已到转生上限 {limit}");
                string level = renew ? values.Read(p[1]) : "0";
                if (level != null && !ushort.TryParse(level, out _)) return Refuse(act, $"转后等级「{level}」无效");
                string target = values.Read(p[0]);
                if (target == null) values.Rebirth = null;
                else
                {
                    if (!int.TryParse(target, out int next) || next <= current)
                        return Refuse(act, $"转生目标「{target}」无效或没有增加");
                    // 与 SetRebirth、RenewLevel 相同，未满时本次最多升到上限。
                    values.Rebirth = Math.Min(limit, next);
                }
                if (level == null || target == null) Dynamic(act, "转数或转后等级");
                continue;
            }
            if (act.Type == ActionType.Rebirth ||
                act.Type == ActionType.VarsFetch && p[0].Equals("TAKESTORAGEITEM", StringComparison.OrdinalIgnoreCase))
                return Refuse(act, "本段另有转生或收取仓库物品，无法一起核对");
            if (!GivesTitle(act) && !TakesTitle(act) && act is not { Type: ActionType.WearExtraLook, Params: ["0", _] })
            {
                values.Observe(act);
                continue;
            }
            if (!RebirthTitleConfig.TitleEnabled) return Refuse(act, "没有开启称号");
            if (GivesTitle(act) && p.Count == 3 && p[2] != "1") return Refuse(act, "称号佩戴参数不正确");
            string text = values.Read(p[1]);
            if (text == null)
            {
                if (scroll) return Refuse(act, "称号卷需要明确的称号名称或编号");
                if (GivesTitle(act) && RebirthTitleConfig.Titles.Values.Any(title => title.TitleFreeOnly))
                    return Refuse(act, "当前有仅能免费授予的称号，收费分支须明确晋升目标");
                if (GivesTitle(act) && p.Count == 3) return Refuse(act, "佩戴新称号前必须确认称号名称或编号");
                Dynamic(act, "称号名称或编号");
                continue;
            }
            if (act.Type == ActionType.WearExtraLook && text == "0") continue;
            short index = PlayerObject.ResolveLook(0, text);
            if (index <= 0 || !RebirthTitleConfig.GetList(0).TryGetValue(index, out var title))
                return Refuse(act, $"找不到称号「{text}」，请核对称号表及编号");
            if (GivesTitle(act) && title.TitleFreeOnly)
                return Refuse(act, $"称号「{text}」还在核对，只能从免费分支授予");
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

        void Dynamic(NPCActions act, string field) =>
            (act.Source with { Role = player.Name, Page = Page?.Key }).Report($"晋升预检无法确定{field}，按原脚本执行，请核对运行时的值");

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
        if (!segment.PromotionReady(player, acts, scroll: true)) return false;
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
