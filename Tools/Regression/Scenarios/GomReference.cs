using static Regression.SampleBench;

namespace Regression;

/// <summary>「老 GOM 写法对照」里每一条能跑的，都在引擎里跑一遍，结果和对照表上写的一样才算过。</summary>
internal static partial class Scenarios
{
    /// <param name="Before">先做什么</param> <param name="Lines">要验的写法</param> <param name="Show">拿什么看结果；空的是判断</param>
    private sealed record GomTry(string Name, string Before, string[] Lines, string Show, string Want);

    private static IEnumerable<GomTry> GomTries()
    {
        string section = "";
        foreach (string row in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "GomReference.txt")))
        {
            if (row.StartsWith("# ", StringComparison.Ordinal)) { section = row[2..]; continue; }
            string[] cells = row.Split('¦', StringSplitOptions.TrimEntries);
            if (cells.Length < 5 || section.StartsWith("触发", StringComparison.Ordinal)) continue;
            // 表上说「不认」的变量，照抄要原样显示出来。
            if (section.StartsWith("变量", StringComparison.Ordinal) && cells[2].Length > 0 && cells[1].StartsWith("<$", StringComparison.Ordinal) && !cells[3].StartsWith('异'))
                yield return new($"{section} {cells[0]}：{cells[1]}", "", [], cells[1], cells[1]);
            // 第 5 列验雄哥写法，第 6 列验「照抄会怎样」。
            foreach (var (tests, line) in new[] { (cells[4], cells[2].Length > 0 ? cells[2] : cells[1]), (cells.ElementAtOrDefault(5) ?? "", cells[1]) })
                foreach (string test in tests.Split(";;", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    bool check = test.Contains("=>") && !test.Contains(">>");
                    int cut = test.LastIndexOf(check ? "=>" : ">>", StringComparison.Ordinal);
                    string before = test[..cut].Trim(), after = test[(cut + 2)..].Trim();
                    string[] lines = section.StartsWith("变量", StringComparison.Ordinal) ? [] : line.Split('⏎');
                    int equal = after.LastIndexOf(" = ", StringComparison.Ordinal);
                    yield return check ? new($"{section} {cells[0]}：{line}", before, lines, "", after)
                        : new($"{section} {cells[0]}：{line}", before, lines, after[..equal].Trim(), after[(equal + 3)..].Trim());
                }
        }
    }

    private static string GomPage(GomTry test, int number)
    {
        var page = new List<string> { $"[@_CustomCommand(对照{number})]", "#ACT" };
        page.AddRange(test.Before.Split('⏎', StringSplitOptions.RemoveEmptyEntries));
        page.Add("#IF");
        string show = test.Show;
        if (show.Length == 0)
        {
            page.AddRange(test.Lines);
            return string.Join('\n', page) + $"\n#ACT\nLOCALMESSAGE \"【{number}】1\" System\n#ELSEACT\nLOCALMESSAGE \"【{number}】0\" System\n\n";
        }
        page.Add("#ACT");
        page.AddRange(test.Lines);
        page.Add("#IF");
        string? asked = show is ['件' or '技' or '差', ..] ? show[(show.IndexOf('(') + 1)..show.LastIndexOf(')')] : null;
        if (show.StartsWith("技能", StringComparison.Ordinal) || show.StartsWith("怪数", StringComparison.Ordinal) || show == "组队模式")
        {
            page.Add(show[0] == '怪' ? $"CHECKMAPSAMEMONCOUNT 3 WhiteBoar = {show[2..]}" : asked == null ? "CHECKATTACKMODE 组队" : $"CHECKSKILL {asked}");
            return string.Join('\n', page) + $"\n#ACT\nLOCALMESSAGE \"【{number}】1\" System\n#ELSEACT\nLOCALMESSAGE \"【{number}】0\" System\n\n";
        }
        page.Add("#ACT");
        if (show[0] == '件') page.Add($"GETITEMSNUMBER {asked} N$对照件数");
        show = show[0] == '件' ? "<$STR(N$对照件数)>" : show == "宝宝" ? "<$SLAVECOUNT>" : asked ?? show;
        page.Add($"LOCALMESSAGE \"【{number}】{show}\" System");
        return string.Join('\n', page) + "\n\n";
    }

    [Scenario(912, "GOM 写法对照")]
    public static async Task<string> GomReference(string root, string evidence, CancellationToken token)
    {
        // 引擎里两条文本命令拼路径的办法不同，反斜杠在 Linux 上有一条打不开，换成两边都认的写法。
        var tests = GomTries().Select(test => OperatingSystem.IsWindows() ? test : test with
        {
            Before = test.Before.Replace('\\', '/'),
            Lines = test.Lines.Select(line => line.Replace('\\', '/')).ToArray(),
        }).ToArray();
        Directory.CreateDirectory(evidence);
        string pages = Path.Combine(evidence, "对照试页.txt");
        await File.WriteAllTextAsync(pages, string.Concat(tests.Select(GomPage)), token);
        Environment.SetEnvironmentVariable("ENGINE_SAMPLE_PAGES", Path.GetFullPath(pages));
        try
        {
            await using var bench = await Open(root, evidence, "写法对照", token);
            var hero = bench.Hero;
            var wrong = new List<string>();
            for (int number = 0; number < tests.Length; number++)
            {
                var test = tests[number];
                // 宝宝要到世界跑到下一轮才真死，前一条刚清过就等一下。
                if (number > 0 && (tests[number - 1].Before + tests[number - 1].Lines.FirstOrDefault()).Contains("CLEARPETS", StringComparison.Ordinal)) await Task.Delay(1500, token);
                await bench.Do("清包", hero);
                await bench.Do("钱", hero, 0);
                await bench.Do("元宝", hero, 0);
                await bench.Do("红名", hero, 0);
                await bench.Do("页", hero, $"@_CustomCommand(对照{number})");
                string mark = $"【{number}】", said;
                try { said = (await bench.Hear(mark, seconds: 2)).Trim(); }
                catch (TimeoutException) { wrong.Add($"{test.Name} 没有回音"); continue; }
                catch (Exception error) when (error.Message.Contains("超时", StringComparison.Ordinal)) { wrong.Add($"{test.Name} 没有回音"); continue; }
                string got = said[(said.IndexOf(mark, StringComparison.Ordinal) + mark.Length)..];
                if (test.Show.StartsWith('差') && got.Split(',') is [var left, var right] && int.TryParse(left, out int a) && int.TryParse(right, out int b))
                    got = (a - b).ToString();
                bool fine = test.Want switch
                {
                    "数" => long.TryParse(got, out _),
                    "有" => got.Length > 0 && !got.Contains("<$", StringComparison.Ordinal),
                    _ => got == test.Want,
                };
                if (!fine) wrong.Add($"{test.Name}（先 {test.Before}）应当是 {test.Want}，实际是 {got}");
            }
            await File.WriteAllLinesAsync(Path.Combine(evidence, "对照不符.txt"), wrong, token);
            Check.That(wrong.Count == 0, $"{tests.Length} 条里 {wrong.Count} 条对不上：" + string.Join("；", wrong.Take(5)));
            return $"{tests.Length} 条写法对照";
        }
        finally { Environment.SetEnvironmentVariable("ENGINE_SAMPLE_PAGES", null); }
    }
}
