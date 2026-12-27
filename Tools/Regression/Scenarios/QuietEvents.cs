using Server;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1602, "事件页不关开着的对话和商店")]
    public static async Task<string> QuietEvents(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "事件页"));
        await StartWithScripts(lab, "main", token, node =>
        {
            WriteNpc(node, "RegressionGuide", """
                [@Main]
                #SAY
                首页内容
                <一/@Quiet> <二/@Hop> <三/@Loud> <四/@Dice> <五/@Click> <六/@Fill> <七/@OldDice> <八/@Box> <九/@Ask>

                [@Quiet]
                #ACT
                CHANGELEVEL 21
                #SAY
                升了一级
                <点我/@Click>

                [@Hop]
                #ACT
                CHANGELEVEL 22
                #SAY
                又升一级
                <点我/@Click>

                [@Loud]
                #ACT
                CHANGELEVEL 23
                #SAY
                还没说话

                [@Dice]
                #ACT
                CHANGELEVEL 24
                #SAY
                还没掷

                [@OldDice]
                #ACT
                CHANGELEVEL 25
                #SAY
                老骰子还没掷

                [@Box]
                #ACT
                CHANGELEVEL 26
                #SAY
                还没放东西

                [@Ask]
                #ACT
                CHANGELEVEL 27
                #SAY
                还没问

                [@Fill]
                #ACT
                ETOPENINPUTBOX @@InputString5
                CHANGELEVEL 21
                #SAY
                先填字

                [@InputString5]
                #ACT
                LOCALMESSAGE "QA-QUIET:填了" System

                [@Click]
                #SAY
                点到了
                """);
            WriteNpc(node, Settings.DefaultNPCFilename, """
                [@_LevelUp]
                #IF
                LEVEL == 21
                #ACT
                LOCALMESSAGE "QA-QUIET:静" System
                #IF
                LEVEL == 22
                #ACT
                GOTO @Hop2
                #IF
                LEVEL == 23
                #ACT
                GOTO @Speak
                #IF
                LEVEL == 24
                #ACT
                ROLLDIE @Rolled true
                #IF
                LEVEL == 25
                #ACT
                PLAYDICE 1 @Rolled
                #IF
                LEVEL == 26
                #ACT
                OPENUPGRADEDLG 请放入装备

                #IF
                LEVEL == 27
                #ACT
                GOTO @@InputString5

                [@InputString5]
                #ACT
                LOCALMESSAGE "QA-QUIET:答了" System

                [@UPGRADEDLGITEM]
                #ACT
                LOCALMESSAGE "QA-QUIET:放了" System

                [@Hop2]
                #ACT
                LOCALMESSAGE "QA-QUIET:跳" System

                [@Speak]
                #SAY
                恭喜升级
                <领奖/@Prize>

                [@Prize]
                #SAY
                领到了

                [@Rolled]
                #ACT
                LOCALMESSAGE "QA-QUIET:骰" System
                """);
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);

        foreach (var (page, text, mark) in new[] { ("@Quiet", "升了一级", "QA-QUIET:静"), ("@Hop", "又升一级", "QA-QUIET:跳") })
        {
            uint npc = await Open(page, text);
            await Mark(mark);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.NPCResponse>(_ => true), $"{page} 没有文字的升级页把开着的窗口换掉了");
            Check.That(!bot.HasBuffered<S.NPCUpdate>(_ => true), $"{page} 没有文字的升级页改了客户端记着的 NPC");
            await bot.Select(npc, "@Click", token);
            await Text("点到了");
        }

        await Open("@Loud", "还没说话");
        uint other = (await bot.Expect<S.NPCUpdate>(token)).NPCID;
        await Text("恭喜升级");
        await bot.Select(other, "@Prize", token);
        await Text("领到了");

        foreach (var (page, text) in new[] { ("@Dice", "还没掷"), ("@OldDice", "老骰子还没掷") })
        {
            await Open(page, text);
            await bot.Expect<S.Roll>(token);
            Check.That((await bot.Expect<S.NPCUpdate>(token)).NPCID == other, $"{page} 升级页的骰子没有挂在升级页上");
            await bot.Select(other, "@Rolled", token);
            await Mark("QA-QUIET:骰");
        }

        await Open("@Box", "还没放东西");
        await bot.Expect<S.ItemBox>(token, box => box.Mode == 1);
        await bot.Send(new C.ItemBoxPut { UniqueID = bot.Bag.Values.First(item => item.ItemIndex == Fixture.Sword).UniqueID }, token);
        await Mark("QA-QUIET:放了");

        await Open("@Ask", "还没问");
        var ask = await bot.Expect<S.NPCRequestInput>(token);
        Check.That(ask.NPCID == other, "升级页的输入框没有挂在升级页上");
        await bot.Send(new C.NPCConfirmInput { NPCID = ask.NPCID, PageName = ask.PageName, Value = "小明" }, token);
        await Mark("QA-QUIET:答了");

        await Open("@Fill", "先填字");
        var fill = await bot.Expect<S.NPCRequestInput>(token);
        await Mark("QA-QUIET:静");
        await bot.Send(new C.NPCConfirmInput { NPCID = fill.NPCID, PageName = fill.PageName, Value = "小明" }, token);
        await Mark("QA-QUIET:填了");
        return "升级页没有文字时，开着的对话还能接着点，跳一次页也一样；有文字的照样弹出，选项能点；升级页掷骰子、开放装备窗口、问玩家填字照常用；填到一半升级，填的字不作废";

        async Task Mark(string expected)
        {
            var chat = await bot.Expect<S.Chat>(token, line => line.Message.StartsWith("QA-QUIET:", StringComparison.Ordinal));
            Check.That(chat.Message == expected, $"应为 {expected}，实际 {chat.Message}");
        }

        async Task<uint> Open(string page, string text)
        {
            uint id = await OpenGuide(bot, token);
            while (bot.HasBuffered<S.NPCUpdate>(_ => true)) await bot.Expect<S.NPCUpdate>(token);
            await bot.Select(id, page, token);
            await Text(text);
            return id;
        }

        async Task Text(string text) =>
            await bot.Expect<S.NPCResponse>(token, response => response.Page.Any(line => line.Contains(text, StringComparison.Ordinal)));
    }
}
