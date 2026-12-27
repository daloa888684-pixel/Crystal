using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1022, "定时页里的变量和用物品前拦下")]
    public static async Task<string> ScriptTimedText(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "定时"));
        await StartWithScripts(lab, "main", token, node =>
        {
            WriteNpc(node, "RegressionGuide", """
                [@Main]
                #SAY
                首页内容 <存/@Save> <拿/@Take>

                [@Save]
                #ACT
                MOV A71 甲乙
                MOV G71 7
                LOCALMESSAGE "QA-TIMED:存好" System

                [@Take]
                #ACT
                GIVEITEM RegressionPotion 2
                LOCALMESSAGE "QA-TIMED:拿到" System
                """);
            WriteNpc(node, "00Robot", """
                [@_TIME(*,#,#,#,#)]
                #IF
                EQUAL <$STR(A71)> 甲乙
                LARGE <$STR(G71)> 6
                #ACT
                MOV A72 <$DATETIME>
                GLOBALMESSAGE "QA-TIMED:<$STR(A71)>|<$STR(G71)>|<$USERCOUNT>|<$STR(A72)>|<$TIMEUNIXS>|<$YEAR>|<$USERNAME>" System
                """);
            WriteNpc(node, "00Default", """
                [@_UseItemBefore]
                #ACT
                STOP
                LOCALMESSAGE "QA-TIMED:拦下" System
                """);
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint npc = await OpenGuide(bot, token);
        await Click("Save", "存好");

        string timed = await Said(90);
        string[] parts = timed.Split('|');
        Check.That(parts.Length == 7 && parts[0] == "甲乙" && parts[1] == "7" && parts[2] == "1" && DateTime.TryParse(parts[3], out _) && long.TryParse(parts[4], out _) && int.TryParse(parts[5], out _),
            $"定时页的公告没有换成内容：{timed}");
        Check.That(parts[6] == "<$USERNAME>", "定时页没有玩家，名字应当原样留着：" + parts[6]);

        await OpenGuide(bot, token);
        await Click("Take", "拿到");
        await bot.Ping(token);
        await bot.Use(bot.Bag.Values.First(item => item.ItemIndex == Fixture.Potion).UniqueID, token);
        Check.That(await Said(10) == "拦下", "用物品前的页没有执行");
        var used = await bot.Expect<S.UseItem>(token);
        Check.That(!used.Success, "用物品前写了 STOP，物品还是用掉了");
        return "定时页的公告、判断和存变量里，全局变量、人数、时间都换成内容；用物品前的页写 STOP 拦得下，物品不少";

        async Task Click(string key, string answer)
        {
            await bot.Select(npc, "@" + key, token);
            Check.That(await Said(10) == answer, key + " 没有执行");
        }

        async Task<string> Said(int seconds)
        {
            for (int i = 0; i < seconds * 5; i++)
            {
                await bot.Ping(token);
                if (bot.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("QA-TIMED:", StringComparison.Ordinal)))
                    return (await bot.Expect<S.Chat>(token, chat => chat.Message.StartsWith("QA-TIMED:", StringComparison.Ordinal))).Message["QA-TIMED:".Length..];
                await Task.Delay(200, token);
            }
            return "";
        }
    }
}
