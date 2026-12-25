using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(138, "ET 背包五个按钮回调与显示控制")]
    public static async Task<string> EtBagButtons(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET背包按钮"));
        await lab.Start(Lab.FirstPort, token, "et-bag-buttons");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        await first.Send(new C.GomMessagesReady(), token);
        await second.Send(new C.GomMessagesReady(), token);
        await SetFiveButtons(first);
        await second.Ping(token);
        Check.That(!second.HasBuffered<S.GomClientAction>(IsBagButton), "配置动作发给了另一名角色");

        for (byte slot = 1; slot <= 5; slot++)
        {
            if (slot > 1) await Task.Delay(600, token);
            await Click(first, slot);
        }

        await SetFiveButtons(second);
        await ChangeButtons(first, "@EtButtonsHide", "QA-BUTTON-HIDDEN");
        await first.Expect<S.GomClientAction>(token, packet => IsBagButton(packet) && packet.Slot == 3 && !packet.Visible);
        await Click(second, 3);
        await first.Ping(token);
        await second.Ping(token);
        Check.That(!first.HasBuffered<S.Chat>(IsButtonMessage) && !second.HasBuffered<S.Chat>(IsButtonMessage) &&
            !second.HasBuffered<S.GomClientAction>(packet => IsBagButton(packet) && !packet.Visible),
            "按钮点击重复执行，或某角色隐藏按钮影响了另一人");
        return "五个按钮位置和提示逐个回读，五个编号触发各自的 QFunction，另一角色可独立显示与点击";

        async Task SetFiveButtons(Bot bot)
        {
            await ChangeButtons(bot, "@EtButtonsShow", "QA-BUTTONS-SHOWN");
            for (byte slot = 1; slot <= 5; slot++)
            {
                var update = await bot.Expect<S.GomClientAction>(token, packet => IsBagButton(packet) && packet.Slot == slot);
                Check.That(update.Visible && update.X == 40 + slot && update.Y == 60 + slot &&
                    update.Text == $"验收按钮 {slot}", $"背包按钮 {slot} 显示参数与脚本不符");
            }
        }

        async Task ChangeButtons(Bot bot, string page, string expected)
        {
            uint guide = await OpenGuide(bot, token);
            await bot.Select(guide, page, token);
            await bot.Expect<S.NPCResponse>(token, response => response.Page.Contains(expected));
        }

        async Task Click(Bot bot, byte slot)
        {
            await bot.Send(new C.GomPanelButtonClick { Panel = GomPanel.Bag, Slot = slot }, token);
            await bot.Expect<S.Chat>(token, packet => packet.Message == $"QA-BUTTON-CLICK:{slot}:{bot.Name}");
        }
    }

    private static bool IsBagButton(S.GomClientAction packet) =>
        packet.Kind == GomClientActionKind.PanelButton && packet.Panel == GomPanel.Bag;

    private static bool IsButtonMessage(S.Chat packet) => packet.Message.StartsWith("QA-BUTTON-CLICK:", StringComparison.Ordinal);
}
