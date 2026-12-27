using System.Drawing;
using Server;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1010, "延时页和对话状态")]
    public static async Task<string> NpcDelayState(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "延时"));
        await StartWithScripts(lab, "main", token, node =>
        {
            WriteNpc(node, "RegressionGuide", """
                [@Main]
                #SAY
                首页内容
                <一/@Recall> <二/@Quiet> <三/@Loud> <四/@Open> <五/@Last>

                [@Recall]
                #ACT
                TIMERECALL 2 @Back
                TIMERECALL 4 @Back
                #SAY
                开始计时

                [@Back]
                #ACT
                LOCALMESSAGE "QA-DELAY:回" System

                [@Quiet]
                #ACT
                DELAYGOTO 2 @Later
                #SAY
                等一会

                [@Later]
                #ACT
                GOTO @Later2

                [@Later2]
                #ACT
                LOCALMESSAGE "QA-DELAY:静" System

                [@Loud]
                #ACT
                DELAYGOTO 2 @Speak
                #SAY
                等一会

                [@Speak]
                #SAY
                时间到了

                [@Open]
                #SAY
                另一页
                <点我/@Click>

                [@Click]
                #SAY
                点到了

                [@Last]
                #ACT
                DELAYGOTO 2 @Gift
                HUMANHP = 0

                [@Gift]
                #ACT
                LOCALMESSAGE "QA-DELAY:礼" System
                """);
            WriteNpc(node, Settings.DefaultNPCFilename, """
                [@_Die]
                #ACT
                GIVEHP 50
                MOVE regression 20 20
                LOCALMESSAGE "QA-DELAY:死" System
                """);
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);

        uint npc = await Open("@Recall", "开始计时");
        await Task.Delay(3000, token);
        await bot.Ping(token);
        Check.That(!bot.HasBuffered<S.Chat>(IsMark), "前一次的计时应当作废");
        await Mark("QA-DELAY:回");

        await Open("@Quiet", "等一会");
        await Open("@Open", "另一页");
        while (bot.HasBuffered<S.NPCResponse>(_ => true)) await bot.Expect<S.NPCResponse>(token);
        await Mark("QA-DELAY:静");
        await bot.Ping(token);
        Check.That(!bot.HasBuffered<S.NPCResponse>(_ => true), "没有文字的延时页把开着的窗口换掉了");
        await bot.Select(npc, "@Click", token);
        await Text("点到了");

        await Open("@Loud", "等一会");
        await Open("@Open", "另一页");
        await Text("时间到了");

        Point place = bot.Location;
        await OpenGuide(bot, token);
        await bot.Select(npc, "@Last", token);
        await Mark("QA-DELAY:死");
        await Task.Delay(3000, token);
        await bot.Ping(token);
        Check.That(bot.Health == 0 && bot.Location == place, $"死后生命 {bot.Health}，位置 {bot.Location}，原来 {place}");
        Check.That(!bot.HasBuffered<S.Chat>(IsMark), "死后到点的页还在执行");
        await bot.Send(new ClientPackets.TownRevive(), token);
        await Mark("QA-DELAY:礼");
        return "限时返回只留最后一个；没有文字的延时页不换掉开着的窗口，有文字的照样弹出；死后加生命和移动不执行，到点的页等复活以后再执行，死亡页的其他动作照常";

        static bool IsMark(S.Chat chat) => chat.Message.StartsWith("QA-DELAY:", StringComparison.Ordinal);

        async Task Mark(string expected)
        {
            var chat = await bot.Expect<S.Chat>(token, IsMark);
            Check.That(chat.Message == expected, $"应为 {expected}，实际 {chat.Message}");
        }

        async Task<uint> Open(string page, string text)
        {
            uint id = await OpenGuide(bot, token);
            await bot.Select(id, page, token);
            await Text(text);
            return id;
        }

        async Task Text(string text) =>
            await bot.Expect<S.NPCResponse>(token, response => response.Page.Any(line => line.Contains(text, StringComparison.Ordinal)));
    }
}
