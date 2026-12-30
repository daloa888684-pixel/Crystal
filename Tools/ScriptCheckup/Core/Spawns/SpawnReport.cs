// SPDX-License-Identifier: GPL-3.0-only
using System.Text;

namespace ScriptCheckup;

public static class SpawnReport
{
    public static string Markdown(SpawnSummary result)
    {
        var opt = result.Limits;
        var b = new StringBuilder("# 刷怪体检\n\n").AppendLine(result.Caption).AppendLine(result.DestinationCaption).AppendLine()
            .AppendLine($"按单人满刷估算，发现玩家达到 {opt.NoticeLimit} 只或半径 {opt.ScreenRadius} 格内达到 {opt.ScreenLimit} 只就提醒。")
            .AppendLine($"成堆从 {opt.MinimumCount} 只起算，同中心或覆盖较小刷区至少 {opt.OverlapPercent}%，建议每只留 {opt.CellsPerMonster} 格。")
            .AppendLine($"等级差从 {opt.LevelGap} 级起算，有复活点或有 {opt.BeginnerLevel} 级及以下怪物的图另查首领。")
            .AppendLine("入口的只数是相关刷点的配置总量。实际能发现玩家和进入一屏的预计数量见问题栏。")
            .AppendLine("仅核对世界库登记的刷点、门口、传送目的地和复活点，未计脚本临时传送、刷怪、特殊行动和玩家移动。")
            .AppendLine();
        foreach (string note in result.Notes) b.AppendLine("- " + Escape(note));
        if (result.Notes.Count != 0) b.AppendLine();
        if (result.Issues.Count == 0) return b.AppendLine("已核验部分没有触发提醒。").ToString();
        b.AppendLine("| 顺序 | 位置 | 类别 | 只数 | 问题 | 建议 |")
            .AppendLine("|---:|---|---|---:|---|---|");
        int index = 0;
        foreach (var row in result.Issues)
            b.AppendLine($"| {++index} | {Escape(row.Where)} | {row.Kind} | {row.Count} | {Escape(row.Detail)} | {Escape(row.Advice)} |");
        return b.ToString();
    }

    public static void Write(SpawnSummary result, string path)
    {
        if (!Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase))
            throw new UserException("刷怪体检只导出 .md 文件。");
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new StreamWriter(output, new UTF8Encoding(false));
        writer.Write(Markdown(result));
    }

    private static string Escape(string text) => System.Net.WebUtility.HtmlEncode(text.ReplaceLineEndings(" "))
        .Replace("\\", "&#92;").Replace("|", "&#124;").Replace("[", "&#91;").Replace("]", "&#93;").Replace("`", "&#96;");
}