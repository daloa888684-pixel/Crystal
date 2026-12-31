using System.Diagnostics;
using System.Text;
using Regression;
using S = ServerPackets;
using GomImportCheck.Import;
using Server.MirEnvir;

namespace GomImportCheck.Tests;

internal static partial class SafetyTests
{
    public static ImportResult Products(string work, Action<string, bool, string> check)
    {
        void Check(string what, bool ok, string info = "") => check("交易成品：" + what, ok, info);
        string version = ImportSamples.Version(Path.Combine(work, "成品样例"));
        string envir = Path.Combine(version, "Mir200", "Envir");
        string goods = Path.Combine(version, "Mud2", "DB", "StdItems.DB");
        File.WriteAllBytes(goods, Samples.Paradox(
            [("Idx", 4, 4), ("Name", 1, 20), ("StdMode", 4, 4), ("Shape", 4, 4), ("Looks", 4, 4), ("DuraMax", 4, 4), ("OverLap", 4, 4)],
            [
                [0, "样例药", 0, 0, 200, 1, 100],
                [1, "样例披风", 93, 6, 34, 2000, 0],
                [2, "样例战衣", 94, 5, 32, 3000, 0],
                [3, "老装备", 93, 7, 36, 3000, 0],
                [4, "样例矿渣", 42, 0, 201, 1, 0],
                [5, "样例印记", 47, 0, 220, 1, 0],
                [6, "样例护衣", 93, 2, 31, 3000, 0],
                [7, "样例铁", 43, 0, 221, 1, 0]
            ]));
        string original = Path.Combine(envir, "Market_Def", "样例店-3.txt");
        File.WriteAllText(original, """
            [@main]
            #SAY
            <领材料/@Supplies> <领取/@Free> <合成/@Make> <兑换/@Pay> <裁缝/@Craft>
            [@Supplies]
            #ACT
            GIVE 样例药 6
            GIVE 金币 50
            SENDMSG 6 QA-PREPARED
            [@Free]
            #ACT
            GIVE 样例披风 1
            [@Make]
            #IF
            CHECKITEM 样例药 2
            #ACT
            TAKE 样例药 2
            GIVE 样例披风 1
            SENDMSG 6 QA-MADE
            [@Pay]
            #IF
            CHECKGOLD 10
            #ACT
            TAKE 金币 10
            GOTO @Transfer
            [@Transfer]
            #ACT
            #CALL [\供货.txt] @发货
            [@PayLater]
            #ACT
            #CALL [\供货.txt] @收取
            GIVE 样例护衣 1
            [@Craft]
            #IF
            CHECKITEM 样例药 2
            #ACT
            TAKE 样例药 2
            GIVE 样例战衣 1
            SENDMSG 6 QA-CRAFT
            [@Base]
            #ACT
            TAKE 样例药 1
            GIVE 老装备 1
            [@Material]
            #ACT
            TAKE 样例药 1
            GIVE 样例矿渣 1
            GIVE 样例印记 1
            [@Choice]
            #IF
            CHECKGOLD 10
            #ACT
            TAKE 金币 10
            GIVE 样例战衣 1
            #ELSEACT
            GIVE 样例披风 1
            """, Samples.Gbk);
        File.WriteAllText(Path.Combine(envir, "QuestDiary", "供货.txt"), """
            [@发货]
            {
            #ACT
            GIVE 样例护衣 1
            }
            [@收取]
            {
            #ACT
            TAKE 样例药 2
            }
            """, Samples.Gbk);
        byte[] before = File.ReadAllBytes(original);
        string output = Path.Combine(work, "成品输出");
        string table = Directory.CreateDirectory(Path.Combine(output, "对照表")).FullName;
        var rules = Tables.DefaultFields();
        rules.Add(new("分类", "94", "StdMode", "Armour", "", "样例自定装备"));
        Tables.WriteFields(Path.Combine(table, Tables.Fields), rules);
        var result = Importer.Run(new()
        {
            Version = version, Server = ImportSamples.Server(Path.Combine(work, "成品底板")),
            Output = output, Trial = false
        });

        string shop = File.ReadAllText(Path.Combine(result.TestServer, "Envir", "NPCs", "样例店-3.txt"));
        string Active(string name) => Live(Page(shop, "[@" + name + "]"));
        Check("分类由最终采用的物品决定", Envir.Main.GetItemInfo("样例披风")?.Type == ItemType.Nothing &&
            Envir.Main.GetItemInfo("样例战衣")?.Type == ItemType.Armour && Envir.Main.GetItemInfo("老装备")?.Type == ItemType.Helmet);
        foreach (string page in new[] { "Make", "Pay", "PayLater" })
        {
            string act = Active(page);
            Check(page + " 在收取前停用", act.Contains(ScriptConverter.StoppedMessage) &&
                !act.Contains("TAKE") && !act.Contains("GIVE") && !act.Contains("GOTO") && !act.Contains("QA-MADE"), act);
        }
        Check("主菜单和免费领取保留", Active("main").Contains("@Craft") && Active("Free").Contains("GIVE 样例披风 1"), Active("Free"));
        Check("公用发货页不被收费入口一并封掉", Live(Page(result.Scan.Output["Envir/QuestDiary/供货.txt"], "[@发货]")).Contains("GIVE 样例护衣 1"));
        Check("手填分类和保留底板装备照常", Active("Craft").Contains("TAKE 样例药 2|GIVE 样例战衣 1") &&
            Active("Base").Contains("TAKE 样例药 1|GIVE 老装备 1"), Active("Craft") + " / " + Active("Base"));
        Check("普通材料和明确保留的脚本物品照常", Active("Material").Contains("TAKE 样例药 1|GIVE 样例矿渣 1|GIVE 样例印记 1"), Active("Material"));
        Check("正反两支不串账", Active("Choice").Contains("TAKEGOLD 10|GIVE 样例战衣 1|#ELSEACT|GIVE 样例披风 1"), Active("Choice"));
        Check("报告给出收取页和外部发货原行", result.Scan.Stopped.Any(s => s.File.EndsWith("样例店-3.txt") &&
            s.Page == "[@Pay]" && s.Why.Contains("供货.txt") && s.Why.Contains("第 4 行") && s.Why.Contains("样例护衣")));
        Check("原始数据分类和来源能追查", result.Remarks.Any(r => r.Skipped && r.Text.Contains("StdItems.DB") && r.Text.Contains("93") && r.Text.Contains("样例披风")));
        Check("原脚本没改", before.SequenceEqual(File.ReadAllBytes(original)));
        return result;
    }

    public static int ProductHost()
    {
        string[] location = Path.GetRelativePath(Path.GetTempPath(), Environment.CurrentDirectory).Split(Path.DirectorySeparatorChar);
        if (location is not [var folder, "成品输出", "测试服"] ||
            !folder.StartsWith("GomImportCheckTests_", StringComparison.Ordinal) || !File.Exists("Server.MirDB")) return 2;
        Console.OutputEncoding = new UTF8Encoding(false);
        return Walk.Host(Environment.CurrentDirectory, Lab.FirstPort);
    }

    public static async Task TryProducts(string server, (string File, string[] Args) self, Action<string, bool, string> check)
    {
        var start = new ProcessStartInfo(self.File)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = server,
            RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8
        };
        foreach (string arg in self.Args.Append("--成品试开")) start.ArgumentList.Add(arg);
        using var host = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(75));
        var token = timeout.Token;
        try
        {
            string? ready = await host.StandardOutput.ReadLineAsync(token);
            if (ready != "开好了") throw new InvalidOperationException("成品试走未启动 " + ready);
            using var bot = new Bot();
            await LabPorts.Connect(bot, Lab.FirstPort, token);
            await bot.Enter("ProductTrial", Guid.NewGuid().ToString("N")[..12], "成品验收", true, token);
            await bot.Until(() => bot.Npcs.Values.Any(n => n.Name.Contains("样例掌柜")), token);
            await Walk.WaitForLogin(bot, token);
            uint npc = bot.Npcs.Values.First(n => n.Name.Contains("样例掌柜")).ObjectID;
            async Task Choose(string page)
            {
                await bot.Call(npc, token);
                await bot.Expect<S.NPCResponse>(token, r => r.Page.Any(x => x.Contains(page, StringComparison.OrdinalIgnoreCase)));
                await bot.Select(npc, page, token);
            }

            uint gold = bot.Gold + 50, credit = bot.Credit;
            await Choose("@Supplies");
            var stock = (await bot.Expect<S.GainedItem>(token)).Item;
            await bot.Expect<S.Chat>(token, c => c.Message.Contains("QA-PREPARED"));
            // 不同底板可能合成一叠，也可能分成六件。按所有实收编号核对。
            var issued = bot.Bag.Values.Where(i => i.ItemIndex == stock.ItemIndex).ToDictionary(i => i.UniqueID, i => i.Count);
            async Task Ledger(string title, int amount)
            {
                await host.StandardInput.WriteLineAsync(stock.ItemIndex.ToString());
                string? value = await host.StandardOutput.ReadLineAsync(token);
                var items = bot.Bag.Values.Where(i => i.ItemIndex == stock.ItemIndex).ToList();
                int current = items.Sum(i => (int)i.Count);
                bool kept = items.All(i => issued.TryGetValue(i.UniqueID, out var count) && i.Count > 0 && i.Count <= count);
                check(title, value == $"{gold} {amount}" && bot.Gold == gold && bot.Credit == credit &&
                    issued.Values.Sum(c => (int)c) == 6 && kept && current == amount,
                    $"主循环 {value}，客户端 {bot.Gold} {current}，预期 {gold} {amount}");
            }
            await Ledger("备好材料和余额", 6);
            foreach (string page in new[] { "@Make", "@Pay" })
            {
                await Choose(page);
                await bot.Expect<S.Chat>(token, m => m.Message.Contains(ScriptConverter.StoppedMessage));
                await Ledger(page + " 保留余额、材料编号和数量", 6);
            }
            await Choose("@Craft");
            var product = (await bot.Expect<S.GainedItem>(token, p => p.Item.ItemIndex != stock.ItemIndex)).Item;
            await bot.Expect<S.Chat>(token, m => m.Message.Contains("QA-CRAFT"));
            await Ledger("正常成品只扣约定数量", 4);
            await bot.Until(() => bot.Items.ContainsKey(product.ItemIndex), token);
            check("实际收到一件有穿戴分类的成品", product.Count == 1 && product.UniqueID != stock.UniqueID &&
                bot.Items[product.ItemIndex].Type == ItemType.Armour, bot.Items[product.ItemIndex].Name);
        }
        finally
        {
            host.StandardInput.Close();
            var reading = host.StandardOutput.ReadToEndAsync();
            if (!host.WaitForExit(10000)) { host.Kill(); await host.WaitForExitAsync(); }
            string text = await reading;
            check("成品试走退出", host.ExitCode == 0, text.Length > 200 ? text[^200..] : text);
        }
    }
}
