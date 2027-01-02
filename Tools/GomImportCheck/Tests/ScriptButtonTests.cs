using System.Diagnostics;
using System.Text;
using GomImportCheck.Import;
using Regression;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace GomImportCheck.Tests;

internal static class ScriptButtonTests
{
    public static async Task Run(string work, (string File, string[] Args) self, Action<string, bool, string> check)
    {
        void Verify(string title, bool valid, string detail = "") => check("个人菜单：" + title, valid, detail);
        string version = ImportSamples.Version(Path.Combine(work, "菜单版本"));
        string envir = Path.Combine(version, "Mir200", "Envir");
        string manage = Path.Combine(envir, "MapQuest_def", "QManage.txt");
        string callback = Path.Combine(envir, "Market_Def", "QFunction-0.txt");
        File.WriteAllLines(Path.Combine(envir, DialogPictures.ListFile), ["Prguse.wil", @"Data\Prguse2.lib", "", "本机没有的图库.wil", "NewopUI.pak"], Samples.Gbk);
        File.WriteAllText(manage, """
            [@Login]
            #IF
            #ACT
            AddButton 0 1 100 101 102 10 80 0 等级<$LEVEL> 253/查看\254/下一页
            ADDBUTTON 1 3 15 16 17 35 100 0 -1
            ADDBUTTON 4 4 60 61 62 4 40 0 -1 行程
            [@EnterMap]
            #IF
            #ACT
            ADDBUTTON 0 20 0 1 2 50 90 0 新地图
            """, Samples.Gbk);
        File.WriteAllText(callback, """
            [@ButtonClick1]
            #IF
            #ACT
            MOV U1 7
            DELBUTTON 1 0
            ADDBUTTON 0 3 23 24 25 90 20 0 次数<$STR(U1)>
            SENDMSG 6 QA-MENU-1
            [@ButtonClick3]
            #IF
            #ACT
            SENDMSG 6 QA-MENU-3
            MAPMOVE 0 20 20
            [@ButtonClick4]
            #IF
            #ACT
            SENDMSG 6 QA-MENU-4
            [@ButtonClick20]
            #IF
            #ACT
            DELBUTTON 20
            SENDMSG 6 QA-MENU-20
            """, Samples.Gbk);
        byte[] original = File.ReadAllBytes(callback);
        string target = ImportSamples.Server(Path.Combine(work, "按钮底板"));
        string ini = Path.Combine("Configs", "MainButtons.ini");
        Directory.CreateDirectory(Path.Combine(target, "Configs"));
        const string old = "[MainButtons]\nEnabled=True\nClickCooldown=0\n[Button1]\nName=原按钮\nText=原按钮\nShow=True\n";
        File.WriteAllText(Path.Combine(target, ini), old);
        var moved = Importer.Run(new() { Version = version, Server = target, Output = Path.Combine(work, "按钮输出"), Trial = false });
        var converted = moved.Scan.Findings.Where(f => f.Name is "ADDBUTTON" or "DELBUTTON").ToList();
        Verify("添加、替换及两种个人删除均转成原有命令", converted.Count == 7 && converted.All(f =>
            f.Outcome == Outcome.Auto && f.After.Contains("MAINBUTTON")), string.Join("、", converted.Select(f => f.Note)));
        string output = moved.TestServer;
        Verify("合成测试目录可用", output.Length > 0);
        if (output.Length == 0) return;
        string config = File.ReadAllText(Path.Combine(output, ini));
        Verify("原有配置保留，三态图和标题提示可读", config.Contains("Name=原按钮") && config.Contains("HoverImage=101") &&
            config.Contains("PressImage=102") && config.Contains("Library=Prguse2") && config.Contains("查看") && config.Contains("下一页"));
        Verify("原脚本和底板未写入", File.ReadAllBytes(callback).SequenceEqual(original) && File.ReadAllText(Path.Combine(target, ini)) == old);
        string script = File.ReadAllText(Path.Combine(output, "Envir", "NPCs", "00Default.txt"));
        Verify("点击页在默认脚本内，换图重新判断", script.Contains("[@_GomButtonClick1]") && script.Contains("[@_GomButtonClick20]") &&
            script.Contains("HIDEMAINBUTTON") && script.Contains("SETMAINBUTTONTEXT") && !config.Contains("Chat="));
        string[] bad =
        [
            "ADDBUTTON 0 0 1 2 3 1 2 0 一", "ADDBUTTON 0 21 1 2 3 1 2 0 二", "ADDBUTTON 0 2 1 2 3 1 2 0 缺页",
            "ADDBUTTON 2 1 1 2 3 1 2 0 空行", "ADDBUTTON 3 1 1 2 3 1 2 0 未知库",
            "ADDBUTTON 0 1 65536 2 3 1 2 0 图号", "ADDBUTTON 0 1 1 -1 3 1 2 0 图号",
            "ADDBUTTON 0 1 1 2 3 -1 2 0 坐标", "ADDBUTTON 0 1 1 2 3 1 4001 0 坐标",
            "ADDBUTTON 0 1 1 2 3 1 2 2 移动", "ADDBUTTON 0 1 1 2 3 1 2 0", "ADDBUTTON 0 1 1 2 3 1 2 0 甲 乙 丙",
            "ADDBUTTON 0 1 1 2 3 1 2 0 <$STR(T1)>", "ADDBUTTON 0 1 1 2 3 1 2 0 %INPUTSTR",
            "DELBUTTON 1 1", "DELBUTTON 0", "DELBUTTON 21", "DELBUTTON 1 0 0"
        ];
        File.WriteAllLines(manage, ["[@Login]", "#ACT", .. bad, "ADDBUTTON 1 1 65535 2 3 4000 0 1 按钮"], Samples.Gbk);
        var scan = Scanner.Scan(version);
        for (int i = 0; i < bad.Length; i++)
            Verify($"第 {i + 3} 行不确定写法标红", scan.Findings.Any(f => f.File.EndsWith("QManage.txt") && f.Line == i + 3 &&
                f.Name == bad[i].Split(' ')[0] && f.Outcome == Outcome.No && f.Note.Length > 0), bad[i]);
        Verify("移动按钮改固定位置，提示核对", scan.Findings.Any(f => f.File.EndsWith("QManage.txt") &&
            f.Line == bad.Length + 3 && f.Outcome == Outcome.Auto && f.Confirm && f.Note.Contains("固定")));
        Verify("没有现成菜单时保留引擎默认按钮", scan.Output.TryGetValue("Configs/MainButtons.ini", out var fresh) &&
            fresh.Contains("Name=活动") && fresh.Contains("Image=65535"));
        if (converted.Count != 7 || converted.Any(f => f.Outcome != Outcome.Auto)) return;

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var token = timeout.Token;
        string key = Guid.NewGuid().ToString("N")[..12];

        async Task Visit(bool create)
        {
            var info = new ProcessStartInfo(self.File)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = output,
                RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8
            };
            foreach (string arg in self.Args.Append("--个人菜单试开")) info.ArgumentList.Add(arg);
            using var host = Process.Start(info)!;
            try
            {
                string? ready = await host.StandardOutput.ReadLineAsync(token);
                if (!int.TryParse(ready, out int port)) throw new InvalidOperationException("菜单试开失败 " + ready);
                async Task Join(Bot bot, int n)
                {
                    await LabPorts.Connect(bot, port, token);
                    await bot.Enter($"MenuLab{n}", key, $"菜单验收{n}", create, token);
                }
                Task Click(Bot bot, string name) => bot.Send(new C.MainButtonClick { Name = name }, token);
                async Task Reply(Bot bot, int n) => await bot.Expect<S.Chat>(token, m => m.Message == $"QA-MENU-{n}", 4);
                async Task<List<MainButtonInfo>> Bar(Bot bot, int image)
                {
                    var packet = await bot.Expect<S.MainButtonList>(token, p => p.Buttons.Any(b => b.Index == image), 5);
                    Verify("保留原有按钮", packet.Buttons.Any(b => b.Name == "原按钮"));
                    return packet.Buttons.Where(b => b.Name != "原按钮").ToList();
                }
                using var a = new Bot();
                await Join(a, 1);
                var first = await Bar(a, 100);
                var one = first.Single(b => b.Index == 100);
                Verify(create ? "登录按脚本添加" : "重登恢复登录菜单", first.Count == 3 &&
                    one.X == 10 && one.Y == 80 && one.HasPos && one.Text == "等级30" &&
                    first.Single(b => b.Index == 15).Text.Length == 0, one.Text);
                var et = first.Single(b => b.Index == 60);
                Verify("ET 图库编号与备用按键文字", et.Library == "NewopUI" && et.Text == "行程");
                if (!create) return;
                await Click(a, et.Name);
                await Reply(a, 4);

                using var b = new Bot();
                await Join(b, 2);
                await Bar(b, 100);
                await Click(a, "[@_GomButtonClick3]");
                await Bar(a, 100);
                Verify("客户端提交页面名称不触发回调", !a.HasBuffered<S.Chat>(x => x.Message == "QA-MENU-3"));
                await Click(a, one.Name);
                await Reply(a, 1);
                var changed = await Bar(a, 23);
                Verify("删除一号后替换三号外观与个人文字", changed.Count == 2 && changed.Single(b => b.Index == 23).X == 90 && changed.Single(b => b.Index == 23).Text == "次数7");
                await Click(a, one.Name);
                await Bar(a, 23);
                Verify("失效按钮不再执行", !a.HasBuffered<S.Chat>(x => x.Message == "QA-MENU-1"));
                await b.Ping(token);
                Verify("个人更新不影响另一玩家", !b.HasBuffered<S.MainButtonList>(_ => true));
                await Click(b, one.Name);
                await Reply(b, 1);
                await Click(a, changed.Single(b => b.Index == 23).Name);
                await Reply(a, 3);
                await a.Until(() => a.MapFile == "0", token, 5);
                var next = await Bar(a, 0);
                Verify("换图保留 ET 脚本按钮和进图重新添加的常规按钮", next.Count == 2 &&
                    next.Single(b => b.Index == 0).Text == "新地图" && next.Any(b => b.Index == 60));
                await Click(a, et.Name);
                await Reply(a, 4);
                await Click(a, next.Single(b => b.Index == 0).Name);
                await Reply(a, 20);
                Verify("删掉末项不影响底板", (await a.Expect<S.MainButtonList>(token, p => p.Buttons.Count == 2 && p.Buttons.All(b => b.Index != 0), 5)).Buttons.Any(b => b.Name == "原按钮"));
            }
            finally
            {
                host.StandardInput.Close();
                if (!host.WaitForExit(10000)) { host.Kill(); await host.WaitForExitAsync(); }
                Verify("试开结束", host.ExitCode == 0, host.ExitCode.ToString());
            }
        }
        await Visit(true);
        await Visit(false);
    }

    public static void Config(string work, Action<string, bool, string> check)
    {
        string version = ImportSamples.Version(Path.Combine(work, "菜单占位版本"));
        string target = ImportSamples.Server(Path.Combine(work, "菜单占位底板"));
        string menu = Path.Combine(target, "Configs", "MainButtons.ini");
        Directory.CreateDirectory(Path.GetDirectoryName(menu)!);
        string envir = Path.Combine(version, "Mir200", "Envir");
        File.WriteAllText(Path.Combine(envir, DialogPictures.ListFile), "Prguse.wil\n", Samples.Gbk);
        string source = Path.Combine(envir, "MapQuest_def", "QManage.txt");
        string callback = Path.Combine(envir, "Market_Def", "QFunction-0.txt");
        string main = Path.Combine(target, "Envir", "NPCs", "00Default.txt");
        File.AppendAllText(main, "#INSERT [NPCs/旧入口.txt]\n");
        File.WriteAllText(Path.Combine(target, "Envir", "NPCs", "旧入口.txt"), "[@_GomButtonClick1]\n#ACT\nBREAK\n");
        const string cmd = "ADDBUTTON 0 1 1 2 3 5 6 0 任务";
        File.WriteAllText(source, $"[@Login]\n#ACT\n{cmd}\n[@_Startup]\n#ACT\n{cmd}\n[@Startup]\n#ACT\nDELBUTTON 1\n", Samples.Gbk);
        File.WriteAllText(callback, "[@ButtonClick1]\n#ACT\nSENDMSG 6 任务\n", Samples.Gbk);
        ScanResult TestMenu(string label, string text)
        {
            File.WriteAllText(menu, text);
            var scan = Importer.Run(new() { Version = version, Server = target, Output = Path.Combine(work, label), Trial = true }).Scan;
            check(label + "原配置未改", File.ReadAllText(menu) == text, "");
            return scan;
        }
        static bool Red(ScanResult scan, int line) => scan.Findings.Any(f => f.File.EndsWith("QManage.txt") &&
            f.Line == line && f.Outcome == Outcome.No && f.Name.EndsWith("BUTTON"));
        string all = string.Concat(Enumerable.Range(1, 50).Select(n => $"[Button{n}]\nName=原有{n}\n"));
        var full = TestMenu("已满", all);
        check("无空位不覆盖原配置", Red(full, 3) && !full.Output.ContainsKey("Configs/MainButtons.ini"), "");
        var off = TestMenu("关闭", "[MainButtons]\nEnabled=False\n");
        check("不重开底板关闭的总开关", Red(off, 3) && !off.Output.ContainsKey("Configs/MainButtons.ini"), "");
        var conflict = TestMenu("占号", "[Button1]\nName=GomMenu1_2\n");
        string patch = conflict.Output.GetValueOrDefault("Configs/MainButtons.ini", "");
        check("避开原名和引用文件里的同名页", patch.Contains("Name=GomMenu1_2_1") && patch.Contains("Page=[@_GomButtonClick1_1]") &&
            conflict.Output["Envir/NPCs/00Default.txt"].Contains("[@_GomButtonClick1_1]"), patch);
        check("两种开服页都没有玩家", Red(conflict, 6) && Red(conflict, 9), "");
        File.AppendAllText(callback, "[@ButtonClick1]\n#ACT\nBREAK\n", Samples.Gbk);
        var duplicate = TestMenu("重名", "[MainButtons]\nEnabled=True\n");
        check("点击入口重名时不生成按钮", Red(duplicate, 3) && !duplicate.Output.ContainsKey("Configs/MainButtons.ini"), "");
    }

    public static int Host()
    {
        string[] parts = Path.GetRelativePath(Path.GetTempPath(), Environment.CurrentDirectory).Split(Path.DirectorySeparatorChar);
        if (parts is not [var folder, "按钮输出", "测试服"] ||
            !folder.StartsWith("GomImportCheckTests_", StringComparison.Ordinal) || !File.Exists("Server.MirDB")) return 2;
        Console.OutputEncoding = new UTF8Encoding(false);
        try
        {
            var start = TrialStart.Load(0, out var endpoint, true);
            if (!start.Started) throw new InvalidOperationException(string.Join("、", start.Problems.Take(3)));
            Console.WriteLine(endpoint.Port);
            Console.ReadLine();
            return 0;
        }
        finally { Envir.Main.Stop(); }
    }
}