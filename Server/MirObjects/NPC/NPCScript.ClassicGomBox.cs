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

        var (origin, speech, success) = (player.NPCPage, player.NPCSpeech, new Dictionary<NPCSegment, bool>(player.NPCSuccess));
        player.NPCSpeech = [];
        player.NPCSuccess.Clear();
        ScriptTriggers.ForgetLinks(player);
        page.BreakFromSegments = false;
        foreach (var segment in page.SegmentList)
        {
            if (page.BreakFromSegments) break;
            ProcessSegment(player, page, segment, objectId);
        }
        page.BreakFromSegments = false;
        ScriptTriggers.ForgetLinks(player);

        if (player.NPCSpeech.Count > 0)
        {
            Response(player, page);
            return;
        }
        player.NPCPage = origin;
        player.NPCSpeech = speech;
        player.NPCSuccess.Clear();
        foreach (var pair in success) player.NPCSuccess[pair.Key] = pair.Value;
    }
}
