using System.Diagnostics;
using System.Text;
using GomImportCheck.Import;
using Regression;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace GomImportCheck.Tests;

internal static class EquipmentSyntaxTests
{
    public static void EtAccessory(Action<string, bool, string> check)
    {
        using var engine = new Engine();
        var legacy = new Rewriter(engine, []);
        var et = new Rewriter(engine, [], etItemAttributes: true);
        Check(et, "MUL <$STR(N$样例数)> <$STR(N$比例)>", "MUL N$样例数 <$STR(N$样例数)> <$STR(N$比例)>", false);
        Check(et, "MUL N$样例数 2", "MUL N$样例数 <$STR(N$样例数)> 2", false);
        Check(et, "MUL <$STR(S$样例文)> 2", null, false);
        Check(legacy, "MUL <$STR(N$样例数)> 2", null, false);
        Check(et, "CHECKLUCKPOINT > 9", "CHECKLUCKYPOINT > 9", true);
        Check(et, "CHECKLUCKPOINT = 9", "CHECKLUCKYPOINT = 9", true);
        Check(et, "CHECKLUCKPOINT < 9", "CHECKLUCKYPOINT < 9", true);
        Check(et, "CHECKLUCKPOINT 9", null, true);
        Check(et, "CHECKLUCKPOINT > 1001", null, true);
        Check(legacy, "CHECKLUCKPOINT > 9", null, true);
        Check(et, "CHECKITEMSTATE 2 5", "CHECKITEMSTATE 照明物 KEEPONDEATH", true);
        Check(et, "CHECKITEMSTATE -1 5", null, true);
        Check(et, "CHECKITEMSTATE 2 6", null, true);
        Check(et, "SETITEMSTATE 2 5 1", null, false);
        Check(legacy, "CHECKITEMSTATE 2 5", null, true);
        Check(et, "CHECKITEMADDVALUE 3 1 > 4", "CHECKITEMADDVALUE 项链 魔御 > 4", true);
        Check(et, "CHANGEITEMADDVALUE 3 1 + 2", "CHANGEITEMADDVALUE 项链 魔御 + 2", false);
        Check(et, "CHECKITEMADDVALUE -1 1 = 2", "CHECKITEMADDVALUE -1 魔御 = 2", true, "项链");
        Check(et, "CHECKITEMADDVALUE -1 1 = 2", null, true);
        Check(et, "CHECKITEMADDVALUE -1 12 = 2", null, true, "项链");
        const string indexedText = "MOV S$样例列<$STR(N$序号)> <$STR(S$来源)>";
        Check(et, indexedText, "ETSETINDEXEDTEXT S$样例列 N$序号 S$来源", false);
        Check(legacy, indexedText, null, false);
        var scheduled = et.Line(indexedText, false, robot: true);
        check("定时脚本拒绝按行写个人文字", scheduled.Outcome == Outcome.No, scheduled.Note);
        Check(et, indexedText.Replace("N$序号", "S$序号", StringComparison.Ordinal), null, false);
        Check(et, indexedText.Replace("S$来源", "N$来源", StringComparison.Ordinal), null, false);
        Check(et, "CHANGEITEMADDVALUE 2 2 + 1", null, false);
        Check(legacy, "CHECKITEMADDVALUE 3 1 > 4", null, true);
        Check(et, "SETSHOWITEMMSG 0", "; SETSHOWITEMMSG 0（缺少指定穿戴物时默认不弹窗）", false);
        Check(et, "SETSHOWITEMMSG 1", null, false);
        Check(et, "SETSHOWITEMMSG 0 1", null, false);
        Check(legacy, "SETSHOWITEMMSG 0", null, false);
        const string storage = "SETSTORAGEOPEN 20130801 20130802 20130803 20130804 2 20130806 20130807 20130808 1 20130810";
        Check(et, storage, "SETSTORAGEOPEN 2 1", false);
        Check(legacy, storage, null, false);
        Check(et, storage.Replace(" 2 ", " 3 ", StringComparison.Ordinal), null, false);
        Check(et, storage.Replace(" 1 ", " 0 ", StringComparison.Ordinal), null, false);
        Check(et, storage.Replace("20130801", "20200101", StringComparison.Ordinal), null, false);

        void Check(Rewriter rewriter, string original, string? wanted, bool condition, string? boxType = null)
        {
            var rewritten = rewriter.Line(original, condition, boxType: boxType);
            bool passed = wanted == null ? rewritten.Outcome == Outcome.No :
                rewritten.Outcome == Outcome.Auto && rewritten.Lines.SequenceEqual([wanted]);
            check(original, passed, rewritten.Note);
        }
    }

    public static void Run(string work, Action<string, bool, string> check)
    {
        using (var engine = new Engine())
        {
            var rewriter = new Rewriter(engine, []);
            void Rule(string original, string? expected, bool condition = false)
            {
                var result = rewriter.Line(original, condition);
                check(original, expected == null ? result.Outcome == Outcome.No && result.Lines.Count == 0 :
                    result.Outcome == Outcome.Auto && result.Lines.SequenceEqual([expected]),
                    $"{result.Outcome} {string.Join(" / ", result.Lines)} {result.Note}");
            }

            foreach (var (id, name) in new[] { (6, "攻击速度"), (7, "强度") })
            {
                Rule($"CHANGEITEMADDVALUE 1 {id} + 2", $"CHANGEITEMADDVALUE 武器 {name} + 2");
                Rule($"CHECKITEMADDVALUE 1 {id} = 2", $"CHECKITEMADDVALUE 武器 {name} = 2", true);
                Rule($"NOT CHECKITEMADDVALUE 1 {id} < 1", $"NOT CHECKITEMADDVALUE 武器 {name} < 1", true);
                Rule($"GETITEMADDVALUE 1 {id} <$STR(M10)>", $"GETITEMADDVALUE 武器 {name} U4010");
                Rule($"CHANGEITEMADDVALUE 0 {id} + 2", null);
                Rule($"CHECKITEMADDVALUE -1 {id} = 1", null, true);
            }
            Rule("CHANGEITEMADDVALUE 1 0 + 5", "CHANGEITEMADDVALUE 武器 攻击 + 5");
            Rule("CHECKITEMADDVALUE 1 0 < <$LEVEL>", "CHECKITEMADDVALUE 武器 攻击 < <$LEVEL>", true);
            Rule("CHANGEITEMADDVALUE 1 0 + <$STR(N$加点)>", "CHANGEITEMADDVALUE 武器 攻击 + <$STR(N$加点)>");
            Rule("CHANGEITEMADDVALUE 1 6 + <$USERNAME>", null);
            Rule("CHECKITEMADDVALUE 0 0 > 5", "CHECKITEMADDVALUE 衣服 防御 > 5", true);
            Rule("CHECKITEMADDVALUE 1 0 != 2", "CHECKITEMADDVALUE 武器 攻击 != 2", true);
            Rule("!CHECKITEMADDVALUE 盔甲 0 <> 2", "NOT CHECKITEMADDVALUE 衣服 防御 <> 2", true);
            Rule("CHANGEITEMADDVALUE 盔甲 1 + 3", "CHANGEITEMADDVALUE 衣服 魔御 + 3");
            Rule("GETITEMADDVALUE 盔甲 2 N3", "GETITEMADDVALUE 衣服 攻击 U5003");
            Rule("CHECKITEMADDVALUE 1 0 !== 2", null, true);
            Rule("CHECKITEMADDVALUE 1 0 != <$STR(S1)>", null, true);
            Rule("CHECKITEMADDVALUE -1 2 <> 2", null, true);
            Rule("CHECKITEMADDVALUE 首饰 2 = 2", null, true);
            Rule("GETITEMADDVALUE 1 0 M10", "GETITEMADDVALUE 武器 攻击 U4010");
            Rule("GETITEMADDVALUE 1 0 <$STR(N$上次)>", "GETITEMADDVALUE 武器 攻击 N$上次");
            Rule("GETITEMADDVALUE 1 6 <$STR(U10000)>", null);
            Rule("GETITEMADDVALUE 1 6 <$STR(N1)>尾", null);
            Rule("GETITEMADDVALUE 1 7 <$STR(S1)>", null);
            Rule("CHECKITEMADDVALUE -1 2 = 1", null, true);
            Rule("CHANGEITEMADDVALUE -1 2 = 1", null);
            Rule("CHECKITEMADDVALUE 3 0 = 2", null, true);
            Rule("CHANGEITEMADDVALUE 1 4 + 2", null);
            Rule("CHANGEITEMADDVALUE 1 6 + 2 3", null);
            Rule("CHECKITEMADDVALUE 1 6 = 2 3", null, true);
            Rule("CHANGEITEMADDVALUE 1 <$STR(N1)> = 2", null);
            Rule("TAKEONITEM 样例刀 1", "TAKEONITEM 样例刀 武器");
            Rule("TAKEONITEM 样例帽 13", "TAKEONITEM 样例帽 斗笠");
            Rule("TAKEONITEM 样例盾 16", "TAKEONITEM 样例盾 盾牌");
            Rule("TAKEONITEM 样例刀 <$STR(N1)>", "TAKEON 样例刀 <$STR(U5001)>");
            Rule("TAKEONITEM 123 <$STR(N1)>", null);
            Rule("TAKEONITEM 样例刀 <$STR(S1)>", null);
            Rule("TAKEONITEM 样例刀 -1", null);
            Rule("TAKEONITEM 样例刀 14", null);
            Rule("TAKEONITEM 样例刀 %A1", null);
            Rule("TAKEONITEM 样例刀 \"1\"", "TAKEONITEM 样例刀 武器");
            Rule("TAKEONITEM 样例刀 \"14\"", null);
            Rule("TAKEONITEM 样例刀 9999999999999", null);
            Rule("TAKEONITEM 样例刀 1 2", null);
            Rule("CHECKITEMADDVALUE 1 6 = 2.5", null, true);
            Rule("CHANGEITEMADDVALUE 1 7 + 2147483648", null);
            Rule("CHANGEITEMADDVALUE 1 6 = RANDOM(2,3)", "CHANGEITEMADDVALUE 武器 攻击速度 = RANDOM(2,3)");
            Rule("CHANGEITEMADDVALUE 1 6 + <$STR(N1)>", "CHANGEITEMADDVALUE 武器 攻击速度 + <$STR(U5001)>");
            Rule("CHECKITEMADDVALUE 1 7 = <$STR(S1)>", null, true);
            Rule("GETITEMADDVALUE 1 6 HUMAN 上次", "GETITEMADDVALUE 武器 攻击速度 HUMAN 上次");
            Rule("GETITEMADDVALUE 1 6 <$STR(N1)> <$STR(N2)>", null);
            Rule("CHANGEITEMADDVALUE -1 6 + 1", null);
            Rule("CHANGEITEMADDVALUE 1 6 + RANDOM(2,9999999999999)", null);
            Rule("TAKEONITEM 样例刀 99", null);
            Rule("ADDSKILL thunderbolt 2", "GIVESKILL ThunderBolt 2");
            Rule("ADDSKILL \"雷电术\" 3", "GIVESKILL ThunderBolt 3");
            Rule("ADDSKILL FireBall", "GIVESKILL FireBall 0");
            Rule("ADDSKILL 不存在的技能 1", null);
            Rule("ADDSKILL \"雷电术 1", null);
            Rule("ADDSKILL 雷电术 4", null);
            Rule("ADDSKILL 雷电术 -1", null);
            Rule("ADDSKILL 雷电术 1 2", null);
        }

        string version = ImportSamples.Version(Path.Combine(work, "装备写法样例"));
        string file = Path.Combine(version, "Mir200", "Envir", "Market_Def", "样例店-3.txt");
        var cases = new (string SetUp, string Condition, string Action, string? Stat)[]
        {
            ("CLEARLINKITEM", "CHECKOKITEMTYPE 武器", "", "道术"),
            ("CLEARLINKITEM", "CHECKOKITEMTYPE 盔甲", "", "攻击"),
            ("SETUPGRADEITEM 0", "CHECKOKITEMTYPE 衣服", "", "攻击"),
            ("CLEARLINKITEM", "CHECKOKITEMTYPE 头盔", "", "攻击"),
            ("CLEARLINKITEM", "CHECKOKITEMTYPE 项链", "", "攻击"),
            ("SETUPGRADEITEM 0", "CHECKOKITEMTYPE 手镯", "", "攻击"),
            ("CLEARLINKITEM", "CHECKOKITEMTYPE 戒指", "", "攻击"),
            ("CLEARLINKITEM", "CHECKOKITEMTYPE 首饰", "", "攻击"),
            ("CLEARLINKITEM", "CHECKOKITEMTYPE 首饰\n#OR\nLEVEL > 1", "", null),
            ("CLEARLINKITEM", "CHECKOKITEMTYPE 首饰", "[@另页]\n#ACT", "攻击"),
            ("CLEARLINKITEM", "CHECKOKITEMTYPE 首饰", "SETUPGRADEITEM 1", "攻击"),
            ("SETUPGRADEITEM 2", "CHECKOKITEMTYPE 戒指", "", null),
            ("CLEARLINKITEM", "NOT CHECKOKITEMTYPE 项链", "", null),
            ("LINKGIVEITEM", "CHECKOKITEMTYPE 武器", "", null),
            ("SETUPGRADEITEM 1", "CHECKOKITEMTYPE 武器", "", null),
            ("CLEARLINKITEM", "NOT CHECKOKITEMTYPE 武器", "", null),
            ("CLEARLINKITEM", "CHECKOKITEMTYPE 防具", "", null),
            ("CLEARLINKITEM", "CHECKOKITEMTYPE 武器\n#OR\nLEVEL > 1", "", null),
            ("CLEARLINKITEM", "CHECKOKITEMTYPE 武器", "SETUPGRADEITEM 1", "道术"),
            ("CLEARLINKITEM", "CHECKOKITEMTYPE 武器", "#ELSEACT", "道术"),
            ("CLEARLINKITEM", "CHECKOKITEMTYPE 武器", "LINKGIVEITEM", "道术")
        };
        var rows = new List<string>();
        var expected = new List<(int Line, string? Text)>();
        for (int i = 0; i < cases.Length; i++)
        {
            var (setup, condition, action, stat) = cases[i];
            rows.AddRange([i == 0 ? "[@main]" : $"[@检测{i}]", "#ACT", setup, "#IF", .. condition.Split('\n'), "CHECKITEMADDVALUE -1 2 < 3"]);
            expected.Add((rows.Count, stat == null ? null : $"CHECKITEMADDVALUE -1 {stat} < 3"));
            rows.Add("#ACT");
            if (action.Length != 0) { rows.AddRange(action.Split('\n')); stat = null; }
            rows.Add("CHANGEITEMADDVALUE -1 2 + 1");
            expected.Add((rows.Count, stat == null ? null : $"CHANGEITEMADDVALUE -1 {stat} + 1"));
            rows.Add("GETITEMADDVALUE -1 2 <$STR(M10)>");
            expected.Add((rows.Count, stat == null ? null : $"GETITEMADDVALUE -1 {stat} U4010"));
        }
        rows.AddRange(["[@首饰比较]", "#ACT", "CLEARLINKITEM", "#IF", "CHECKOKITEMTYPE 首饰"]);
        rows.Add("NOT CHECKITEMADDVALUE -1 3 != 1");
        expected.Add((rows.Count, "NOT CHECKITEMADDVALUE -1 魔法 != 1"));
        rows.Add("!CHECKITEMADDVALUE -1 4 <> 2");
        expected.Add((rows.Count, "NOT CHECKITEMADDVALUE -1 道术 <> 2"));
        rows.Add("#ACT");
        rows.Add("CHANGEITEMADDVALUE -1 3 + 1");
        expected.Add((rows.Count, "CHANGEITEMADDVALUE -1 魔法 + 1"));
        foreach (int index in new[] { 0, 1, 5 })
        {
            rows.AddRange([$"[@待核{index}]", "#ACT", "CLEARLINKITEM", "#IF", "CHECKOKITEMTYPE 首饰",
                $"CHECKITEMADDVALUE -1 {index} < 2"]);
            expected.Add((rows.Count, null));
            rows.AddRange(["#ACT", $"CHANGEITEMADDVALUE -1 {index} + 1"]);
            expected.Add((rows.Count, null));
        }
        File.WriteAllLines(file, rows, Samples.Gbk);
        byte[] original = File.ReadAllBytes(file);
        var scan = Scanner.Scan(version);
        foreach (var (number, text) in expected)
        {
            var found = scan.Findings.SingleOrDefault(f => f.File.EndsWith("样例店-3.txt") &&
                f.Line == number && f.Name.EndsWith("ITEMADDVALUE"));
            check($"物品框第 {number} 行", text == null ? found?.Outcome == Outcome.No && found.Note.Length > 0 :
                found?.Outcome == Outcome.Auto && found.After == text, $"{found?.After} {found?.Note}");
        }
        check("保留原脚本", original.SequenceEqual(File.ReadAllBytes(file)), "");
    }

    // 同名两把武器分别穿上、放框，断开后重读存档，比对编号、属性和实际收支。
    public static async Task Play(string work, (string File, string[] Args) self, Action<string, bool, string> check)
    {
        string version = ImportSamples.Version(Path.Combine(work, "装备试走"));
        string file = Path.Combine(version, "Mir200", "Envir", "Market_Def", "样例店-3.txt");
        File.WriteAllText(file, """
            [@main]
            #SAY
            <试装备/@Test>
            [@Test]
            #ACT
            GIVE 样例匕首 1
            MOV N2 1
            MOV $(N1) $(N2)
            TAKEONITEM 样例匕首 <$STR(N1)>
            CHANGEITEMADDVALUE 1 6 = 2
            CHANGEITEMADDVALUE 1 7 = 3
            GETITEMADDVALUE 1 6 <$STR(M10)>
            ADDSKILL slaying 2
            GIVE 样例匕首 1
            #IF
            CHECKITEMADDVALUE 1 7 = 3
            CHECKITEMADDVALUE 1 7 != 2
            CHECKITEMADDVALUE 1 6 < <$LEVEL>
            #ACT
            OPENITEMBOX @Placed 分开验收 选择另一件
            [@Placed]
            #ACT
            CLEARLINKITEM
            #IF
            CHECKOKITEMTYPE 武器
            NOT CHECKITEMADDVALUE -1 2 <> 0
            CHECKITEMADDVALUE -1 2 < 10
            #ACT
            CHANGEITEMADDVALUE -1 2 = 4
            GETITEMADDVALUE -1 2 <$STR(M11)>
            SENDMSG 6 QA-BOX-<$STR(M10)>-<$STR(M11)>
            """, Samples.Gbk);
        string target = ImportSamples.Server(Path.Combine(work, "装备底板"));
        var moved = Importer.Run(new() { Version = version, Server = target, Output = Path.Combine(work, "装备输出"), Trial = false });
        var issues = moved.Scan.Findings.Where(f => f.File.EndsWith("样例店-3.txt") && f.Outcome == Outcome.No).ToList();
        check("装备菜单按行转换", issues.Count == 0 && moved.TestServer.Length != 0, string.Join("、", issues.Select(f => $"{f.Line} {f.Note}")));
        if (issues.Count != 0 || moved.TestServer.Length == 0) return;

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(70));
        var token = timeout.Token;
        ulong worn = 0, boxed = 0;
        uint gold = 0, credit = 0;
        long count = 0;
        foreach (bool restore in new[] { false, true })
        {
            var info = new ProcessStartInfo(self.File)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = moved.TestServer,
                RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8
            };
            foreach (string arg in self.Args.Append("--旧装备试开")) info.ArgumentList.Add(arg);
            using var host = Process.Start(info)!;
            try
            {
                string? ready = await host.StandardOutput.ReadLineAsync(token);
                if (!int.TryParse(ready, out int port)) throw new InvalidOperationException("装备试开失败 " + ready);
                using var bot = new Bot();
                if (!restore)
                {
                    await LabPorts.Connect(bot, port, token);
                    await bot.Enter("GearTrial", Guid.NewGuid().ToString("N")[..12], "装备验收", true, token);
                    await bot.Until(() => bot.Npcs.Values.Any(n => n.Name.Contains("样例掌柜")), token);
                    await Walk.WaitForLogin(bot, token);
                    uint npc = bot.Npcs.Values.First(n => n.Name.Contains("样例掌柜")).ObjectID;
                    gold = bot.Gold;
                    credit = bot.Credit;
                    count = bot.InitialInventory.Concat(bot.InitialEquipment).Sum(i => (long)(i?.Count ?? 0));
                    await bot.Call(npc, token);
                    await bot.Expect<S.NPCResponse>(token, p => p.Page.Any(t => t.Contains("@Test", StringComparison.OrdinalIgnoreCase)));
                    await bot.Select(npc, "@Test", token);
                    worn = (await bot.Expect<S.GainedItem>(token)).Item.UniqueID;
                    boxed = (await bot.Expect<S.GainedItem>(token)).Item.UniqueID;
                    await bot.Expect<S.ItemBox>(token, p => p.Mode == 1);
                    await bot.Send(new C.ItemBoxPut { UniqueID = boxed }, token);
                    await bot.Expect<S.ItemBox>(token, p => p.Mode == 2 && p.UniqueID == boxed);
                    var result = await bot.Expect<S.Chat>(token, p => p.Message.Contains("QA-BOX-"));
                    check("穿戴和框内分别写回原变量", worn != 0 && boxed != 0 && worn != boxed && result.Message.Contains("QA-BOX-2-4"), result.Message);
                    check("玩家余额不变", gold == bot.Gold && credit == bot.Credit, "");
                }
                await host.StandardInput.WriteLineAsync("核对");
                string? data = await host.StandardOutput.ReadLineAsync(token);
                string expected = $"{worn} 2 3 0 {boxed} 0 0 4 2 {count + 2} {gold} {credit}";
                check(restore ? "重读存档逐项一致" : "服务端核对两件实例、属性、技能、总量和余额", data == expected, $"得到 {data}，预期 {expected}");
            }
            finally
            {
                host.StandardInput.Close();
                if (!host.WaitForExit(10000)) { host.Kill(); await host.WaitForExitAsync(); }
                check("装备试开正常退出", host.ExitCode == 0, host.ExitCode.ToString());
            }
        }
    }

    public static int Host()
    {
        string[] parts = Path.GetRelativePath(Path.GetTempPath(), Environment.CurrentDirectory).Split(Path.DirectorySeparatorChar);
        if (parts is not [var folder, "装备输出", "测试服"] ||
            !folder.StartsWith("GomImportCheckTests_", StringComparison.Ordinal) || !File.Exists("Server.MirDB")) return 2;
        Console.OutputEncoding = new UTF8Encoding(false);
        var world = Envir.Main;
        try
        {
            var start = TrialStart.Load(0, out var endpoint, true);
            if (!start.Started) throw new InvalidOperationException(string.Join("、", start.Problems.Take(3)));
            Console.WriteLine(endpoint.Port);
            if (Console.ReadLine() != "核对") return 2;
            world.RunOnMainLoop(() =>
            {
                var account = world.AccountList.Single(a => a.Characters.Any(c => c.Name == "装备验收"));
                var role = account.Characters.Single(c => c.Name == "装备验收");
                var worn = role.Equipment[(int)EquipmentSlot.Weapon];
                var boxed = role.Inventory.FirstOrDefault(i => i != null && i.ItemIndex == worn?.ItemIndex);
                static string Stats(UserItem? item) => item == null ? "空" :
                    $"{item.UniqueID} {item.AddedStats[Stat.AttackSpeed]} {item.AddedStats[Stat.Strong]} {item.AddedStats[Stat.MaxSC]}";
                long count = role.Inventory.Concat(role.Equipment).Sum(i => (long)(i?.Count ?? 0));
                var skill = role.Magics.SingleOrDefault(m => m.Spell == Spell.Slaying);
                Console.WriteLine($"{Stats(worn)} {Stats(boxed)} {skill?.Level} {count} {account.Gold} {account.Credit}");
            }).GetAwaiter().GetResult();
            Console.ReadLine();
            return 0;
        }
        finally { world.Stop(); }
    }
}
