using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    private const string EtPromptPrefix = "[!ETINPUT:";
    private const int EtInputLength = 128;
    private static long _lastEtPrompt;
    private sealed record EtNpcInput(uint Npc, int Script, NPCPage Origin, NPCPage Callback, string Variable, string Token, long Expires,
        ScriptPanels.Target Panel = null, string PanelPage = null);
    private EtNpcInput _etNpcInput;

    internal void BeginEtNpcInput(uint npc, int script, NPCPage origin, NPCPage callback, string variable)
    {
        string token = $"{EtPromptPrefix}{Interlocked.Increment(ref _lastEtPrompt):X}]";
        _etNpcInput = new(npc, script, origin, callback, variable, token, Envir.Time + Settings.Minute);
        Enqueue(new S.NPCRequestInput { NPCID = npc, PageName = token });
        NpcAwaitsReply = true;
    }

    /// <summary>脚本面板上要玩家填的字（claude/script-panels）。和对话共用一个输入框，后问的顶掉先问的。</summary>
    internal void BeginPanelInput(uint npc, int script, string page, string variable, ScriptPanels.Target panel)
    {
        string token = $"{EtPromptPrefix}{Interlocked.Increment(ref _lastEtPrompt):X}]";
        _etNpcInput = new(npc, script, null, null, variable, token, Envir.Time + Settings.Minute, panel, page);
        Enqueue(new S.NPCRequestInput { NPCID = npc, PageName = token });
    }

    internal void CancelEtNpcInput() => _etNpcInput = null;

    /// <summary>正等着玩家填的那一格，后台页跑完要原样放回去。</summary>
    internal object PendingEtInput
    {
        get => _etNpcInput;
        set => _etNpcInput = (EtNpcInput)value;
    }

    internal bool TryCompleteEtNpcInput(C.NPCConfirmInput packet)
    {
        if (packet.PageName?.StartsWith(EtPromptPrefix, StringComparison.Ordinal) != true) return false;
        var request = _etNpcInput;
        if (request == null || packet.PageName != request.Token || packet.NPCID != request.Npc) return true;
        _etNpcInput = null;

        if (request.Panel != null)
        {
            if (!ScriptPanels.IsOpen(this, request.Panel)) return true; // 面板收掉了，填的不算
            if (Dead || Envir.Time >= request.Expires || packet.Value == null || packet.Value.Length > EtInputLength ||
                !Envir.Scripts.TryGetValue(request.Script, out NPCScript home) || !TryInputValue(request, packet.Value, out string typed)) return true;
            if (request.Variable != null) ScriptExternalData.SetOutput(this, request.Variable, typed, number: request.Variable[0] == 'N');
            NPCData["NPCInputStr"] = typed;
            try { ScriptPanels.Resume(this, request.Panel, home, request.PanelPage, typed: true); }
            finally { NPCData.Remove("NPCInputStr"); }
            return true;
        }

        if (Dead || Envir.Time >= request.Expires || NPCObjectID != request.Npc ||
            NPCScriptID != request.Script || !ReferenceEquals(NPCPage, request.Origin) ||
            packet.Value == null || packet.Value.Length > EtInputLength ||
            !Envir.Scripts.TryGetValue(request.Script, out NPCScript script) ||
            !script.NPCPages.Contains(request.Callback)) return true;

        bool isDefault = request.Npc == Envir.DefaultNPC.LoadedObjectID;
        if (!isDefault && (NPCObject.Get(request.Npc) is not { } npc ||
            npc.CurrentMap != CurrentMap || !Functions.InRange(npc.CurrentLocation, CurrentLocation, Globals.DataRange)))
            return true;

        if (!TryInputValue(request, packet.Value, out string value)) return true;
        ScriptExternalData.SetOutput(this, request.Variable, value, number: request.Variable[0] == 'N');
        NPCData["NPCInputStr"] = value;
        NPCDelayed = true;
        try
        {
            if (isDefault) CallDefaultNPC(request.Callback.Key);
            else CallNPC(request.Npc, request.Callback.Key);
        }
        finally
        {
            NPCDelayed = false;
            NPCData.Remove("NPCInputStr");
        }
        return true;
    }

    private bool TryInputValue(EtNpcInput request, string text, out string value)
    {
        value = CleanInput(text);
        if (request.Variable?[0] != 'N') return true;
        // [@InputInteger1]：只收 0 以上的整数，负数拿去扣钱会变成加钱
        if (!int.TryParse(value.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number))
        {
            ReceiveChat("只能填数字", ChatType.System);
            return false;
        }
        value = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return true;
    }
}
