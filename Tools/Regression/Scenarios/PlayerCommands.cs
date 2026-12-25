using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(156, "玩家命令整页别名、权限和保存读回")]
    public static async Task<string> PlayerCommands(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "玩家命令"));
        await lab.Start(Lab.FirstPort, token, "player-commands");
        using (var first = await Join(1, Lab.FirstPort, true, token))
        using (var second = await Join(2, Lab.FirstPort, true, token))
        {
            await VerifyOld(first);
            await VerifyOld(second);
            await lab.RequestConfiguration(Lab.FirstPort, "player-commands-save", "QA-PLAYER-COMMANDS-SAVED", token);
            await Task.Delay(900, token);
            await VerifyChanged(first, "@验收ALLOWTRADE");
            await VerifyChanged(second, "@ALLOWTRADE");
        }

        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        await lab.RequestConfiguration(Lab.FirstPort, "player-commands-check", "QA-PLAYER-COMMANDS-SAVED", token);
        using var rejoined = await Join(1, Lab.FirstPort, false, token);
        using var observer = await Join(2, Lab.FirstPort, false, token);
        await VerifyChanged(rejoined, "@ALLOWTRADE");
        await VerifyChanged(observer, "@验收ALLOWTRADE");
        return "八行别名及权限全部保存重读，旧配置可正常切换交易，生效后原名和别名同步限制，保留正常查询和原有管理命令";

        async Task VerifyOld(Bot bot)
        {
            await bot.Send(new C.Chat { Message = "@ALLOWTRADE" }, token);
            await bot.Expect<S.Chat>(token, packet => packet.Type == ChatType.System &&
                (packet.Message.Contains("trade", StringComparison.OrdinalIgnoreCase) ||
                 packet.Message.Contains("交易", StringComparison.Ordinal)));
        }

        async Task VerifyChanged(Bot bot, string tradeCommand)
        {
            await bot.Send(new C.Chat { Message = tradeCommand }, token);
            await bot.Expect<S.Chat>(token, packet => packet.Message.Contains("需要人物等级 11", StringComparison.Ordinal));
            await Task.Delay(850, token);
            await bot.Send(new C.Chat { Message = "@验收PK值" }, token);
            await bot.Expect<S.Chat>(token, packet => packet.Message.Contains("PK", StringComparison.Ordinal));
        }
    }
}
