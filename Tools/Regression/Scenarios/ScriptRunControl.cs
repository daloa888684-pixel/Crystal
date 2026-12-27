using Server;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    private const string RunControlMain = """
        [@Main]
        #SAY
        首页内容
        <一/@Divide> <二/@Flag> <三/@Draw> <四/@Empty> <五/@Formula> <六/@Deep>
        <七/@Again> <八/@Twin> <九/@Nest> <十/@Turns> <十一/@Mob> <十二/@Fine>
        <十三/@Edge> <十四/@Work> <十五/@Hop>

        [@Fine]
        #SAY
        照常打开

        [@Divide]
        #ACT
        MOV C1 5
        CALC C1 / 0
        LOCALMESSAGE "QA-RUN-WRONG" System

        [@Flag]
        #IF
        CHECK [1999] 1
        #SAY
        不该成立
        #ELSESAY
        不成立

        [@Draw]
        #IF
        RANDOM -5
        #SAY
        不该成立
        #ELSESAY
        不成立

        [@Empty]
        #ACT
        GETRANDOMTEXT QaEmptyText.txt C1
        #SAY
        没有文本

        [@Formula]
        #ACT
        MOV U71 7
        FORMULATION 【长】 U71
        LOCALMESSAGE "QA-RUN-LONG:<$STR(U71)>" System

        [@Deep]
        #ACT
        MOV U71 7
        FORMULATION 【深】 U71
        LOCALMESSAGE "QA-RUN-DEEP:<$STR(U71)>" System

        [@Edge]
        #ACT
        MOV U71 7
        FORMULATION 【够】 U71
        LOCALMESSAGE "QA-RUN-EDGE:<$STR(U71)>" System

        [@Again]
        #SAY
        又一次
        #ACT
        GOTO @Again

        [@Twin]
        #ACT
        GOTO @Twin
        GOTO @Twin

        [@Nest]
        #ACT
        MOV U71 0
        While U71 < 1
        While U71 < 1
        While U71 < 1
        EndWhile
        EndWhile
        EndWhile
        LOCALMESSAGE "QA-RUN-WRONG" System

        [@Turns]
        #ACT
        LOOPGOTO @Turns 10000

        [@Work]
        #ACT
        MOV U71 0
        While U71 < 1500
        INC U71 1
        EndWhile
        GOTO @Worked

        [@Worked]
        #ACT
        LOCALMESSAGE "QA-RUN-WORK:<$STR(U71)>" System

        [@Hop]
        #ACT
        INC U72 1
        #IF
        SMALL U72 150
        #ACT
        GOTO @Hop
        #ELSEACT
        LOCALMESSAGE "QA-RUN-HOP:<$STR(U72)>" System

        [@Mob]
        #ACT
        PARAM1 regression 1
        PARAM2 20
        PARAM3 15
        MONGEN RegressionHen 3
        #SAY
        出怪完成
        """;

    private static void PrepareRunControl(string node)
    {
        string script = RunControlMain
            .Replace("【长】", "1" + string.Concat(Enumerable.Repeat("+1", 300)))
            .Replace("【深】", new string('(', 65) + "1" + new string(')', 65))
            .Replace("【够】", new string('(', 64) + "3" + new string(')', 64));
        WriteNpc(node, "RegressionGuide", script);
        WriteNpc(node, "QaEmptyText", "");
        WriteNpc(node, Settings.DefaultNPCFilename, """
            [@_CustomCommand(QaShop)]
            #ACT
            GOTO @BUY

            [@_CustomCommand(QaBad)]
            #ACT
            MOV C1 5
            CALC C1 / 0

            [@BUY]
            #SAY
            随身商店
            """);
        WriteNpc(node, Settings.MonsterNPCFilename, """
            [@_SPAWN(RegressionHen)]
            #ACT
            MOV C1 5
            CALC C1 / 0
            """);
        WriteNpc(node, Settings.RobotNPCFilename, """
            [@_TIME(#,#,#,#,#)]
            #ACT
            INC G71 1
            #IF
            CHECKMON 错 1 regression 1
            #ACT
            INC G71 10

            [@_TIME(*,#,#,#,#)]
            #ACT
            INC G72 1
            """);
    }

    [Scenario(1003, "脚本异常处理")]
    public static async Task<string> ScriptRunErrors(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "异常"));
        await StartWithScripts(lab, "main", token, PrepareRunControl);
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        uint npc = await OpenGuide(first, token);

        // 出错的页没有打开，玩家看到的还是首页，首页上的选项要接着能点。
        await first.Select(npc, "@Divide", token);
        await first.Expect<S.Chat>(token, chat => chat.Message.Contains("没有执行完", StringComparison.Ordinal));
        await first.Select(npc, "@Fine", token);
        await Shown("照常打开");
        Check.That(!first.HasBuffered<S.Chat>(chat => chat.Message == "QA-RUN-WRONG"), "出错以后还在往下执行");

        foreach (var (page, text) in new[] { ("@Flag", "不成立"), ("@Draw", "不成立"), ("@Empty", "没有文本") })
        {
            await Open(page);
            await Shown(text);
        }
        foreach (var (page, text) in new[] { ("@Formula", "QA-RUN-LONG:7"), ("@Deep", "QA-RUN-DEEP:7"), ("@Edge", "QA-RUN-EDGE:3") })
        {
            await Open(page);
            string prefix = text[..(text.LastIndexOf(':') + 1)];
            var chat = await first.Expect<S.Chat>(token, x => x.Message.StartsWith(prefix, StringComparison.Ordinal));
            Check.That(chat.Message == text, $"{page} 应为 {text}，实际 {chat.Message}");
        }

        await Open("@Mob");
        await Shown("出怪完成");
        await second.Until(() => second.Monsters.Count >= 3, token);

        await first.Chat("@QaBad", token);
        await first.Chat("@QaShop", token);
        await Shown("随身商店");
        await first.Expect<S.NPCGoods>(token);
        await first.Ping(token);
        await second.Ping(token);
        await lab.Stop();

        string log = File.ReadAllText(Path.Combine(evidence, "异常", $"server-{Lab.FirstPort}-reopen.log"));
        foreach (string expected in new[] { "RegressionGuide.txt｜第 15 行｜CALC", "｜第 28 行｜RANDOM", "｜第 36 行｜GETRANDOMTEXT",
            "00Default.txt｜第 8 行｜CALC", "00Monster.txt｜第 4 行｜CALC", "00Robot.txt｜第 5 行｜CHECKMON", "角色 QaRole001", "怪物 RegressionHen" })
            Check.That(log.Contains(expected, StringComparison.Ordinal), $"日志里没有「{expected}」");
        return "算式、判断、随机、随身商店和怪物页出错都只停那一次，日志写明文件和行号，首页接着能点，两个人都在线";

        async Task Open(string page)
        {
            await OpenGuide(first, token);
            await first.Select(npc, page, token);
        }

        async Task Shown(string text)
        {
            var page = await first.Expect<S.NPCResponse>(token, response => response.Page.Count > 0);
            Check.That(page.Page.Any(line => line.Contains(text, StringComparison.Ordinal)),
                $"应看到「{text}」，实际：{string.Join("/", page.Page)}");
        }
    }

    [Scenario(1004, "脚本执行次数上限")]
    public static async Task<string> ScriptRunLimits(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "上限"));
        await StartWithScripts(lab, "main", token, PrepareRunControl);
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        uint npc = 0;
        foreach (string page in new[] { "@Again", "@Twin", "@Nest", "@Turns" })
        {
            npc = await OpenGuide(first, token);
            await first.Select(npc, page, token);
            await first.Expect<S.Chat>(token, chat => chat.Message.Contains("没有执行完", StringComparison.Ordinal));
            await second.Ping(token);
            // 停下以后不会自己接着跑。
            await first.Ping(token);
            while (first.HasBuffered<S.NPCResponse>(_ => true)) await first.Expect<S.NPCResponse>(token);
            await Task.Delay(500, token);
            await first.Ping(token);
            Check.That(!first.HasBuffered<S.NPCResponse>(_ => true), $"{page} 停下以后还在跳");
            Check.That(!first.HasBuffered<S.Chat>(chat => chat.Message == "QA-RUN-WRONG"), $"{page} 停下以后还在往下执行");
        }

        // 正常的长循环、多次跳转不受影响，每点一次重新数。
        for (int i = 0; i < 2; i++)
        {
            await OpenGuide(first, token);
            await first.Select(npc, "@Work", token);
            var work = await first.Expect<S.Chat>(token, chat => chat.Message.StartsWith("QA-RUN-WORK:", StringComparison.Ordinal));
            Check.That(work.Message == "QA-RUN-WORK:1500", $"长循环没跑完：{work.Message}");
        }
        await OpenGuide(first, token);
        await first.Select(npc, "@Hop", token);
        var hop = await first.Expect<S.Chat>(token, chat => chat.Message.StartsWith("QA-RUN-HOP:", StringComparison.Ordinal), 30);
        Check.That(hop.Message == "QA-RUN-HOP:150", $"连续跳转没跑完：{hop.Message}");
        string ini = File.ReadAllText(Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Configs", "ScriptLimits.ini"));
        Check.That(ini.Contains("StepLimit=10000") && ini.Contains("JumpLimit=200"), "没有生成上限配置");
        return "来回跳、一页跳两处、三层循环、循环套自己都停得下来，别的玩家不卡；1500 圈的循环和 150 次跳转照常跑完";
    }

    [Scenario(1005, "怪物出生页层数")]
    public static async Task<string> MonsterPageDepth(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "层数"));
        await StartWithScripts(lab, "main", token, node =>
        {
            PrepareRunControl(node);
            WriteNpc(node, Settings.MonsterNPCFilename, """
                [@_SPAWN(RegressionHen)]
                #ACT
                PARAM1 regression 1
                PARAM2 20
                PARAM3 15
                MONGEN RegressionHen 1
                """);
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint npc = await OpenGuide(bot, token);
        int before = bot.Monsters.Count;
        await bot.Select(npc, "@Mob", token);
        await bot.Expect<S.NPCResponse>(token, page => page.Page.Any(line => line.Contains("出怪完成", StringComparison.Ordinal)));
        await bot.Ping(token);
        // 每只引出 8 层，第 9 只照常出现，不再往下引。
        Check.That(bot.Monsters.Count - before == 27, $"应多出 27 只，实际 {bot.Monsters.Count - before}");
        await lab.Stop();
        string log = File.ReadAllText(Path.Combine(evidence, "层数", $"server-{Lab.FirstPort}-reopen.log"));
        Check.That(log.Contains("怪物「RegressionHen」的事件页套了超过 8 层", StringComparison.Ordinal), "日志里没有写明哪只怪");
        return "一只引一只，到第 8 层停，服务端还在，日志写明怪名";
    }

    [Scenario(1006, "定时页各跑各的")]
    public static async Task<string> RobotPageIsolation(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "定时页"));
        await StartWithScripts(lab, "main", token, node =>
        {
            PrepareRunControl(node);
            WriteNpc(node, "RegressionGuide", """
                [@Main]
                #SAY
                首页内容
                #ACT
                LOCALMESSAGE "QA-ROBOT:<$STR(G71)>:<$STR(G72)>" System
                """);
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);
        await OpenGuide(bot, token);
        var chat = await bot.Expect<S.Chat>(token, x => x.Message.StartsWith("QA-ROBOT:", StringComparison.Ordinal));
        Check.That(chat.Message == "QA-ROBOT:1:1", $"两页应各跑一次，实际 {chat.Message}");
        return "同一时刻两页，前一页出错，后一页照常跑，各只跑一次";
    }
}
