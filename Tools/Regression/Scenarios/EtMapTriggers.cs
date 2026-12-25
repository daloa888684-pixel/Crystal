using System.Drawing;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(136, "ET 地图离开与变更回调")]
    public static async Task<string> EtMapTriggers(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET地图回调"));
        await lab.Start(Lab.FirstPort, token, "et-map-triggers");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        await Place(first, 19, 18, token);
        await first.Chat("@MAPMOVE regression-not-found 10 10", token);
        await first.Ping(token);
        Check.That(first.MapFile == "regression" && first.Location == new Point(19, 18),
            "无效地图传送改变了角色所在位置");

        await first.Chat("@MAPMOVE regression-route 22 22", token);
        await first.Until(() => first.MapFile == "regression-route" && first.Location == new Point(22, 22), token);
        await VerifyCallbacks("regression:regression-route:19:18");

        await first.Chat("@MAPMOVE regression 20 18", token);
        await first.Until(() => first.MapFile == "regression" && first.Location == new Point(20, 18), token);
        await VerifyCallbacks("regression-route:regression:22:22");

        await first.Ping(token);
        await second.Ping(token);
        Check.That(!first.HasBuffered<S.Chat>(IsMapCallback) && !second.HasBuffered<S.Chat>(IsMapCallback),
            "首次登录、同图移动、失败传送或另一名角色收到了多余地图回调");
        return "双向真实切图，旧页与 ET 两页顺序、前后地图与原坐标正确，同图和失败传送未触发";

        async Task VerifyCallbacks(string expected)
        {
            foreach (string page in new[] { "legacy-out", "legacy-in", "et-out", "et-in" })
            {
                var chat = await first.Expect<S.Chat>(token, IsMapCallback);
                Check.That(chat.Message == $"QA-MAP:{page}:{expected}", $"地图回调顺序或参数不符：{chat.Message}");
            }
        }
    }

    private static bool IsMapCallback(S.Chat chat) => chat.Message.StartsWith("QA-MAP:", StringComparison.Ordinal);
}
