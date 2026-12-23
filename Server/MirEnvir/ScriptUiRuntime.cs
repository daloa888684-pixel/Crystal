using System.Globalization;
using System.Runtime.CompilerServices;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

namespace Server.MirEnvir;

internal static partial class ScriptUiRuntime
{
    private sealed class Session
    {
        internal readonly Dictionary<ushort, Window> Drafts = new();
        internal readonly Dictionary<ushort, Window> Active = new();
        internal long NextClick;
    }

    private sealed class Window
    {
        internal NPCScript Script;
        internal Map Map;
        internal S.ScriptUiFrame Frame;
        internal readonly Dictionary<ushort, string> Pages = new();
        internal readonly Dictionary<ushort, string> Templates = new();
        internal uint Sequence;
    }

    private const int MaxWindows = 4;
    private static readonly ConditionalWeakTable<PlayerObject, Session> Sessions = new();
    private static bool enabled = true;
    private static int clickCooldown = 450;

    internal static void Load()
    {
        string path = Path.Combine(Settings.ConfigPath, "ScriptUi.ini");
        if (!File.Exists(path)) return;
        var reader = new InIReader(path);
        enabled = reader.ReadBoolean("ScriptUi", "Enabled", true);
        clickCooldown = Math.Clamp(reader.ReadInt32("ScriptUi", "ClickCooldownMs", 450), 250, 4000);
    }

    internal static bool Apply(PlayerObject player, List<string> args,
        IReadOnlyList<string> original, Func<string,string> render)
    {
        if (!enabled || player.Connection?.ScriptUiVersion is null or 0) return true;
        if (!ushort.TryParse(ScriptVars.ResolveValue(player, args[1]), out ushort id) || id == 0 ||
            !Envir.Main.Scripts.TryGetValue(player.NPCScriptID, out var script) ||
            script.LoadedObjectID != player.NPCObjectID)
            return false;

        var state = Sessions.GetOrCreateValue(player);
        switch (args[0].ToUpperInvariant())
        {
            case "UIWINDOW":
                if (!state.Drafts.ContainsKey(id) && state.Drafts.Count >= MaxWindows) return false;
                if (!Number(player,args[2],120,1280,out int width) || !Number(player,args[3],96,960,out int height) ||
                    !Enum.TryParse(ScriptVars.ResolveValue(player,args[4]),true,out ScriptUiAnchor anchor) ||
                    !Enum.IsDefined(anchor) || !Number(player,args[5],-4096,4096,out int x) ||
                    !Number(player,args[6],-4096,4096,out int y)) return false;
                string title = ScriptVars.ResolveValue(player,args[7]);
                if (title.Length > 80) return false;
                state.Drafts[id] = new Window
                {
                    Script = script, Map = player.CurrentMap,
                    Frame = new S.ScriptUiFrame
                    {
                        Open = true, Window = id, Anchor = anchor, X = (short)x, Y = (short)y,
                        Width = (ushort)width, Height = (ushort)height, Title = title
                    }
                };
                return true;
            case "UISHOW":
                if (!state.Drafts.TryGetValue(id,out var draft) || draft.Script != script || !HasAccess(player,draft) ||
                    (!state.Active.ContainsKey(id) && state.Active.Count >= MaxWindows))
                    return false;
                state.Drafts.Remove(id);
                draft.Frame.Instance = Guid.NewGuid();
                state.Active[id] = draft;
                player.Enqueue(draft.Frame);
                return true;
            case "UICLOSE":
                if (state.Drafts.TryGetValue(id,out var pending) && pending.Script == script) state.Drafts.Remove(id);
                if (state.Active.TryGetValue(id,out var open) && open.Script == script) Close(player,state,open);
                return true;
            case "UISETTEXT":
            case "UISETIMAGE":
            case "UIREFRESH":
                if (player.Connection.ScriptUiVersion < 2) return true;
                return state.Active.TryGetValue(id,out var current) && current.Script == script &&
                    HasAccess(player,current) && RefreshWidget(player,current,args,original,render);
            default:
                if (!state.Drafts.TryGetValue(id,out var form) || form.Script != script) return false;
                return AddWidget(player,form,args,original[7],render);
        }
    }

    private static bool AddWidget(PlayerObject player, Window form, List<string> args, string template, Func<string,string> render)
    {
        if (!Number(player,args[2],1,ushort.MaxValue,out int rawId) ||
            !Number(player,args[3],0,form.Frame.Width - 1,out int x) ||
            !Number(player,args[4],30,form.Frame.Height - 1,out int y) ||
            !Number(player,args[5],1,form.Frame.Width - x,out int w) ||
            !Number(player,args[6],1,form.Frame.Height - y,out int h) ||
            form.Frame.Widgets.Count >= S.ScriptUiFrame.MaxWidgets)
            return false;

        ushort id = (ushort)rawId;
        if (form.Frame.Widgets.Any(widget => widget.Id == id)) return false;
        var kind = args[0].ToUpperInvariant() switch
        {
            "UIIMAGE" => ScriptUiKind.Image,
            "UIBUTTON" => ScriptUiKind.Button,
            _ => ScriptUiKind.Text
        };
        string text = render(template);
        if (text.Length > S.ScriptUiFrame.MaxText) return false;
        if (kind == ScriptUiKind.Image && !Image(text)) return false;
        if (kind == ScriptUiKind.Button)
        {
            string page = ButtonPage(args[8]);
            if (page == null || !form.Script.HasScriptUiPage(page)) return false;
            form.Pages[id] = page;
        }
        form.Templates[id] = template;
        form.Frame.Widgets.Add(new ScriptUiWidget(id,kind,(short)x,(short)y,(ushort)w,(ushort)h,text));
        return true;
    }

    private static bool RefreshWidget(PlayerObject player, Window window, List<string> args,
        IReadOnlyList<string> original, Func<string,string> render)
    {
        if (!Number(player,args[2],1,ushort.MaxValue,out int rawId)) return false;
        ushort id = (ushort)rawId;
        if (!window.Templates.TryGetValue(id,out string template)) return false;
        var widget = window.Frame.Widgets.First(control => control.Id == id);
        switch (args[0].ToUpperInvariant())
        {
            case "UISETTEXT":
                if (widget.Kind == ScriptUiKind.Image) return false;
                template = original[3];
                break;
            case "UISETIMAGE":
                if (widget.Kind != ScriptUiKind.Image) return false;
                template = original[3];
                break;
        }
        string text = render(template);
        if (text.Length > S.ScriptUiFrame.MaxText ||
            (widget.Kind == ScriptUiKind.Image && !Image(text))) return false;
        window.Templates[id] = template;
        player.Enqueue(new S.ScriptUiPatch
        {
            Window = window.Frame.Window, Instance = window.Frame.Instance, Control = id, Value = text
        });
        return true;
    }

    internal static string ButtonPage(string label)
    {
        label = label.Trim();
        if (!label.StartsWith('@') || label.Length is < 2 or > 48 ||
            !label[1..].All(c => char.IsLetterOrDigit(c) || c == '_')) return null;
        return "[" + label + "]";
    }

    private static bool Number(PlayerObject player, string raw, int min, int max, out int value) =>
        int.TryParse(ScriptVars.ResolveValue(player,raw),NumberStyles.Integer,CultureInfo.InvariantCulture,out value) &&
        value >= min && value <= max;

    private static bool Image(string value)
    {
        string[] pieces = value.Split('/');
        return pieces.Length == 2 && pieces[0].Length is >= 1 and <= 32 &&
            pieces[0].All(c => char.IsAsciiLetterOrDigit(c) || c == '_') &&
            int.TryParse(pieces[1],NumberStyles.None,CultureInfo.InvariantCulture,out int index) &&
            index <= 100000;
    }

    private static bool HasAccess(PlayerObject player, Window window)
    {
        var envir = Envir.Main;
        if (player.Dead || player.CurrentMap == null || player.CurrentMap != window.Map ||
            !envir.Scripts.TryGetValue(window.Script.ScriptID,out var script) || script != window.Script)
            return false;
        if (script == envir.DefaultNPC) return true;
        var npc = NPCObject.Get(script.LoadedObjectID);
        return npc != null && npc.Node != null && npc.CurrentMap == player.CurrentMap &&
            Functions.InRange(npc.CurrentLocation,player.CurrentLocation,Globals.DataRange);
    }

    internal static void Click(PlayerObject player, C.ScriptUiClick packet)
    {
        if (!enabled || !Sessions.TryGetValue(player,out var session) ||
            !session.Active.TryGetValue(packet.Window,out var window) ||
            window.Frame.Instance != packet.Instance || packet.Sequence <= window.Sequence)
            return;
        if (!HasAccess(player,window))
        {
            Close(player,session,window);
            return;
        }
        if (packet.Control == 0)
        {
            Close(player,session,window);
            return;
        }
        if (!window.Pages.TryGetValue(packet.Control,out string page)) return;
        window.Sequence = packet.Sequence;
        long now = Envir.Main.Time;
        if (now < session.NextClick) return;
        session.NextClick = now + clickCooldown;
        window.Script.CallTrigger(player,page);
    }

    internal static void Prune(PlayerObject player)
    {
        if (!Sessions.TryGetValue(player,out var session)) return;
        foreach (var window in session.Active.Values)
            if (!HasAccess(player,window)) Close(player,session,window);
        foreach (var pair in session.Drafts)
            if (!HasAccess(player,pair.Value)) session.Drafts.Remove(pair.Key);
    }

    internal static void Reset(PlayerObject player) => Sessions.Remove(player);

    private static void Close(PlayerObject player, Session session, Window window)
    {
        session.Active.Remove(window.Frame.Window);
        player.Enqueue(new S.ScriptUiFrame { Window = window.Frame.Window, Instance = window.Frame.Instance });
    }
}
