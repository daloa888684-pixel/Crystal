using System.Drawing;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(135, "ET 安全区进出回调")]
    public static async Task<string> EtSafeZoneEvents(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET安全区"));
        await lab.Start(Lab.FirstPort, token, "et-safe-zone");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        await Place(second, 15, 14, token);
        await Place(first, 14, 15, token);
        await WalkOne(MirDirection.Left, 13);
        await ExpectBoundary("OUT", 1, 13);
        await WalkOne(MirDirection.Left, 12);
        await WalkOne(MirDirection.Right, 13);
        await WalkOne(MirDirection.Right, 14);
        await ExpectBoundary("IN", 1, 14);
        await WalkOne(MirDirection.Right, 15);
        await Place(first, 20, 15, token);
        await ExpectBoundary("OUT", 2, 20);
        await Place(first, 15, 15, token);
        await ExpectBoundary("IN", 2, 15);
        await first.Ping(token);
        await second.Ping(token);
        Check.That(!first.HasBuffered<S.Chat>(chat => chat.Message.Contains("QA-SAFE-", StringComparison.Ordinal)) &&
            !second.HasBuffered<S.Chat>(chat => chat.Message.Contains("QA-SAFE-", StringComparison.Ordinal)),
            "登录、同区移动或另一名角色收到多余的安全区回调");
        return "两角色核对步行和传送的进出边界、事件坐标、同区无重复、首次登录无回调";

        async Task WalkOne(MirDirection direction, int x)
        {
            await Task.Delay(650, token);
            await first.Walk(direction, token);
            await first.Until(() => first.Location == new Point(x, 15), token);
        }

        Task<S.Chat> ExpectBoundary(string direction, int count, int x) =>
            first.Expect<S.Chat>(token, chat => chat.Message == $"QA-SAFE-{direction}:{count}:regression:{x}:15");
    }
}
