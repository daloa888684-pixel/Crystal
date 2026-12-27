using System.Drawing;
using System.Reflection;
using Server.MirNetwork;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(276, "脚本加载、重载和数据读回")]
    public static async Task<string> ScriptLoading(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, evidence);
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "script-load");
        using (var first = await Join(1, port, true, token))
        using (var second = await Join(2, port, true, token))
        {
            await lab.RequestConfiguration(port, "check-pages", "QA-PAGES-OK", token);
            await Task.WhenAll(first.Ping(token), second.Ping(token));
        }
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "停服异常");
        var path = Path.Combine(evidence, "脚本装载.txt");
        var rows = File.ReadAllLines(path).ToList();
        var log = File.ReadAllLines(Path.Combine(evidence, $"server-{port}.log"));
        void Logged(string key, Func<string, bool> match) =>
            rows.Add((log.Any(match) ? "通过 " : "失败 ") + key);
        for (int i = 0; i < InvalidScriptLines.Length; i++)
        {
            string at = $"QaArgs{i}.txt｜第 3 行｜";
            Logged("参数来源 " + i, line => line.Contains("脚本报错｜") && line.Contains(at));
        }
        Logged("初次链路", l => l.Contains("QaColdB.txt｜第 3 行｜CALL") && l.Contains("QaColdA → QaColdB → QaColdA"));
        rows.Add((log.Length > 0 && !log.Any(l => l.Contains("Failed to remove MapObject") ||
            l.Contains("运行异常｜对象处理")) ? "通过 " : "失败 ") + "地图无残留");
        foreach (string entry in new[] { "QaCharge.txt｜第 3 行｜TAKEGOLD", "QaShelf.txt｜第 5 行｜[TRADE]",
            "QaLogin.txt｜第 3 行｜GTSALE", "QaChild.txt｜第 3 行｜GTSALE", "QaParent.txt｜第 3 行｜CALL",
            "00Robot.txt｜第 1 行｜[@_TIME(#,#,9,61,#)]" })
            Logged("重载错误行号 " + entry, l => l.Contains("脚本报错｜") && l.Contains(entry));
        Logged("循环链路", l => l.Contains("脚本报错｜") && (l.Contains("QaPartA → QaPartB → QaPartA") || l.Contains("QaPartB → QaPartA → QaPartB")));
        Logged("保留旧页", l => l.Contains("QaKeep") && l.Contains("保留"));
        Logged("怪物定位", l => l.Contains("QaMob.txt｜第 7 行｜") && l.Contains("怪物"));
        Logged("坐标定位", l => l.Contains("QaCoord.txt｜第 4 行｜") && l.Contains("坐标"));
        Logged("关系比较诊断", l => l.Contains("QaRelation.txt｜第 3 行｜CHECKCALC") && l.Contains("数"));
        Logged("等级诊断", l => l.Contains("QaLevel0.txt｜第 3 行｜CHANGELEVEL") && l.Contains("等级"));
        await lab.Start(port, token, "resume-node");
        using var a = await Join(1, port, false, token);
        using var b = await Join(2, port, false, token);
        rows.Add((a.EnteredLevel == 17 && b.EnteredLevel > 0 ? "通过 " : "失败 ") + "双角色重登");
        File.WriteAllLines(path, rows);
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(bad == 0 && rows.Count == 63, $"装载与数据检查 {rows.Count} 项，未通过 {bad} 项");
        return $"双角色在线与重登、脚本加载及数值实测 {rows.Count} 项通过";
    }

    private static readonly string[] InvalidScriptLines =
    [
        "GTRECALL", "GTSALE", "LOADVALUE N1 \"\" 节 键", "SAVEVALUE \"\" 节 键 7",
        "ADDNAMELIST \"\"", "CHECKNAMELIST \"\"", "CHECKCALC 1 ="
    ];

    internal static void RestartScripts(Envir world, string report)
    {
        bool fresh;
        world.Start();
        try
        {
            if (!SpinWait.SpinUntil(() => world.NetworkListening || !world.Running, TimeSpan.FromSeconds(15)) ||
                !world.NetworkListening) throw new InvalidOperationException("同进程开服未监听");
            lock (world.Connections)
                fresh = world.NPCs.Count == world.MapList.Sum(m => m.NPCs.Count) &&
                    world.Scripts.Values.All(x => x.FileName != "QaPartA") &&
                    world.Scripts.Values.Count(x => x.FileName == Settings.RobotNPCFilename) == 1;
        }
        finally { world.Stop(); }
        File.AppendAllText(Path.Combine(report, "脚本装载.txt"), (fresh ? "通过 " : "失败 ") + "同进程重新开服\n");
    }

    internal static void InspectScriptLoading(Envir world, string report)
    {
        var rows = new List<string>();
        void Test(string name, Func<bool> check)
        {
            // 模拟 M2 窗口取出显示队列，连续多次重载也要看得到后续错误。
            while (MessageQueue.Instance.MessageLog.TryDequeue(out var message)) Console.Write(message);
            try { rows.Add((check() ? "通过 " : "失败 ") + name); }
            catch (Exception ex) { rows.Add($"失败 {name} {ex.GetType().Name} {ex.Message}"); }
        }
        void Write(string key, string content) => File.WriteAllText(Path.Combine(Settings.NPCPath, key + ".txt"), content + "\n");
        NPCScript Read(string key, string content, NPCScriptType type = NPCScriptType.Normal)
        {
            Write(key, content);
            return NPCScript.GetOrAdd(0, key, type);
        }
        lock (world.Connections)
        {
            var p = world.GetCharacterInfo("QaRole001").Player;
            bool Run(string key, string content)
            {
                p.Info.Flags[184] = false;
                var script = Read(key, "[@MAIN]\n" + content);
                foreach (var part in script.NPCPages[0].SegmentList) part.Check(p);
                return p.Info.Flags[184];
            }
            string Value(string group, string name) =>
                new InIReader(Path.Combine(Settings.ValuePath, "Qa 1.ini")).ReadExisting(group, name);
            Test("数字段键", () => {
                Run("QaSave1", "#ACT\nSAVEVALUE \"Qa 1.ini\" Page1 Day1 1");
                return Value("Page1", "Day1") == "1";
            });
            Test("带空格读回", () => Run("QaSave2", "#ACT\nSAVEVALUE \"Qa 1.ini\" \"Group A\" \"Item 1\" \"hello 1\"\n" +
                "LOADVALUE S1 \"Qa 1.ini\" \"Group A\" \"Item 1\"\nSET [184] 1") &&
                p.NPCVar.Any(pair => pair.Key == "S1" && pair.Value == "hello 1") &&
                Value("Group A", "Item 1") == "hello 1");
            Test("空字符串及下一行", () => Run("QaBlank", "#ACT\nSAVEVALUE \"Qa 1.ini\" Page1 Day1 \"\"\nSET [184] 1") &&
                Value("Page1", "Day1") == "" &&
                File.ReadAllLines(Path.Combine(Settings.ValuePath, "Qa 1.ini")).Count(row => row == "Day1=") == 1);
            for (int i = 0; i < InvalidScriptLines.Length; i++)
            {
                bool condition = InvalidScriptLines[i].StartsWith("CHECK");
                string content = (condition ? "#IF\n" : "#ACT\n") + InvalidScriptLines[i] +
                    (condition ? "\n#ACT" : "") + "\nSET [184] 1";
                Test("逐行读取 " + i, () => Run("QaArgs" + i, content) == !condition);
            }
            void CompareValue(string key, string expression, bool expected) =>
                Test(key, () => Run(key, "#IF\n" + expression + "\n#ACT\nSET [184] 1") == expected);
            CompareValue("QaBig", "CHECKCALC 10000000000 < 99", false);
            CompareValue("QaDecimal", "CHECKCALC 10.25 > 2.50", true);
            CompareValue("QaRelation", "CHECKCALC book > 7", false);
            CompareValue("QaNegation", "NOT CHECKCALC apple < 7", false);
            CompareValue("QaEqual", "CHECKCALC book == book", true);
            CompareValue("QaUnequal", "CHECKCALC book != stone", true);
            CompareValue("QaLegacy", "CHECKCALC 006 = 6", true);
            int max = Math.Min(ushort.MaxValue, Settings.ExperienceList.Count);
            foreach (string change in new[] { "0", "%N882", "-2", (max + 1).ToString() })
            {
                p.Level = 16;
                p.Experience = 9;
                Test("等级保护 " + change, () => {
                    Run("QaLevel" + change.TrimStart('%'), "#ACT\nCHANGELEVEL " + change);
                    return p.Level == 16 && p.Experience == 9;
                });
            }
            Test("经验表末级", () => {
                Run("QaCap", "#ACT\nCHANGELEVEL " + max);
                return p.Level == max && p.Experience == 0;
            });
            Test("合法调整", () => {
                Run("QaNormal", "#ACT\nCHANGELEVEL 17");
                return p.Level == 17;
            });
            foreach (bool priorLogout in new[] { false, true })
            {
                Test("老角色保留 " + priorLogout, () => {
                    bool preserved = false;
                    WithRuntimeConnection(c =>
                    {
                        var old = new CharacterInfo { Index = 910, Name = "QaOldRole", Experience = 19 };
                        if (priorLogout) old.LastLogoutDate = world.Now.AddDays(-1);
                        else old.LastLoginDate = world.Now.AddDays(-1);
                        c.Stage = GameStage.Select;
                        c.Account = old.AccountInfo = new AccountInfo();
                        c.Account.Characters.Add(old);
                        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
                        typeof(MirConnection).GetMethod("StartGame", hidden)!.Invoke(c,
                            [new ClientPackets.StartGame { CharacterIndex = old.Index }]);
                        var sent = (IEnumerable<Packet>)typeof(MirConnection).GetField("_sendList", hidden)!.GetValue(c)!;
                        preserved = old.Level == 0 && old.Experience == 19 && old.Player == null &&
                            c.Stage == GameStage.Select && sent.OfType<ServerPackets.StartGame>().Any(r => r.Result == 7);
                    });
                    return preserved;
                });
            }
            Test("地图与商人分别加载", () => {
                var info = new MapInfo { Index = 89, FileName = "regression", Title = "QaMap" };
                var map = new Map(info);
                foreach (string name in new[] { "QaBrokenPage", "QaNextPage" })
                {
                    int i = info.NPCs.Count;
                    info.NPCs.Add(new NPCInfo { FileName = name, Name = name, Location = new Point(11 + i, 13),
                        Index = 800 + i, MapIndex = 89 });
                    Write(name, "[@MAIN]\n" + (i == 0 ? "#QABAD" : "#SAY\n继续"));
                }
                return map.Load() && map.NPCs.Count == 1 && map.NPCs[0].Info.FileName == "QaNextPage" &&
                    !world.NPCs.Any(n => n.Info.FileName == "QaBrokenPage") &&
                    !world.Scripts.Values.Any(s => s.FileName == "QaBrokenPage");
            });
            Test("按名与编号触发", () => {
                var model = world.GetMonsterInfo(1);
                var extra = new MonsterInfo { Index = 42001, Name = "QaEntry", Image = Monster.Hen };
                world.MonsterInfoList.Add(extra);
                var events = Read("QaMob", $"[@_SPAWN({model.Name})]\n#ACT\nSAVEVALUE \"Qa 1.ini\" Mob State 7\n" +
                    "[@_DIE(42001)]\n#SAY\nOK\n[@_DIE(QaMissing)]\n#SAY\nNo", NPCScriptType.AutoMonster);
                events.Call(MonsterObject.GetMonster(model), "[@_SPAWN(1)]");
                return Value("Mob", "State") == "7" && model.HasSpawnScript && extra.HasDieScript &&
                    events.NPCPages.Any(x => x.Key == "[@_DIE(42001)]") && events.NPCPages.Count == 2;
            });
            Test("坐标与事件页", () => {
                var events = Read("QaCoord", "[@_MapCoord(regression,012,13)]\n#SAY\nOK\n" +
                    "[@_MapCoord(regression,40000,12)]\n#SAY\nNo", NPCScriptType.AutoPlayer);
                return events.NPCPages.Count == 1 && events.NPCPages[0].Key.Equals("[@_MapCoord(regression,12,13)]",
                    StringComparison.OrdinalIgnoreCase) && world.MapList[0].Info.ActiveCoords.Contains(new Point(12,13));
            });

            const string main = "[@MAIN]\n#SAY\n";
            var keep = Read("QaKeep", main + "原页");
            var update = Read("QaChanged", main + "原页");
            Write("QaKeep", "[@MAIN]\n#QABAD");
            Write("QaChanged", "[@MAIN]\n#SAY\n新页\n#ACT\nCALL QaAdditional");
            Write("QaAdditional", main + "新增");
            bool Says(NPCScript script, string value) =>
                script.NPCPages.SelectMany(x => x.SegmentList).Any(x => x.Say.Contains(value));
            Test("逐份重载", () => { world.ReloadNPCs(); return world.Running; });
            Test("保留可用页", () => Says(keep, "原页") && world.Scripts[keep.ScriptID] == keep);
            Test("后续更新", () => Says(update, "新页") && world.Scripts.Values.Any(x => x.FileName == "QaAdditional"));
            Test("已登记子页相互引用", () => {
                Write("QaKeep", main + "原页");
                var a = Read("QaPartA", main + "第一", NPCScriptType.Called);
                var b = Read("QaPartB", main + "第二", NPCScriptType.Called);
                Write("QaPartA", "[@MAIN]\n#ACT\nCALL QaPartB");
                Write("QaPartB", "[@MAIN]\n#ACT\nCALL QaPartA");
                world.ReloadNPCs();
                return a.NPCPages.Sum(x => x.ScriptCalls.Count) + b.NPCPages.Sum(x => x.ScriptCalls.Count) <= 1
                    && world.Scripts.Values.Count(s => s.FileName is "QaPartA" or "QaPartB") == 2;
            });
            Test("初次装载和共享子页", () => {
                Write("QaColdB", "[@MAIN]\n#ACT\nCALL QaColdA");
                var start = Read("QaColdA", "[@MAIN]\n#ACT\nCALL QaColdB", NPCScriptType.Called);
                var other = Read("QaUse", "[@MAIN]\n#ACT\nCALL QaColdB");
                int id = start.NPCPages[0].ScriptCalls.Single();
                return other.NPCPages[0].ScriptCalls.Single() == id &&
                    NPCScript.Get(id).NPCPages[0].ScriptCalls.Count == 0;
            });
            Test("重载前后定时页面", () => {
                const string schedule = "[@_TIME(#,#,#,15,#)]";
                var robot = world.RobotNPC;
                Write(robot.FileName, schedule + "\n#SAY\n定时");
                robot.Load();
                var timers = (System.Collections.IList)typeof(Robot).GetField("Robots",
                    BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
                object original = timers[0]!;
                Write(robot.FileName, schedule + "\n#QABAD");
                world.ReloadNPCs();
                bool kept = timers.Count == 1 && timers[0] == original && Says(robot, "定时");
                Write(robot.FileName, schedule + "\n#SAY\n更新");
                world.ReloadNPCs();
                return kept && timers.Count == 1 && timers[0] != original && Says(robot, "更新");
            });
            Test("解析中止与独立段", () => {
                p.Info.Flags[185] = false;
                bool next = Run("QaCharge", "#ACT\nTAKEGOLD %ARG(9999999999)\nSET [184] 1\n#IF\n#ACT\nSET [185] 1");
                return !next && p.Info.Flags[185];
            });
            Test("商品与页面同时保留", () => {
                var shop = Read("QaShelf", main + "原商店\n[TRADE]\nRegressionPotion 3");
                Write("QaShelf", main + "待验商店\n[TRADE]\nQaMissing 4");
                try { shop.Load(); }
                catch (InvalidDataException) { return Says(shop, "原商店") && shop.Goods.Single().Count == 3; }
                return false;
            });
            Test("登录页单独重读", () => {
                var login = Read("QaLogin", "[@_LOGIN]\n#SAY\n原登录", NPCScriptType.AutoPlayer);
                Write("QaLogin", "[@_LOGIN]\n#ACT\nGTSALE");
                try { typeof(NPCScript).GetMethod("ReloadLoginPage", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(login, null); }
                catch (TargetInvocationException error) when (error.InnerException is InvalidDataException) { return Says(login, "原登录"); }
                return false;
            });
            Test("重载新增引用的登记", () => {
                var first = Read("QaReload", main + "保留");
                Write("QaReloadPart", main + "试读");
                Write("QaReload", "[@MAIN]\n#ACT\nCALL QaReloadPart\nGTSALE");
                try { first.Load(); }
                catch (InvalidDataException)
                {
                    return Says(first, "保留") && !world.Scripts.Values.Any(s => s.FileName == "QaReloadPart");
                }
                return false;
            });
            Test("重载子页参数检查", () => {
                var first = Read("QaParent", main + "保留");
                Write("QaChild", "[@MAIN]\n#ACT\nGTSALE");
                Write("QaParent", "[@MAIN]\n#ACT\nCALL QaChild");
                try { first.Load(); }
                catch (InvalidDataException) { return Says(first, "保留") && !world.Scripts.Values.Any(s => s.FileName == "QaChild"); }
                return false;
            });
            Test("定时规则验证", () => {
                var robot = world.RobotNPC;
                Write(robot.FileName, "[@_TIME(#,#,9,61,#)]\n#SAY\n新规则");
                try { robot.Load(); }
                catch (InvalidDataException) { return Says(robot, "更新"); }
                finally { Write(robot.FileName, "[@_TIME(#,#,#,15,#)]\n#SAY\n更新"); }
                return false;
            });
        }
        File.WriteAllLines(Path.Combine(report, "脚本装载.txt"), rows);
    }
}
