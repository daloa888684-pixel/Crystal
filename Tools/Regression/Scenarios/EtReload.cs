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

    [Scenario(120, "QManage 登录脚本独立重读")]
    public static async Task<string> ReloadLogin(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "QManage"));
        await lab.Start(Lab.FirstPort, token, "et-login");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        await LoginMessage(first, "QA-LOGIN-OLD");
        await LoginMessage(second, "QA-LOGIN-OLD");
        string environment = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Envir");
        string rootScript = Path.Combine(environment, "NPCs", "00Default.txt");
        string login = Path.Combine(environment, "SystemScripts", "00Default", "Login.txt");

        File.WriteAllText(rootScript, Fixture.FunctionPage("QA-FUNCTION-ON-BOOT") + Fixture.LoginReference);
        File.WriteAllText(login, Fixture.LoginPage("QA-LOGIN-NEW"));
        await lab.RequestConfiguration(Lab.FirstPort, "qmanage", "QManage 登录脚本已重读", token);
        await first.Chat("@QaEtEcho", token);
        await first.Expect<S.Chat>(token, packet => packet.Message == "QA-FUNCTION-KEEP");

        using var updatedFirst = await Relog(first, second, 1, "QA-LOGIN-NEW");
        using var updatedSecond = await Relog(second, updatedFirst, 2, "QA-LOGIN-NEW");

        File.WriteAllText(login, "; 登录页被移除");
        await lab.RequestConfiguration(Lab.FirstPort, "qmanage", "重读设置失败（QManage）", token);
        using var retained = await Relog(updatedFirst, updatedSecond, 1, "QA-LOGIN-NEW");
        await retained.Chat("@QaEtEcho", token);
        await retained.Expect<S.Chat>(token, packet => packet.Message == "QA-FUNCTION-KEEP");

        File.WriteAllText(login, Fixture.LoginPage("QA-LOGIN-NEW"));
        retained.Dispose();
        updatedSecond.Dispose();
        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var afterA = await Join(1, Lab.FirstPort, false, token);
        using var afterB = await Join(2, Lab.FirstPort, false, token);
        await LoginMessage(afterA, "QA-LOGIN-NEW");
        await LoginMessage(afterB, "QA-LOGIN-NEW");
        await afterA.Chat("@QaEtEcho", token);
        await afterA.Expect<S.Chat>(token, packet => packet.Message == "QA-FUNCTION-ON-BOOT");
        return "两账号下一次登录执行新脚本，缺页保留有效登录行为，独立重读不影响 QFunction，重启后从磁盘回读";

        Task<S.Chat> LoginMessage(Bot bot, string expected) =>
            bot.Expect<S.Chat>(token, packet => packet.Message == expected);

        async Task<Bot> Relog(Bot old, Bot observer, int index, string expected)
        {
            await observer.Expect<S.ObjectPlayer>(token, packet => packet.ObjectID == old.ObjectId);
            old.Dispose();
            await observer.Expect<S.ObjectRemove>(token, packet => packet.ObjectID == old.ObjectId);
            var current = await Join(index, Lab.FirstPort, false, token);
            try
            {
                await LoginMessage(current, expected);
                return current;
            }
            catch
            {
                current.Dispose();
                throw;
            }
        }
    }
}
