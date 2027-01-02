using System.Globalization;

namespace Server.MirObjects;

public partial class NPCScript
{
    internal static bool TryEtInputPage(string label, out string page, out string variable, out string prompt)
    {
        const string text = "@@InputString", number = "@@InputInteger"; // 数字框的内容放进 N 变量（claude/gom-cmd5-small）
        page = variable = prompt = null;
        // 128 字标题，加两位编号、括号、页面方括号和较长的 InputInteger 前缀。
        if (label.Length > 148) return false;
        if (label.StartsWith('[') && label.EndsWith(']')) label = label[1..^1];
        bool digits = label.StartsWith(number, StringComparison.OrdinalIgnoreCase);
        if (!digits && !label.StartsWith(text, StringComparison.OrdinalIgnoreCase)) return false;
        string suffix = label[(digits ? number : text).Length..];
        int opening = suffix.IndexOf('(');
        if (opening >= 0)
        {
            if (!suffix.EndsWith(')')) return false;
            prompt = CleanInput(suffix[(opening + 1)..^1]);
            suffix = suffix[..opening];
        }
        if (suffix.Length is < 1 or > 2 ||
            !int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out int id)) return false;
        page = (digits ? "[@INPUTINTEGER" : "[@INPUTSTRING") + suffix + "]";
        variable = (digits ? "N" : "S") + id.ToString(CultureInfo.InvariantCulture);
        return true;
    }

    internal bool RequestEtInput(PlayerObject player, uint npc, NPCPage origin, string label)
    {
        if (!TryEtInputPage(label, out string key, out string variable, out string prompt)) return false;
        var callback = NPCPages.FirstOrDefault(page => page.Key.Equals(key, StringComparison.OrdinalIgnoreCase) &&
            page.SegmentList.Count != 0);
        if (callback == null) return false;
        player.BeginEtNpcInput(npc, ScriptID, origin, callback, variable, prompt);
        return true;
    }
}
