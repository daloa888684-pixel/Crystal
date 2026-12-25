using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(110, "QFunction 在线重读与回退")]
    public static async Task<string> ReloadFunction(string root, string evidence, CancellationToken token)
    {
        const string alias = "@QaEtEcho";
        var log = Path.Combine(evidence, "QFunction");
        await using var lab = new Lab(root, log);
        await lab.Start(Lab.FirstPort, token, "et-function");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        string environment = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Envir");
        string script = Path.Combine(environment, "NPCs", "00Default.txt");
        string included = Path.Combine(environment, "QaEtFunction.txt");

        await Both(first, second, "QA-FUNCTION-OLD");
        File.WriteAllText(included, Fixture.FunctionPage("QA-FUNCTION-NEW"));
        await lab.RequestConfiguration(Lab.FirstPort, "qfunction", "QFunction 功能脚本已重读", token);
        await Both(first, second, "QA-FUNCTION-NEW");

        File.WriteAllText(script, "#INSERT \"QaEtMissing.txt\"");
        await lab.RequestConfiguration(Lab.FirstPort, "qfunction", "重读设置失败（QFunction）", token);
        await Both(first, second, "QA-FUNCTION-NEW");

        File.WriteAllText(script, Fixture.FunctionReference);
        first.Dispose();
        second.Dispose();
        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var afterA = await Join(1, Lab.FirstPort, false, token);
        using var afterB = await Join(2, Lab.FirstPort, false, token);
        await Both(afterA, afterB, "QA-FUNCTION-NEW");
        return "两端在线取到新引用内容，引用缺失时保持旧有效动作，停服再开服仍能执行新内容";

        async Task Both(Bot a, Bot b, string expected)
        {
            foreach (var bot in new[] { a, b })
            {
                await bot.Chat(alias, token);
                await bot.Expect<S.Chat>(token, p => p.Message == expected);
            }
        }
    }
}
