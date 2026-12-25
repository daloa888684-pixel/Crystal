using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCScript
{
    private IList<string> etFlowLines;
    private readonly Dictionary<string, NPCPage> etFlowPages = new(StringComparer.OrdinalIgnoreCase);

    private void UpdateEtFlowPages(IList<string> lines)
    {
        etFlowPages.Clear();
        etFlowLines = Type == NPCScriptType.AutoPlayer || Type == NPCScriptType.Normal && lines.Any(line =>
        {
            string command = line.TrimStart().Split([' ', '\t'], 2, StringSplitOptions.None)[0];
            return command.Equals("ETLOOPGOTO", StringComparison.OrdinalIgnoreCase) ||
                command.Equals("GOTOLABEL", StringComparison.OrdinalIgnoreCase) ||
                command.Equals("GOTOLABELEX", StringComparison.OrdinalIgnoreCase) ||
                command.Equals("HCALL", StringComparison.OrdinalIgnoreCase);
        }) ? lines : null;
    }

    internal NPCPage FindEtFlowPage(string key)
    {
        if (key.Length < 4 || key[0] != '[' || key[^1] != ']' || !GameConvenience.IsLabel(key[1..^1])) return null;

        var existing = NPCPages.FirstOrDefault(page => page.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (existing != null) return existing;
        if (etFlowLines == null) return null;
        if (etFlowPages.TryGetValue(key, out NPCPage cached)) return cached;
        if (!etFlowLines.Any(line => line.TrimEnd().Equals(key, StringComparison.OrdinalIgnoreCase))) return null;

        var parsed = ParsePage(etFlowLines, key, literalKey: true);
        etFlowPages.Add(key, parsed);
        return parsed;
    }

    internal void CallEtRoutedPage(PlayerObject player, string key)
    {
        var page = FindEtFlowPage(key);
        if (page != null) CallTriggerCore(player, key, true, page);
    }
}
