using System.Diagnostics;
using System.Drawing;
using System.Text;
using GomImportCheck.Import;
using Regression;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace GomImportCheck.Tests;

internal static class MapQuestTests
{
    public static async Task Run(string work, (string File, string[] Arguments) self, Action<string, bool, string> check)
    {
        void Test(string what, bool ok, string detail = "") => check("地图任务：" + what, ok, detail);
        string version = ImportSamples.Version(Path.Combine(work, "地图任务版本"));
        string monsters = Path.Combine(version, "Mud2", "DB", "Monster.csv");
        string roster = File.ReadAllText(monsters, Samples.Gbk);
        string example = roster.Split('\n').Single(line => line.StartsWith("样例鸡,", StringComparison.Ordinal)).TrimEnd();
        File.WriteAllText(monsters, roster.TrimEnd() + "\r\n" + example.Replace("样例鸡,", "【样例】·鸡,") + "\r\n", Samples.Gbk);
        string envir = Path.Combine(version, "Mir200", "Envir");
        void Put(string file, string text) => File.WriteAllText(Path.Combine(envir, file), text, Samples.Gbk);
        string Global(ScanResult r) => r.Output.GetValueOrDefault("Envir/NPCs/00Default.txt", "");
        Put("MapQuest_def/QManage.txt", "[@_MapEnter(0)]\n#ACT\nSET [705] 1\nBREAK\n[@_KillMob(【样例】·鸡)]\n#ACT\nSET [706] 1\nBREAK\n");
        Put("Market_Def/QFunction-0.txt", "[@GomMapQuest_1]\n#ACT\nSET [709] 1\nBREAK\n");
        const string table = "MapQuest.txt";
        string Page(int bit) => $"[@main]\n#IF\nCHECK [{bit}] 1\n#ACT\nSET [{bit + 2}] 1\n#IF\n#ACT\nSET [{bit}] 1\nBREAK\n";
        Put("MapQuest_def/入城.txt", Page(701));
        Put("MapQuest_def/5.【样例】.txt", Page(702));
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
            "0 [15] 0 * 样例药 5.【样例】", "0 [15] 0 【样例】·鸡 * 5.【样例】 其他", "0 [15] 2 * * 入城", "0 [1999] 0 * * 入城",
            "0 [A] 0 * * 入城", "0 [15] 0 * * ../入城", "0 [15] 0 * * 5..【样例】", "0 [15] 0 * * 空白", "0 [15] 0 * * 别页",
            "0 [15] 0 * * 未完", "0 [15] 0 * * 未定义", "没这张图 [15] 0 * * 入城", "0 [15] 0 没这只怪 * 5.【样例】",
            "0 [15] 0 * * QManage", "0 [15] 0 【样例】·鸡) * 5.【样例】", "0 [15] 0 * * 两页", "0 [15] 0 * * 冲突", "0 [15] 0 * * 缺物"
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
        const string rules = "; 自动任务\n0 [701] 0 * * 入城 ; 安全区\n0\t[702]\t0\t【样例】·鸡\t*\t5.【样例】.txt\n" +
            "0 [0702] 0 【样例】·鸡 * 5.【样例】\n0 [701] 1 * * 后续\n0 [702] 1 【样例】·鸡 * 统计\n";
        Put(table, rules);
        var result = Scanner.Scan(version, _ => { });
        var rows = result.Findings.Where(f => f.File == table).ToArray();
        Test("进图和杀怪两行都列出目标", rows.Length == 5 && rows.All(f => f.Outcome == Outcome.Auto) &&
            rows[0].After.Contains("MapEnter(0)") && rows[1].After.Contains("KillMob(【样例】·鸡)"), string.Join("；", rows.Select(x => x.Note)));
        Test("重复行只接一次", rows.Length == 5 && rows[2].Note.Contains("重复") && Global(result).Split("CHECK [702] 0").Length == 2);
        Test("引擎复读合成页", !result.LoadProblems.Except(before.LoadProblems).Any() && Global(result).Contains("SET [701]") &&
            Global(result).Contains("SET [702]") && Global(result).Contains("<$MONMAP>"), string.Join("；", result.LoadProblems));
        Test("原表没有改写", File.ReadAllText(Path.Combine(envir, table), Samples.Gbk) == rules);
        Put("MapQuest_def/限时掉落.txt", "[@main]\n#ACT\nTHROWITEM 0 23 26 3 样例药 2|60\n");
        Put("MapQuest_def/限制拾取.txt", "[@main]\n#ACT\nTHROWITEM 0 23 26 3 样例药 2|0 0 0\n");
        Put("MapQuest_def/立即掉落.txt", "[@main]\n#ACT\nTHROWITEM 0 23 26 3 样例药 2|0 0 1\n");
        Put(table, "0 [10] 0 * * 限时掉落\n0 [11] 0 * * 限制拾取\n0 [12] 0 * * 立即掉落\n");
        var etDrops = Scanner.Scan(version, etItemAttributes: true);
        var dropRows = etDrops.Findings.Where(f => f.File == table).ToArray();
        Test("ET 计时和限制拾取的任务保守停用", dropRows.Length == 3 &&
            dropRows.Take(2).All(f => f.Outcome == Outcome.No && f.Note.Contains("拾取规则")) &&
            dropRows[2].Outcome == Outcome.Auto && !Global(etDrops).Contains("CHECK [10]") &&
            !Global(etDrops).Contains("CHECK [11]") && Global(etDrops).Contains("CHECK [12]"));
        Put(table, rules);
        string target = ImportSamples.Server(Path.Combine(work, "任务底板"));
        string maps = File.ReadAllText(Path.Combine(envir, "MapInfo.txt"), Samples.Gbk);
        Put("MapInfo.txt", maps.Replace("NORECONNECT(N0)", "NORECONNECT(N0) NODROPUSEITEMS")
            .Replace("[3 样例土城 0]", "[3 样例土城 0] SAFE noallowuseitems(回城卷,,样例药) NOTALLOWUSEITEMS(样例药|样例神水) NOTALLOWUSEMAGIC(火球术,双龙斩，半月弯刀)")
            .Replace("[N0 样例擂台 0]", "[N0 样例擂台 0] NODROPUSEITEMS NOALLOWUSEMAGIC(流星火雨) NOALLOWUSEITEMS(缺样品) NOTALLOWUSEMAGIC(缺招式)"));
        const string manual = """{"3":{"BlockedItems":"Candle"}}""";
        File.WriteAllText(Path.Combine(target, "Configs", "MapParameters.json"), manual);
        // 保留底板时，地图 0 的原名单应原样保留，3 的旧规则不应带到新图。
        var keep = Importer.Run(new() { Version = version, Server = target, Output = Path.Combine(work, "地图限制试搬"), KeepWorld = true, Trial = true });
        string merged = keep.Edits.Where(e => e.Path == "Configs/MapRestrictions.txt")
            .Aggregate("0\t禁物品\tCandle\n3\t死亡保装备\n", (old, edit) => edit.Change(old));
        Test("只按被采用的图替换规则", merged.Contains("0\t禁物品\tCandle") && !merged.Split("\r\n").Contains("0\t死亡保装备") &&
            !merged.Contains("3\t死亡保装备") && merged.Contains("3\t整图安全"));
        Test("空名称所在行有提示，保留能确认的物品", keep.Remarks.Any(r => r.Skipped && r.Text.Contains("MapInfo.txt 第 2 行") &&
            r.Text.Contains("有效名称")) && merged.Contains("3\t禁物品\t样例药"));
        var moved = Importer.Run(new() { Version = version, Server = target, Output = Path.Combine(work, "任务输出"), Trial = false });
        string server = moved.TestServer;
        Test("搬入后保留任务和已有触发点", server.Length != 0 && File.ReadAllText(Path.Combine(server, "Envir", "NPCs", "00Default.txt")).Contains("SET [701]"));
        if (server.Length == 0) return;
        string path = Path.Combine(server, "Configs", "MapRestrictions.txt");
        var limits = File.Exists(path) ? File.ReadAllLines(path) : [];
        Test("两种物品写法合并去重", limits.Count(x => x.StartsWith("3\t禁物品\t")) == 3 &&
            limits.Contains("3\t禁物品\t回城卷") && limits.Contains("3\t禁物品\t样例药") && limits.Contains("3\t禁物品\t样例神水"));
        Test("两种禁招写法按底板技能名转换", limits.Contains("3\t禁技能\tFireBall") && limits.Contains("N0\t禁技能\tMeteorStrike"));
        Test("整图安全与死亡保护分别落到对应地图", limits.Contains("3\t整图安全") && limits.Contains("N0\t死亡保装备") && limits.Contains("0\t死亡保装备"));
        Test("缺项有文件和原始行号", new[] { "缺样品", "缺招式" }.All(name =>
            moved.Remarks.Any(x => x.Skipped && x.Text.Contains("MapInfo.txt 第 3 行") && x.Text.Contains(name)) &&
            !limits.Any(x => x.Contains(name))));
        Test("不改原设置和底板", File.ReadAllText(Path.Combine(server, "Configs", "MapParameters.json")) == manual &&
            !File.Exists(Path.Combine(target, "Configs", "MapRestrictions.txt")));
        Put("MapQuest_def/QManage.txt", "; 没有公共触发页");
        Put("Market_Def/QFunction-0.txt", "; 也没有功能页");
        var solo = Scanner.Scan(version, _ => { });
        Test("没有公共脚本时合成触发页", Global(solo).Contains("[@Main]") && Global(solo).Contains("[@_MapEnter(0)]") &&
            Global(solo).Contains("[@_KillMob(【样例】·鸡)]") && !solo.LoadProblems.Any(p => p.File == "00Default"));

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
                    await Step("图内限制", "111111");
                    await Step("禁图使用", "111");
                    await Step("进图", "10001110");
                    await Step("换图解除", "000000");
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
                if (order == "禁图使用")
                {
                    await world.RunOnMainLoop(() =>
                    {
                        var p = world.Players.Single();
                        int slot = Array.FindLastIndex(p.Info.Inventory, item => item == null);
                        var potion = world.CreateFreshItem(world.GetItemInfo("样例药"));
                        p.Info.Inventory[slot] = potion;
                        int mp = p.MP;
                        bool half = p.Info.HalfMoon;
                        var slash = new UserMagic(Spell.TwinDrakeBlade);
                        var moon = new UserMagic(Spell.HalfMoon);
                        p.Info.Magics.AddRange([slash, moon]);
                        try
                        {
                            p.UseItem(potion.UniqueID);
                            bool kept = p.Info.Inventory[slot] == potion && potion.Count == 1;
                            p.MP = 500;
                            p.SpellToggle(Spell.TwinDrakeBlade, SpellToggleState.True);
                            p.Info.HalfMoon = false;
                            p.SpellToggle(Spell.HalfMoon, SpellToggleState.True);
                            bool blocked = !p.Info.HalfMoon && !p.TwinDrakeBlade && p.MP == 500;
                            p.Info.HalfMoon = true;
                            p.SpellToggle(Spell.HalfMoon, SpellToggleState.None);
                            p.Attack(MirDirection.Up, Spell.HalfMoon);
                            bool closed = !p.Info.HalfMoon && p.MP == 500;
                            Console.WriteLine($"{(kept ? 1 : 0)}{(blocked ? 1 : 0)}{(closed ? 1 : 0)}");
                        }
                        finally
                        {
                            p.Info.Inventory[slot] = null;
                            p.Info.Magics.Remove(slash);
                            p.Info.Magics.Remove(moon);
                            p.Info.HalfMoon = half;
                            p.MP = mp;
                        }
                    });
                    continue;
                }
                if (order is "图内限制" or "换图解除")
                {
                    await world.RunOnMainLoop(() =>
                    {
                        var p = world.Players.Single();
                        bool Blocks(string name, object value) => (bool)typeof(MapParameters)
                            .GetMethod(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                            .Invoke(null, [p, value])!;
                        var here = p.CurrentMap;
                        bool Safe(Point at) => here.GetSafeZone(at) != null;
                        bool[] checks = [p.InSafeZone, Safe(new Point(1, 1)) && !Safe(new Point(-1, 0)) &&
                            p.BindLocation == new Point(30, 30) && !here.Info.NoDropPlayer && !here.Info.NoFight,
                            Blocks("BlocksItem", world.GetItemInfo("回城卷")), Blocks("BlocksItem", world.GetItemInfo("样例神水")),
                            Blocks("BlocksItem", world.GetItemInfo("Candle")), Blocks("BlocksSpell", Spell.FireBall)];
                        Console.WriteLine(string.Concat(checks.Select(b => b ? '1' : '0')));
                    });
                    continue;
                }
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
                        case "别处击杀": Enter("3"); Kill("【样例】·鸡"); break;
                        case "进图": Enter("0"); break;
                        case "再次进图": Enter("3"); Enter("0"); break;
                        case "别的怪": Kill("鹿"); break;
                        case "击杀后换图": Kill("【样例】·鸡"); Enter("3"); break;
                        case "再次击杀": Kill("【样例】·鸡"); break;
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
