using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class NPCScript
{
    /// <summary>
    /// 给脚本面板跑一页（claude/script-panels）：照普通对话执行，但字和链接交给面板，玩家正开着的对话、商店原样留着。
    /// 返回有没有这一页。执行出错时 speech 是 null，已经记进日志。
    /// </summary>
    internal bool RunPanelPage(PlayerObject player, string link, out List<string> speech, out List<string> links)
    {
        speech = null;
        links = null;
        if (!TryPanelPage(link, out var page, out string[] args)) return false;

        using var run = ScriptRun.Begin(player.Dead ? player : null);
        var state = new DialogState(player);
        using var rolls = new ClassicGomDice.TriggerRolls(player);
        player.NPCSpeech = new List<string>();
        player.NPCSuccess.Clear();
        try
        {
            FlowFrame frame = args == null ? null : new FlowFrame { Args = args };
            void Render() => RunSegments(page, segment => ProcessSegment(player, page, segment, LoadedObjectID), () => frame?.Returned == true);
            if (frame == null) Render();
            else WithFlowFrame(player, frame, Render);

            var response = new S.NPCResponse { Page = player.NPCSpeech };
            player.SendNpcLayoutItems(response);
            speech = response.Page;
            links = PanelLinks(player, page);
            if (rolls.Any) ScriptRun.Write(new ScriptPoint(FileName + ".txt", 0, page.Key), "面板里不能掷骰子，这一次没有掷");
        }
        catch (Exception error) when (ScriptRun.Locate())
        {
            ScriptRun.Halt();
            ScriptRun.Report(error, this, page.Key, "角色 " + player.Name);
            speech = null;
        }
        finally { state.Restore(); }
        return true;
    }

    internal bool HasPanelPage(string link) => TryPanelPage(link, out _, out _);

    /// <summary>页名两种写法都认：[@页] 和 [@_页]。后面带参数的拆开。</summary>
    private bool TryPanelPage(string link, out NPCPage page, out string[] args)
    {
        page = null;
        args = null;
        link = (link ?? "").Trim();
        if (link.StartsWith('[') && link.EndsWith(']')) link = link[1..^1];
        if (!link.StartsWith('@')) return false;
        if ((page = Named(link)) != null) return true;
        if (!(link.Contains(',') && !link.Contains('(') && TryFlowTarget(link, true, out var target) ||
              link.Contains('(') && TryFlowTarget(link, false, out target))) return false;
        args = target.Args;
        return (page = Named(target.Key[1..^1])) != null;

        NPCPage Named(string name) => Written("[" + name + "]") ?? Written("[@_" + name[1..] + "]");
        NPCPage Written(string key) => NPCPages.FirstOrDefault(known => known.SegmentList.Count > 0 && string.Equals(known.Key, key, StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> PanelLinks(PlayerObject player, NPCPage page)
    {
        var links = new List<string>();
        foreach (var segment in page.SegmentList)
        {
            if (!player.NPCSuccess.TryGetValue(segment, out bool passed)) continue;
            foreach (string button in passed ? segment.Buttons : segment.ElseButtons)
            {
                string link = button.Contains(',') && !button.Contains('(') ? segment.ReplaceFlowLink(player, button) : button;
                if (link.Length > 2) links.Add(link[1..^1]);
            }
        }
        return links;
    }

    private NPCPage PanelService(string key) =>
        IsServicePage(key) ? NPCPages.FirstOrDefault(known => string.Equals(known.Key, key, StringComparison.OrdinalIgnoreCase)) : null;

    internal bool IsPanelService(string link) => PanelService("[" + link.ToUpperInvariant() + "]") != null;

    /// <summary>面板上点了 [@BUY] [@STORAGE] 这类引擎自带的页：照普通对话开窗口。</summary>
    internal bool OpenPanelService(PlayerObject player, string link)
    {
        string key = "[" + link.ToUpperInvariant() + "]";
        var page = PanelService(key);
        if (page == null) return false;

        using var run = ScriptRun.Begin();
        var state = new DialogState(player);
        player.NPCSpeech = new List<string>();
        player.NPCSuccess.Clear();
        try
        {
            RunSegments(page, segment => ProcessSegment(player, page, segment, LoadedObjectID));
            player.NPCObjectID = LoadedObjectID;
            player.NPCScriptID = ScriptID;
            player.NPCPage = page;
            player.Enqueue(new S.NPCUpdate { NPCID = LoadedObjectID });
            Response(player, page, true, state);
        }
        catch (Exception error) when (ScriptRun.Locate())
        {
            ScriptRun.Halt();
            ScriptRun.Report(error, this, key, "角色 " + player.Name);
            if (!state.Shown) state.Restore();
        }
        return true;
    }

    /// <summary>面板上点了 @@InputString1 这类要玩家填字的链接。填完跑的页仍放回这个面板。</summary>
    internal void RequestPanelInput(PlayerObject player, ScriptPanels.Target panel, string link)
    {
        int prompt = link.IndexOf('(');
        if (prompt > 0) link = link[..prompt];
        string key = "[" + link + "]";
        string variable = null;
        if (!HasFlowPage(key) && TryEtInputPage(link, out string callback, out variable)) key = callback;
        if (HasFlowPage(key)) player.BeginPanelInput(LoadedObjectID, ScriptID, key, variable, panel);
        else player.ReceiveChat("这个功能还没开", ChatType.System);
    }
}
