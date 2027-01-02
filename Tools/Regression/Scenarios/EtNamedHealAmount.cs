using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1591, "ET 命名血量结果先除后乘")]
    public static async Task<string> EtNamedHealAmount(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "命名乘法"));
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", """
            [@Main]
            #SAY
            首页内容
            <验恢复/@Heal>

            [@Heal]
            #ACT
            HUMANHP = 2
            MOV N$样例比例 2
            DIV N$样例恢复 700 100
            MUL N$样例恢复 <$STR(N$样例恢复)> <$STR(N$样例比例)>
            HUMANHP + <$STR(N$样例恢复)>
            LOCALMESSAGE "QA-HEAL:<$STR(N$样例恢复)>" System
            """));
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint gold = bot.Gold, credit = bot.Credit;

        await bot.Select(await OpenGuide(bot, token), "@Heal", token);
        var result = await bot.Expect<S.Chat>(token, packet => packet.Message.StartsWith("QA-HEAL:", StringComparison.Ordinal));
        Check.That(result.Message == "QA-HEAL:14", $"命名结果实际为 {result.Message}");
        await bot.Expect<S.HealthChanged>(token, packet => packet.HP == 16);
        Check.That(bot.Gold == gold && bot.Credit == credit, "恢复动作改变了钱包");
        return "整数运算先除后乘，结果写回同一变量，实际从 2 点生命回到 16 点";
    }
}
