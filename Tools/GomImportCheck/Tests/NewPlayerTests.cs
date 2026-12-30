// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Drawing;
using System.Text;
using GomImportCheck.Import;
using Regression;
using Server.MirEnvir;
using Server.MirObjects;

namespace GomImportCheck.Tests;

internal static class NewPlayerTests
{
    private static readonly (string Name, int Mode, int Position, EquipmentSlot Slot)[] ExtraGear =
    [
        ("样例战衣", 10, 0, EquipmentSlot.Armour), ("样例战链", 19, 3, EquipmentSlot.Necklace),
        ("样例战盔", 15, 4, EquipmentSlot.Helmet), ("样例右镯", 24, 5, EquipmentSlot.BraceletR),
        ("样例左镯", 24, 6, EquipmentSlot.BraceletL), ("样例右戒", 22, 7, EquipmentSlot.RingR),
        ("样例左戒", 22, 8, EquipmentSlot.RingL), ("样例战带", 54, 10, EquipmentSlot.Belt),
        ("样例战靴", 52, 11, EquipmentSlot.Boots)
    ];

    private static readonly Spell[] StarterSkills = [Spell.Fencing, Spell.Slaying, Spell.Thrusting, Spell.HalfMoon, Spell.FlamingSword];

    public static async Task Run(string work, (string File, string[] Arguments) self, Action<string, bool, string> check)
    {
        void Test(string what, bool ok, string detail = "") => check("接待：" + what, ok, detail);
        using (var engine = new Engine())
        {
            var rewrite = new Rewriter(engine, ["3", "0", "N0"]);
            foreach (string line in new[] { "ISDUMMY", "NOT ISDUMMY", "!isdummy" })
                Test("判断 " + line, rewrite.Line(line, true, false).Outcome != Outcome.No);
            Test("不接受多余参数", rewrite.Line("NOT ISDUMMY 1", true, false).Outcome == Outcome.No);
            Test("不是发放指令", rewrite.Line("ISDUMMY", false, false).Outcome == Outcome.No);
        }

        string version = ImportSamples.Version(Path.Combine(work, "接待样例"), ExtraGear.Select(g => (g.Name, g.Mode)));
        string mir = Path.Combine(version, "Mir200"), envir = Path.Combine(mir, "Envir");
        void Put(string name, string text) => File.WriteAllText(Path.Combine(envir, name), text, Samples.Gbk);
        const string global = "MapQuest_def/QManage.txt";
        const string starts = "3 30 30 0 5\n0 20 20 0 3\nN0 8 8 0 2\n3 20 20 0 3\nK01 5 6 0 2\n3 15 15 0 2\n0 29 31 0 3\n";
        Put("StartPoint.txt", starts);
        File.WriteAllBytes(Path.Combine(mir, "Map", "3.map"), ImportSamples.Map(256, 272));
        File.WriteAllText(Path.Combine(mir, "!Setup.txt"), "[Setup]\nHomeMap=3\nHomeX=31\nHomeY=30\n", Samples.Gbk);
        const string first = "[@Login]\n#IF\nNOT ISDUMMY\nISNEWHUMAN\n#ACT\n";
        const string desk = "MAPMOVE N0 8 8";
        Put(global, first + desk);
        var probe = Scanner.Scan(version);
        Test("首登唯一目的地优先于回城", probe.Checks.Applied is { Map: "N0", X: 8, Y: 8 } &&
            probe.Checks.Choices.Count == 7 && probe.Output["导入用/MapInfo.txt"].Split("SAFEZONE(").Length == 7);
        Put(global, first + desk + "\nMAPMOVE 0 20 20");
        Test("首登去向有冲突时保留选择", Scanner.Scan(version).Checks.NeedsStartChoice);
        Put(global, "[@Login]\n#IF\nNOT ISDUMMY\n#ACT\n" + desk);
        Test("普通玩家传送不等于新人点", Scanner.Scan(version).Checks.Applied?.Map == "3");
        File.AppendAllText(Path.Combine(envir, "Merchant.txt"), "接引 n0 9 8 新人接待 0 12 0\n", Samples.Gbk);
        Put("Market_Def/接引-N0.txt", "[@main]\n#SAY\n欢迎。\n");
        Test("登录分流与接待员对应", Scanner.Scan(version).Checks.Applied?.Map == "N0");
        Put(global, "[@Login]\n#IF\nISDUMMY\n#ACT\n" + desk);
        Test("不取假人专用落点", Scanner.Scan(version).Checks.Applied?.Map == "3");
        Put(global, first + "CHECKQAUNKNOWN 1\n" + desk);
        Test("不取停用动作的目的地", Scanner.Scan(version).Checks.Applied?.Map == "3");

        string wear = string.Join("\n", ExtraGear.Select(g => $"GIVE {g.Name} 1\nTAKEONITEM {g.Name} {g.Position}"));
        string login = $$"""
            [@Login]
            #IF
            ISDUMMY
            #ACT
            SET [821] 1
            #ELSEACT
            SET [822] 1
            #IF
            ISNEWHUMAN
            NOT ISDUMMY
            #ACT
            GIVE 样例匕首 1
            TAKEONITEM 样例匕首 1
            {{wear}}
            ADDSKILL 基本剑术 1
            ADDSKILL slaying 2
            ADDSKILL 刺杀剑术 1
            ADDSKILL 半月弯刀 1
            ADDSKILL 烈火剑法 1
            CONFERTITLE 1
            SET [823] 1
            MAPMOVE N0 8 8
            #IF
            NOT ISDUMMY
            CHECK [824] 0
            #ACT
            MAPMOVE N0 8 8
            """;
        Put(global, login);
        Put("Market_Def/QFunction-0.txt", """
            [@PickUpItemEx]
            #IF
            NOT ISDUMMY
            CHECK [825] 1
            CHECKITEM 样例药 1
            #ACT
            TAKE 样例药 1
            GIVEGOLD 3
            SET [826] 1
            """);
        string target = ImportSamples.Server(Path.Combine(work, "接待底板"));
        var choice = probe.Checks.Choices.FirstOrDefault(c => c.Map == "0" && c.X == 20);
        var manual = Importer.Run(new() { Version = version, Server = target, Output = Path.Combine(work, "手选"), SelectedStart = choice });
        Test("点选优先且可改选", choice != null && manual.Checks.Applied == choice);
        var moved = Importer.Run(new() { Version = version, Server = target, Output = Path.Combine(work, "接待输出"), Trial = false });
        ImportReport.Write(moved);
        string server = moved.TestServer;
        Test("报告指出选用依据", moved.Checks.Applied?.Map == "N0" && File.ReadAllText(moved.Report).Contains("登录分流"));
        Test("未改动旧表", File.ReadAllText(Path.Combine(envir, global), Samples.Gbk) == login &&
            File.ReadAllText(Path.Combine(envir, "StartPoint.txt"), Samples.Gbk) == starts);
        string page = moved.Scan.Output["Envir/NPCs/00Default.txt"];
        bool active = page.Contains("GIVE 样例匕首") && page.Contains("TAKEONITEM 样例匕首 武器") && page.Contains("GIVESKILL Slaying") &&
            page.Contains("TAKE 样例药") && page.Contains("GIVEGOLD 3") && page.Contains("NOT ISDUMMY");
        Test("两页均启用", active, string.Join("，", moved.Scan.Findings.Where(f => f.Outcome == Outcome.No &&
            (f.File.Contains("QManage") || f.File.Contains("QFunction"))).Select(f => $"{f.Line} {f.Note}").Take(5)));
        Test("写出独立底板", server.Length != 0);
        if (!active || server.Length == 0 || moved.Checks.Applied?.Map != "N0") return;

        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        string key = Guid.NewGuid().ToString("N")[..12];
        string? original = null;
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
            foreach (string arg in self.Arguments.Append("--迎新试开")) info.ArgumentList.Add(arg);
            using var host = Process.Start(info)!;
            var token = stop.Token;
            try
            {
                string? ready = await host.StandardOutput.ReadLineAsync(token);
                if (!int.TryParse(ready, out int port)) throw new InvalidOperationException("迎新启动失败 " + ready);
                using var bot = new Bot();
                await LabPorts.Connect(bot, port, token);
                await bot.Enter("WelcomeQA", key, "迎新验收", create, token);
                async Task<string> Query(string order)
                {
                    await host.StandardInput.WriteLineAsync(order);
                    return await host.StandardOutput.ReadLineAsync(token) ?? throw new InvalidOperationException("没有读到接待记录");
                }
                string state = await Query("核对");
                var values = state.Split('|');
                Test("真人标记、七处安全区和接待点", values[0] == "011" && values[1] == "N0" && values[2] == "7,1", state);
                Test("唯一武器、穿戴和技能", values[3] == "1,样例匕首,2" && values[4] != "0", state);
                Test("原尺寸地图正常载入", values[7] == "256,272", state);
                Test("十件穿戴、五招和一个称号", values[8] == "9,5,True", state);
                if (create)
                {
                    string picked = await Query("回收");
                    var after = picked.Split('|');
                    Test("拾取回收只结一次", after[6] == values[6] && uint.Parse(after[5]) == uint.Parse(values[5]) + 3, picked);
                    original = picked;
                    Test("离开接待点", (await Query("离开")).Split('|')[1] == "3");
                }
                else Test("重开未登记回接待，武器编号、技能、钱和药都一致", state == original, state);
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

    // 只在本测试新建的试搬目录里运行，真实角色登录、传送、拾取及存取均经过引擎。
    public static async Task<int> Host()
    {
        var pieces = Path.GetRelativePath(Path.GetTempPath(), Environment.CurrentDirectory).Split(Path.DirectorySeparatorChar);
        if (pieces is not [var folder, "接待输出", "测试服"] ||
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
                    if (order == "回收")
                    {
                        player.Info.Flags[825] = true;
                        var item = new ItemObject(player, world.CreateFreshItem(world.GetItemInfo("样例药")!), player.CurrentLocation);
                        player.CurrentMap.AddObject(item);
                        item.Spawned();
                        player.PickUp();
                    }
                    if (order == "离开" && !player.Teleport(world.GetMapByNameAndInstance("3"), new Point(30, 30)))
                        throw new InvalidOperationException("接待样例不能换图");
                });
                var watch = Stopwatch.StartNew();
                bool ready = false;
                while (!ready && watch.Elapsed < TimeSpan.FromSeconds(6))
                {
                    await Task.Delay(10);
                    await world.RunOnMainLoop(() =>
                    {
                        var player = world.Players.Single();
                        ready = world.Time > started && !player.ActionList.Any(a => a.Type == DelayedType.NPC && !a.FlaggedToRemove) &&
                            (order != "回收" || player.Info.Flags[826]);
                    });
                }
                await world.RunOnMainLoop(() =>
                {
                    var player = world.Players.Single();
                    var info = player.Info;
                    var zones = world.MapInfoList.SelectMany(m => m.SafeZones).ToList();
                    var sword = info.Equipment[(int)EquipmentSlot.Weapon];
                    var spell = info.Magics.SingleOrDefault(m => m.Spell == Spell.Slaying);
                    int total = info.Equipment.Concat(info.Inventory).Where(i => i?.Info.Name == "样例匕首").Sum(i => (int)i.Count);
                    int potions = info.Inventory.Where(i => i?.Info.Name == "样例药").Sum(i => (int)i.Count);
                    string flags = string.Concat(info.Flags[821..824].Select(f => f ? '1' : '0'));
                    var land = world.GetMapByNameAndInstance("3");
                    int worn = ExtraGear.Count(g => info.Equipment[(int)g.Slot]?.Info.Name == g.Name &&
                        info.Inventory.All(i => i?.Info.Name != g.Name));
                    int learned = StarterSkills.Count(id => info.Magics.Count(m => m.Spell == id) == 1);
                    string ids = string.Join(",", ExtraGear.Select(g => info.Equipment[(int)g.Slot]?.UniqueID ?? 0));
                    Console.WriteLine($"{flags}|{player.CurrentMap.Info.FileName}|{zones.Count},{zones.Count(z => z.StartPoint)}|" +
                        $"{total},{sword?.Info.Name},{spell?.Level}|{sword?.UniqueID ?? 0}|{player.Account.Gold}|{potions}|{land.Width},{land.Height}|" +
                        $"{worn},{learned},{player.HasLook(0, 1)}|{ids}");
                });
            }
            return 0;
        }
        finally { world.Stop(); }
    }
}
