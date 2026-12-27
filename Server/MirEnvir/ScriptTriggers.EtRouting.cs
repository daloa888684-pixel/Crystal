using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class ScriptTriggers
{
    private const string EtRoutedPage = "__ETROUTEDPAGE";
    private const int MaxWaitingRoutedPages = 5;

    internal static bool IsEtRoutedPage(PlayerObject player) => TryGetArg(player, EtRoutedPage, out _);

    /// <summary>同一个人的同一页最多排 5 个，多的不排：被叫的页跳到别的页再叫人，不会越排越多。</summary>
    internal static void QueueEtRoutedPage(PlayerObject source, NPCScript script, string key, IEnumerable<PlayerObject> recipients)
    {
        Dictionary<PlayerObject, int> waiting;
        lock (_queueLock)
            waiting = _queue.Where(one => one.RouteScript == script && one.Player != null && one.Keys[0] == key).GroupBy(one => one.Player).ToDictionary(group => group.Key, group => group.Count());

        foreach (PlayerObject target in recipients.Distinct())
        {
            if (target?.Node == null || waiting.GetValueOrDefault(target) >= MaxWaitingRoutedPages) continue;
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
