using System.Drawing;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(164, "ET 传送戒指与脚本传送拦截")]
    public static async Task<string> EtTeleport(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET传送"));
        await lab.Start(Lab.FirstPort, token, "et-teleport");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);

        await Click(first, "@CheckRecall", "QA-TELEPORT-RECALL-ALLOWED");
        uint npc = await OpenGuide(second, token);
        await second.Select(npc, "@Send", token);
        await Notice(second, "QA-TELEPORT-ALLOWED-脚本-regression-route");
        await second.Expect<S.MapChanged>(token, packet => packet.FileName == "regression-route");
        Check.That(second.Location == new Point(20, 20), "正常脚本传送坐标错误");
        await Click(first, "@CheckRecall", "QA-TELEPORT-RECALL-BLOCKED");
        await Click(first, "@CheckMissing", "QA-TELEPORT-RECALL-MISSING");
        await Place(second, 15, 15, token);
        await second.Expect<S.MapChanged>(token, packet => packet.FileName == "regression");
        await Click(second, "@DefaultTag", "QA-TELEPORT-DEFAULT-TAG");
        npc = await OpenGuide(second, token);
        await second.Select(npc, "@Instance", token);
        await Notice(second, "QA-TELEPORT-DEFAULT-脚本实例-regression-route");
        await second.Expect<S.MapChanged>(token, packet => packet.FileName == "regression-route");
        Check.That(second.Location == new Point(21, 20), "未调用开关时的实例传送失败");

        var ring = first.Bag.Values.Single(item => item.ItemIndex == 33);
        await first.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.RingL, UniqueID = ring.UniqueID }, token);
        await first.Expect<S.EquipItem>(token, packet => packet.Success && packet.UniqueID == ring.UniqueID);
        await Click(first, "@BlockRing", "QA-TELEPORT-BLOCK-RING");
        Point start = first.Location;
        long firstRequest = Environment.TickCount64;
        await first.Chat("@MOVE 24 21", token);
        await Notice(first, "QA-TELEPORT-RING-DENIED-24-21");
        await first.Ping(token);
        Check.That(first.Location == start && !first.HasBuffered<S.Chat>(chat =>
            chat.Message.StartsWith("QA-TELEPORT-ALLOWED-", StringComparison.Ordinal)), "戒指拦截后仍进入通用回调或移动");

        await Click(first, "@BlockMap", "QA-TELEPORT-BLOCK-MAP");
        npc = await OpenGuide(first, token);
        await first.Select(npc, "@Send", token);
        await Notice(first, "QA-TELEPORT-DENIED-脚本-regression-route-20-20");
        await first.Ping(token);
        Check.That(first.Location == start && !first.HasBuffered<S.MapChanged>(packet =>
            packet.FileName == "regression-route"), "ET拒绝后脚本仍传送");

        await Click(first, "@AllowMap", "QA-TELEPORT-ALLOW-MAP");
        await Task.Delay((int)Math.Max(0, firstRequest + 10_500 - Environment.TickCount64), token);
        await first.Chat("@MOVE 24 21", token);
        await Notice(first, "QA-TELEPORT-ALLOWED-传送戒指-regression");
        await first.Until(() => first.Location == new Point(24, 21), token);
        Check.That(second.Location == new Point(21, 20), "一号角色传送改变了另一个角色的位置");

        return "真戒指与脚本坐标传送分别实测，拒绝保持位置、恢复后实际到达，在线召回限制正反及缺人均通过";

        async Task Click(Bot bot, string page, string message)
        {
            uint guide = await OpenGuide(bot, token);
            await ScriptMessage(bot, guide, page, message, token);
        }

        Task<S.Chat> Notice(Bot bot, string message) => bot.Expect<S.Chat>(token, packet => packet.Message == message);
    }
}
