using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(208, "ET 指定窗口显示、定位、关闭与旧编号隔离")]
    public static async Task<string> EtDialogRoutes(string root, string evidence, CancellationToken token)
    {
        foreach (string invalid in new[] { "1", "1 1", "1 1 1", "16 -1", "16 3", "0 1 0 0",
            "33 0", "16 1 -1 0", "16 1 15 32768", "16 1 大 0", "16 1 20 10 1" })
            Check.That(!EtDialogRequest.TryParse(("ETOPENCLIENTDLG " + invalid).Split(' '), out _), "拒绝非法参数失败 " + invalid);

        await using var lab = new Lab(root, Path.Combine(evidence, "ET指定窗口"));
        await lab.Start(Lab.FirstPort, token, "et-dialogs");
        using var first = await Join(1, Lab.FirstPort, true, token, C.ClientVersion.EtDialogVersion);
        using var second = await Join(2, Lab.FirstPort, true, token, C.ClientVersion.EtDialogVersion);
        await first.Send(new C.GomMessagesReady(), token);
        await second.Send(new C.GomMessagesReady(), token);

        await Run(first, "@Equip", "EQUIP");
        await Read(first, EtDialogId.Equipment, EtDialogMode.Position);
        await Read(first, EtDialogId.Equipment, EtDialogMode.Position, 91, 53);
        await NoExtra(second, "窗口发给了旁人");

        await Run(second, "@Close", "CLOSE");
        await Read(second, EtDialogId.Equipment, EtDialogMode.Hide);
        await Run(first, "@Windows", "ALL");
        var ids = new byte[] { 1, 2, 3, 4, 5, 7, 8, 9, 10, 11, 13, 15, 16, 17, 18, 19, 20, 21, 23, 24, 25, 26, 29, 30, 31 };
        foreach (var id in ids) await Read(first, (EtDialogId)id, EtDialogMode.Show);
        await NoExtra(first, "批量路由发出了多余动作");
        await Run(second, "@Old", "OLD");
        await ReadOld(second);
        await Read(second, EtDialogId.Shop, EtDialogMode.Show);

        using var older = await Join(3, Lab.FirstPort, true, token, C.ClientVersion.EtNpcFieldsVersion);
        await older.Send(new C.GomMessagesReady(), token);
        await Run(older, "@Old", "OLD");
        await ReadOld(older);
        await NoExtra(older, "旧客户端收到不支持的 ET 扩展");
        await Run(first, "@Unsupported", "MISSING");
        await first.Expect<S.Chat>(token, s => s.Message.Contains("暂未提供 14 号"));
        await NoExtra(first, "未实现的窗口被冒充为其他页");

        await Run(first, "@Trade", "TRADE");
        await first.Expect<S.Chat>(token, s => s.Message.Contains("双方同意交易"));
        await NoExtra(first, "没有交易对象仍打开了交易");
        await OpenTrade(first, second, token);
        await Run(first, "@Trade", "TRADE");
        await Read(first, EtDialogId.Trade, EtDialogMode.Position, 61, 122);
        await Run(second, "@CloseTrade", "TRADE-END");
        await Read(second, EtDialogId.Trade, EtDialogMode.Hide);
        await first.Ping(token);
        Check.That(!first.HasBuffered<S.TradeCancel>(_ => true), "脚本代替玩家取消交易");
        await first.Send(new C.TradeCancel(), token);
        await second.Expect<S.TradeCancel>(token, t => !t.Unlock);
        return "26 个窗口编号、边界坐标和三种动作，原版 1/2、旧端、无对应页、双人真实同意交易前后与取消确认隔离";

        async Task Run(Bot bot, string route, string marker)
        {
            var npc = await OpenGuide(bot, token);
            await bot.Select(npc, route, token);
            await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-DLG-" + marker);
        }

        async Task Read(Bot bot, EtDialogId id, EtDialogMode mode, short x = 0, short y = 0)
        {
            var packet = await bot.Expect<S.GomClientAction>(token, action => action.Kind == GomClientActionKind.EtDialog);
            Check.That(packet.EtDialog == new EtDialogRequest(id, mode, x, y) && packet.EtDialog.Valid,
                $"窗口动作不符 {packet.EtDialog}，期望 {id}/{mode}/{x}/{y}");
        }

        async Task ReadOld(Bot bot)
        {
            foreach (var id in new[] { GomClientWindow.Inventory, GomClientWindow.Equipment })
            {
                var packet = await bot.Expect<S.GomClientAction>(token, action => action.Kind == GomClientActionKind.OpenWindow);
                Check.That(packet.Window == id, "原版窗口编号改变");
            }
        }

        async Task NoExtra(Bot bot, string reason)
        {
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.GomClientAction>(action => action.Kind == GomClientActionKind.EtDialog), reason);
        }
    }
}
