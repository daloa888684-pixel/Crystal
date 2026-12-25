using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(139, "ET 禁止与恢复手动和自动拾取")]
    public static async Task<string> EtPickupState(string root, string evidence, CancellationToken token)
    {
        await using (var baseline = new Lab(root, Path.Combine(evidence, "直入背包基线")))
        {
            await baseline.Start(Lab.FirstPort, token);
            using var player = await Join(1, Lab.FirstPort, true, token);
            await ChangePickup(player, "@EtPickupDirect", "QA-PICKUP-DIRECT");
            await DefeatFixtureChicken(player, token);
            await player.Expect<S.GainedItem>(token, IsPotion);
            Check.That(!player.Drops.Values.Any(item => item.Name == "验收药水"), "原有直入背包没有生效");
        }

        foreach (bool automatic in new[] { false, true })
        {
            string mode = automatic ? "自动拾取" : "手动拾取";
            await using var lab = new Lab(root, Path.Combine(evidence, mode));
            await lab.Start(Lab.FirstPort, token, automatic ? "et-pickup-auto" : "main");
            using var first = await Join(1, Lab.FirstPort, true, token);
            using var second = await Join(2, Lab.FirstPort, true, token);
            await ChangePickup(first, "@EtPickupBlock", "QA-PICKUP-BLOCKED");
            await ChangePickup(second, "@EtPickupAllow", "QA-PICKUP-ALLOWED");
            await DefeatFixtureChicken(first, token);
            await first.Until(() => first.Drops.Values.Any(item => item.Name == "验收药水"), token);
            var drop = first.Drops.Values.Single(item => item.Name == "验收药水");
            await Place(first, drop.Location.X, drop.Location.Y, token);
            if (!automatic) await first.PickUp(token);
            await Task.Delay(550, token);
            await first.Ping(token);
            Check.That(first.Drops.ContainsKey(drop.ObjectID) && !first.HasBuffered<S.GainedItem>(IsPotion),
                $"禁止状态下执行了{mode}");

            await Place(first, 18, 15, token);
            await ChangePickup(first, "@EtPickupAllow", "QA-PICKUP-ALLOWED");
            if (!automatic)
            {
                await Place(first, drop.Location.X, drop.Location.Y, token);
                await first.PickUp(token);
            }

            var gained = await first.Expect<S.GainedItem>(token, IsPotion);
            Check.That(gained.Item.UniqueID != 0, $"{mode}后没有拿到有效物品");
            await first.Until(() => !first.Drops.ContainsKey(drop.ObjectID), token);
            await first.Ping(token);
            await second.Ping(token);
            Check.That(!first.HasBuffered<S.GainedItem>(IsPotion) && !second.HasBuffered<S.GainedItem>(IsPotion),
                $"恢复{mode}后出现第二次分发");
        }

        return "双角色验证关闭期间直入背包退回地面，恢复后按键拾取和范围自动拾取各只结算一次";

        static bool IsPotion(S.GainedItem packet) => packet.Item.ItemIndex == Fixture.Potion;

        async Task ChangePickup(Bot bot, string page, string expected)
        {
            uint guide = await OpenGuide(bot, token);
            await bot.Select(guide, page, token);
            await bot.Expect<S.NPCResponse>(token, response => response.Page.Contains(expected));
        }
    }
}
