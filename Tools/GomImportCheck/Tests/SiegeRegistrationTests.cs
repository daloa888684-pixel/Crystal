// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using GomImportCheck.Import;
using Regression;
using S = ServerPackets;
using Server.MirEnvir;

namespace GomImportCheck.Tests;

internal static class SiegeRegistrationTests
{
    public static async Task Run(string work, (string File, string[] Args) self, Action<string, bool, string> check)
    {
        void Test(string title, bool ok, string why = "") => check("攻城报名 " + title, ok, why);
        string version = ImportSamples.Version(Path.Combine(work, "报名样例"));
        string server = ImportSamples.Server(Path.Combine(work, "报名底板"));
        string root = Path.Combine(version, "Mir200");
        const string shop = "Market_Def/样例店-3.txt", npc = "Envir/NPCs/样例店-3.txt";
        const string robot = "Envir/Robot_def/RobotManage.txt", record = "QuestDiary/记录/旧计数.ini";
        const string values = "[进度]\n天数=17\n开放=1\n次数=2\n";
        string Put(string relative, string text)
        {
            string file = Path.Combine(root, "Envir", relative);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text, Samples.Gbk);
            return file;
        }
        const string read = """
            #ACT
            READCONFIGFILEITEM ..\QuestDiary\记录\旧计数.ini 进度 天数 $(N$开区-天数)
            READCONFIGFILEITEM ..\QuestDiary\记录\旧计数.ini 进度 开放 N$开放 FAST
            READCONFIGFILEITEM ..\QuestDiary\记录\旧计数.ini 进度 次数 N$已领-次数
            SENDMSG 6 QA-STATE-<$STR(N$开区-天数)>-<$STR(N$开放)>-<$STR(N$已领-次数)>
            """;
        const string globals = "QuestDiary/记录/全局.txt";
        Put(globals, "[Global]\n开区=17\n可领取=1\n领过=2\n旁项=88\n[某人]\n领过=91\n");
        string source = Put(record, values);
        Put("QuestDiary/记录/多余.ini", "[其他]\n值=99\n");
        Put(shop, """
            [@main]
            #SAY
            <提交祖玛头像/@requestcastlewarnow>\
            <查看/@核对> <领奖/@领取> <申请攻城/@已有> <提交纪念头像/@纪念>\
            <旧记录/@旧记录> <更新后/@更新后> <新记录/@新记录>\
            [@新记录]
            #ACT
            MOV N1 73
            READCONFIGFILEITEM ..\QuestDiary\记录\新计数.ini 活动 次数 N1
            INC N1 1
            WRITECONFIGFILEITEM ..\QuestDiary\记录\新计数.ini 活动 次数 <$STR(N1)>
            SENDMSG 6 QA-FRESH-<$STR(N1)>
            [@旧记录]
            #ACT
            LOADVAR GLOBAL 开区 ..\QuestDiary\记录\全局.txt
            LOADVAR GLOBAL 可领取 ..\QuestDiary\记录\全局.txt
            LOADVAR GLOBAL 领过 ..\QuestDiary\记录\全局.txt
            #IF
            CHKVAR GLOBAL 开区 = 17
            CHKVAR GLOBAL 可领取 = 1
            CHKVAR GLOBAL 领过 = 2
            #ACT
            CALCVAR GLOBAL 领过 + 1
            SENDMSG 6 QA-OLD-OK
            #ELSEACT
            SENDMSG 6 QA-OLD-NO
            [@更新后]
            #ACT
            LOADVAR GLOBAL 领过 ..\QuestDiary\记录\全局.txt
            #IF
            CHKVAR GLOBAL 领过 = 3
            #ACT
            SENDMSG 6 QA-NEW-OK
            #ELSEACT
            SENDMSG 6 QA-NEW-NO
            [@已有]
            #SAY
            保留旧受理页
            [@核对]
            """ + "\n" + read + "\n[@领取]\n" + read + "\n");
        Put("Robot_def/RobotManage.txt", """
            #AutoRun NPC DAY 1 @点名
            [@点名]
            #ACT
            ADDATTACKSABUKALL 0 3
            ADDTOCASTLEWARLIST 0 * 2
            """);
        File.AppendAllText(Path.Combine(root, "!Setup.txt"), "\n[Setup]\nStartCastleWarDays=4\n", Samples.Gbk);
        string previous = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = server;
            var world = Envir.Main;
            world.MagicInfoList.Clear();
            if (!world.LoadDB()) throw new InvalidDataException("样例底板读取失败");
            world.ConquestIndex = 8;
            world.ItemInfoList.Add(new ItemInfo { Index = ++world.ItemIndex, Name = "祖玛头像", Type = ItemType.CraftingMaterial });
            world.SaveDB();
        }
        finally { Environment.CurrentDirectory = previous; }

        ImportResult Trial(string name, bool write = false) => Importer.Run(new()
        {
            Version = version, Server = server, Output = Path.Combine(work, name), Trial = !write
        });
        var result = Trial("报名输出", true);
        var castle = Envir.Main.ConquestInfoList.Single();
        var scan = result.Scan;
        string body = scan.Output.GetValueOrDefault(npc, ""), schedule = scan.Output.GetValueOrDefault(robot, "");
        bool Has(string text, string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);
        Test("使用底板计数后的新编号", castle.Index == 9, castle.Index.ToString());
        Test("定时报名保留天数和范围", Has(schedule, $"ADDATTACKSABUKALL {castle.Index} 3") &&
            Has(schedule, $"ADDTOCASTLEWARLIST {castle.Index} * 2"), schedule);
        Test("补齐手动入口", Has(body, "[@requestcastlewarnow]") && Has(body, $"SUBMITCASTLEWAR {castle.Index} 4 祖玛头像") &&
            !scan.Missing.Any(m => Has(m.Name, "requestcastlewarnow")), body);
        Test("其他头像不当成攻城申请", scan.Missing.Any(m => m.Name == "[@纪念]") && !Has(body, "[@纪念]"));
        Test("不改已有页", Has(body, "保留旧受理页") && body.Split("SUBMITCASTLEWAR").Length == 2);
        Test("首次领奖保留原读写，不造初值", !scan.Output.ContainsKey("Envir/QuestDiary/记录/新计数.ini") &&
            body.Split('\n').Count(l => !l.TrimStart().StartsWith(';') && Has(l, "新计数.ini")) == 2);
        Test("两页六处读旧值", body.Split('\n').Count(l => l.TrimStart().StartsWith("READCONFIGFILEITEM") && Has(l, "旧计数.ini")) == 6 &&
            body.Split("GOM_N_开区_H天数").Length >= 5 && body.Split("GOM_N_已领_H次数").Length >= 5 &&
            !scan.Findings.Any(f => f.File == shop && f.Outcome == Outcome.No && f.Name == "READCONFIGFILEITEM"), body);
        Test("按静态引用带入初值", scan.Output.TryGetValue("Envir/" + record, out var ini) && Has(ini, "天数=17") &&
            Has(ini, "开放=1") && Has(ini, "次数=2") && !scan.Output.ContainsKey("Envir/QuestDiary/记录/多余.ini"));
        string Copy(string name) => result.TestServer.Length > 0 && File.Exists(Path.Combine(result.TestServer, name))
            ? File.ReadAllText(Path.Combine(result.TestServer, name)) : "";
        Test("存盘读回", Has(Copy(npc), $"SUBMITCASTLEWAR {castle.Index} 4") && Has(Copy(robot), $"ADDATTACKSABUKALL {castle.Index} 3") &&
            Has(Copy("Envir/" + record), "天数=17"));
        Test("原件不改", File.ReadAllText(source, Samples.Gbk) == values && !File.Exists(Path.Combine(server, "Envir", record)));
        ScriptVars.VarFile ReadGlobals() => JsonSerializer.Deserialize<ScriptVars.VarFile>(Copy(ScriptVars.FilePath) is { Length: > 0 } data ? data : "{}")!;
        string Counters(ScriptVars.VarFile file) => string.Join(", ", file.Global.Int.Select(p => $"{p.Key}={p.Value}")) +
            $"，角色 {file.Players.Count}，底板有变量文件 {File.Exists(Path.Combine(server, ScriptVars.FilePath))}，带入原文件 {scan.Output.ContainsKey("Envir/" + globals)}";
        var first = ReadGlobals();
        Test("仅装入点名的公共计数，不带角色数据", first.Global.Int.Count == 3 && first.Global.Int.GetValueOrDefault("@领过") == 2 &&
            first.Players.Count == 0 && !File.Exists(Path.Combine(server, ScriptVars.FilePath)) && !scan.Output.ContainsKey("Envir/" + globals), Counters(first));
        await WalkEntry(result.TestServer, self, check);
        var saved = ReadGlobals();
        Test("关服存下更新后的次数", saved.Global.Int.GetValueOrDefault("@领过") == 3, Counters(saved));

        string setup = Path.Combine(root, "!Setup.txt");
        string originalSetup = File.ReadAllText(setup, Samples.Gbk);
        File.WriteAllText(setup, originalSetup.Replace("StartCastleWarDays=4", "StartCastleWarDays=366"), Samples.Gbk);
        var invalidDays = Trial("天数越界");
        Test("错误天数报设置文件和行号", !Has(invalidDays.Scan.Output[npc], "SUBMITCASTLEWAR") &&
            invalidDays.Remarks.Any(r => r.Skipped && Has(r.Text, "!Setup.txt 第") && Has(r.Text, "StartCastleWarDays")));
        File.WriteAllText(setup, originalSetup, Samples.Gbk);

        string items = Path.Combine(version, "Mud2", "DB", "StdItems.csv");
        const string oldItems = "Idx,Name,StdMode,Shape,Looks,Price\n1,样例材料,41,0,19,100\n";
        File.WriteAllText(items, oldItems + "92,ZumaRelic,41,0,20,100\n", Samples.Gbk);
        var ambiguous = Trial("两种头像");
        Test("中英文分别对应两件物品时不收", !Has(ambiguous.Scan.Output[npc], "SUBMITCASTLEWAR") &&
            ambiguous.Remarks.Any(r => r.Skipped && Has(r.Text, "唯一的祖玛头像")));
        File.WriteAllText(items, oldItems, Samples.Gbk);

        // 两座城都保留旧目录号，名称和新分配顺序无关。缺少目标时不能转报第一座。
        string second = Directory.CreateDirectory(Path.Combine(root, "CASTLE", "21")).FullName;
        void Second(string map) => File.WriteAllText(Path.Combine(second, "SabukW.txt"),
            $"[Setup]\nCastleName=另一城\nCastleMap={map}\nCastleHomeX=27\nCastleHomeY=25\nCastlePlaceMap=n0\n", Samples.Gbk);
        Second("0");
        Put("Robot_def/RobotManage.txt", """
            #AutoRun NPC DAY 1 @点名
            [@点名]
            #ACT
            ADDATTACKSABUKALL 0 3
            ADDTOCASTLEWARLIST 21 行会乙 5
            """);
        var many = Trial("多城");
        var cities = Envir.Main.ConquestInfoList;
        string secondScript = many.Scan.Output[robot];
        Test("两处旧编号各自指向新城", cities.Count == 2 &&
            Has(secondScript, $"ADDATTACKSABUKALL {cities.Single(c => c.Name == "样例城").Index} 3") &&
            Has(secondScript, $"ADDTOCASTLEWARLIST {cities.Single(c => c.Name == "另一城").Index} 行会乙 5"), secondScript);
        Test("多城不猜无城号的提交", !Has(many.Scan.Output[npc], "SUBMITCASTLEWAR") &&
            many.Remarks.Any(r => r.Skipped && Has(r.Text, "没有唯一的目标城")));
        Second("没有这张图");
        var absent = Trial("没带入的城");
        Test("漏搬不转报别城", absent.Remarks.Any(r => r.Skipped && Has(r.Text, "21") && Has(r.Text, "第 5 行")) &&
            !absent.Scan.Output[robot].Split('\n').Any(l => l.TrimStart().StartsWith("ADDTOCASTLEWARLIST")), absent.Scan.Output[robot]);
        Test("漏搬时无城号入口仍需指定", !Has(absent.Scan.Output[npc], "SUBMITCASTLEWAR"));
        Put(record, "[进度]\n天数=17\n开放=1\n没有引用=55\n");
        const string writer = "Market_Def/空店-N0.txt";
        Put(writer, """
            [@main]
            #SAY
            WRITECONFIGFILEITEM ..\QuestDiary\记录\旧计数.ini 进度 次数 1
            #ACT
            ; WRITECONFIGFILEITEM ..\QuestDiary\记录\旧计数.ini 进度 次数 1
            WRITECONFIGFILEITEM ..\QuestDiary\记录\其他.ini 进度 次数 1
            WRITECONFIGFILEITEM ..\QuestDiary\记录\旧计数.ini 其他 次数 1
            WRITECONFIGFILEITEM ..\QuestDiary\记录\旧计数.ini 进度 其他 1
            """);
        var missing = Trial("旧计数缺键");
        Test("缺键提示两处原行且不误带其他值", missing.Scan.Findings.Count(f => f.File == shop && f.Outcome == Outcome.No &&
            f.Name == "READCONFIGFILEITEM" && Has(f.Note, "次数") && f.Line > 0) == 2 &&
            !Has(missing.Scan.Output["Envir/" + record], "没有引用") &&
            missing.Scan.Stopped.Count(s => s.File == shop) >= 2);

        Put(writer, """
            [@main]
            #ACT
            writeconfigfileitem questdiary/记录/旧计数.INI 进度 次数 1 FAST
            """);
        var freshKey = Trial("计数脚本补键").Scan;
        Test("别页写同一键时保留两处读取，不补零也不丢旧值",
            freshKey.Output[npc].Split('\n').Count(l => l.TrimStart().StartsWith("READCONFIGFILEITEM") && Has(l, "进度 次数")) == 2 &&
            freshKey.Output.TryGetValue("Envir/" + record, out string? kept) && Has(kept, "天数=17") &&
            !Has(kept, "次数=") && !Has(kept, "没有引用") &&
            !freshKey.Findings.Any(f => f.File == shop && f.Name == "READCONFIGFILEITEM" && f.Outcome == Outcome.No));

        Put(record, "[进度]\n天数=17\n开放=1\n次数=三\n");
        Put(globals, "[Global]\n开区=17\n可领取=1\n领过=99999999999999999999999999\n");
        var bad = Trial("非数字");
        Test("溢出的全局次数提示原行", bad.Scan.Findings.Count(f => f.File == shop && f.Outcome == Outcome.No &&
            f.Name == "LOADVAR" && Has(f.Note, globals) && Has(f.Note, "第 4 行")) == 2);
        Test("坏计数标明配置的原行，不按零次领取", bad.Scan.Findings.Count(f => f.File == shop && f.Outcome == Outcome.No &&
            f.Name == "READCONFIGFILEITEM" && Has(f.Note, record) && Has(f.Note, "第 4 行") && Has(f.Note, "次数")) == 2 &&
            bad.Scan.Stopped.Count(s => s.File == shop) >= 2);

        Put(shop, """
            [@main]
            #ACT
            READCONFIGFILEITEM ..\QuestDiary\记录\新计数.ini 活动 次数 N1
            """);
        var absentFile = Trial("无写入的初值文件").Scan;
        Test("无人写时缺文件仍标明原行并停用", absentFile.Stopped.Any(s => s.File == shop) &&
            absentFile.Findings.Any(f => f.File == shop && f.Outcome == Outcome.No && f.Line == 3 &&
                Has(f.Note, "找不到初值文件") && Has(f.Note, "新计数.ini")));
    }

    public const string HostArgument = "--攻城报名试开";

    public static int Host(int port)
    {
        string[] parts = Path.GetRelativePath(Path.GetTempPath(), Environment.CurrentDirectory).Split(Path.DirectorySeparatorChar);
        if (parts is not [var folder, "报名输出", "测试服"] ||
            !folder.StartsWith("GomImportCheckTests_", StringComparison.Ordinal) || !File.Exists("Server.MirDB")) return 2;
        Console.OutputEncoding = new UTF8Encoding(false);
        try { return Walk.Host(Environment.CurrentDirectory, port); }
        finally { Envir.Main.Stop(); }
    }

    private static async Task WalkEntry(string server, (string File, string[] Args) self, Action<string, bool, string> check)
    {
        if (server.Length == 0) throw new InvalidOperationException("没有生成报名试走目录");
        const int port = Lab.FirstPort;
        var start = new ProcessStartInfo(self.File)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = server,
            RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8
        };
        foreach (string arg in self.Args.Concat([HostArgument, port.ToString()])) start.ArgumentList.Add(arg);
        using var host = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(80));
        var token = timeout.Token;
        string? pending = "进入样例";
        try
        {
            string? ready = await host.StandardOutput.ReadLineAsync(token);
            if (ready != "开好了") throw new InvalidOperationException("报名试开失败 " + ready);
            using var bot = new Bot();
            await LabPorts.Connect(bot, port, token);
            await bot.Enter("SiegeTrial", Guid.NewGuid().ToString("N")[..12], "报名验收", true, token);
            await bot.Until(() => bot.Npcs.Values.Any(n => n.Name.Contains("样例掌柜")), token);
            await Walk.WaitForLogin(bot, token);
            uint npc = bot.Npcs.Values.First(n => n.Name.Contains("样例掌柜")).ObjectID;
            async Task Open(string label)
            {
                pending = label;
                await bot.Call(npc, token);
                await bot.Expect<S.NPCResponse>(token, r => r.Page.Any(x => x.Contains(label, StringComparison.OrdinalIgnoreCase)));
                await bot.Select(npc, label, token);
            }

            await Open("@requestcastlewarnow");
            var reply = await bot.Expect<S.NPCResponse>(token, r => r.Page.Count > 0);
            check("攻城报名 进服先确认", reply.Page.Any(l => l.Contains("@确认攻城9")), string.Join(" ", reply.Page));
            pending = "交件";
            await bot.Select(npc, "@确认攻城9", token);
            await bot.Expect<S.Chat>(token, r => r.Message.Contains("行会会长"));
            check("攻城报名 无行会不能交件", true, "");
            foreach (string page in new[] { "@核对", "@领取" })
            {
                await Open(page);
                var state = await bot.Expect<S.Chat>(token, r => r.Message.Contains("QA-STATE-"));
                check("攻城报名 " + page + " 读回原计数", state.Message.Contains("QA-STATE-17-1-2"), state.Message);
            }
            foreach (var (page, prefix) in new[] { ("@旧记录", "QA-OLD-"), ("@更新后", "QA-NEW-") })
            {
                await Open(page);
                var state = await bot.Expect<S.Chat>(token, r => r.Message.StartsWith(prefix));
                check("攻城报名 " + page + " 初值只读一次", state.Message == prefix + "OK", state.Message);
            }
            foreach (int count in new[] { 1, 2 })
            {
                await Open("@新记录");
                var state = await bot.Expect<S.Chat>(token, r => r.Message.StartsWith("QA-FRESH-"));
                check("攻城报名 自建计数第 " + count + " 次", state.Message == "QA-FRESH-" + count, state.Message);
            }
            pending = null;
        }
        finally
        {
            host.StandardInput.Close();
            var log = host.StandardOutput.ReadToEndAsync();
            if (!host.WaitForExit(10000)) { host.Kill(); await host.WaitForExitAsync(); }
            string text = await log;
            if (pending != null) Console.WriteLine($"报名试走中断 {pending}，{(text.Length > 1500 ? text[^1500..] : text)}");
            check("报名试走退出", host.ExitCode == 0, text.Length > 200 ? text[^200..] : text);
        }
    }
}
