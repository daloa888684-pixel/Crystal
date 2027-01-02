using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1598, "生命点数固定值原行校验")]
    public static async Task<string> ScriptHealthLiteralLimit(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string directory = Path.Combine(evidence, "生命点数校验");
        await using var lab = new Lab(root, directory);
        const string script = """
            [@Main]
            #SAY
            <验错/@Bad> <验数值/@Check>

            [@Bad]
            #ACT
            M.HUMANHP - 9999999999
            LOCALMESSAGE "QA-HP:bad" System

            [@Check]
            #ACT
            HUMANHP = 2
            MOV U1 3
            HUMANHP + <$STR(U1)>
            LOCALMESSAGE "QA-HP:complete" System
            """;
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", script));
        using (var bot = await Join(1, port, true, token))
        {
            var items = bot.Bag.Keys.Order().ToArray();
            uint credit = bot.Credit, gold = bot.Gold;
            await bot.Select(await OpenGuide(bot, token), "@Bad", token);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(packet => packet.Message == "QA-HP:bad"), "出错的页面仍执行后续动作");
            await ScriptMessage(bot, await OpenGuide(bot, token), "@Check", "QA-HP:complete", token);
            await bot.Expect<S.HealthChanged>(token, packet => packet.HP == 5);
            Check.That(bot.Gold == gold && bot.Credit == credit && items.SequenceEqual(bot.Bag.Keys.Order()),
                "点数校验改变了钱物");
        }
        await lab.Stop();
        string[] lines = File.ReadLines(Path.Combine(directory, $"server-{port}-reopen.log")).ToArray();
        Check.That(lines.Count(line => line.Contains("RegressionGuide.txt｜第 7 行｜M.HUMANHP｜", StringComparison.Ordinal) &&
            line.Contains("0 至 1000000 的整数", StringComparison.Ordinal)) == 1,
            "固定超限值应在原文件第 7 行仅报一次");
        return "固定超限值载入时记录原行，合规的整数变量执行后生命变为 5，钱物一致";
    }
}
