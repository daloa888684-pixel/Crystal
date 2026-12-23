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
        internal IReadOnlyDictionary<ushort,string> Submitted;
    }

    private sealed class Window
    {
        internal NPCScript Script;
        internal Map Map;
        internal S.ScriptUiFrame Frame;
        internal readonly Dictionary<ushort, string> Pages = new();
        internal readonly Dictionary<ushort, string> Templates = new();
        internal readonly Dictionary<ushort,int> Fields = new();
        internal uint Sequence;
        internal byte RequiredVersion = 1;
        internal bool Persistent, Hud, Drag, Escape;
        internal sbyte Layer;
    }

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
            case "UIHUD":
                if (!ReferenceEquals(script,Envir.Main.DefaultNPC)) return false;
                if (!HasSpace(state.Drafts, id, hud: true)) return ReportWindowLimit(script, hud: true);
                if (!CreateHud(player,script,id,args,out var hud)) return false;
                state.Drafts[id] = hud;
                return true;
            case "UIOPTIONS":
            case "UIPERSIST":
                return state.Drafts.TryGetValue(id,out var styled) && styled.Script == script &&
                    SetStyle(player,styled,args);
            case "UIWINDOW":
                if (!HasSpace(state.Drafts, id, hud: false)) return ReportWindowLimit(script, hud: false);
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
                if (!state.Drafts.TryGetValue(id,out var draft) || draft.Script != script || !HasAccess(player,draft))
                    return false;
                if (!HasSpace(state.Active, id, draft.Hud))
                    return ReportWindowLimit(script, draft.Hud);
                state.Drafts.Remove(id);
                if (player.Connection.ScriptUiVersion < draft.RequiredVersion) return true;
                draft.Frame.Instance = Guid.NewGuid();
                state.Active[id] = draft;
                player.Enqueue(draft.Frame);
                if (player.Connection.ScriptUiVersion >= 4)
                    player.Enqueue(new S.ScriptUiStyle
                    {
                        Window=id, Instance=draft.Frame.Instance, Hud=draft.Hud,
                        Layer=draft.Layer, Drag=draft.Drag, Escape=draft.Escape
                    });
                return true;
            case "UICLOSE":
                if (state.Drafts.TryGetValue(id,out var pending) && pending.Script == script) state.Drafts.Remove(id);
                if (state.Active.TryGetValue(id,out var open) && open.Script == script) Close(player,state,open);
                return true;
            case "UISETTEXT":
            case "UISETIMAGE":
            case "UIREFRESH":
            case "UISETPROGRESS":
                if (player.Connection.ScriptUiVersion < 2) return true;
                return state.Active.TryGetValue(id,out var current) && current.Script == script &&
                    HasAccess(player,current) && RefreshWidget(player,current,args,original,render);
            default:
                if (!state.Drafts.TryGetValue(id,out var form) || form.Script != script) return false;
                return AddWidget(player,form,args,original,render);
        }
    }

    private static bool HasSpace(Dictionary<ushort,Window> windows, ushort id, bool hud) =>
        windows.Count(pair => pair.Key != id && pair.Value.Hud == hud) < ScriptUiHud.MaxWindowsPerKind;

    private static bool ReportWindowLimit(NPCScript script, bool hud)
    {
        string kind = hud ? "常驻" : "普通";
        MessageQueue.Instance.Enqueue($"脚本界面窗口数已满（{kind}） [{script.FileName}]");
        return true;
    }

    private static bool AddWidget(PlayerObject player, Window form, List<string> args, IReadOnlyList<string> original, Func<string,string> render)
    {
        if (!Number(player,args[2],1,ushort.MaxValue,out int rawId) ||
            !Number(player,args[3],0,form.Frame.Width - 1,out int x) ||
            !Number(player,args[4],form.Hud ? 0 : 30,form.Frame.Height - 1,out int y) ||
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
            "UIICON" => ScriptUiHud.Icon,
            "UIITEM" => ScriptUiForm.Item,
            "UIPROGRESS" => ScriptUiForm.Progress,
            "UIINPUT" => ScriptUiForm.Input,
            "UICHECK" => ScriptUiForm.Check,
            "UILIST" => ScriptUiForm.List,
            _ => ScriptUiKind.Text
        };
        string template = original[7];
        string text = render(template);
        if (kind == ScriptUiHud.Icon)
        {
            form.RequiredVersion = 4;
            if (player.Connection.ScriptUiVersion < 4) return true;
        }
        else if ((byte)kind >= (byte)ScriptUiForm.Item)
        {
            form.RequiredVersion = Math.Max(form.RequiredVersion,(byte)3);
            if (player.Connection.ScriptUiVersion < 3) return true;
            if (!CreateFormValue(player,form,id,kind,args,original,render,out text)) return false;
        }
        if (text.Length > S.ScriptUiFrame.MaxText) return false;
        if ((kind is ScriptUiKind.Image or ScriptUiHud.Icon) && !Image(text)) return false;
        if (kind is ScriptUiKind.Button or ScriptUiHud.Icon)
        {
            string page = ButtonPage(args[8]);
            if (page == null || !form.Script.HasScriptUiPage(page)) return false;
            form.Pages[id] = page;
        }
        if (kind is ScriptUiKind.Text or ScriptUiKind.Button or ScriptUiKind.Image or ScriptUiHud.Icon)
            form.Templates[id] = template;
        form.Frame.Widgets.Add(new ScriptUiWidget(id,kind,(short)x,(short)y,(ushort)w,(ushort)h,text));
        return true;
    }

    private static bool RefreshWidget(PlayerObject player, Window window, List<string> args,
        IReadOnlyList<string> original, Func<string,string> render)
    {
        if (!Number(player,args[2],1,ushort.MaxValue,out int rawId)) return false;
        ushort id = (ushort)rawId;
        var widget = window.Frame.Widgets.FirstOrDefault(control => control.Id == id);
        if (widget == null) return false;
        if (args[0].Equals("UISETPROGRESS",StringComparison.OrdinalIgnoreCase))
        {
            if (player.Connection.ScriptUiVersion < 3 || widget.Kind != ScriptUiForm.Progress ||
                !ReadProgress(player,args[3],args[4],out string progress)) return false;
            SendPatch(player,window,id,progress);
            return true;
        }
        if (!window.Templates.TryGetValue(id,out string template)) return false;
        switch (args[0].ToUpperInvariant())
        {
            case "UISETTEXT":
                if (widget.Kind is not (ScriptUiKind.Text or ScriptUiKind.Button)) return false;
                template = original[3];
                break;
            case "UISETIMAGE":
                if (widget.Kind is not (ScriptUiKind.Image or ScriptUiHud.Icon)) return false;
                template = original[3];
                break;
        }
        string text = render(template);
        if (text.Length > S.ScriptUiFrame.MaxText ||
            ((widget.Kind is ScriptUiKind.Image or ScriptUiHud.Icon) && !Image(text))) return false;
        window.Templates[id] = template;
        SendPatch(player,window,id,text);
        return true;
    }

    private static void SendPatch(PlayerObject player, Window window, ushort id, string value) =>
        player.Enqueue(new S.ScriptUiPatch
        {
            Window = window.Frame.Window, Instance = window.Frame.Instance, Control = id, Value = value
        });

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
        if (player.CurrentMap == null ||
            (!window.Persistent && (player.Dead || player.CurrentMap != window.Map)) ||
            !envir.Scripts.TryGetValue(window.Script.ScriptID,out var script) || script != window.Script)
            return false;
        if (script == envir.DefaultNPC) return true;
        var npc = NPCObject.Get(script.LoadedObjectID);
        return npc != null && npc.Node != null && npc.CurrentMap == player.CurrentMap &&
            Functions.InRange(npc.CurrentLocation,player.CurrentLocation,Globals.DataRange);
    }

    internal static void Click(PlayerObject player,C.ScriptUiClick packet) =>
        Dispatch(player,packet.Window,packet.Instance,packet.Control,packet.Sequence,null);

    internal static void Submit(PlayerObject player,C.ScriptUiSubmit packet) =>
        Dispatch(player,packet.Window,packet.Instance,packet.Control,packet.Sequence,packet.Fields);

    private static void Dispatch(PlayerObject player, ushort id, Guid instance, ushort control,
        uint sequence, IReadOnlyDictionary<ushort,string> values)
    {
        if (!enabled || !Sessions.TryGetValue(player,out var session) ||
            !session.Active.TryGetValue(id,out var window) ||
            window.Frame.Instance != instance || sequence <= window.Sequence)
            return;
        if (!HasAccess(player,window))
        {
            Close(player,session,window);
            return;
        }
        if (control == 0)
        {
            Close(player,session,window);
            return;
        }
        if (player.Dead || !window.Pages.TryGetValue(control,out string page) ||
            !TryCleanForm(window, values, out var cleaned)) return;
        window.Sequence = sequence;
        long now = Envir.Main.Time;
        if (now < session.NextClick) return;
        session.NextClick = now + clickCooldown;
        var previous = session.Submitted;
        session.Submitted = cleaned;
        try { window.Script.CallScriptUiCallback(player,page); }
        finally { session.Submitted = previous; }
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
