using Server;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1008, "触发页去重")]
    public static async Task<string> TriggerPageOnce(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "触发页"));
        await StartWithScripts(lab, "main", token, node =>
        {
            WriteNpc(node, "RegressionGuide", """
                [@Main]
                #SAY
                首页内容
                <一/@One> <二/@Two> <三/@Lower>

                [@One]
                #ACT
                LOCALMESSAGE "QA-TP:一" System

                [@Two]【空】
                #ACT
                LOCALMESSAGE "QA-TP:二" System

                [@Lower]
                #ACT
                LOCALMESSAGE "QA-TP:三" System
                #if
                CHECK [5] 1
                #ACT
                LOCALMESSAGE "QA-TP:四" System
                """.Replace("【空】", " "));
            WriteNpc(node, Settings.DefaultNPCFilename, """
                [@_CustomCommand(QaA)]
                #ACT
                GOTO @Prize

                [@_CustomCommand(QaB)]
                #ACT
                GOTO @Prize

                [@_CustomCommand(QaC)]【空】
                #ACT
                GOTO @Prize

                [@PlayLevelUp]
                #ACT
                GOTO @Prize

                [@_CustomCommand(QaTwice)]
                #ACT
                LOCALMESSAGE "QA-TP:前" System

                [@_CustomCommand(QaTwice)]
                #ACT
                LOCALMESSAGE "QA-TP:后" System

                [@Prize]
                #ACT
                LOCALMESSAGE "QA-TP:奖" System
                """.Replace("【空】", " "));
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);
        foreach (string command in new[] { "QaA", "QaB", "QaC" })
            await Once(() => bot.Chat("@" + command, token), "QA-TP:奖", command);
        await Once(() => bot.Chat("@QaTwice", token), "QA-TP:前", "同一个触发页写了两处");

        uint npc = 0;
        foreach (var (page, text) in new[] { ("@One", "QA-TP:一"), ("@Two", "QA-TP:二"), ("@Lower", "QA-TP:三") })
        {
            npc = await OpenGuide(bot, token);
            await Once(() => bot.Select(npc, page, token), text, page);
        }
        return "三个触发页跳到同一页，触发一次只执行一遍；同一个触发页写两处只用前一处；页名后有空格、小写的条件段照常分开";

        async Task Once(Func<Task> act, string expected, string what)
        {
            await act();
            await Task.Delay(400, token);
            await bot.Ping(token);
            var seen = new List<string>();
            while (bot.HasBuffered<S.Chat>(IsMark)) seen.Add((await bot.Expect<S.Chat>(token, IsMark)).Message);
            Check.That(seen.Count == 1 && seen[0] == expected, $"{what} 应只有 {expected}，实际 {string.Join("、", seen)}");
        }

        static bool IsMark(S.Chat chat) => chat.Message.StartsWith("QA-TP:", StringComparison.Ordinal);
    }
}
