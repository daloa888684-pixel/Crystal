using System.Diagnostics;
using System.Text;
using GomImportCheck.Import;
using Regression;
using S = ServerPackets;

namespace GomImportCheck.Tests;

internal static partial class SafetyTests
{
    public static void Grants(string work, Action<string, bool, string> check)
    {
        var r = Small(work, new()
        {
            ["QuestDiary/礼物.txt"] = """
                [@一份]
                {
                #IF
                #ACT
                ADDSKILL 缺少的招一 1
                GIVE 样例药 1
                }
                [@收取]
                {
                #IF
                #ACT
                TAKE 样例石 2
                }
                """
        }, """
            [@main]
            <领取/@礼包> <商店/@交易>
            [@礼包]
            #IF
            CHECK [73] 0
            #ACT
            ADDSKILL 雷电术 1
            ADDSKILL 缺少的招二 2
            GIVE 样例药 1
            GIVE 缺少的礼物 1
            GIVE 样例剑 1
            SET [73] 1
            [@交易]
            #IF
            CHECKGOLD 5
            #ACT
            TAKE 金币 5
            GIVE 样例药 1
            #SAY
            <返回/@main>
            [@空的一支]
            #IF
            CHECKGOLD 5
            #ACT
            GIVE 样例药 1
            #ELSEACT
            ADDSKILL 缺少的招十一 1
            SET [75] 1
            [@免费调用]
            #ACT
            GIVE 样例剑 1
            #CALL [\礼物.txt] @一份
            [@付费调用]
            #ACT
            TAKE 样例石 1
            #CALL [\礼物.txt] @一份
            [@收在子页]
            #ACT
            #CALL [\礼物.txt] @收取
            ADDSKILL 缺少的招三 1
            GIVE 样例剑 1
            [@分别调用]
            #ACT
            #CALL [\礼物.txt] @收取
            #CALL [\礼物.txt] @一份
            [@先收后选]
            #ACT
            TAKE 金币 1
            #SAY
            <选礼包/@礼包>
            [@跳转]
            #ACT
            TAKE 金币 5
            GOTO @中间
            [@中间]
            #ACT
            GOTO @礼包
            [@跨段]
            #IF
            #ACT
            TAKE 样例石 2
            #IF
            #ACT
            GIVE 缺少的礼物 1
            [@后收]
            #ACT
            GIVE 样例药 1
            ADDSKILL 缺少的招四 1
            GAMEGOLD - 2
            [@强化]
            #IF
            CHECKITEM 样例石 10
            #ACT
            TAKE 样例石 10
            skilllevel 雷电术 + 1 1 ; 按强化重数
            SENDMSG 6 已提升
            [@跨页强化]
            #ACT
            TAKE 样例石 10
            GOTO @强化页
            [@强化页]
            #ACT
            SKILLLEVEL 雷电术 = 1 1
            [@普通等级]
            #ACT
            SKILLLEVEL 雷电术 + 1
            SKILLLEVEL 雷电术 = 2 0
            [@读强化]
            #IF
            CHECKSKILL 雷电术 = 0 1
            #ACT
            TAKE 样例石 1
            GIVE 样例药 1
            [@条件]
            #IF
            CHECKNOSUCH 1
            #ACT
            ADDSKILL 缺少的招五 1
            GIVE 样例剑 1
            [@计算]
            #ACT
            CALCNOSUCH N1 N2
            GIVE 样例剑 1
            [@登记]
            #ACT
            ADDSKILL 缺少的招六 1
            SET [74] 1
            """, """
            [@Login]
            #IF
            ISNEWHUMAN
            #ACT
            GIVE 样例剑 1
            TAKEONITEM 样例剑 1
            ADDSKILL 缺少的招七 1
            ADDSKILL 雷电术 1
            [@TakeOnEx]
            #IF
            #ACT
            ADDSKILL 缺少的招八 1
            ADDSKILL 雷电术 1
            [@TakeOffEx]
            #IF
            #ACT
            DELSKILL 缺少的招八
            DELSKILL 雷电术
            [@OnKillMob]
            #IF
            #ACT
            SENDMSG 6 独立提示
            #IF
            #ACT
            TAKE 样例石 1
            #IF
            #ACT
            ADDSKILL 缺少的招九 1
            GIVE 样例药 1
            [@StdModeFunc7]
            #ACT
            ADDSKILL 缺少的招十 1
            GIVE 样例药 1
            """);
        string shop = r.Output["Envir/NPCs/店-3.txt"], all = r.Output["Envir/NPCs/00Default.txt"];
        void Check(string title, bool ok, string info = "") => check("发奖：" + title, ok, info);
        string Menu(string name) => Live(Page(shop, "[@" + name + "]"));
        string Event(string name) => Live(Page(all, "[@" + name + "]"));
        string package = Menu("礼包");
        Check("免费礼包只略去缺的奖励，保留条件和领取登记", package.Contains("[73] 0") &&
            package.Contains("GIVESKILL ThunderBolt 1|GIVE 样例药 1|GIVE 样例剑 1|SET [73] 1") && !package.Contains("缺少"), package);
        Check("按原文件行号列明跳过的奖励和原因", r.Findings.Count(f => f.File.EndsWith("店-3.txt") &&
            f.Line is 8 or 10 && f.Outcome == Outcome.No && f.Note.Contains("跳过") && f.Confirm) == 2);
        Check("未把免费礼包当作停用页", !r.Stopped.Any(s => s.Page == "[@礼包]"));
        Check("同一菜单可分别选择免费和正常付费", Menu("main").Contains("@礼包") && Menu("交易").Contains("TAKEGOLD 5|GIVE 样例药 1"));
        string shared = Live(Page(r.Output["Envir/QuestDiary/礼物.txt"], "[@一份]"));
        Check("公用页缺一奖，免费调用照常", Menu("免费调用").Contains("GIVE 样例剑 1|LOOPGOTO @一份 1") &&
            Menu("一份").Contains(@"#INCLUDE [QuestDiary\礼物.txt] @一份") && shared.Contains("GIVE 样例药 1") &&
            !shared.Contains("缺少"), Menu("一份") + " / " + shared);
        foreach (string title in new[] { "付费调用", "收在子页", "分别调用", "先收后选", "跳转", "跨段", "后收", "强化",
            "跨页强化", "强化页", "读强化", "条件", "计算", "登记", "空的一支" })
            Check(title + "整笔停用", Menu(title) == $"#ACT|LOCALMESSAGE \"{ScriptConverter.StoppedMessage}\" System", Menu(title));
        Check("普通技能等级保留", Menu("普通等级").Contains("SKILLLEVEL 雷电术 + 1|SKILLLEVEL 雷电术 = 2 0"), Menu("普通等级"));
        Check("强化原因注明重数", r.Findings.Any(f => f.Name == "SKILLLEVEL" && f.Outcome == Outcome.No && f.Note.Contains("重数")));
        Check("新人有装备、穿戴和可用技能", Event("_Login").Contains("GIVE 样例剑 1|TAKEONITEM 样例剑 武器|GIVESKILL ThunderBolt 1"), Event("_Login"));
        string on = Event(all.Contains("[@TakeOnEx]", StringComparison.OrdinalIgnoreCase) ? "TakeOnEx" : "_Equip");
        string off = Event(all.Contains("[@TakeOffEx]", StringComparison.OrdinalIgnoreCase) ? "TakeOffEx" : "_Unequip");
        Check("同一招穿上和卸下成对", on.Contains("GIVESKILL ThunderBolt 1") && off.Contains("REMOVESKILL ThunderBolt") &&
            !on.Contains("缺少") && !off.Contains("缺少"), on + " / " + off);
        string kill = Event("_KillMob");
        Check("先收后发的触发段保留更早的提示", kill.Contains("独立提示") && !kill.Contains("TAKE") && !kill.Contains("GIVE"), kill);
        string use = Event("_UseItem(7)");
        Check("双击消耗仍拦住并退原件", use.Contains(ScriptConverter.StoppedMessage) && use.EndsWith("GIVE 样例符 1") && !use.Contains("样例药"), use);
        Check("引擎载入无误", r.LoadProblems.Count == 0, string.Join("、", r.LoadProblems.Select(p => p.Message)));
    }

    public static async Task PlayGrants(string work, (string File, string[] Args) self, Action<string, bool, string> check)
    {
        string version = ImportSamples.Version(Path.Combine(work, "领奖样例"));
        string source = Path.Combine(version, "Mir200", "Envir", "Market_Def", "样例店-3.txt");
        File.WriteAllText(source, """
            [@main]
            #SAY
            <领一次/@Gift> <学招/@Learn> <提升/@Improve>
            [@Gift]
            #IF
            CHECK [73] 0
            #ACT
            GIVE 样例药 10
            ADDSKILL 缺少的招一 1
            GIVE 金币 17
            SET [73] 1
            SENDMSG 6 QA-GIFT
            #ELSEACT
            SENDMSG 6 QA-DONE
            [@Learn]
            #IF
            CHECKGOLD 10
            #ACT
            TAKE 金币 10
            GOTO @Teach
            [@Teach]
            #ACT
            ADDSKILL 缺少的招二 1
            GIVE 样例药 1
            [@Improve]
            #IF
            CHECKITEM 样例药 10
            #ACT
            TAKE 样例药 10
            SKILLLEVEL 雷电术 + 1 1
            """, Samples.Gbk);
        var import = Importer.Run(new()
        {
            Version = version, Server = ImportSamples.Server(Path.Combine(work, "领奖底板")),
            Output = Path.Combine(work, "领奖输出"), Trial = false
        });
        string server = import.TestServer;
        if (server.Length == 0) throw new InvalidOperationException("没有生成领奖试走目录");
        const int port = Lab.FirstPort;
        var start = new ProcessStartInfo(self.File)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = server,
            RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8
        };
        foreach (string arg in self.Args.Concat([Walk.HostArgument, server, port.ToString()])) start.ArgumentList.Add(arg);
        using var host = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(80));
        var token = timeout.Token;
        try
        {
            string? ready = await host.StandardOutput.ReadLineAsync(token);
            if (ready != "开好了") throw new InvalidOperationException("领奖试开失败 " + ready);
            using var bot = new Bot();
            await LabPorts.Connect(bot, port, token);
            await bot.Enter("GrantTrial", Guid.NewGuid().ToString("N")[..12], "领奖验收", true, token);
            await bot.Until(() => bot.Npcs.Values.Any(n => n.Name.Contains("样例掌柜")), token);
            uint npc = bot.Npcs.Values.First(n => n.Name.Contains("样例掌柜")).ObjectID;
            uint initial = bot.Gold, credit = bot.Credit;
            async Task Choose(string page)
            {
                await bot.Call(npc, token);
                await bot.Expect<S.NPCResponse>(token, r => r.Page.Any(x => x.Contains(page, StringComparison.OrdinalIgnoreCase)));
                await bot.Select(npc, page, token);
            }
            await Choose("@Gift");
            var product = (await bot.Expect<S.GainedItem>(token)).Item;
            await bot.Expect<S.Chat>(token, m => m.Message.Contains("QA-GIFT"));
            long before = bot.InitialInventory.OfType<UserItem>().Where(i => i.ItemIndex == product.ItemIndex).Sum(i => (long)i.Count);
            async Task Verify(string title)
            {
                await host.StandardInput.WriteLineAsync(product.ItemIndex.ToString());
                string? line = await host.StandardOutput.ReadLineAsync(token);
                long bag = bot.Bag.Values.Where(i => i.ItemIndex == product.ItemIndex).Sum(i => (long)i.Count);
                check(title, line == $"{initial + 17} {before + 10}" && bot.Gold == initial + 17 && bot.Credit == credit &&
                    bag == before + 10, $"主循环 {line}，客户端 {bot.Gold} {bag}，预期 {initial + 17} {before + 10}");
            }
            await Verify("免费领取后按实收对账");
            await Choose("@Gift");
            await bot.Expect<S.Chat>(token, m => m.Message.Contains("QA-DONE"));
            await Verify("已登记的奖励不重复");
            foreach (string page in new[] { "@Learn", "@Improve" })
            {
                await Choose(page);
                await bot.Expect<S.Chat>(token, m => m.Message.Contains(ScriptConverter.StoppedMessage));
                await Verify(page + " 不收费、不收材料");
            }
        }
        finally
        {
            host.StandardInput.Close();
            var log = host.StandardOutput.ReadToEndAsync();
            if (!host.WaitForExit(10000)) { host.Kill(); await host.WaitForExitAsync(); }
            string text = await log;
            check("领奖试走退出", host.ExitCode == 0, text.Length > 200 ? text[^200..] : text);
        }
    }
}
