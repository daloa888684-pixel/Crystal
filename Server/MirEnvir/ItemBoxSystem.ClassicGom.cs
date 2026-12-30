using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir;

/// <summary>
/// 老 GOM 的“自定义 OK 框”（claude/gom-cmd4-bag）。对话里写 &lt;ITEMBOX:编号:…:能放的 StdMode:颜色#提示&gt;，
/// 引擎把标签去掉，换成自己的多格物品框（最多八格，编号 0 到 7）。编号 0 就是 BOX1。
/// 玩家放进、取回时，跑这个 NPC 脚本里的 [@ItemIntoBox编号] [@ItemOutBox编号]。
/// </summary>
public static partial class ItemBoxSystem
{
    private sealed class TagBox
    {
        public uint Npc;
        public int Script;
        public string[] Allowed = [];
        public int Put = -1; // 正在跑放入触发的那一格
    }

    private static readonly ConditionalWeakTable<PlayerObject, TagBox> TagBoxes = new();
    private static readonly Regex BoxTag = new(@"<ITEMBOX:(\d{1,4})((?::[^>]*)?)>", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>一行对话里写到的格子编号，载入脚本时拿来把触发页一起载入。</summary>
    internal static IEnumerable<int> TagSlots(string line) =>
        line.Contains("<ITEMBOX:", StringComparison.OrdinalIgnoreCase) ? BoxTag.Matches(line).Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)) : [];

    /// <summary>对话发出去之前：把标签去掉，再开对应格数的框。没有标签的一页，关掉上一页开的框；没写字的页不动它。</summary>
    internal static List<string> OpenTags(PlayerObject player, List<string> speech)
    {
        if (speech.Count == 0) return speech;
        var allowed = new string[ItemBoxSlotLimits.MaxSlots];
        int slots = 0;
        string hint = null;
        List<string> clean = null;
        for (int i = 0; i < speech.Count; i++)
        {
            if (!speech[i].Contains("<ITEMBOX:", StringComparison.OrdinalIgnoreCase)) continue;
            clean ??= [.. speech];
            clean[i] = BoxTag.Replace(speech[i], match =>
            {
                int slot = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                if (slot >= allowed.Length)
                {
                    ScriptPoint.Reject($"<ITEMBOX:{slot}…> 编号只能写 0 到 {allowed.Length - 1}，这一格没有开");
                    return string.Empty;
                }
                string[] parts = match.Groups[2].Value.Split(':');
                allowed[slot] = parts.Length > 7 ? parts[7].Trim() : string.Empty;
                if (hint == null && parts.Length > 8) hint = parts[8].Split('#').ElementAtOrDefault(1)?.Split('^')[0].Trim();
                slots = Math.Max(slots, slot + 1);
                return string.Empty;
            });
        }

        if (slots == 0)
        {
            if (TagBoxes.TryGetValue(player, out var old) && old.Npc == player.NPCObjectID && old.Script == player.NPCScriptID)
            {
                TagBoxes.Remove(player);
                Close(player);
            }
            return clean ?? speech;
        }

        if (slots > ItemBoxSlotLimits.LegacySlots && !CanOpenExtended(player)) return [];
        int before = GetState(player)?.ScriptID ?? 0;
        TagBoxes.AddOrUpdate(player, new TagBox { Npc = player.NPCObjectID, Script = player.NPCScriptID, Allowed = allowed });
        if (slots == 1) Open(player, string.Empty, string.Empty, hint);
        else OpenMultiple(player, slots, string.Empty, hint);
        RecheckTags(player, before);
        return clean;
    }

    /// <summary>从别的一页带过来的东西，按这一页的标签再查一遍，不能放的退回去。换了脚本的全退：放入触发不是同一份。</summary>
    private static void RecheckTags(PlayerObject player, int before)
    {
        if (GetState(player) is not { } state || CurrentTags(player, state) == null) return;
        for (int slot = 0; slot < state.Items.Length; slot++)
        {
            if (state.Items[slot] == 0) continue;
            if (before != state.ScriptID || FindInInventory(player, state.Items[slot], out _) is not { } item || !string.IsNullOrEmpty(TagRefusal(player, state, slot, item))) ReturnItem(player, slot);
        }
    }

    private static TagBox CurrentTags(PlayerObject player, BoxState state) =>
        state != null && TagBoxes.TryGetValue(player, out var tags) && tags.Npc == state.NPCObjectID && tags.Script == state.ScriptID ? tags : null;

    /// <summary>标签开的框，能不能放由标签说了算，叠着的材料也能放。null = 不是标签开的，照旧。空字 = 能放。</summary>
    private static string TagRefusal(PlayerObject player, BoxState state, int slot, UserItem item)
    {
        if (CurrentTags(player, state) is not { } tags) return null;
        string allowed = tags.Allowed[slot];
        if (allowed == null) return "这一格不能放东西。";
        if (allowed.Length == 0 || allowed == "*") return string.Empty;
        string mode = ScriptTriggers.EtWearStdMode(item.Info).ToString(CultureInfo.InvariantCulture);
        return allowed.Split(',', StringSplitOptions.TrimEntries).Contains(mode) ? string.Empty : "这一格不能放这种东西。";
    }

    private static void TagEvent(PlayerObject player, BoxState state, int slot, bool put)
    {
        if (CurrentTags(player, state) is not { } tags || NPCScript.Get(state.ScriptID) is not { } script) return;
        tags.Put = put ? slot : -1;
        try { script.CallItemBoxPage(player, state.NPCObjectID, $"[@Item{(put ? "Into" : "Out")}Box{slot}]"); }
        finally { tags.Put = -1; }
    }

    /// <summary>UNALLOWITEMINTOBOX：把刚放进来的退回去。不在放入触发里返回 false。</summary>
    internal static bool RefusePut(PlayerObject player)
    {
        if (!TagBoxes.TryGetValue(player, out var tags) || tags.Put < 0) return false;
        ReturnItem(player, tags.Put);
        return true;
    }

    /// <summary>物品已经在哪一格里。不在返回 -1。</summary>
    internal static int SlotOf(PlayerObject player, UserItem item) =>
        GetState(player) is { } state && StillAtNPC(player, state) ? Array.IndexOf(state.Items, item.UniqueID) : -1;

    /// <summary>脚本替玩家放，不跑放入触发。返回空字 = 放好了，不然是原因。</summary>
    internal static string PutByScript(PlayerObject player, int slot, UserItem item)
    {
        var state = GetState(player);
        if (state == null || !StillAtNPC(player, state) || (uint)slot >= (uint)state.Items.Length) return $"没有开 {slot} 号格子";
        if (state.Items[slot] != 0 && FindInInventory(player, state.Items[slot], out _) != null) return $"{slot} 号格子里已经有东西";
        if (!PlayerObject.CanUseAsMaterial(item) || PlayerObject.PastExpiry(item)) return "这件物品不能作为材料";
        if (!AllowBound && item.SoulBoundId != -1) return "不能放绑定的物品";
        string refusal = TagRefusal(player, state, slot, item);
        if (!string.IsNullOrEmpty(refusal)) return refusal;
        state.Items[slot] = item.UniqueID;
        SendState(player, state, 2);
        return string.Empty;
    }
}
