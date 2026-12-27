using Server;

namespace Regression;

/// <summary>老 GOM 第二批命令的验收环境：NPC 用 Fixtures/ClassicGom名字.txt，系统脚本用 ClassicGom名字Default.txt（可以没有）。</summary>
internal abstract class ClassicGomProfile(string part) : FixtureProfile
{
    public override string Name => "classic-gom-" + part;

    public override void Scripts()
    {
        string scripts = Path.Combine(AppContext.BaseDirectory, "Fixtures", "ClassicGom" + part), system = scripts + "Default.txt";
        GuideScript(File.ReadAllText(scripts + ".txt"));
        if (File.Exists(system)) DefaultScript(File.ReadAllText(system));
    }
}

internal static class ClassicGomFixture
{
    /// <summary>脚本里“;错”到“;完”之间的每一行都要报错，而且只有这些行报错。载入时报一次，执行时一分钟内同一处也只报一次。</summary>
    /// <param name="refused">这一页写对了，但执行时故意让它不够，也会报。</param>
    public static string VerifyErrors(string report, string fixture, string? refused = null)
    {
        string[] source = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        var expected = new List<int>();
        bool bad = false;
        for (int i = 0; i < source.Length; i++)
        {
            if (source[i] == ";错") bad = true;
            else if (source[i] == ";完") bad = false;
            else if (bad) expected.Add(i + 1);
        }
        string log = string.Join('\n', Directory.GetFiles(report, $"server-{Lab.FirstPort}*.log").Select(File.ReadAllText));
        var reported = System.Text.RegularExpressions.Regex.Matches(log, @"脚本报错｜[^｜]*RegressionGuide\.txt｜第 (\d+) 行")
            .Select(match => int.Parse(match.Groups[1].Value)).ToList();
        var missing = expected.Except(reported).ToList();
        int allowed = refused == null ? -1 : Array.IndexOf(source, $"[{refused}]");
        int next = allowed < 0 ? -1 : Array.FindIndex(source, allowed + 1, line => line.StartsWith('['));
        var extra = reported.Where(row => allowed < 0 || row <= allowed || row > next).Except(expected).Distinct().ToList();
        Check.That(missing.Count == 0, "写错却没报的行：" + string.Join("；", missing.Select(row => $"{row} {source[row - 1]}")));
        Check.That(extra.Count == 0, "写对却报错的行：" + string.Join("；", extra.Select(row => $"{row} {source[row - 1]}")));
        return $"{expected.Count} 处写错都报了原文件行号";
    }
}
