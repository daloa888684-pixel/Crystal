using System.Text;

namespace TrialStart;

internal static class TrialReport
{
    // 引擎有些提示不走错误级别，靠字眼挑出来。
    private static readonly string[] Suspicious =
        ["失败", "错误", "异常", "找不到", "不存在", "无法", "缺少", "未找到", "无效", "Exception", "Error", "not found", "Could not", "Cannot", "Failed", "Missing"];

    /// <param name="limit">每组原话最多列几条。屏幕上列一部分，报告文件里全列。</param>
    public static string Write(string root, TrialResult trial, int limit, out int code)
    {
        var bad = new List<string>();
        var look = new List<string>();
        var good = new List<string>();

        if (!trial.Listening || !trial.Completed || !trial.SurvivedWatch)
            bad.Add(trial.Failure.Length > 0 ? trial.Failure : "没有开成，看下面的原话。");
        else
            good.Add($"能开起来，用了 {trial.LoadSeconds:F1} 秒，开着看了 {trial.WatchSeconds} 秒没有停，内存约 {trial.MemoryMegabytes} MB。");
        if (trial.Maps + trial.Items + trial.Monsters > 0)
            good.Add($"数据库读出来了：地图 {trial.Maps}，物品 {trial.Items}，怪物 {trial.Monsters}，NPC {trial.Npcs}，场上刷出怪物 {trial.LiveMonsters}。");
        if (trial.Listening)
        {
            good.Add($"存档读出来了：账号 {trial.Accounts}，角色 {trial.Characters}，行会 {trial.Guilds}，管理员账号 {trial.AdminAccounts}。");
            if (trial.StartPoints == 0) bad.Add("没有一张地图设了出生点，新角色进不了游戏。");
        }
        if (trial.NewlyArchived > 0)
            look.Add($"有 {trial.NewlyArchived} 个很久没上线或删掉的角色，正式开服时会被移进 Archive 文件夹。先备份再开。");
        AddMissing("地图文件", trial.MissingMaps, "Maps");
        AddMissing("NPC 脚本", trial.MissingScripts, @"Envir\NPCs");

        var errors = trial.Errors.Select(FirstLine).Distinct().ToList();
        var warnings = trial.Messages.Where(text => trial.MissingMaps.Count == 0 || !text.StartsWith("Failed to Load Map", StringComparison.Ordinal))
            .Where(text => Suspicious.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .Select(FirstLine).Distinct().Except(errors).ToList();
        if (errors.Count > 0) look.Add($"引擎报了 {errors.Count} 种错误，原话在下面。");
        if (warnings.Count > 0) look.Add($"引擎有 {warnings.Count} 条提醒，原话在下面。");

        code = bad.Count > 0 ? 2 : look.Count > 0 ? 1 : 0;
        var text = new StringBuilder();
        text.AppendLine(code switch { 2 => "【红】现在开不起来，先修红的。", 1 => "【黄】能开，有几条要看一眼。", _ => "【绿】能正常开。" });
        text.AppendLine($"服务端：{root}");
        text.AppendLine($"时间：{DateTime.Now:yyyy-MM-dd HH:mm}（用的是副本，正式的文件没有改动）");
        text.AppendLine();
        foreach (string line in bad) text.AppendLine("  [红] " + line);
        foreach (string line in look) text.AppendLine("  [黄] " + line);
        foreach (string line in good) text.AppendLine("  [绿] " + line);
        AddQuotes("引擎报的错误", errors);
        AddQuotes("引擎的提醒", warnings);
        if (code == 2 && errors.Count + warnings.Count == 0) AddQuotes("停下来之前的最后几句", trial.Messages.TakeLast(8).Select(FirstLine).ToList());
        return text.ToString();

        void AddMissing(string kind, List<string> names, string folder)
        {
            if (names.Count == 0) return;
            int count = limit < 100 ? 8 : names.Count;
            string shown = string.Join("、", names.Take(count));
            look.Add($"数据库里写了、但 {folder} 里没有的{kind}有 {names.Count} 个：{shown}{(names.Count > count ? " 等" : "")}");
        }

        void AddQuotes(string title, List<string> lines)
        {
            if (lines.Count == 0) return;
            text.AppendLine();
            text.AppendLine(title + "：");
            foreach (string line in lines.Take(limit)) text.AppendLine("  - " + line);
            if (lines.Count > limit) text.AppendLine($"  （还有 {lines.Count - limit} 条，全部写在报告文件里）");
        }
    }

    private static string FirstLine(string text)
    {
        string line = text.Split('\n', 2)[0].Trim();
        return line.Length > 300 ? line[..300] + "…" : line;
    }
}
