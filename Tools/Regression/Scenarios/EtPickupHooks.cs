using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(157, "ET 拾取通用、物品编号、脚本拾取与关联")]
    public static async Task<string> EtPickupHooks(string root, string evidence, CancellationToken token)
    {
        foreach (bool scripted in new[] { false, true })
        {
            await using var lab = new Lab(root, Path.Combine(evidence, scripted ? "脚本拾取" : "手动拾取"));
            await lab.Start(Lab.FirstPort, token, "et-pickup-hooks");
            using var first = await Join(1, Lab.FirstPort, true, token);
            using var second = await Join(2, Lab.FirstPort, true, token);
            await DefeatFixtureChicken(first, token);
            await first.Until(() => first.Drops.Values.Any(drop => drop.Name == "验收药水"), token);
            var drop = first.Drops.Values.Single(item => item.Name == "验收药水");

            await Place(second, drop.Location.X, drop.Location.Y, token);
            // Wait through the existing 1500 ms range-pickup delay before testing ownership.
            await Task.Delay(1700, token);
            await second.Send(new C.Chat { Message = "@QaPickupArea" }, token);
            await Chat(second, "QA-PICK-SCAN");
            await second.Ping(token);
            Check.That(!second.HasBuffered<S.GainedItem>(IsPotion) && !second.HasBuffered<S.Chat>(IsPickupEvent),
                "非归属角色收到拾取物品或回调");

            if (scripted)
            {
                await first.Send(new C.Chat { Message = "@QaPickupArea" }, token);
                await Chat(first, "QA-PICK-SCAN");
            }
            else
            {
                await Place(first, drop.Location.X, drop.Location.Y, token);
                await first.PickUp(token);
            }
            var receipt = await first.Expect<S.GainedItem>(token, IsPotion);
            Check.That(receipt.Item.UniqueID != 0, "没有实际拾取物品实例");
            await Chat(first, "QA-OLD-PICK-RegressionPotion");
            await Chat(first, "QA-PICK-GENERAL-RegressionPotion");
            await Chat(first, $"QA-PICK-EX-{drop.Location.X}-{drop.Location.Y}");
            await Chat(first, "QA-PICK-LINK-RegressionPotion-2");
            if (scripted) await Chat(first, "QA-PICK-AUTO-验收药水");
            await first.Ping(token);
            Check.That(!first.HasBuffered<S.Chat>(IsPickupEvent) && !first.HasBuffered<S.GainedItem>(IsPotion),
                "同一物品重复发放或误触发其他拾取页");

            await Task.Delay(850, token);
            await first.Send(new C.Chat { Message = "@QaPickupCheck" }, token);
            await Chat(first, "QA-PICK-OUTSIDE-");
        }

        return "双角色分别验证按键与脚本拾取、原归属保护、实际落点、IDX 回调与单次获得，以及关联不会流入普通脚本页";

        Task<S.Chat> Chat(Bot bot, string text) => bot.Expect<S.Chat>(token, packet => packet.Message == text);
        static bool IsPotion(S.GainedItem packet) => packet.Item.ItemIndex == Fixture.Potion;
        static bool IsPickupEvent(S.Chat packet) => packet.Message.StartsWith("QA-PICK-", StringComparison.Ordinal) &&
            packet.Message != "QA-PICK-SCAN";
    }
}
