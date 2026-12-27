using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1018, "引用文件和进包触发")]
    public static async Task<string> ScriptIncludeBag(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "引用"));
        await StartWithScripts(lab, "main", token, node =>
        {
            WriteNpc(node, "RegressionGuide", """
                [@Main]
                #SAY
                首页内容
                <拿/@Take>

                [@Take]
                #ACT
                GIVEITEM RegressionPotion 1

                [@公用]
                #INCLUDE [NPCs\没有这个文件.txt] @页
                """);
            WriteNpc(node, "00Default", """
                [@AddBag]
                #ACT
                LOCALMESSAGE "QA-BAG:<$ITEMCODE>" System
                GIVEITEM RegressionPotion 1
                GIVEITEM RegressionSword 1
                """);
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint npc = await OpenGuide(bot, token);
        await bot.Select(npc, "@Take", token);
        await Task.Delay(3000, token);
        await bot.Ping(token);
        var said = new List<string>();
        while (bot.HasBuffered<S.Chat>(packet => packet.Message.StartsWith("QA-BAG:", StringComparison.Ordinal)))
            said.Add((await bot.Expect<S.Chat>(token, packet => packet.Message.StartsWith("QA-BAG:", StringComparison.Ordinal))).Message["QA-BAG:".Length..]);
        // 点一次先来一瓶药；药的页面给剑，剑的页面再给药和剑，到这里为止
        Check.That(said.SequenceEqual(["RegressionPotion", "RegressionSword"]), $"触发了 {said.Count} 次：{string.Join("、", said.Take(12))}");
        return "引用的文件不存在时其余页照常打开；进包触发里再给同一种物品，每种只触发一次";
    }
}
