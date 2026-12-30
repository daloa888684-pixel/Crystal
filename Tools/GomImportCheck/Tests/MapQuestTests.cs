using System.Diagnostics;
using System.Drawing;
using System.Text;
using GomImportCheck.Import;
using Regression;
using Server.MirEnvir;
using Server.MirObjects;

namespace GomImportCheck.Tests;

internal static class MapQuestTests
{
    public static async Task Run(string work, (string File, string[] Arguments) self, Action<string, bool, string> check)
    {
        void Test(string what, bool ok, string detail = "") => check("地图任务：" + what, ok, detail);
        string version = ImportSamples.Version(Path.Combine(work, "地图任务版本"));
        string envir = Path.Combine(version, "Mir200", "Envir");
        void Put(string file, string text) => File.WriteAllText(Path.Combine(envir, file), text, Samples.Gbk);
        string Global(ScanResult r) => r.Output.GetValueOrDefault("Envir/NPCs/00Default.txt", "");
        Put("MapQuest_def/QManage.txt", "[@_MapEnter(0)]\n#ACT\nSET [705] 1\nBREAK\n[@_KillMob(样例鸡)]\n#ACT\nSET [706] 1\nBREAK\n");
        Put("Market_Def/QFunction-0.txt", "[@GomMapQuest_1]\n#ACT\nSET [709] 1\nBREAK\n");
        const string table = "MapQuest.txt";
        string Page(int bit) => $"[@main]\n#IF\nCHECK [{bit}] 1\n#ACT\nSET [{bit + 2}] 1\n#IF\n#ACT\nSET [{bit}] 1\nBREAK\n";
        Put("MapQuest_def/入城.txt", Page(701));
        Put("MapQuest_def/猎物.txt", Page(702));
        Put("MapQuest_def/空白.txt", "[@main]\n");
        Put("MapQuest_def/未完.txt", "[@main]\n#IF\nCHECKQAUNKNOWN 1\n#ACT\nSET [704] 1\n");
        Put("MapQuest_def/别页.txt", "[@别页]\n#ACT\nSET [704] 1\n");
        Put("MapQuest_def/后续.txt", "[@main]\n#ACT\nSET [707] 1\n");
        Put("MapQuest_def/统计.txt", "[@main]\n#ACT\nSET [708] 1\n");
        Put("MapQuest_def/两页.txt", "[@main]\n#ACT\nGOTO @二\n[@二]\n#ACT\nSET [704] 1\n");
        Put("MapQuest_def/冲突.txt", "[@main]\n#ACT\nSET [703] 1\n[@Main]\n#ACT\nSET [704] 1\n");
        Put("MapQuest_def/缺物.txt", "[@main]\n#ACT\nGIVE 样例没有的物品 1\n");
        var before = Scanner.Scan(version, _ => { });
        Test("不放表时保留原触发页", Global(before).Contains("SET [705]") && Global(before).Contains("SET [706]") &&
            !Global(before).Contains("SET [701]") && !before.Findings.Any(f => f.File == table));

        string[] invalid = [
            "0 [15] 0 * 样例药 猎物", "0 [15] 0 样例鸡 * 猎物 其他", "0 [15] 2 * * 入城", "0 [1999] 0 * * 入城",
            "0 [A] 0 * * 入城", "0 [15] 0 * * ../入城", "0 [15] 0 * * 空白", "0 [15] 0 * * 别页",
            "0 [15] 0 * * 未完", "0 [15] 0 * * 未定义", "没这张图 [15] 0 * * 入城", "0 [15] 0 没这只怪 * 猎物",
            "0 [15] 0 * * QManage", "0 [15] 0 样例鸡) * 猎物", "0 [15] 0 * * 两页", "0 [15] 0 * * 冲突", "0 [15] 0 * * 缺物"
        ];
        Put(table, "; 只读核对\n\n" + string.Join('\n', invalid));
        var stopped = Scanner.Scan(version, _ => { });
        for (int i = 0; i < invalid.Length; i++)
            Test($"第 {i + 3} 行保留具体原因", stopped.Findings.Any(f => f.File == table && f.Line == i + 3 &&
                f.Outcome == Outcome.No && f.Note.Length > 0 && f.Before == invalid[i]));
        Test("不支持的行不挂到别的页", Global(stopped) == Global(before));
        Put(table, "n0 [0] 0 * * 入城.TXT\n0 [1998] 0 * * 后续\n0 [1] 1 * 样例药 统计\n");
        var edges = Scanner.Scan(version, _ => { });
        Test("边界标记、大小写和混合坏行", Global(edges).Contains("MapEnter(N0)") &&
            Global(edges).Contains("CHECK [0] 0") && Global(edges).Contains("CHECK [1998] 0") && !Global(edges).Contains("SET [708]"));
        const string rules = "; 自动任务\n0 [701] 0 * * 入城 ; 安全区\n0\t[702]\t0\t样例鸡\t*\t猎物.txt\n" +
            "0 [0702] 0 样例鸡 * 猎物\n0 [701] 1 * * 后续\n0 [702] 1 样例鸡 * 统计\n";
        Put(table, rules);
        var result = Scanner.Scan(version, _ => { });
        var rows = result.Findings.Where(f => f.File == table).ToArray();
        Test("进图和杀怪两行都列出目标", rows.Length == 5 && rows.All(f => f.Outcome == Outcome.Auto) &&
            rows[0].After.Contains("MapEnter(0)") && rows[1].After.Contains("KillMob(样例鸡)"), string.Join("；", rows.Select(x => x.Note)));
        Test("重复行只接一次", rows.Length == 5 && rows[2].Note.Contains("重复") && Global(result).Split("CHECK [702] 0").Length == 2);
        Test("引擎复读合成页", !result.LoadProblems.Except(before.LoadProblems).Any() && Global(result).Contains("SET [701]") &&
            Global(result).Contains("SET [702]") && Global(result).Contains("<$MONMAP>"), string.Join("；", result.LoadProblems));
        Test("原表没有改写", File.ReadAllText(Path.Combine(envir, table), Samples.Gbk) == rules);
        string target = ImportSamples.Server(Path.Combine(work, "任务底板"));
        var moved = Importer.Run(new() { Version = version, Server = target, Output = Path.Combine(work, "任务输出"), Trial = false });
        string server = moved.TestServer;
        Test("搬入后保留任务和已有触发点", server.Length != 0 && File.ReadAllText(Path.Combine(server, "Envir", "NPCs", "00Default.txt")).Contains("SET [701]"));
        if (server.Length == 0) return;
        Put("MapQuest_def/QManage.txt", "; 没有公共触发页");
        Put("Market_Def/QFunction-0.txt", "; 也没有功能页");
        var solo = Scanner.Scan(version, _ => { });
        Test("没有公共脚本时合成触发页", Global(solo).Contains("[@Main]") && Global(solo).Contains("[@_MapEnter(0)]") &&
            Global(solo).Contains("[@_KillMob(样例鸡)]") && !solo.LoadProblems.Any(p => p.File == "00Default"));

        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        string key = Guid.NewGuid().ToString("N")[..12];
        await Visit(true);
        await Visit(false);

        async Task Visit(bool create)
        {
            var info = new ProcessStartInfo(self.File)
            {
                UseShellExecute = false, WorkingDirectory = server, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8, StandardInputEncoding = new UTF8Encoding(false)
            };
            foreach (string arg in self.Arguments.Append("--地图任务试开")) info.ArgumentList.Add(arg);
            using var host = Process.Start(info)!;
            var token = stop.Token;
            try
            {
                string? ready = await host.StandardOutput.ReadLineAsync(token);
                if (!int.TryParse(ready, out int port)) throw new InvalidOperationException("地图任务启动失败 " + ready);
                using var bot = new Bot();
                await LabPorts.Connect(bot, port, token);
                await bot.Enter("MapQuestQA", key, "任务验收", create, token);
                async Task Step(string order, string expected)
                {
                    await host.StandardInput.WriteLineAsync(order);
                    string? answer = await host.StandardOutput.ReadLineAsync(token);
                    Test((create ? "首登 " : "重登 ") + order, answer == expected, $"标记 {answer}，预期 {expected}");
                }
                if (create)
                {
                    // 701、702 是任务进度，703、704 表示误接第二次，705、706 原有页，707、708 后续任务。
                    await Step("别处击杀", "00000100");
                    await Step("进图", "10001110");
                    await Step("别的怪", "10001110");
                    await Step("击杀后换图", "11001111");
                }
                else await Step("已保存", "11001111");
                await Step("再次进图", "11001111");
                await Step("再次击杀", "11001111");
            }
            finally
            {
                host.StandardInput.Close();
                try { await host.WaitForExitAsync(token); }
                catch (OperationCanceledException)
                {
                    if (!host.HasExited) host.Kill();
                    await host.WaitForExitAsync();
                    throw;
                }
                Test("正常停服", host.ExitCode == 0);
            }
        }
    }

    // 只在本测试新建的试搬目录里运行，真实角色登录、传送、杀怪及存取均经过引擎。
    public static async Task<int> Host()
    {
        var pieces = Path.GetRelativePath(Path.GetTempPath(), Environment.CurrentDirectory).Split(Path.DirectorySeparatorChar);
        if (pieces is not [var folder, "任务输出", "测试服"] ||
            !folder.StartsWith("GomImportCheckTests_", StringComparison.Ordinal) || !File.Exists("Server.MirDB")) return 2;
        Console.OutputEncoding = new UTF8Encoding(false);
        Console.InputEncoding = new UTF8Encoding(false);
        var world = Envir.Main;
        try
        {
            var result = TrialStart.Load(0, out var endpoint, true);
            if (!result.Started) throw new InvalidOperationException(string.Join("；", result.Problems.Take(3)));
            Console.WriteLine(endpoint.Port);
            while (await Console.In.ReadLineAsync() is { } order)
            {
                long started = 0;
                await world.RunOnMainLoop(() =>
                {
                    started = world.Time;
                    var player = world.Players.Single();
                    void Enter(string map)
                    {
                        if (!player.Teleport(world.GetMapByNameAndInstance(map), new Point(18, 18)))
                            throw new InvalidOperationException("传送失败：" + map);
                    }
                    void Kill(string name)
                    {
                        var monster = MonsterObject.GetMonster(world.GetMonsterInfo(name));
                        if (!monster.Spawn(player.CurrentMap, new Point(20, 18))) throw new InvalidOperationException("样例怪物没有出现：" + name);
                        monster.EXPOwner = player;
                        monster.Die();
                    }
                    switch (order)
                    {
                        case "别处击杀": Enter("3"); Kill("样例鸡"); break;
                        case "进图": Enter("0"); break;
                        case "再次进图": Enter("3"); Enter("0"); break;
                        case "别的怪": Kill("鹿"); break;
                        case "击杀后换图": Kill("样例鸡"); Enter("3"); break;
                        case "再次击杀": Kill("样例鸡"); break;
                        case "已保存": break;
                        default: throw new InvalidOperationException("未知核对项");
                    }
                });
                // 杀怪排在下一帧，进图排在角色自己的 NPC 动作里。连续两次主循环委托可能在同一帧。
                bool ready = false;
                var watch = Stopwatch.StartNew();
                while (!ready)
                {
                    if (watch.Elapsed > TimeSpan.FromSeconds(5)) throw new TimeoutException("等待触发页执行：" + order);
                    await Task.Delay(10);
                    await world.RunOnMainLoop(() => ready = world.Time > started &&
                        !world.Players.Single().ActionList.Any(a => a.Type == DelayedType.NPC && !a.FlaggedToRemove));
                }
                await world.RunOnMainLoop(() =>
                {
                    var flags = world.Players.Single().Info.Flags;
                    if (flags[709]) throw new InvalidOperationException("误入原来的同名页");
                    Console.WriteLine(string.Concat(flags[701..709].Select(b => b ? '1' : '0')));
                });
            }
            return 0;
        }
        finally { world.Stop(); }
    }
}
