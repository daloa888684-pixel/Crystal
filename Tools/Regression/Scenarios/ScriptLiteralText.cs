using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1014, "填进来的文字照字面用")]
    public static async Task<string> ScriptLiteralText(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "文字"));
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", """
            [@Main]
            #SAY
            首页内容
            <填字/@@Code>
            <自己写/@Self>

            [@@Code]
            #ACT
            MOV A9 芝麻开门
            MOV T71 %INPUTSTR
            LOCALMESSAGE "QA-TEXT:<$STR(T71)>" System

            [@Self]
            #ACT
            MOV A9 芝麻开门
            MOV T72 "A9"
            MOV T73 <$STR(T72)>
            MOV T74 A9
            MOV U71 7
            MOV N70 71
            MOV U72 U<$STR(N70)>
            #IF
            EQUAL <$STR(T72)> A9
            #ACT
            MOV T74 不对
            #IF
            #ACT
            LOCALMESSAGE "QA-TEXT:<$STR(T73)>|<$STR(T74)>|<$STR(U72)>" System
            """));
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint npc = await OpenGuide(bot, token);
        var wrong = new List<string>();
        foreach (var (typed, expected) in new[] { ("A9", "A9"), ("U71", "U71"), ("GLOBAL 甲", "GLOBAL 甲"), ("你好 123", "你好 123"),
            ("一\r\n[二]\t三", "一[二]三"), ("<Img|id=1>", "＜Img｜id=1＞"), ("<I\tmg|id=1>", "＜Img｜id=1＞"), (new string('长', 300), new string('长', 128)) })
        {
            await bot.Call(npc, token);
            await bot.Expect<S.NPCResponse>(token, response => response.Page.Count > 0);
            await bot.Select(npc, "@@Code", token);
            var ask = await bot.Expect<S.NPCRequestInput>(token);
            await bot.Send(new C.NPCConfirmInput { NPCID = ask.NPCID, PageName = ask.PageName, Value = typed }, token);
            string said = await Text();
            if (said != expected) wrong.Add($"填「{typed[..Math.Min(typed.Length, 9)]}」得到「{said[..Math.Min(said.Length, 9)]}」共 {said.Length} 字");
        }
        await bot.Call(npc, token);
        await bot.Expect<S.NPCResponse>(token, response => response.Page.Count > 0);
        await bot.Select(npc, "@Self", token);
        string self = await Text();
        if (self != "A9|芝麻开门|7") wrong.Add($"脚本自己写的结果「{self}」");
        Check.That(wrong.Count == 0, string.Join("；", wrong));
        return "玩家填变量名、换行和 300 个字，都照字面用、去掉换行、只留 128 个字；脚本里直接写的变量名照常取值";

        async Task<string> Text() =>
            (await bot.Expect<S.Chat>(token, x => x.Message.StartsWith("QA-TEXT:", StringComparison.Ordinal))).Message["QA-TEXT:".Length..];
    }
}
