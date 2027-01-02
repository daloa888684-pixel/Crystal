using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1023, "结果放进临时变量")]
    public static async Task<string> ScriptTempResults(string root, string evidence, CancellationToken token)
    {
        // 命令，显示的内容，应当看到什么（* 是有内容就行）。角色出生带 1 瓶药，再给 3 瓶
        (string Act, string Show, string Expected)[] cases =
        [
            ("", "<$STR(N71)>|<$STR(P7)>|<$STR(D7)>|<$STR(M71)>|[<$STR(S71)>]", "0|0|0|0|[]"),
            ("GETITEMSNUMBER RegressionPotion N1", "<$STR(N1)>", "4"),
            ("GETITEMCOUNT 0 RegressionPotion P1", "<$STR(P1)>", "4"),
            ("GETMAPHUMCOUNT 0 0 N2", "<$STR(N2)>", "0"),
            ("GETPOSENAME S1", "[<$STR(S1)>]", "[]"),
            ("FORMULATION (1+2)*3 N3", "<$STR(N3)>", "9"),
            ("CALCPER 300 15 D1", "<$STR(D1)>", "45"),
            ("CALCUMOD 11 2 N4 N5", "<$STR(N4)>,<$STR(N5)>", "5,1"),
            ("MUL N6 6 7", "<$STR(N6)>", "42"),
            ("STRLEN N7 你好", "<$STR(N7)>", "2"),
            ("STRSUB S2 屠龙刀 1 2", "<$STR(S2)>", "屠龙"),
            ("GETTIME S3 yyyy", "<$STR(S3)>", "*"),
            ("RANDOMNUM N8 5 5", "<$STR(N8)>", "5"),
            ("ADDTEXTLIST ..\\QuestDiary\\临时结果.txt 第一行⏎GETLISTSTRING ..\\QuestDiary\\临时结果.txt 0 S4", "<$STR(S4)>", "第一行"),
            ("VAR String GLOBAL 样例姓名⏎VAR Integer GLOBAL 样例积分⏎ADDTEXTLIST ..\\QuestDiary\\榜单样例.txt 甲:27⏎GETLISTSTRING ..\\QuestDiary\\榜单样例.txt 0 GLOBAL 样例姓名 GLOBAL 样例积分", "<$GLOBAL(样例姓名)>|<$GLOBAL(样例积分)>", "甲|27"),
            ("GETLISTSTRING ..\\QuestDiary\\榜单样例.txt 1 GLOBAL 样例姓名 GLOBAL 样例积分", "[<$GLOBAL(样例姓名)>]|<$GLOBAL(样例积分)>", "[]|0"),
            ("CALCVAR GLOBAL 样例姓名 = 角色甲⏎CALCVAR GLOBAL 样例积分 = 28⏎CALCVAR GLOBAL 样例姓名 = \"\"", "[<$GLOBAL(样例姓名)>]|<$GLOBAL(样例积分)>", "[]|28"),
            ("GIVESKILL FlamingSword 2⏎#IF⏎CHECKSKILL FlamingSword >= 1 0 N10 N11⏎#ACT", "<$STR(N10)>", "2"),
            ("MOV N9 5⏎FORMULATION 1+1 N9⏎INC N9 3", "<$STR(N9)>", "5"),
        ];
        await using var lab = new Lab(root, Path.Combine(evidence, "临时"));
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", "[@Main]\n#SAY\n首页内容\n" +
            string.Join("\n", cases.Select((_, i) => $"<第{i}条/@Case{i}>")) + "\n<给/@Give>\n\n[@Give]\n#ACT\nGIVEITEM RegressionPotion 3\nLOCALMESSAGE \"QA-TEMP:给\" System\n\n" +
            string.Join("\n", cases.Select((item, i) => $"[@Case{i}]\n#ACT\n{item.Act.Replace("⏎", "\n")}\nLOCALMESSAGE \"QA-TEMP:{item.Show}\" System\n"))));
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint npc = await OpenGuide(bot, token);
        await Run("Give");
        var wrong = new List<string>();
        for (int i = 0; i < cases.Length; i++)
        {
            string got = await Run("Case" + i);
            if (cases[i].Expected == "*" ? got.Contains("<$", StringComparison.Ordinal) || got.Length == 0 : got != cases[i].Expected) wrong.Add($"「{cases[i].Act}」得到「{got}」，应为「{cases[i].Expected}」");
        }
        Check.That(wrong.Count == 0, string.Join("；", wrong));
        return $"{cases.Length} 种写法：临时变量可收结果，两列名单可写进全局命名变量，越过最后一行时清空文字与数字，显式空串只清文字";

        async Task<string> Run(string key)
        {
            await bot.Call(npc, token);
            await bot.Expect<S.NPCResponse>(token, page => page.Page.Count > 0);
            await bot.Select(npc, "@" + key, token);
            return (await bot.Expect<S.Chat>(token, chat => chat.Message.StartsWith("QA-TEMP:", StringComparison.Ordinal))).Message["QA-TEMP:".Length..];
        }
    }
}
