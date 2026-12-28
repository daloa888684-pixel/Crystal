using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(335, "老 GOM 骰子动画和结果页顺序")]
    public static async Task<string> ClassicDiceWindow(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "骰子"));
        await lab.Start(Lab.FirstPort, token, "classic-gom-Player");
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint guide = await OpenGuide(bot, token);
        await bot.Select(guide, "@Dice", token);
        // 客户端收到无文字的对话会关闭旧窗口，之后才应看到这次骰子。
        var first = await bot.Expect<Packet>(token, p => p is S.NPCResponse or S.Roll);
        var second = await bot.Expect<Packet>(token, p => p is S.NPCResponse or S.Roll);
        Check.That(first is S.NPCResponse { Page.Count: 0 } &&
            second is S.Roll { Type: 0, AutoRoll: true, Result: 4, Page: "@DiceEnd" },
            $"对话和骰子的顺序或内容不符，收到 {first.GetType().Name}、{second.GetType().Name}");
        await bot.Ping(token);
        Check.That(!bot.HasBuffered<S.NPCResponse>(_ => true) && !bot.HasBuffered<S.Roll>(_ => true), "同一页重复发了窗口");
        await Task.Delay(300, token);
        await bot.Select(guide, "@DiceEnd", token);
        await bot.Expect<S.Chat>(token, p => p.Message == "QA-OLD:4:4");
        await Task.Delay(300, token);
        await bot.Select(guide, "@DiceEnd", token);
        await bot.Ping(token);
        Check.That(!bot.HasBuffered<S.Chat>(p => p.Message == "QA-OLD:4:4"), "结果页重复执行");
        return "旧窗口先收起，骰子照脚本演 4 点，结果页只走一次";
    }

    [Scenario(337, "物品框骰子和结果页")]
    public static async Task<string> ItemBoxRolls(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "框内点数"));
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", """
            [@Main]
            #ACT
            GIVEITEM RegressionPotion 1
            #SAY
            选一格
            <ITEMBOX:0:2:117:10:10:76:76:*><ITEMBOX:1:2:117:90:10:76:76:*>

            [@ItemIntoBox1]
            #ACT
            PLAYDICE 1 @Stopped
            LOCALMESSAGE "QA-BOX:中断" System
            MOV C1 5
            CALC C1 / 0

            [@Stopped]
            #ACT
            LOCALMESSAGE "QA-BOX:不应跳页" System

            [@ItemIntoBox0]
            #ACT
            MOV D0 2
            PLAYDICE 1 @Score
            LOCALMESSAGE "QA-BOX:放入" System

            [@ItemOutBox0]
            #ACT
            MOV D0 5
            PLAYDICE 1 @Score
            LOCALMESSAGE "QA-BOX:取回" System
            #SAY
            已取回

            [@Score]
            #ACT
            LOCALMESSAGE "QA-SCORE:<$ROLLRESULT>" System
            """));
        using var bot = await Join(1, Lab.FirstPort, true, token, multiItemBox: true);
        uint guide = await OpenGuide(bot, token);
        await bot.Expect<S.ItemBoxSlots>(token, x => x.Mode == 1 && x.Items.Length == 2);
        ulong id = bot.Bag.Values.First(x => x.ItemIndex == Fixture.Potion).UniqueID;
        await bot.Send(new ClientPackets.ItemBoxSlotPut { Slot = 1, UniqueID = id }, token);
        await bot.Expect<S.Chat>(token, x => x.Message == "QA-BOX:中断");
        await Task.Delay(300, token);
        await bot.Select(guide, "@Stopped", token);
        await bot.Ping(token);
        Check.That(!bot.HasBuffered<S.Roll>(_ => true) && !bot.HasBuffered<S.Chat>(x => x.Message == "QA-BOX:不应跳页"),
            "中断的页留下了骰子或可点的结果页");
        await bot.Send(new ClientPackets.ItemBoxSlotPut { Slot = 1, UniqueID = 0 }, token);
        foreach (bool put in new[] { true, false })
        {
            await Task.Delay(300, token);
            await bot.Send(new ClientPackets.ItemBoxSlotPut { Slot = 0, UniqueID = put ? id : 0 }, token);
            await bot.Expect<S.Chat>(token, x => x.Message == (put ? "QA-BOX:放入" : "QA-BOX:取回"));
            await CheckPageRoll(bot, guide, put ? 2 : 5, put ? "" : "已取回", token);
        }
        return "放入时直接显示骰子，取回时先显示文字，再播放骰子，两个结果页各到一次";
    }

    [Scenario(338, "触发页骰子和结果页")]
    public static async Task<string> TriggerRolls(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "触发点数"));
        await StartWithScripts(lab, "main", token, node =>
        {
            WriteNpc(node, "RegressionGuide", "[@Main]\n#SAY\n向导在这里\n");
            WriteNpc(node, Server.Settings.DefaultNPCFilename, """
                [@ClickNPC]
                #IF
                EQUAL <$STR(U73)> 1
                #ACT
                MOV D0 6
                PLAYDICE 1 @Score
                LOCALMESSAGE "QA-TRIGGER:有字" System
                #SAY
                这次的点数
                #ELSEACT
                MOV U73 1
                MOV D0 3
                PLAYDICE 1 @Score
                LOCALMESSAGE "QA-TRIGGER:无字" System

                [@Score]
                #ACT
                LOCALMESSAGE "QA-SCORE:<$ROLLRESULT>" System
                """);
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);
        foreach (bool say in new[] { false, true })
        {
            await OpenGuide(bot, token);
            await bot.Expect<S.Chat>(token, x => x.Message == (say ? "QA-TRIGGER:有字" : "QA-TRIGGER:无字"));
            await CheckPageRoll(bot, null, say ? 6 : 3, say ? "这次的点数" : "", token);
            await Task.Delay(300, token);
        }
        return "触发页有字和没字都能掷，每次都回到发出骰子的脚本";
    }

    private static async Task CheckPageRoll(Bot bot, uint? npc, int points, string caption, CancellationToken token)
    {
        await bot.Ping(token);
        Check.That(bot.HasBuffered<S.Roll>(_ => true), "已经执行了掷骰子动作，没收到骰子");
        if (caption.Length > 0)
        {
            var response = await bot.Expect<Packet>(token, x => x is S.Roll or S.NPCResponse);
            Check.That(response is S.NPCResponse page && page.Page.Any(s => s.Contains(caption)), "对话应当先于骰子");
        }
        npc ??= (await bot.Expect<S.NPCUpdate>(token)).NPCID;
        var roll = await bot.Expect<S.Roll>(token);
        Check.That(roll is { Type: 0, AutoRoll: true, Page: "@Score" } && roll.Result == points, "点数、动画或结果页不符");
        Check.That(!bot.HasBuffered<S.Roll>(_ => true) && !bot.HasBuffered<S.NPCResponse>(_ => true), "多发了骰子或对话");
        await Task.Delay(300, token);
        await bot.Select(npc.Value, roll.Page, token);
        await bot.Expect<S.Chat>(token, x => x.Message == $"QA-SCORE:{points}", 3);
        await bot.Expect<S.NPCResponse>(token);
        await Task.Delay(300, token);
        await bot.Select(npc.Value, roll.Page, token);
        await bot.Ping(token);
        Check.That(!bot.HasBuffered<S.Chat>(x => x.Message.StartsWith("QA-SCORE:")), "同一次点数重复进了结果页");
    }

    [Scenario(336, "离线挂机和管理下线分别提示")]
    public static async Task<string> OfflinePlayNotices(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "下线提示");
        await using var lab = new Lab(root, report);
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", """
            [@Main]
            #SAY
            <按分钟/@Minutes> <按间隔/@Interval> <管理下线/@Admin>

            [@Minutes]
            #ACT
            OFFLINEPLAY 5 1000

            [@Interval]
            #ACT
            OFFLINE 60 1000

            [@Admin]
            #ACT
            KICK
            """));
        byte? minutes = await Leave(1, "@Minutes");
        byte? interval = await Leave(2, "@Interval");
        byte? admin = await Leave(3, "@Admin");
        Check.That(minutes == 7 && interval == 7 && admin == 4,
            $"下线原因，按分钟 {minutes}，按间隔 {interval}，管理下线 {admin}");
        await lab.Stop();
        // 单路验收共用证据目录。三次下线都在本场景换好脚本、重开服务后发生。
        string file = Path.Combine(report, $"server-{Lab.FirstPort}-reopen.log");
        const string notice = "已下线，开始离线挂机。";
        string[] log = LabFiles.Read(() => File.ReadAllLines(file), token)
            .Where(line => line.Contains(notice, StringComparison.Ordinal)).ToArray();
        int first = log.Count(line => line.EndsWith("QaRole001 " + notice, StringComparison.Ordinal));
        int second = log.Count(line => line.EndsWith("QaRole002 " + notice, StringComparison.Ordinal));
        Check.That(log.Length == 2 && first == 1 && second == 1,
            $"离线挂机日志应为两人各一条，实际共 {log.Length} 条，第一人 {first} 条，第二人 {second} 条");
        return "两种离线挂机通知下次登录结算，管理下线仍用原提示";

        async Task<byte?> Leave(int id, string page)
        {
            using var bot = await Join(id, Lab.FirstPort, true, token);
            await bot.Select(await OpenGuide(bot, token), page, token);
            try { await bot.Expect<S.Chat>(token, _ => false); }
            catch (EndOfStreamException) when (bot.ClosedReason.HasValue) { return bot.ClosedReason; }
            throw new InvalidOperationException(page + " 没有收到下线通知");
        }
    }
}
