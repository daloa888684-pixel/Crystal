using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1012, "判断写错时按不成立算")]
    public static async Task<string> ScriptConditions(string root, string evidence, CancellationToken token)
    {
        string[] broken =
        [
            "CHECKGOLDD >= 1", "没有这种判断 1", "CHECKGOLD 1", "LEVEL 1", "CHECKPKPOINT 0", "CHECKCREDIT 0", "GROUPCOUNT 1",
            "PETCOUNT 0", "PETLEVEL 0", "HASBAGSPACE 1", "CHECKREBIRTH 0", "CHECK [1]", "CHECK 1 0", "CHECKQUEST 1", "CHECKRANGE 10 10",
            "CHECKMON >= 0", "CHECKHUM >= 0", "CHECKSTRENGTHEN 0 >=", "AFFORDGATE 1", "AFFORDGUARD 1", "AFFORDWALL 1", "AFFORDSIEGE 1",
            "CHECKITEMFLAG", "CHKVAR", "CHECKMAP", "HOUR", "RANDOM",
            "CHECKGOLD => 1", "LEVEL ? 1", "HASBAGSPACE => 1", "PETCOUNT => 0", "CHECKHUM => 0 regression 1", "CHECKMON => 0 regression 1",
            "CHECKEXACTMON RegressionHen => 0 regression 1", "NOT CHECKGOLD => 1", "NOT CHECKGOLD > 很多", "NOT LEVEL > 很高",
            "PETLEVEL >= 0", "PETLEVEL < 9", "HASGT", "CHECKTIMER QaNone > 0",
        ];
        string[] right =
        [
            "CHECKGOLD >= 1", "LEVEL >= 1", "HASBAGSPACE >= 1", "PETCOUNT == 0", "NOT CHECKGOLD < 1", "NOT CHECKNAMELIST QaNoSuchList.txt",
            "CHECKHUM >= 1 regression 1", "NOT HASGT", "CHECKTIMER QaNone == 0", "CHECKTIMER QaWait > 100", "CHECKTIMER QaWait <= 500", "CHECKTIMER QaWorld > 100", "//说明\n;说明\nLEVEL >= 1",
        ];
        string[] all = [.. broken, .. right];
        var pages = all.Select((line, i) =>
            $"[@P{i}]\n#IF\n{line}\n#ACT\nLOCALMESSAGE \"QA-IF:成立\" System\n#ELSEACT\nLOCALMESSAGE \"QA-IF:不成立\" System\n").ToList();
        pages.Add("[@Timers]\n#ACT\nSETTIMER QaWait 500 0\nSETTIMER QaWorld 500 0 true\nLOCALMESSAGE \"QA-IF:计时\" System\n");
        pages.Add("[@Mob]\n#ACT\nPARAM1 regression 1\nPARAM2 20\nPARAM3 15\nMONGEN RegressionHen 1\n");
        string links = string.Join("\n", pages.Select(page => $"<选/{page[1..page.IndexOf(']')]}>"));

        await using var lab = new Lab(root, Path.Combine(evidence, "判断"));
        await StartWithScripts(lab, "main", token, node =>
        {
            WriteNpc(node, "RegressionGuide", "[@Main]\n#SAY\n首页内容\n" + links + "\n\n" + string.Join("\n", pages));
            WriteNpc(node, Server.Settings.MonsterNPCFilename, """
                [@_SPAWN(RegressionHen)]
                #IF
                CHECKGOLD >= 0
                #ACT
                GLOBALMESSAGE "QA-MOB:成立" System
                #ELSEACT
                GLOBALMESSAGE "QA-MOB:不成立" System
                #IF
                LEVEL >= 0
                #ACT
                GLOBALMESSAGE "QA-MOB:等级" System
                """);
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint npc = await OpenGuide(bot, token);
        await Say("Timers");
        var wrong = new List<string>();
        for (int i = 0; i < all.Length; i++)
        {
            string expected = i < broken.Length ? "QA-IF:不成立" : "QA-IF:成立", said = await Say("P" + i);
            if (said != expected) wrong.Add($"「{all[i]}」{said[6..]}");
        }
        await bot.Call(npc, token);
        await bot.Expect<S.NPCResponse>(token, response => response.Page.Count > 0);
        await bot.Select(npc, "@Mob", token);
        string first = await Mob(), second = await Mob();
        if (first != "QA-MOB:不成立" || second != "QA-MOB:等级") wrong.Add($"怪物页 {first}、{second}");
        Check.That(wrong.Count == 0, "判断结果不对：" + string.Join("；", wrong));

        await lab.Stop();
        string file = Path.Combine(evidence, "判断", $"server-{Lab.FirstPort}-reopen.log");
        string[] log = LabFiles.Read(() => File.ReadAllLines(file), token)
            .Where(line => line.Contains("脚本报错｜")).ToArray();
        Check.That(log.Any(line => line.Contains("｜CHECKGOLDD｜")) && log.Any(line => line.Contains("｜没有这种判断｜")) &&
            log.Any(line => line.Contains("比较符「=>」不对")), "写错的判断没有写进日志");
        return $"{broken.Length} 种写错或看不了的判断都按不成立算，{right.Length} 种写对的照常成立，怪物页里要看玩家的判断不成立，日志写了哪一行";

        async Task<string> Say(string key)
        {
            await bot.Call(npc, token);
            await bot.Expect<S.NPCResponse>(token, response => response.Page.Count > 0);
            await bot.Select(npc, "@" + key, token);
            return (await bot.Expect<S.Chat>(token, x => x.Message.StartsWith("QA-IF:", StringComparison.Ordinal) ||
                x.Message.Contains("没有执行完", StringComparison.Ordinal))).Message;
        }
        async Task<string> Mob() => (await bot.Expect<S.Chat>(token, x => x.Message.StartsWith("QA-MOB:", StringComparison.Ordinal))).Message;
    }
}
