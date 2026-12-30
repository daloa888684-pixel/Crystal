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
            if (action.Length != 0) { rows.Add(action); stat = null; }
            rows.Add("CHANGEITEMADDVALUE -1 2 + 1");
            expected.Add((rows.Count, stat == null ? null : $"CHANGEITEMADDVALUE -1 {stat} + 1"));
            rows.Add("GETITEMADDVALUE -1 2 <$STR(M10)>");
            expected.Add((rows.Count, stat == null ? null : $"GETITEMADDVALUE -1 {stat} U4010"));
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

        File.WriteAllText(file, """
            [@main]
            #SAY
            <ITEMBOX:0:37:40><ITEMBOX:37:37:40><ITEMBOX:50:50:40>
            <$BOXITEM[37].NAME> <确认/@Confirm>
            ; <ITEMBOX:2:0:0>
            [@ItemIntoBox37]
            #ACT
            SETUPGRADEITEM 37
            GETITEMFIELDVALUE -1 SC2 N21
            ETGETITEMFIELDVALUE 137 SC2 N22
            UPDATEBOXITEM 37
            [@ItemOutBox50]
            #ACT
            CLEARLINKITEM
            [@Confirm]
            #IF
            CHECKBOXITEMCOUNT 37 1
            #ACT
            SETUPGRADEITEM 37
            TAKE 金币 37
            SETNEWITEMVALUE -1 7 = 12
            SENDUPGRADEITEM 37
            RETURNBOXITEM 50
            """, Samples.Gbk);
        original = File.ReadAllBytes(file);
        scan = Scanner.Scan(version);
        string converted = string.Join("\n", scan.Output.Where(t => t.Key.EndsWith("样例店-3.txt")).Select(t => t.Value));
        check("低号框及坐标照旧，两个高号分开安排", converted.Contains("<ITEMBOX:0:37:40>") &&
            converted.Contains("<ITEMBOX:1:37:40>") && converted.Contains("<ITEMBOX:2:50:40>"), converted);
        check("放入、取回、读取、选择和刷新同一格", new[] { "[@ItemIntoBox1]", "[@ItemOutBox2]", "<$BOXITEM[1].NAME>",
            "CHECKBOXITEMCOUNT 1 1", "SETUPGRADEITEM 1", "GETITEMFIELDVALUE -1 SC2 U5021", "ETGETITEMFIELDVALUE 101 SC2 U5022",
            "UPDATEBOXITEM 1", "SENDUPGRADEITEM 1", "RETURNBOXITEM 2", "TAKEGOLD 37" }.All(converted.Contains) &&
            !scan.Stopped.Any(s => s.File.EndsWith("样例店-3.txt")), converted);
        check("逐行说明改过的格号，旧文件保持不变", scan.Findings.Any(f => f.Name == "对应格号" && f.Line == 8 &&
            f.Before == "SETUPGRADEITEM 37" && f.After == "SETUPGRADEITEM 1") && original.SequenceEqual(File.ReadAllBytes(file)), "");
        foreach (string conflict in new[] {
            string.Concat(Enumerable.Range(0, 8).Select(i => $"<ITEMBOX:{i}:0:0>")),
            "\n#ACT\nRETURNBOXITEM <$STR(N1)>", "\n#ACT\nDELBOXITEM 38 1", "\n[@ItemIntoBox37]\n#ACT\nBREAK" })
        {
            File.WriteAllText(file, $"""
                [@main]
                #SAY
                <ITEMBOX:37:12:40>{conflict}
                [@ItemIntoBox37]
                #ACT
                SETUPGRADEITEM 37
                [@Confirm]
                #ACT
                TAKE 金币 37
                SETNEWITEMVALUE -1 7 = 12
                UPDATEBOXITEM 37
                [@Other]
                #SAY
                另外的页照常。
                """, Samples.Gbk);
            scan = Scanner.Scan(version);
            var stopped = scan.Stopped.Where(s => s.File.EndsWith("样例店-3.txt")).Select(s => s.Page).ToList();
            check("格号不明确时放入与扣费一起停，其他页保留", stopped.Contains("[@ItemIntoBox37]") &&
                stopped.Contains("[@Confirm]") && !stopped.Contains("[@Other]"), string.Join("/", stopped));
        }
    }

    // 同名两把武器分别穿上、放框，断开后重读存档，比对编号、属性和实际收支。
    public static async Task Play(string work, (string File, string[] Args) self, Action<string, bool, string> check)
    {
        string version = ImportSamples.Version(Path.Combine(work, "装备试走"));
        string file = Path.Combine(version, "Mir200", "Envir", "Market_Def", "样例店-3.txt");
        File.WriteAllText(file, """
            [@main]
            #SAY
            <试装备/@Test>\
            <洗炼/@Wash>
            [@Test]
            #ACT
            GIVE 样例匕首 1
            MOV N1 1
            TAKEONITEM 样例匕首 <$STR(N1)>
            CHANGEITEMADDVALUE 1 6 = 2
            CHANGEITEMADDVALUE 1 7 = 3
            GETITEMADDVALUE 1 6 <$STR(M10)>
            ADDSKILL slaying 2
            GIVE 样例匕首 1
            #IF
            CHECKITEMADDVALUE 1 7 = 3
            CHECKITEMADDVALUE 1 6 < <$LEVEL>
            #ACT
            OPENITEMBOX @Placed 分开验收 选择另一件
            [@Placed]
            #ACT
            CLEARLINKITEM
            #IF
            CHECKOKITEMTYPE 武器
            CHECKITEMADDVALUE -1 2 < 10
            #ACT
            CHANGEITEMADDVALUE -1 2 = 4
            GETITEMADDVALUE -1 2 <$STR(M11)>
            SENDMSG 6 QA-BOX-<$STR(M10)>-<$STR(M11)>
            [@Wash]
            #SAY
            <ITEMBOX:37:12:40>放入装备。<确认/@Confirm> <检查/@Bad> <核对/@Target> <分级/@Grade> <先扣/@Before> <晋升/@Together> <随机/@Random> <固定/@Constant> <递增/@Increase> <越界/@Outside>
            [@ItemIntoBox37]
            #ACT
            SETUPGRADEITEM 37
            GETITEMFIELDVALUE -1 SC2 N21
            GETITEMFIELDVALUE -1 DURAMAX N22
            SENDMSG 6 QA-BASE-<$STR(N21)>-<$STR(N22)>
            UPDATEBOXITEM 37
            [@Grade]
            #IF
            CHECKBOXITEMCOUNT 37 1
            CHECKITEMUPGRADECOUNT 0 -1 > 0
            #ACT
            SETUPGRADEITEM 37
            TAKE 金币 37
            SETNEWITEMVALUE -1 7 = 5
            UPDATEBOXITEM 37
            #ELSEACT
            SENDMSG 6 QA-WASH-GRADE
            [@Target]
            #IF
            CHECKBOXITEMCOUNT 37 1
            #ACT
            SETUPGRADEITEM 37
            TAKE 金币 37
            SETNEWITEMVALUE -1 7 = 5
            DELBOXITEM 37 1
            UPDATEBOXITEM 37
            [@Before]
            #IF
            CHECKBOXITEMCOUNT 37 1
            #ACT
            SETUPGRADEITEM 37
            TAKE 金币 37
            DELBOXITEM 37 1
            SETNEWITEMVALUE -1 7 = 5
            UPDATEBOXITEM 37
            [@Together]
            #IF
            CHECKBOXITEMCOUNT 37 1
            #ACT
            SETUPGRADEITEM 37
            TAKE 金币 37
            SETREBIRTH 1
            SETNEWITEMVALUE -1 7 = 5
            DELBOXITEM 37 1
            UPDATEBOXITEM 37
            [@Bad]
            #IF
            CHECKBOXITEMCOUNT 37 1
            #ACT
            SETUPGRADEITEM 37
            TAKE 金币 37
            SETNEWITEMVALUE -1 7 = 101
            UPDATEBOXITEM 37
            [@Random]
            #IF
            CHECKBOXITEMCOUNT 37 1
            #ACT
            SETUPGRADEITEM 37
            TAKE 金币 37
            MOVR N25 1 99
            SETNEWITEMVALUE -1 7 = <$STR(N25)>
            UPDATEBOXITEM 37
            SENDMSG 6 QA-VALUE-<$STR(N25)>-END
            [@Constant]
            #IF
            CHECKBOXITEMCOUNT 37 1
            #ACT
            SETUPGRADEITEM 37
            TAKE 金币 37
            MOV N25 14
            SETNEWITEMVALUE -1 7 = <$STR(N25)>
            UPDATEBOXITEM 37
            SENDMSG 6 QA-VALUE-<$STR(N25)>-END
            [@Increase]
            #IF
            CHECKBOXITEMCOUNT 37 1
            #ACT
            SETUPGRADEITEM 37
            TAKE 金币 37
            MOV N25 13
            INC N25 2
            SETNEWITEMVALUE -1 7 = <$STR(N25)>
            UPDATEBOXITEM 37
            SENDMSG 6 QA-VALUE-<$STR(N25)>-END
            [@Outside]
            #IF
            CHECKBOXITEMCOUNT 37 1
            #ACT
            SETUPGRADEITEM 37
            TAKE 金币 37
            MOVR N25 101 120
            SETNEWITEMVALUE -1 7 = <$STR(N25)>
            UPDATEBOXITEM 37
            SENDMSG 6 QA-VALUE-<$STR(N25)>-END
            [@Confirm]
            #IF
            CHECKBOXITEMCOUNT 37 1
            CHECKITEMUPGRADECOUNT 0 -1 = 0
            #ACT
            SETUPGRADEITEM 37
            TAKE 金币 37
            SETNEWITEMVALUE -1 7 = 12
            UPDATEBOXITEM 37
            SENDMSG 6 QA-WASH-OK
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

                    async Task PutForWash()
                    {
                        await Task.Delay(300, token);
                        await bot.Call(npc, token);
                        await bot.Expect<S.NPCResponse>(token, p => p.Page.Any(t => t.Contains("@Wash", StringComparison.OrdinalIgnoreCase)));
                        await bot.Select(npc, "@Wash", token);
                        await bot.Expect<S.ItemBox>(token, p => p.Mode == 1);
                        await bot.Send(new C.ItemBoxPut { UniqueID = boxed }, token);
                        await bot.Expect<S.ItemBox>(token, p => p.Mode == 2 && p.UniqueID == boxed);
                        var read = await bot.Expect<S.Chat>(token, p => p.Message.Contains("QA-BASE-"));
                        check("读到基础道术和持久上限，附加道术不混入原属性", read.Message.Contains("QA-BASE-0-4000"), read.Message);
                        await Task.Delay(300, token);
                    }
                    await PutForWash();
                    await bot.Select(npc, "@Grade", token);
                    await bot.Expect<S.Chat>(token, p => p.Message.Contains("QA-WASH-GRADE"));
                    check("等级不符不收费", gold == bot.Gold && credit == bot.Credit, "");
                    await PutForWash();
                    await bot.Select(npc, "@Target", token);
                    await bot.Expect<S.Chat>(token, p => p.Message.Contains("未收取"));
                    check("洗炼目标和扣料分别核对", gold == bot.Gold && credit == bot.Credit, "");
                    await PutForWash();
                    await bot.Select(npc, "@Before", token);
                    await bot.Expect<S.Chat>(token, p => p.Message.Contains("未收取"));
                    check("先扣框内原件再洗炼也不收费", gold == bot.Gold && credit == bot.Credit, "");
                    await PutForWash();
                    await bot.Select(npc, "@Together", token);
                    await bot.Expect<S.Chat>(token, p => p.Message.Contains("晋升没有完成"));
                    check("晋升和洗炼同段时保留目标和费用", gold == bot.Gold && credit == bot.Credit, "");
                    await PutForWash();
                    await bot.Select(npc, "@Bad", token);
                    await bot.Expect<S.Chat>(token, p => p.Message.Contains("未收取"));
                    check("洗炼参数越界不收费", gold == bot.Gold && credit == bot.Credit, "");
                    async Task Wash(string page, int min = 0, int max = 0)
                    {
                        await PutForWash();
                        uint before = bot.Gold;
                        int previous = bot.Bag[boxed].AddedStats[Stat.HPRatePercent];
                        await bot.Select(npc, page, token);
                        var message = await bot.Expect<S.Chat>(token, x =>
                            x.Message.Contains("QA-VALUE-") || x.Message.Contains("未收取"));
                        await bot.Ping(token);
                        int actual = bot.Bag[boxed].AddedStats[Stat.HPRatePercent];
                        bool valid = max > 0;
                        bool result = valid ? actual >= min && actual <= max && message.Message.Contains($"QA-VALUE-{actual}-END")
                            : previous == actual && message.Message.Contains("未收取");
                        check(page + " 洗炼读数、原件和收费一致", result && bot.Credit == credit &&
                            bot.Gold == before - (valid ? 37u : 0u) && bot.Bag[boxed].UniqueID == boxed,
                            $"{message.Message}，实际 {actual}，金币 {before} 到 {bot.Gold}");
                    }
                    await Wash("@Constant", 14, 14);
                    await Wash("@Increase", 15, 15);
                    await Wash("@Random", 1, 99);
                    await Wash("@Outside");
                    await PutForWash();
                    await bot.Select(npc, "@Confirm", token);
                    await bot.Expect<S.Chat>(token, p => p.Message.Contains("QA-WASH-OK"));
                    check("确认洗炼只收约定金额", gold >= 148 && gold - 148 == bot.Gold && credit == bot.Credit, bot.Gold.ToString());
                }
                await host.StandardInput.WriteLineAsync("核对");
                string? data = await host.StandardOutput.ReadLineAsync(token);
                string expected = $"{worn} 2 3 0 0 {boxed} 0 0 4 12 2 {count + 2} {gold - 148} {credit}";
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
                    $"{item.UniqueID} {item.AddedStats[Stat.AttackSpeed]} {item.AddedStats[Stat.Strong]} {item.AddedStats[Stat.MaxSC]} {item.AddedStats[Stat.HPRatePercent]}";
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