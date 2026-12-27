using System.Drawing;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private bool ParseEtRoutingAct(List<NPCActions> acts, string command, string[] parts)
    {
        bool? valid = command switch
        {
            "GOTOLABEL" => parts.Length is 3 or 4 && GameConvenience.IsLabel(parts[2]),
            "GOTOLABELEX" => parts.Length == 7 && GameConvenience.IsLabel(parts[6]),
            "HCALL" => parts.Length == 3 && GameConvenience.IsLabel(parts[2]),
            _ => null,
        };
        if (!valid.HasValue) return false;
        if (valid.Value)
        {
            parts[0] = command;
            acts.Add(new NPCActions(ActionType.GomFlow, parts));
        }
        else GomParseError($"{command} 参数不完整或目标字段不正确");
        return true;
    }

    private void RouteEtLabel(PlayerObject player, List<string> args)
    {
        if (player.CurrentMap == null || ScriptTriggers.IsEtRoutedPage(player)) return;

        NPCScript script;
        try { script = NPCScript.Get(player.NPCScriptID); }
        catch (KeyNotFoundException) { return; }
        string name = args[^1];
        IEnumerable<PlayerObject> recipients;
        switch (args[0])
        {
            case "HCALL":
                var named = Envir.GetPlayer(args[1].Trim().Trim('"'));
                if (named == null) return;
                recipients = new[] { named };
                break;
            case "GOTOLABEL":
                name = args[2];
                recipients = args[1] switch
                {
                    "0" => player.GroupMembers ?? Enumerable.Empty<PlayerObject>(),
                    "1" => EtGuildMembers(player),
                    "2" => player.CurrentMap.Players,
                    "3" when args.Count == 4 && TryPlayerAmount(player, args[3], out int radius) =>
                        InEtRange(player.CurrentMap.Players, player.CurrentMap, player.CurrentLocation, radius),
                    _ => Enumerable.Empty<PlayerObject>(),
                };
                break;
            case "GOTOLABELEX":
                if (!TryPlayerAmount(player, args[2], out int x) || !TryPlayerAmount(player, args[3], out int y) ||
                    !TryPlayerAmount(player, args[4], out int distance) || args[5] is not ("0" or "1")) return;
                if (args[5] == "0") script = Envir.DefaultNPC;
                recipients = args[1] switch
                {
                    "0" => player.GroupMembers ?? Enumerable.Empty<PlayerObject>(),
                    "1" => EtGuildMembers(player),
                    _ => Enumerable.Empty<PlayerObject>(),
                };
                recipients = InEtRange(recipients, player.CurrentMap, new Point(x, y), distance);
                break;
            default:
                return;
        }

        string key = "[" + name + "]";
        if (script?.FindEtFlowPage(key) == null && args[0] == "HCALL")
            script = Envir.DefaultNPC;
        if (script?.FindEtFlowPage(key) == null) return;
        // 发给几个人就算几步，套在循环里也有个头。
        var targets = recipients.ToArray();
        foreach (var _ in targets) ScriptRun.Step();
        ScriptTriggers.QueueEtRoutedPage(player, script, key, targets);
    }

    private static IEnumerable<PlayerObject> EtGuildMembers(PlayerObject player) =>
        player.MyGuild == null ? Enumerable.Empty<PlayerObject>() :
        Envir.Players.Where(target => target.MyGuild == player.MyGuild);

    private static IEnumerable<PlayerObject> InEtRange(IEnumerable<PlayerObject> players, Map map, Point centre, int radius) =>
        players.Where(target => target.CurrentMap == map && Functions.InRange(target.CurrentLocation, centre, radius));
}
