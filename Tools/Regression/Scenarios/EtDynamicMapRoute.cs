using System.Drawing;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(131, "动态地图连接点回读与删除")]
    public static async Task<string> EtDynamicMapRoute(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "动态地图连接点"));
        await lab.Start(Lab.FirstPort, token, "et-routes");
        using (var first = await Join(1, Lab.FirstPort, true, token))
        using (var second = await Join(2, Lab.FirstPort, true, token))
        {
            await CheckRoutePage(first, "@Link", "QA-ET-LINK-SAVED", token);
            await CheckRoutePage(second, "@Read", "QA-ET-LINK-POINTS", token);
            await first.Walk(MirDirection.Right, token);
            await first.Until(() => first.MapFile == "regression-route" && first.Location == new Point(22, 22), token);
            Check.That(second.MapFile == "regression", "第二名角色不应随第一名角色传送");
        }

        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using (var second = await Join(2, Lab.FirstPort, false, token))
        {
            await CheckRoutePage(second, "@Read", "QA-ET-LINK-POINTS", token);
            await CheckRoutePage(second, "@Delete", "QA-ET-LINK-REMOVED", token);
            await second.Walk(MirDirection.Right, token);
            await second.Until(() => second.Location == new Point(16, 15), token);
            Check.That(second.MapFile == "regression", "删除连接后仍然发生跨地图移动");
        }
        return "两角色核对两步登记、双向查询参数、真实踩格、重启恢复与删除后的原地移动";
    }

    private static async Task CheckRoutePage(Bot bot, string page, string expected, CancellationToken token)
    {
        uint guide = await OpenGuide(bot, token, "验收连接点");
        await bot.Select(guide, page, token);
        var reply = await bot.Expect<S.NPCResponse>(token);
        Check.That(reply.Page.Contains(expected), $"地图连接脚本回包不符 {string.Join(" / ", reply.Page)}");
    }
}
