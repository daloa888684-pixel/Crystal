using System.Text.RegularExpressions;
using static Regression.SampleBench;

namespace Regression;

/// <summary>「老 GOM 写法对照」里每一条能跑的，都在引擎里跑一遍，结果和对照表上写的一样才算过。</summary>
internal static partial class Scenarios
{
    /// <param name="Before">先做什么</param> <param name="Lines">要验的写法</param> <param name="Show">拿什么看结果；空的是判断</param>
    /// <param name="Copied">验的是「照抄会怎样」</param> <param name="Wait">做完等几秒再看</param> <param name="Need">先要有行会、队友、站在对面的人</param>
    private sealed record GomTry(string Name, string Before, string[] Lines, string Show, string Want, bool Copied, int Wait = 0, string Need = "");

    /// <summary>「先做的事 =&gt; 1」验判断，「先做的事 &gt;&gt; 看什么 = 结果」验动作，「&gt;&gt;3 」是等三秒再看。</summary>
    [GeneratedRegex(@"^(?:〔(?<need>\w+)〕)?(?<before>.*?)(?<kind>=>|>>)(?<wait>\d*)(?<after>(?:(?!=>|>>).)*)$")]
    private static partial Regex GomTest();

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
                yield return new($"{section} {cells[0]}：{cells[1]}", "", [], cells[1], cells[1], true);
            // 第 5 列验雄哥写法，第 6 列验「照抄会怎样」。
            foreach (var (tests, line, copied) in new[] { (cells[4], cells[2].Length > 0 ? cells[2] : cells[1], false), (cells.ElementAtOrDefault(5) ?? "", cells[1], true) })
                foreach (string test in tests.Split(";;", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    var part = GomTest().Match(test);
                    Check.That(part.Success, "对照表写错了：" + test);
                    string before = part.Groups["before"].Value.Trim(), after = part.Groups["after"].Value.Trim(), need = part.Groups["need"].Value;
                    bool check = part.Groups["kind"].Value == "=>";
                    int wait = part.Groups["wait"].Length > 0 ? int.Parse(part.Groups["wait"].Value) : 0;
                    int equal = after.LastIndexOf(" = ", StringComparison.Ordinal);
                    string show = check ? "" : after[..equal].Trim();
                    // 判断和变量也能写「>> 判」，这时那一行本身不当动作跑。
                    string[] lines = section.StartsWith("变量", StringComparison.Ordinal) || !check && section.StartsWith("判断", StringComparison.Ordinal) ? [] : line.Split('⏎');
                    // 前面以 × 收尾的，这一行换成前面那样写来试，表上的不再跑一遍。
                    if (before.EndsWith('×')) (before, lines) = (before[..^1], []);
                    yield return new($"{section} {cells[0]}：{line}", before, lines, show, check ? after : after[(equal + 3)..].Trim(), copied, wait, need);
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
        if (test.Wait > 0) page.Add($"\n[@_CustomCommand(再看{number})]");
        page.Add("#IF");
        if (show[0] is '查' or '包') return string.Join('\n', page) + $"\n#ACT\nLOCALMESSAGE \"【{number}】\" System\n\n";
        if (show[0] == '判')
        {
            page.AddRange(show[1..].Trim().Split('⏎'));
            return string.Join('\n', page) + $"\n#ACT\nLOCALMESSAGE \"【{number}】1\" System\n#ELSEACT\nLOCALMESSAGE \"【{number}】0\" System\n\n";
        }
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

    /// <summary>跳页、定时器这些要用到的页。</summary>
    private const string GomHelpers = """
        [@_CustomCommand(对照KICK)]
        #IF
        #ACT
        KICK

        [@_CustomCommand(对照LOGOUT)]
        #IF
        #ACT
        LOGOUT

        [@新甲]
        #IF
        #ACT
        INC N$对照合 1

        [@新乙]
        #IF
        #ACT
        INC N$对照合 1

        [@旧甲]
        #IF
        #ACT
        INC N$对照合 1

        [@旧乙]
        #IF
        #ACT
        INC N$对照合 1

        [@专跳]
        #IF
        #ACT
        INC N$对照甲 1

        [@专延]
        #IF
        #ACT
        INC N$对照甲 1

        [@专等]
        #IF
        #ACT
        INC N$对照甲 1

        [@甲]
        #IF
        #ACT
        INC N$对照甲 1

        [@乙]
        #IF
        #ACT
        INC N$对照乙 1

        [@页]
        #IF
        #ACT
        INC N$对照甲 1

        [@到点]
        #IF
        #ACT
        INC N$对照甲 1

        [@是]
        #IF
        #ACT
        

        [@否]
        #IF
        #ACT
        

        [@改五]
        #IF
        #ACT
        MOV N$对照数 5

        [@摇]
        #IF
        #ACT
        RANDOMGOTO 100 30:@新甲 100:@新乙

        [@老摇]
        #IF
        #ACT
        RANDOMGOTO 100 30:@旧甲 70:@旧乙

        [@OnTimer7]
        #IF
        #ACT
        INC N$对照甲 1

        """;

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
        await File.WriteAllTextAsync(pages, string.Concat(tests.Select(GomPage)) + GomHelpers, token);
        Environment.SetEnvironmentVariable("ENGINE_SAMPLE_PAGES", Path.GetFullPath(pages));
        try
        {
            await using var bench = await Open(root, evidence, "写法对照", token, 2);
            Bot hero = bench.Hero, mate = bench[1];
            List<string> wrong = [], changed = [];
            string ready = "";
            // 要行会、要队友的排在后面，免得影响「没有行会」那些。
            int Packets(string type)
            {
                int count = 0;
                hero.HasBuffered<Packet>(packet => { if (type.StartsWith('：') ? packet is ServerPackets.NPCResponse talk && talk.Page.Any(line => line.Contains(type[1..], StringComparison.Ordinal)) : packet.GetType().Name == type) count++; return false; });
                return count;
            }
            foreach (int number in Enumerable.Range(0, tests.Length).OrderBy(each => tests[each].Need, StringComparer.Ordinal))
            {
                var test = tests[number];
                if (number % 20 == 0) await mate.Ping(token); // 站着不动的那个也要出声，不然一分钟就被踢
                if (test.Need != ready)
                {
                    ready = test.Need;
                    if (ready == "行会") await bench.Do("建行会", hero, "对照行会");
                    if (ready == "队友") await bench.Do("组队", hero, mate);
                    if (ready == "对面")
                    {
                        await bench.Do("去", hero, "3", 330, 330);
                        await bench.Do("去", mate, "3", 331, 330);
                        await hero.Send(new ClientPackets.Turn { Direction = MirDirection.Right }, token);
                        await mate.Send(new ClientPackets.Turn { Direction = MirDirection.Left }, token);
                        await Task.Delay(700, token);
                    }
                }
                // 宝宝要到世界跑到下一轮才真死，前一条刚清过就等一下。
                if (number > 0 && (tests[number - 1].Before + tests[number - 1].Lines.FirstOrDefault()).Contains("CLEARPETS", StringComparison.Ordinal))
                    for (int wait = 0; wait < 40 && await bench.Do("查", hero, "宝宝数") != "0"; wait++) await Task.Delay(250, token);
                await bench.Do("清身", hero);
                await bench.Do("清包", hero);
                await bench.Do("钱", hero, 0);
                await bench.Do("元宝", hero, 0);
                await bench.Do("红名", hero, 0);
                int packets = test.Show.StartsWith('包') ? Packets(test.Show[1..].Trim()) : 0;
                await bench.Do("页", hero, $"@_CustomCommand(对照{number})");
                if (test.Wait > 0)
                {
                    await Task.Delay(test.Wait * 1000, token);
                    await bench.Do("页", hero, $"@_CustomCommand(再看{number})");
                }
                string mark = $"【{number}】", said;
                try { said = (await bench.Hear(mark, seconds: 2)).Trim(); }
                catch (TimeoutException) { (test.Copied ? changed : wrong).Add($"{test.Name}（先 {test.Before}）没有回音"); continue; }
                catch (Exception error) when (error.Message.Contains("超时", StringComparison.Ordinal)) { (test.Copied ? changed : wrong).Add($"{test.Name}（先 {test.Before}）没有回音"); continue; }
                if (test.Show.StartsWith('查') || test.Show.StartsWith('包'))
                {
                    await Task.Delay(300, token);
                    await hero.Ping(token);
                }
                string got = test.Show.StartsWith('查') ? await bench.Do("查", hero, test.Show[1..].Trim()) is { Length: > 0 } seen ? seen : "空"
                    : test.Show.StartsWith('包') ? (Packets(test.Show[1..].Trim()) - packets).ToString()
                    : said[(said.IndexOf(mark, StringComparison.Ordinal) + mark.Length)..];
                if (test.Show.StartsWith('差') && got.Split(',') is [var left, var right] && int.TryParse(left, out int a) && int.TryParse(right, out int b))
                    got = (a - b).ToString();
                bool fine = test.Want switch
                {
                    "数" => long.TryParse(got, out _),
                    "有" => got.Length > 0 && !got.Contains("<$", StringComparison.Ordinal),
                    _ => got == test.Want,
                };
                if (!fine) (test.Copied ? changed : wrong).Add($"{test.Name}（先 {test.Before}）应当是 {test.Want}，实际是 {got}");
            }
            // 踢下线和小退放在最后，人真的不在了才算。
            foreach (string leave in new[] { "KICK", "LOGOUT" })
            {
                await bench.Do("页", mate, $"@_CustomCommand(对照{leave})");
                try { for (int wait = 0; ; wait++) { await bench.Do("查", mate, "死了"); await Task.Delay(500, token); if (wait > 8) break; } wrong.Add(leave + " 以后人还在线"); }
                catch (InvalidOperationException) { }
                if (leave == "KICK") mate = await bench.Rejoin(2);
            }
            await File.WriteAllLinesAsync(Path.Combine(evidence, "对照不符.txt"), wrong, token);
            // 引擎后来认了的老写法不算错，只列出来，提醒把表上那几行改掉。
            await File.WriteAllLinesAsync(Path.Combine(evidence, "照抄的结果变了.txt"), changed, token);
            Check.That(wrong.Count == 0, $"{tests.Length} 条里 {wrong.Count} 条对不上：" + string.Join("；", wrong.Take(5)));
            return $"{tests.Length} 条写法对照" + (changed.Count > 0 ? $"，照抄的结果有 {changed.Count} 条变了，表要更新：" + string.Join("；", changed.Take(5)) : "");
        }
        finally { Environment.SetEnvironmentVariable("ENGINE_SAMPLE_PAGES", null); }
    }
}
