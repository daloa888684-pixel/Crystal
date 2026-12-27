using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class ScriptTriggers
{
    private const string EtRoutedPage = "__ETROUTEDPAGE";

    internal static bool IsEtRoutedPage(PlayerObject player) => TryGetArg(player, EtRoutedPage, out _);

    internal static void QueueEtRoutedPage(PlayerObject source, NPCScript script, string key, IEnumerable<PlayerObject> recipients)
    {
        foreach (PlayerObject target in recipients.Distinct())
        {
            if (target?.Node == null) continue;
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
