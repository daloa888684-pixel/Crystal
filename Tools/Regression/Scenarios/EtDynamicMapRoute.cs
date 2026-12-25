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

    [Scenario(132, "ET 临时 NPC 建立与按图删除")]
    public static async Task<string> EtDynamicNpcLifecycle(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "动态NPC"));
        await lab.Start(Lab.FirstPort, token, "et-routes");
        const string name = "验收 临时客";
        using (var first = await Join(1, Lab.FirstPort, true, token))
        using (var second = await Join(2, Lab.FirstPort, true, token))
        {
            await CheckRoutePage(first, "@SpawnEtNpc", "QA-ET-NPC-SPAWN", token);
            await first.Until(() => first.Npcs.Values.Any(npc => npc.Name == name), token);
            uint actor = first.Npcs.Values.Single(npc => npc.Name == name).ObjectID;
            await second.Until(() => second.Npcs.ContainsKey(actor), token);
            await first.Call(actor, token);
            var dialog = await first.Expect<S.NPCResponse>(token);
            Check.That(dialog.Page.Contains("QA-ET-ROUTE"), "动态 NPC 的脚本对话不可用");

            await CheckRoutePage(second, "@DeleteEtNpcElsewhere", "QA-ET-NPC-OTHER", token);
            await second.Ping(token);
            Check.That(second.Npcs.ContainsKey(actor), "指定其他地图时删除了当前 NPC");
            await CheckRoutePage(second, "@DeleteEtNpc", "QA-ET-NPC-DELETE", token);
            await first.Until(() => !first.Npcs.ContainsKey(actor), token);
            await second.Until(() => !second.Npcs.ContainsKey(actor), token);

            await CheckRoutePage(first, "@SpawnEtNpc", "QA-ET-NPC-SPAWN", token);
            await first.Until(() => first.Npcs.Values.Any(npc => npc.Name == name && npc.ObjectID != actor), token);
            await CheckRoutePage(first, "@SpawnEtNpcRandom", "QA-ET-NPC-RANDOM", token);
            await first.Until(() => first.Npcs.Values.Any(npc => npc.Name == "验收 随机客"), token);
            var randomNpc = first.Npcs.Values.Single(npc => npc.Name == "验收 随机客");
            Check.That(randomNpc.Location.Y == 15 && randomNpc.Location.X is >= 0 and < 30, "随机轴改动了固定轴");
            await first.Call(randomNpc.ObjectID, token);
            var suffixDialog = await first.Expect<S.NPCResponse>(token);
            Check.That(suffixDialog.Page.Contains("QA-ET-NPC-SUFFIX"), "带地图后缀的 NPC 没读到生成脚本");
        }

        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var reopened = await Join(1, Lab.FirstPort, false, token);
        await OpenGuide(reopened, token, "验收连接点");
        await reopened.Ping(token);
        Check.That(reopened.Npcs.Values.All(npc => npc.Name != name && npc.Name != "验收 随机客"), "ET 临时 NPC 重启后仍存在");
        return "两端读到动态 NPC 和中文对白，指定地图删除与临时对象重启清理均通过";
    }
    private static async Task CheckRoutePage(Bot bot, string page, string expected, CancellationToken token)
    {
        uint guide = await OpenGuide(bot, token, "验收连接点");
        await bot.Select(guide, page, token);
        var reply = await bot.Expect<S.NPCResponse>(token);
        Check.That(reply.Page.Contains(expected), $"地图连接脚本回包不符 {string.Join(" / ", reply.Page)}");
    }
}
