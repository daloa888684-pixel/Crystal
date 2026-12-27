using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1019, "只有空格的行、关对话框和还没建的名单")]
    public static async Task<string> ScriptBlankLines(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "空行"));
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", string.Join('\n',
        [
            "[@Main]", "#SAY", "首页内容", "<空行/@Blank> <关/@Shut> <先关/@ShutTalk> <进/@Join> <出/@Leave> <清/@Wipe> <查/@Look>", "",
            "[@Blank]", "#IF", "   ", "LEVEL > 0", "\t", "#ACT", " ", "LOCALMESSAGE \"QA-LINE:成立\" System", "  \t ", "#ELSEACT", "   ",
            "LOCALMESSAGE \"QA-LINE:不成立\" System", "",
            "[@Shut]", "#ACT", "LOCALMESSAGE \"QA-LINE:关\" System", "CLOSE", "",
            "[@ShutTalk]", "#ACT", "CLOSE", "#SAY", "关了再说一句", "",
            "[@Leave]", "#ACT", "DELNAMELIST \"后来才建.txt\"", "LOCALMESSAGE \"QA-LINE:出\" System", "",
            "[@Wipe]", "#ACT", "CLEARNAMELIST \"后来才建.txt\"", "LOCALMESSAGE \"QA-LINE:清\" System", "",
            "[@Look]", "#IF", "CHECKNAMELIST \"后来才建.txt\"", "#ACT", "LOCALMESSAGE \"QA-LINE:在\" System", "#ELSEACT", "LOCALMESSAGE \"QA-LINE:不在\" System", "",
        ])));
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint npc = await OpenGuide(bot, token);
        string list = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Envir", "NameLists", "后来才建.txt");

        Check.That(await Says("Blank") == "成立", "条件里有只剩空格的行，整段就不成立了");

        // 名单还没建：删和清都当没事，也不会顺手建出来；建好以后马上起作用，不用重载。
        Check.That(await Says("Leave") == "出" && await Says("Wipe") == "清", "名单还没建，后面的命令没有跑");
        Check.That(!File.Exists(list) && await Says("Look") == "不在", "没有名单时不该建出来");
        Directory.CreateDirectory(Path.GetDirectoryName(list)!);
        File.WriteAllLines(list, [bot.Name, "别人"]);
        Check.That(await Says("Look") == "在" && await Says("Leave") == "出" && await Says("Look") == "不在", "名单后来才建，删名字没有起作用");
        Check.That(File.ReadAllLines(list).SequenceEqual(["别人"]), "别人的名字也被删了");
        Check.That(await Says("Wipe") == "清" && File.ReadAllText(list).Trim().Length == 0, "名单后来才建，清空没有起作用");

        Check.That(await Says("Shut") == "关", "CLOSE 那一页没有跑完");
        await bot.Expect<S.NPCResponse>(token, page => page.Page.Count == 0);
        await Open("ShutTalk");
        await bot.Expect<S.NPCResponse>(token, page => page.Page.Count == 0);
        await bot.Expect<S.NPCResponse>(token, page => page.Page.Any(row => row.Contains("关了再说一句", StringComparison.Ordinal)));

        // 日志是攒着写的，停服时才写全。
        await lab.Stop();
        string[] logs = Directory.GetFiles(Path.Combine(evidence, "空行"), "server-*.log").SelectMany(File.ReadAllLines).ToArray();
        Check.That(logs.Length > 0, "没有找到服务端日志");
        string[] noise = logs.Where(row => row.Contains("脚本报错｜") && row.Contains("RegressionGuide.txt｜")).ToArray();
        Check.That(noise.Length == 0, "写对了的行也报错：" + string.Join("\n", noise));
        return "只剩空格的行不算命令也不算条件；CLOSE 关掉对话框；名单后来才建，删名字和清空照样起作用";

        async Task Open(string key)
        {
            await bot.Call(npc, token);
            await bot.Expect<S.NPCResponse>(token, response => response.Page.Count > 0);
            await bot.Select(npc, "@" + key, token);
        }

        async Task<string> Says(string key)
        {
            await Open(key);
            return (await bot.Expect<S.Chat>(token, x => x.Message.StartsWith("QA-LINE:", StringComparison.Ordinal))).Message["QA-LINE:".Length..];
        }
    }

    [Scenario(1020, "脚本用制表符缩进和分隔")]
    public static async Task<string> ScriptTabs(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "缩进"));
        await StartWithScripts(lab, "main", token, node =>
        {
            string shared = Path.Combine(node, "Envir", "SystemScripts", "缩进引用.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(shared)!);
            File.WriteAllText(shared, "\t[@Shared]\n{\n\t#ACT\n\tLOCALMESSAGE\t\"QA-TAB:引用\"\tSystem\n}\n");
            WriteNpc(node, "RegressionGuide", string.Join('\n',
            [
                "[@Main]", "#SAY", "首页内容", "\t缩进的话\t照样显示 <成/@Pass> <否/@Fail> <指令/@Head> <跳/@Jump> <页/@Page> <引/@Shared> <注/@Note> <名/@Named>", "",
                "[@Pass]", "#IF", "\tLEVEL\t>\t0", "  \tLEVEL > 0", "#ACT", "\t\tMOV\tU31\t7", "\tLOCALMESSAGE\t\"QA-TAB:成 <$STR(U31)>\ta b\"\tSystem\t", "",
                "[@Fail]", "#IF", "\tLEVEL\t>\t60000", "#ACT", "LOCALMESSAGE \"QA-TAB:不该成\" System", "#ELSEACT", "\tLOCALMESSAGE \"QA-TAB:否\" System", "",
                "[@Head]", "\t#IF\t", "\tLEVEL > 60000", "\t#ACT", "\tLOCALMESSAGE \"QA-TAB:不该成\" System", "  #ELSEACT", "\tLOCALMESSAGE \"QA-TAB:指令\" System", "",
                "[@Jump]", "#ACT", "\tGOTO\t@Landing", "",
                "\t[@Landing]", "#ACT", "LOCALMESSAGE \"QA-TAB:跳到\" System", "",
                "  [@Page]", "#ACT", "LOCALMESSAGE \"QA-TAB:页\" System", "",
                "[@Note]", "#IF", "\t;说明", "\t//说明", "LEVEL > 0", "#ACT", "\t; 说明", "LOCALMESSAGE \"QA-TAB:注\" System", "",
                "[@Named] ;页名后面带说明", "#ACT ;说明", "LOCALMESSAGE \"QA-TAB:名\" System", "",
                "[@After]//下一页", "#ACT", "LOCALMESSAGE \"QA-TAB:串页\" System", "",
                "\t#INCLUDE\t[SystemScripts\\缩进引用.txt]\t@Shared",
            ]).Replace("\t#INCLUDE", "[@Shared]\n\t#INCLUDE", StringComparison.Ordinal));
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint npc = await OpenGuide(bot, token);
        string expected = "成 7\ta b；否；指令；跳到；页；引用；注；名";
        var said = new List<string>();
        foreach (string key in new[] { "Pass", "Fail", "Head", "Jump", "Page", "Shared", "Note", "Named" })
        {
            await bot.Call(npc, token);
            await bot.Expect<S.NPCResponse>(token, page => page.Page.Any(row => row.StartsWith("\t缩进的话\t照样显示", StringComparison.Ordinal)));
            await bot.Select(npc, "@" + key, token);
            await bot.Ping(token);
            string text = "没有反应";
            while (bot.HasBuffered<S.Chat>(_ => true))
                if ((await bot.Expect<S.Chat>(token)).Message is var message && message.StartsWith("QA-TAB:", StringComparison.Ordinal)) text = message["QA-TAB:".Length..];
            said.Add(text);
        }
        Check.That(string.Join("；", said) == expected, $"应当是「{expected}」，实际是「{string.Join("；", said)}」");

        await lab.Stop(); // 日志是攒着写的，停服时才写全。
        string[] noise = Directory.GetFiles(Path.Combine(evidence, "缩进"), "server-*.log").SelectMany(File.ReadAllLines)
            .Where(row => row.Contains("脚本报错｜") && (row.Contains("RegressionGuide.txt｜") || row.Contains("缩进引用"))).ToArray();
        Check.That(noise.Length == 0, "写对了的行也报错：" + string.Join("\n", noise));
        return "指令、页名、判断、动作前面有空格或制表符都认，参数用制表符隔开、页名后面带说明也认，对话文字和引号里的制表符不动";
    }
}
