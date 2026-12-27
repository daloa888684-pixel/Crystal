using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class ScriptTriggers
{
    private const string EtRoutedPage = "__ETROUTEDPAGE";
    private const int MaxWaitingRoutedPages = 200;
    private static readonly Dictionary<string, long> DroppedRoutedPages = new(StringComparer.OrdinalIgnoreCase);

    internal static bool IsEtRoutedPage(PlayerObject player) => TryGetArg(player, EtRoutedPage, out _);

    /// <summary>同一个人的同一页最多排 200 个，多的不排，写进错误日志：被叫的页跳到别的页再叫人，不会越排越多。</summary>
    internal static void QueueEtRoutedPage(PlayerObject source, NPCScript script, string key, IEnumerable<PlayerObject> recipients)
    {
        Dictionary<PlayerObject, int> waiting;
        lock (_queueLock)
            waiting = _queue.Where(one => one.RouteScript == script && one.Player != null && one.Keys[0] == key).GroupBy(one => one.Player).ToDictionary(group => group.Key, group => group.Count());

        foreach (PlayerObject target in recipients.Distinct())
        {
            if (target?.Node == null) continue;
            if (waiting.GetValueOrDefault(target) >= MaxWaitingRoutedPages)
            {
                if (DroppedRoutedPages.TryGetValue(key, out long last) && Envir.Time >= last && Envir.Time - last < 60_000) continue;
                DroppedRoutedPages[key] = Envir.Time;
                ScriptPoint.Current.Report($"「{target.Name}」已经有 {MaxWaitingRoutedPages} 个 {key} 等着跑，后面的不跑了，看看是不是写成了没完没了地叫人");
                continue;
            }
            lock (_queueLock) _queue.Add(new Pending
            {
                Player = target,
                Keys = [key],
                RouteScript = script,
                Args = new Dictionary<string, string>
                {
                    [EtRoutedPage] = "1",
                    ["ETLABELSENDER"] = source.Name,
                },
            });
        }
    }
}
