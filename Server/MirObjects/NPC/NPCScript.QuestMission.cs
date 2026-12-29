using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class NPCScript
{
    private HashSet<string> missionEntries = new(StringComparer.OrdinalIgnoreCase);
    private bool missionEnabled;

    internal void ReloadQuestMission()
    {
        QuestMissionSettings config = QuestMissionSettings.Read();
        var entries = config.EntryLabels().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pages = new List<NPCPage>();
        if (config.Enabled)
        {
            List<string> lines = ReadScriptLines(QuestMissionSettings.FileName, requireReferences: true);
            for (int i = 0; i < lines.Count; i++)
            {
                string label = lines[i].Trim();
                if (label.Length > 3 && label[0] == '[' && label[^1] == ']' && GameConvenience.IsLabel(label[1..^1]))
                    lines[i] = label;
            }
            foreach (string entry in entries)
                if (!lines.Contains(entry, StringComparer.OrdinalIgnoreCase))
                    throw new InvalidDataException($"QMission 找不到公开任务页 {entry}。");

            foreach (string root in entries.Append(QuestMissionSettings.LoginPage))
            {
                if (!lines.Contains(root, StringComparer.OrdinalIgnoreCase)) continue;
                pages.AddRange(ParsePages(lines, root));
            }
            pages = pages.DistinctBy(page => page.Key, StringComparer.OrdinalIgnoreCase).ToList();
            if (entries.Any(entry => !pages.Any(page =>
                page.Key.Equals(entry, StringComparison.OrdinalIgnoreCase) && page.SegmentList.Count > 0)))
                throw new InvalidDataException("QMission 的公开任务页不能是空页。");
        }
        NPCPages = pages;
        missionEntries = entries;
        missionEnabled = config.Enabled;
    }

    internal bool TryOpenQuestMission(PlayerObject player, string[] parts)
    {
        if (!missionEnabled || !parts[0].Equals("任务脚本", StringComparison.Ordinal)) return false;
        string page = parts.Length == 2 ? $"[@{parts[1]}]" : "";
        if (player.Dead || !missionEntries.Contains(page))
        {
            player.ReceiveChat("用法：@任务脚本 公开任务页名，角色需存活。", ChatType.System);
            return true;
        }

        player.QuestMissionPages = NPCPages;
        player.NPCDelayed = true;
        player.Enqueue(new S.NPCUpdate { NPCID = LoadedObjectID });
        Call(player, LoadedObjectID, page);
        return true;
    }

    internal void ScheduleQuestMissionLogin(PlayerObject player)
    {
        if (missionEnabled && NPCPages.Any(page => page.Key.Equals(QuestMissionSettings.LoginPage, StringComparison.OrdinalIgnoreCase)))
            player.ActionList.Add(new DelayedAction(DelayedType.NPC, Envir.Time, LoadedObjectID, ScriptID, QuestMissionSettings.LoginPage)
                { AllowDeadNpc = true });
    }

    internal void RunQuestMissionLogin(PlayerObject player)
    {
        if (!missionEnabled) return;
        CallTrigger(player, QuestMissionSettings.LoginPage);
        if (player.NPCScriptID == ScriptID) player.QuestMissionPages = NPCPages;
    }

    private void Call(PlayerObject player, uint objectID, string key, bool invokeSpecial)
    {
        if (Type != NPCScriptType.QuestMission || player.QuestMissionPages == null)
        {
            CallPage(player, objectID, key, invokeSpecial);
            return;
        }

        // Keep the open dialogue's pages coherent while its links and same-file jumps run.
        var current = NPCPages;
        NPCPages = player.QuestMissionPages;
        try { CallPage(player, objectID, key, invokeSpecial: false); }
        finally { NPCPages = current; }
    }
}
