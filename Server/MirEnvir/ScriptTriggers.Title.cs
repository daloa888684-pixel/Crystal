using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class ScriptTriggers
{
    // 延用触发队列。换戴按先卸后戴排队，触发页自身再次换戴不递归。
    internal static void OnTitleChanged(PlayerObject player, short previous, short next)
    {
        if (player.Node == null || previous == next || TryGetArg(player, "TITLECHANGE", out _)) return;
        Dispatch("TitleOff", previous);
        Dispatch("TitleOn", next);

        void Dispatch(string trigger, short index)
        {
            if (index <= 0) return;
            string name = RebirthTitleConfig.GetList(0).GetValueOrDefault(index)?.Name;
            var keys = FindKeys(trigger, index.ToString(), name);
            if (keys == null) return;
            Enqueue(player, keys, new() { ["TITLECHANGE"] = index.ToString(), ["TRIGGERNAME"] = name ?? index.ToString() });
        }
    }

    // 先看整张定时页。目标缺失、载入失败或不是称号显示页时，前面的清榜也不执行。
    internal static bool NotificationsReady(NPCPage page)
    {
        foreach (var segment in page.SegmentList)
            foreach (var act in segment.ActList.Concat(segment.ElseActList))
            {
                if (act.Type != ActionType.NotifyOnline) continue;
                using var source = (act.Source with { Page = page.Key }).Enter();
                if (!NotificationTarget(act.Params, out _)) return false;
            }
        return true;
    }

    private static bool NotificationTarget(List<string> args, out string key)
    {
        key = "";
        if (args is not [var name] || name.Length is < 1 or > 48 || name.Any(c => c != '_' && !char.IsLetterOrDigit(c)))
            return ScriptPoint.Reject("NOTIFYONLINE 只接受一个由汉字、字母、数字或下划线组成的页名，最多 48 个字");
        string label = key = $"[@_Online({name})]";
        var matches = Envir.DefaultNPC?.NPCPages.Where(p => p.Key.Equals(label, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches is not [var page] || page.SegmentList.Count == 0)
            return ScriptPoint.Reject($"在线通知页 {key} 缺失、重复或为空，本次定时任务取消");
        bool found = false;
        foreach (var segment in page.SegmentList)
        {
            if (segment.Say is { Count: > 0 } || segment.ElseSay is { Count: > 0 } ||
                segment.CheckList.Any(c => c.Malformed || c.Type is not (CheckType.CheckExtraLook or CheckType.CheckCalc or CheckType.ScriptVar)))
                return ScriptPoint.Reject($"在线通知页 {key} 只允许检查称号、比较数值和变量");
            foreach (var action in segment.ActList.Concat(segment.ElseActList))
            {
                if (action.Type is ActionType.LocalMessage or ActionType.Break) continue;
                if (action.Type == ActionType.SetRankLevelName || action is { Type: ActionType.ScriptVisual, Params: ["SETICON", ..] })
                {
                    found = true;
                    continue;
                }
                if (action is { Type: ActionType.GiveExtraLook or ActionType.TakeExtraLook or ActionType.WearExtraLook, Params: ["0", _] }
                    or { Type: ActionType.GomPlayer, Params: ["DEPRIVETITLE", _] })
                {
                    string text = action.Params[1];
                    if (RebirthTitleConfig.TitleEnabled && (action.Type == ActionType.WearExtraLook && text == "0" ||
                        RebirthTitleConfig.GetList(0).ContainsKey(PlayerObject.ResolveLook(0, text))))
                    {
                        found = true;
                        continue;
                    }
                }
                using var source = (action.Source with { Page = key }).Enter();
                return ScriptPoint.Reject($"在线通知页 {key} 只允许更新已有配置的称号和头顶显示");
            }
        }
        return found || ScriptPoint.Reject($"在线通知页 {key} 没有称号或头顶显示动作");
    }

    internal static void NotifyOnline(List<string> args)
    {
        if (!NotificationTarget(args, out string key)) return;
        foreach (var player in Envir.Players.ToArray())
            if (player.Node != null && player.Info != null)
                Enqueue(player, [key], new() { ["TRIGGERNAME"] = args[0] });
    }
}
