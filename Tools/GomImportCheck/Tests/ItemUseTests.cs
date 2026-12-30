using System.Diagnostics;
using System.Text;
using GomImportCheck.Import;
using Regression;
using Server.MirEnvir;
using S = ServerPackets;

namespace GomImportCheck.Tests;

internal static partial class ItemUseTests
{
    public static async Task Run(string work, (string File, string[] Arguments) self, Action<string, bool, string> check)
    {
        void Test(string what, bool ok, string detail = "") => check("双击道具：" + what, ok, detail);
        string version = ImportSamples.Version(Path.Combine(work, "道具版本"));
        string envir = Path.Combine(version, "Mir200", "Envir");
        void Put(string file, string text) => File.WriteAllText(Path.Combine(envir, file), text, Samples.Gbk);
        string db = Path.Combine(version, "Mud2", "DB");
        File.Move(Path.Combine(db, "StdItems.DB"), Path.Combine(db, "不用的样例表.bak"));
        string[] rows =
        [
            "Idx,Name,StdMode,Shape,AniCount,Weight,DuraMax,Price",
            "1,样例药,0,0,0,0,1,10",
            "2,样例捆药,31,9,0,0,1,90",
            "3,样例礼盒,31,12001,0,0,1,15",
            "4,无页礼盒,31,0,41,0,1,1",
            "5,空页礼盒,2,0,42,0,1,1",
            "6,停用礼盒,31,0,43,0,1,1",
            "7,错数礼盒,31,8,0,0,1,1",
            "8,缺件礼盒,31,7,0,0,1,1",
            "9,重名礼盒,31,6,0,0,1,1",
            "10,旧式捆药,31,5,0,0,1,1",
            "11,行走令,31,0,44,0,1,1",
            "12,样例任务票,41,0,0,0,1,1",
            "13,陌生令,76,2,44,0,1,1",
            "14,样例怪卷,3,66,0,0,1,1",
            "15,经验令,2,0,45,0,1,1",
            "16,普通卷,3,3,0,0,1,1",
            "17,属性药,0,0,0,0,1,1",
            "18,越界令,31,0,40001,0,1,1",
            "19,自指包,31,3,0,0,1,1",
            "20,过量包,31,4,0,0,1,1",
            "21,共页令,31,0,43,0,1,1",
            "22,同号包,31,10,0,0,1,1",
            "23,有页令,31,0,20010,0,1,1",
            "24,普通材料,42,0,0,0,1,1",
            "25,旧页留号,31,21,0,0,1,1",
            "26,无动作令,31,0,46,0,1,1",
            "27,重名内物,0,0,0,0,1,1",
            "28,重名内物,0,0,0,0,1,1",
            "29,模糊包,31,22,0,0,1,1",
            "30,共用奖励令,31,0,45,0,1,1",
            "31,二次行囊,2,2,0,0,2000,70",
            "32,全装修理剂,2,9,0,0,100,80",
            "33,储金凭证,31,0,47,0,1,100",
            "34,淬炼液,31,0,48,0,1,10",
            "35,另有动作,2,2,44,0,5000,70",
            "36,来源不明,2,2,0,0,0,70",
            "37,清泉液,2,0,49,0,1,10"
        ];
        File.WriteAllLines(Path.Combine(db, "StdItems.csv"), rows, Samples.Gbk);
        const string bundles = "9 样例药 3 1\n12001 样例药 2 1\n8 样例药 错\n7 没有的东西 1\n6 样例药 2\n6 样例药 3\n5 样例药\n3 自指包 1\n4 样例药 65536\n10 样例药 1\n21 样例药 1\n22 重名内物 2\n";
        Put("UnbindList.txt", bundles);
        Put("Market_Def/QFunction-0.txt", """
            [@StdModeFunc42]
            ; 空白
            [@StdModeFunc43]
            #IF
            CHECKNOSUCH 1
            #ACT
            GIVE 样例药 1
            [@StdModeFunc44]
            #IF
            #ACT
            GOHOME
            [@StdModeFunc45]
            #IF
            #ACT
            GIVEGOLD 3
            [@StdModeFunc20010]
            #ACT
            GIVE 样例药 1
            [@StdModeFunc46]
            #IF
            CHECKITEM 旧式捆药 1
            #ACT
            BREAK
            [@StdModeFunc47]
            #IF
            #ACT
            GIVE 金币 37
            BREAK
            [@StdModeFunc48]
            #IF
            CHECKITEMADDVALUE 1 3 < 9
            #ACT
            CHANGEITEMADDVALUE 1 3 + 1
            SENDMSG 6 锻造完成
            BREAK
            #ELSEACT
            GIVE 淬炼液 1
            SENDMSG 6 本次保留
            BREAK
            [@StdModeFunc49]
            #IF
            CHECKITEMADDVALUE 1 3 < 3
            #ACT
            CHANGEITEMADDVALUE 1 3 + 1
            #ELSEACT
            STOP
            [@自制发放]
            #IF
            CHECKITEM 旧式捆药 1
            #ACT
            GIVE 样例礼盒 1
            TAKE 旧式捆药 1
            """);
        Put("MonItems/样例鸡.txt", "1/10 样例捆药\n1/2 陌生令\n");
        Put("ShopItemList.txt", "0 样例礼盒 200 5 0 0 样例\n");
        string target = ImportSamples.Server(Path.Combine(work, "道具底板"));
        AddBaseMaterial(target);
        CheckChoices(work, version, target, Test);
        string defaults = Path.Combine(target, "Envir", "NPCs", "00Default.txt");
        File.AppendAllText(defaults, "#INSERT [NPCs/Old.txt]\r\n[@_UseItem(45)]\r\n#ACT\r\nGIVEGOLD 600\r\n");
        const string oldPages = "[@_UseItem(20021)]\r\n#ACT\r\nGIVEGOLD 1\r\n[@_useitem(44)]\r\n#ACT\r\nGIVEGOLD 700\r\n[@_UseItem(32767)]\r\n#ACT\r\nBREAK\r\n";
        File.WriteAllText(Path.Combine(target, "Envir", "NPCs", "Old.txt"), oldPages);
        var originalDefault = File.ReadAllBytes(defaults);
        string output = Path.Combine(work, "道具输出");
        var moved = Importer.Run(new() { Version = version, Server = target, Output = output, Trial = false, KeepWorld = true });
        var items = moved.Items.ToDictionary(i => i.Name);
        var server = moved.TestServer;
        string html = File.ReadAllText(ImportReport.Write(moved));
        string path = Path.Combine(output, "明细", "双击道具.csv");
        string[] table = File.Exists(path) ? File.ReadAllLines(path) : [];
        string Line(string name) => table.FirstOrDefault(line => line.Contains(name)) ?? "";
        bool actions = items["二次行囊"] is { Type: ItemType.Scroll, Shape: 16, Durability: 2, StackSize: 1 } &&
            items["全装修理剂"] is { Type: ItemType.Scroll, Shape: 17 };
        bool gold = items.TryGetValue("储金凭证", out var bar) && bar is { Type: ItemType.Script, Index: 701, Shape: 47, Price: 73 };
        bool luck = items["淬炼液"] is { Type: ItemType.Script, Shape: 48 };
        Test("按用途和持久登记传送次数、全装特修", actions, Line("二次行囊") + Line("全装修理剂"));
        Test("同名普通材料保留底板编号与售价并接入确定的金币页", gold, Line("储金凭证"));
        Test("武器幸运判断与调整在同一双击页", luck, Line("淬炼液"));
        Test("有触发的先用触发，缺次数不猜", items["另有动作"].Type == ItemType.Script && items["来源不明"].Type == ItemType.Nothing);
        Test("保留原表", File.ReadAllLines(Path.Combine(db, "StdItems.csv"), Samples.Gbk).SequenceEqual(rows) &&
            File.ReadAllText(Path.Combine(envir, "UnbindList.txt"), Samples.Gbk) == bundles);
        Test("旧式和扩展编号的拆包", items["样例捆药"].Shape == 20009 && items["旧式捆药"].Shape == 20005 &&
            items["样例礼盒"].Type == ItemType.Script && items["样例礼盒"].Shape > 0);
        Test("原有脚本和生成的拆包页不串号", items["同号包"].Type == ItemType.Script &&
            items["有页令"].Shape == 20010 && items["同号包"].Shape != 20010 &&
            items["同号包"].Shape != items["样例礼盒"].Shape);
        foreach (string name in new[] { "无页礼盒", "空页礼盒", "停用礼盒", "共页令", "错数礼盒", "缺件礼盒", "重名礼盒", "越界令", "自指包", "过量包", "模糊包", "无动作令" })
            Test(name + "保留原物并标明原表位置", items[name].Type == ItemType.Nothing && Line(name).Contains("StdItems.csv"));
        Test("底板引用页的编号保留", items["旧页留号"] is { Type: ItemType.Script, Shape: > 0 and not 20021 });
        Test("不从陌生类型猜用途", items["陌生令"].Type == ItemType.Nothing && Line("陌生令").Contains("待核"));
        Test("原有回城页和卷轴", items["行走令"].Type == ItemType.Script && items["普通卷"] is { Type: ItemType.Scroll, Shape: 1 });
        Test("报告分类和明细", html.Contains("双击道具.csv") && html.Contains("开箱") && Line("行走令").Contains("传送") &&
            Line("经验令").Contains("经验") && Line("样例任务票").Contains("任务") && Line("样例礼盒").Contains("开箱"));
        Test("列出掉落和商店", Line("样例捆药").Contains("样例鸡") && Line("样例捆药").Contains("样例掌柜"), Line("样例捆药"));
        Test("商城与脚本发放分开列，检查和收取不算来源", Line("样例礼盒").Contains("商城") && Line("样例礼盒").Contains("发放")
            && Line("旧式捆药").Contains("未找到"), Line("样例礼盒") + Line("旧式捆药"));
        Test("表内错误列出文件和行号", moved.Remarks.Any(r => r.Text.Contains("UnbindList.txt 第 3 行") && r.Text.Contains("数量")));
        Test("生成可试开的底板", server.Length > 0);
        if (server.Length == 0) return;

        short goldPage = items["经验令"].Shape, mapPage = items["行走令"].Shape;
        bool changed = items["经验令"].Type == ItemType.Script && goldPage is > 0 and not 45 and not 32767 &&
            mapPage is > 0 and not 44 and not 32767 && goldPage != mapPage;
        Test("底板主文件和引用文件占号时给两页各自换号", changed, $"{goldPage}, {mapPage}");
        Test("同页物品只换一次，避开原拆包和新拆包", items["共用奖励令"].Shape == goldPage &&
            new[] { "样例礼盒", "同号包", "旧页留号" }.All(name => items[name].Shape != goldPage && items[name].Shape != mapPage));
        Test("报告逐件标明原号与新号", Line("经验令").Contains($"双击页 45 改为 {goldPage}") &&
            Line("共用奖励令").Contains($"双击页 45 改为 {goldPage}") && Line("行走令").Contains($"双击页 44 改为 {mapPage}"));
        Test("换号不动底板原文件", originalDefault.SequenceEqual(File.ReadAllBytes(defaults)) &&
            File.ReadAllText(Path.Combine(target, "Envir", "NPCs", "Old.txt")) == oldPages);
        if (!changed) return;
        string main = File.ReadAllText(Path.Combine(server, "Envir", "NPCs", "00Default.txt"));
        Test("两边各有自己的脚本页", main.Contains($"[@_UseItem({goldPage})]") && main.Contains($"[@_UseItem({mapPage})]") &&
            main.Contains("[@_UseItem(45)]") && main.Contains("GIVEGOLD 600") &&
            !moved.SharedPages.Any(p => p.Equals("[@_UseItem(45)]", StringComparison.OrdinalIgnoreCase) || p.Equals("[@_UseItem(44)]", StringComparison.OrdinalIgnoreCase)) &&
            File.ReadAllText(Path.Combine(server, "Envir", "NPCs", "Old.txt")) == oldPages);

        ulong original = 0;
        string? afterUse = null;
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        string key = Guid.NewGuid().ToString("N")[..12];
        await Visit(1);
        if (OperatingSystem.IsWindows()) await Visit(2);
        await Visit(3);
        string pageFile = Path.Combine(server, "Envir", "NPCs", "00Default.txt");
        File.WriteAllText(pageFile, File.ReadAllText(pageFile).Replace("[@_UseItem(20009)]", "[@UnusedPack]"));
        await Visit(4);
        if (afterUse != null) await Visit(5);

        async Task Visit(int round)
        {
            var info = new ProcessStartInfo(self.File)
            {
                UseShellExecute = false, WorkingDirectory = server, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8, StandardInputEncoding = new UTF8Encoding(false)
            };
            foreach (string arg in self.Arguments.Append("--双击道具试开")) info.ArgumentList.Add(arg);
            using var host = Process.Start(info)!;
            var token = stop.Token;
            try
            {
                string? ready = await host.StandardOutput.ReadLineAsync(token);
                if (!int.TryParse(ready, out int port)) throw new InvalidOperationException("双击道具启动失败 " + ready);
                using var bot = new Bot();
                await LabPorts.Connect(bot, port, token);
                await bot.Enter("BundleQA", key, "礼包验收", round == 1, token);
                async Task<string> Request(string command)
                {
                    await host.StandardInput.WriteLineAsync(command);
                    return await host.StandardOutput.ReadLineAsync(token) ?? throw new InvalidOperationException("没有收到物品清单");
                }
                async Task Use(ulong id, bool success)
                {
                    await bot.Use(id, token);
                    var reply = await bot.Expect<S.UseItem>(token, u => u.UniqueID == id);
                    Test(success ? "拆开一包" : "未完成不扣原件", reply.Success == success);
                    await bot.Ping(token);
                }
                if (round == 5)
                {
                    string saved = await Request("用物 核对");
                    Test("使用后立即断开，重开核对穿戴、持久和金额", saved == afterUse, saved);
                    return;
                }
                if (round == 1)
                {
                    original = ulong.Parse(await Request("装满"));
                    await Use(original, false);
                    Test("满包仍是原编号，未另补一件", await Request("账") == $"{original},0,123");
                }
                else if (round is 2 or 3)
                {
                    string read = await Request("账");
                    Test("重开核对原编号和余额", read == $"{original},0,123", read);
                    if (read != $"{original},0,123") return;
                    using var hold = round == 2
                        ? File.Open(Path.Combine(server, Envir.AccountPath), FileMode.Open, FileAccess.Read, FileShare.None) : null;
                    await Request("腾空");
                    await Use(original, true);
                    string result = await Request("账");
                    Test("整包只拆一次，到账三件", result == "0,3,123", result);
                    if (round == 2)
                    {
                        string saved = await Request("存盘");
                        Test("阻止写入时发出存档报警", saved == "已报警", saved);
                        host.Kill();
                        await host.WaitForExitAsync(token);
                        return;
                    }
                    await Use(original, false);
                    Test("同一编号不能重复领取", await Request("账") == "0,3,123");
                    ulong extra = ulong.Parse(await Request("另包"));
                    await Use(extra, true);
                    Test("扩展编号按原表发两件", await Request("账") == "0,5,123");
                }
                else
                {
                    string read = await Request("账");
                    Test("再次开服逐笔核过，不留礼盒", read == "0,5,123", read);
                    string extra = await Request("未启用");
                    // 普通物品没有 UseItem 回包。等下一次心跳确认请求已处理，再从服务端查原件。
                    await bot.Use(ulong.Parse(extra), token);
                    await bot.Ping(token);
                    Test("停用礼盒没有改编号", await Request("未启用编号") == extra && await Request("账") == "0,5,123");
                    string missing = await Request("移除页面");
                    await Use(ulong.Parse(missing), false);
                    Test("运行时缺页也保留未拆原件", await Request("账") == $"{missing},5,123");
                    ulong reward = ulong.Parse(await Request("换号奖励"));
                    await Use(reward, true);
                    // 使用回包只说明道具已处理，双击脚本排在主循环的后续动作里。
                    var receipt = await bot.Expect<S.GainedGold>(token, seconds: 4);
                    string paid = await Request("账");
                    Test("换号只跑来表页一次，余额只增加三", receipt.Gold == 3 && bot.Gold == 126 && paid == $"{missing},5,126",
                        $"到账 {receipt.Gold}，客户端 {bot.Gold}，主循环 {paid}");
                    await Use(reward, false);
                    string repeated = await Request("账");
                    Test("原道具不能重复领取换号奖励", bot.Gold == 126 && repeated == $"{missing},5,126",
                        $"客户端 {bot.Gold}，主循环 {repeated}");
                    if (luck)
                    {
                        ulong oil = ulong.Parse(await Request("用物 保留"));
                        await Use(oil, false);
                        string unchanged = await Request("用物 核对");
                        Test("满运原瓶保留且没有替换编号", unchanged == $"{oil},0,5000,0,0,9,126", unchanged);
                    }
                    Test("保留物品的双击页", items["清泉液"].Type == ItemType.Script, Line("清泉液"));
                    if (actions && gold && luck && items["清泉液"].Type == ItemType.Script) afterUse = await UseActions(bot, Request, Test, token);
                }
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
                Test(round == 2 ? "测试进程中断" : "正常停服", round == 2 ? host.ExitCode != 0 : host.ExitCode == 0);
            }
        }
    }

    // 只在本测试新建的试搬目录里运行，使用隔离账号和合成物品，通过客户端协议双击、重登。
    public static async Task<int> Host()
    {
        var pieces = Path.GetRelativePath(Path.GetTempPath(), Environment.CurrentDirectory).Split(Path.DirectorySeparatorChar);
        if (pieces is not [var folder, "道具输出", "测试服"] ||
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
                await world.RunOnMainLoop(() =>
                {
                    var player = world.Players.Single();
                    var bag = player.Info.Inventory;
                    UserItem Make(string name) => world.CreateFreshItem(world.GetItemInfo(name)!);
                    if (order.StartsWith("用物 ", StringComparison.Ordinal))
                        Console.WriteLine(CheckUseAction(world, player, order[3..]));
                    else if (order == "装满")
                    {
                        player.Account.Gold = 123;
                        bag[0] = Make("样例捆药");
                        for (int i = 1; i < bag.Length; i++) bag[i] = Make("普通材料");
                        player.RefreshBagWeight();
                        Console.WriteLine(bag[0].UniqueID);
                    }
                    else if (order == "腾空")
                    {
                        Array.Clear(bag, 1, bag.Length - 1);
                        player.RefreshBagWeight();
                        Console.WriteLine("好");
                    }
                    else if (order == "存盘")
                    {
                        world.SaveAccounts();
                        Console.WriteLine(Envir.ConsoleSaveAlert.Length > 0 ? "已报警" : "正常");
                    }
                    else if (order is "换号奖励" or "另包" or "移除页面" or "未启用" or "未启用编号")
                    {
                        if (order != "未启用编号")
                        {
                            int slot = Array.FindIndex(bag, i => i == null);
                            bag[slot] = Make(order switch { "换号奖励" => "经验令", "另包" => "样例礼盒", "移除页面" => "样例捆药", _ => "停用礼盒" });
                            player.RefreshBagWeight();
                            Console.WriteLine(bag[slot].UniqueID);
                        }
                        else Console.WriteLine(bag.SingleOrDefault(i => i?.Info.Name == "停用礼盒")?.UniqueID ?? 0);
                    }
                    else
                    {
                        ulong first = bag.FirstOrDefault(x => x?.Info.Name is "样例捆药" or "样例礼盒")?.UniqueID ?? 0;
                        int count = bag.Where(x => x?.Info.Name == "样例药").Sum(x => (int)x.Count);
                        Console.WriteLine($"{first},{count},{player.Account.Gold}");
                    }
                });
            }
            return 0;
        }
        finally { world.Stop(); }
    }
}
