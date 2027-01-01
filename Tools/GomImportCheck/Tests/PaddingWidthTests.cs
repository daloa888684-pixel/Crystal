
using GomImportCheck;

namespace GomImportCheck.Tests;

internal static class PaddingWidthTests
{
    public static int Run(string sample)
    {
        string source = Samples.Create(sample);
        string env = Path.Combine(source, "Mir200", "Envir");
        string config = Directory.CreateDirectory(Path.Combine(env, "QuestDiary", "排版")).FullName;
        File.WriteAllText(Path.Combine(config, "宽度.ini"), """
            #DEFINE $(标签宽度) 17 ←【排版】只给示例标签用
            #DEFINE $(重复宽度) 13
            #DEFINE $(越界宽度) 101 ←【排版】这个值写错了
            """, Samples.Utf8);
        string other = Directory.CreateDirectory(Path.Combine(env, "QuestDiary", "另一份配置")).FullName;
        File.WriteAllText(Path.Combine(other, "宽度.ini"), "#DEFINE $(未知宽度) 18", Samples.Utf8);
        File.WriteAllText(Path.Combine(config, "排版.txt"), """
            #DEFINE $(重复宽度) 12
            [@main]
            #ACT
            SETSTRINGBLANK <$STR(S$标签)> $(标签宽度) 0
            SETSTRINGBLANK <$STR(S$标签)> $(标签宽度) 1
            [@冲突]
            #ACT
            SETSTRINGBLANK <$STR(S$标签)> $(重复宽度) 0
            [@越界]
            #ACT
            SETSTRINGBLANK <$STR(S$标签)> $(越界宽度) 1
            [@无声明]
            #ACT
            SETSTRINGBLANK <$STR(S$标签)> $(未知宽度) 0
            """, Samples.Utf8);

        var result = Scanner.Scan(source);
        var lines = result.Output["Envir/QuestDiary/排版/排版.txt"].Split('\n').Select(l => l.Trim()).ToHashSet();
        foreach (int side in new[] { 0, 1 })
            if (!lines.Contains($"SETSTRINGBLANK <$STR(S$标签)> 17 {side}"))
                throw new InvalidOperationException($"未转换第 {side} 种补空格方向");

        foreach (int line in new[] { 8, 11, 14 })
            if (!result.Findings.Any(f => f.File.EndsWith("排版.txt", StringComparison.Ordinal) &&
                f.Line == line && f.Name == "SETSTRINGBLANK" && f.Outcome == Outcome.No))
                throw new InvalidOperationException($"应在原第 {line} 行报告无效宽度");
        Console.WriteLine("补空格宽度 2 项转换、3 项错误定位通过");
        return 0;
    }
}
