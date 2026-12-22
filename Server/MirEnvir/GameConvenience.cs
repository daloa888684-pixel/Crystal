using System.Drawing;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir;

internal static class GameConvenience
{
    private sealed record Progress(Map Map, Point At, long ActionTime, long Due, uint Object, int Script,
        string Complete, string Cancel, bool Interrupt);

    private static readonly ConditionalWeakTable<PlayerObject, Progress> pending = new();
    private static readonly Regex Label = new(@"^@[\p{L}\p{N}_]{1,25}$");

    internal static bool IsLabel(string label) => Label.IsMatch(label);

    internal static bool SendRoute(PlayerObject player, string mapName, Point destination)
    {
        if (player.Connection == null || !player.Connection.SupportsClientConvenience || player.CurrentMap == null) return false;
        var current = player.CurrentMap;
        if (!string.IsNullOrEmpty(mapName) &&
            !current.Info.FileName.Equals(mapName, StringComparison.OrdinalIgnoreCase) &&
            !current.Info.Title.Equals(mapName, StringComparison.OrdinalIgnoreCase) &&
            !current.Info.GameTitle.Equals(mapName, StringComparison.OrdinalIgnoreCase))
        {
            player.ReceiveChat("请先进入目标地图，再使用自动寻路。", ChatType.Hint);
            return false;
        }
        if (!current.ValidPoint(destination)) return false;
        player.Enqueue(new S.ClientConvenience { Action = ConvenienceAction.Route, Destination = destination, Text = current.Info.FileName });
        return true;
    }

    internal static bool StartProgress(PlayerObject player, int seconds, string text, string complete, bool interrupt, string cancel)
    {
        if (player.Connection == null || !player.Connection.SupportsClientConvenience ||
            player.Dead || player.CurrentMap == null || seconds is < 1 or > 300 || text.Length > 120 ||
            !IsLabel(complete) || (cancel.Length != 0 && !IsLabel(cancel)) || pending.TryGetValue(player, out _))
            return false;
        pending.Add(player, new Progress(player.CurrentMap, player.CurrentLocation, player.ActionTime,
            Envir.Main.Time + seconds * 1000L, player.NPCObjectID, player.NPCScriptID,
            "[" + complete + "]", cancel.Length == 0 ? "" : "[" + cancel + "]", interrupt));
        player.Enqueue(new S.ClientConvenience { Action = ConvenienceAction.ProgressStart, Value = seconds * 1000, Text = text });
        return true;
    }

    internal static void Process(PlayerObject player)
    {
        if (player.Node == null || player.Connection == null || !player.Connection.SupportsClientConvenience) return;
        if (!player.ConvenienceReady)
        {
            player.ConvenienceReady = true;
            player.Enqueue(new S.ClientConvenience { Action = ConvenienceAction.Ready, Value = player.ScriptFashionShown ? 1 : 0 });
        }
        if (!pending.TryGetValue(player, out Progress progress)) return;
        bool interrupted = player.Dead || player.CurrentMap != progress.Map ||
            progress.Interrupt && (player.CurrentLocation != progress.At || player.ActionTime > progress.ActionTime);
        if (!interrupted && Envir.Main.Time < progress.Due) return;

        pending.Remove(player);
        player.Enqueue(new S.ClientConvenience { Action = ConvenienceAction.ProgressStop });
        var world = Envir.Main;
        string page = interrupted ? progress.Cancel : progress.Complete;
        if (page.Length == 0 || !world.Scripts.TryGetValue(progress.Script, out NPCScript script) ||
            script.LoadedObjectID != progress.Object || !script.NPCPages.Any(x => x.Key.Equals(page, StringComparison.OrdinalIgnoreCase)))
            return;
        if (script != world.DefaultNPC && (NPCObject.Get(progress.Object) is not { } npc || npc.CurrentMap != player.CurrentMap ||
            !Functions.InRange(npc.CurrentLocation, player.CurrentLocation, Globals.DataRange)))
            return;
        player.NPCDelayed = true;
        script.Call(player, progress.Object, page);
    }
}
