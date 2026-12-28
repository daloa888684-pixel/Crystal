using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCScript
{
    /// <summary>对话里写了 &lt;ITEMBOX:编号…&gt;，它的放入、取回触发页没有按钮指过去，在这里一起载入（claude/gom-cmd4-bag）。</summary>
    private static void AddItemBoxPages(NPCPage page, IList<string> lines)
    {
        foreach (int slot in page.SegmentList.SelectMany(segment => segment.Say.Concat(segment.ElseSay)).SelectMany(ItemBoxSystem.TagSlots).Distinct())
            foreach (string name in new[] { $"[@ItemIntoBox{slot}]", $"[@ItemOutBox{slot}]" })
                if (lines.Any(line => line.Trim().Equals(name, StringComparison.OrdinalIgnoreCase))) page.ProgressPages.Add(name);
    }

    /// <summary>跑物品框的触发页。没有对话文字就不动玩家正看着的那一页。</summary>
    internal void CallItemBoxPage(PlayerObject player, uint objectId, string key)
    {
        var page = NPCPages.FirstOrDefault(entry => string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase));
        if (page == null || player.NPCObjectID != objectId || player.NPCScriptID != ScriptID) return;

        using var run = ScriptRun.Begin();
        var state = new DialogState(player);
        using var rolls = new ClassicGomDice.TriggerRolls(player);
        player.NPCSpeech = [];
        player.NPCSuccess.Clear();
        ScriptTriggers.ForgetLinks(player);
        try { RunSegments(page, segment => ProcessSegment(player, page, segment, objectId)); }
        catch (Exception error) when (ScriptRun.Locate())
        {
            ScriptRun.Halt();
            ScriptRun.Report(error, this, key, "角色 " + player.Name);
            state.Restore();
            return;
        }
        finally { ScriptTriggers.ForgetLinks(player); }

        if (player.NPCSpeech.Count > 0) Response(player, page, true, state);
        else state.Restore();
        rolls.Send();
    }
}
