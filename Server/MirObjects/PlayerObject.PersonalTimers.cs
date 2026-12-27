using Server.MirEnvir;

namespace Server.MirObjects;

public partial class PlayerObject
{
    private sealed record PersonalTimer((bool Et, int Id) Key, long Interval, int ScriptId, string Page);
    private readonly Dictionary<(bool Et, int Id), PersonalTimer> personalTimers = new();

    internal void SetPersonalTimer(bool et, int id, long interval, NPCScript script, string page)
    {
        if (script == null || !script.HasFlowPage(page) || interval <= 0 || interval > long.MaxValue - Envir.Time) return;
        ClearPersonalTimer(et, id);
        var timer = new PersonalTimer((et, id), interval, script.ScriptID, page);
        personalTimers.Add(timer.Key, timer);
        ActionList.Add(new DelayedAction(DelayedType.PersonalNpcTimer, Envir.Time + interval, timer));
    }

    internal void ClearPersonalTimer(bool et, int id)
    {
        if (!personalTimers.Remove((et, id), out var current)) return;
        foreach (var action in ActionList)
            if (action.Type == DelayedType.PersonalNpcTimer && ReferenceEquals(action.Params[0], current))
                action.FlaggedToRemove = true;
    }

    /// <summary>还有没有等着跑的延时页、定时器，或者正开着的对话用到这份脚本。</summary>
    internal bool WaitsForScript(int scriptId) => NPCScriptID == scriptId ||
        personalTimers.Values.Any(timer => timer.ScriptId == scriptId) ||
        ActionList.Any(action => action.Type == DelayedType.NPC && !action.FlaggedToRemove &&
            action.Params.Length > 1 && action.Params[1] is int id && id == scriptId);

    private void CompletePersonalTimer(DelayedAction action)
    {
        var timer = (PersonalTimer)action.Params[0];
        if (Node == null || !personalTimers.TryGetValue(timer.Key, out var current) || !ReferenceEquals(timer, current))
            return;

        if (!Envir.Scripts.TryGetValue(timer.ScriptId, out var script) ||
            !script.HasFlowPage(timer.Page) || timer.Interval > long.MaxValue - Envir.Time)
        {
            personalTimers.Remove(timer.Key);
            return;
        }

        // 个人定时器是后台触发页。只有显示新对话时才切换当前 NPC 和可点选项。
        script.CallTrigger(this, timer.Page);
        if (Node != null && personalTimers.TryGetValue(timer.Key, out current) && ReferenceEquals(timer, current))
            ActionList.Add(new DelayedAction(DelayedType.PersonalNpcTimer, Envir.Time + timer.Interval, timer));
    }
}
