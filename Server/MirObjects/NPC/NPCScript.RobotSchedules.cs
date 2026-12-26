namespace Server.MirObjects;

public partial class NPCScript
{
    internal Dictionary<string, NPCPage> CompileScheduledRobotPages(string script, IEnumerable<string> labels)
    {
        string[] lines = script.ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim()).ToArray();
        var located = new ScriptLines(MirEnvir.RobotScheduleSettings.FileName, lines);
        var pages = new Dictionary<string, NPCPage>(StringComparer.OrdinalIgnoreCase);
        foreach (string label in labels)
        {
            NPCPage page = ParsePage(located, label, literalKey: true);
            if (page.SegmentList.Count == 0) throw new InvalidDataException($"Robot 定时任务页 {label} 没有脚本动作。");
            pages.Add(label, page);
        }
        return pages;
    }
}
