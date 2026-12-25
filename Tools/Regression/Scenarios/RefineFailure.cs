using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(143, "精炼失败保留武器、开启破碎与保护物")]
    public static async Task<string> RefineFailure(string root, string evidence, CancellationToken token)
    {
        foreach (bool breakWeapon in new[] { false, true })
        {
            string profile = breakWeapon ? "refine-break" : "refine-keep";
            await using var lab = new Lab(root, Path.Combine(evidence, profile));
            await lab.Start(Lab.FirstPort, token, profile);
            using var first = await Join(1, Lab.FirstPort, false, token);
            using var second = await Join(2, Lab.FirstPort, false, token);
            await Verify(first, protectedRole: true);
            await Verify(second, protectedRole: false);

            async Task Verify(Bot bot, bool protectedRole)
            {
                var weapon = bot.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword);
                var protection = bot.Bag.Values.Where(item => item.ItemIndex == Fixture.Potion).Select(item => item.UniqueID).ToArray();
                Check.That(protection.Length == (protectedRole ? 2 : 0), "试炼前保护物数量不符");
                uint npc = await OpenGuide(bot, token);
                await bot.Select(npc, "@REFINECHECK", token);
                await bot.Expect<S.NPCCheckRefine>(token);
                var accessory = bot.Bag.Values.Single(item => item.ItemIndex == 33);
                await bot.Send(new C.CheckRefine { UniqueID = accessory.UniqueID }, token);
                await bot.Expect<S.RefineItem>(token, packet => packet.UniqueID == accessory.UniqueID);
                await bot.Ping(token);
                Check.That(protection.All(bot.Bag.ContainsKey), "非武器破碎时消耗了武器保护物");
                await bot.Send(new C.CheckRefine { UniqueID = weapon.UniqueID }, token);

                if (breakWeapon && !protectedRole)
                {
                    await bot.Expect<S.RefineItem>(token, packet => packet.UniqueID == weapon.UniqueID);
                }
                else
                {
                    var updated = await bot.Expect<S.ItemUpgraded>(token, packet => packet.Item.UniqueID == weapon.UniqueID);
                    Check.That(updated.Item.AddedStats[Stat.MaxDC] == 3 && updated.Item.RefineAdded == 0 &&
                        updated.Item.RefineSuccessChance == 0 && updated.Item.RefinedValue == RefinedValue.None,
                        "武器属性下降或仍可重复试炼");
                }

                await bot.Send(new C.CheckRefine { UniqueID = weapon.UniqueID }, token);
                await bot.Ping(token);
                Check.That(bot.Gold == 767, "试炼又收了一次费用");
                Check.That(protection.All(id => bot.Bag.ContainsKey(id) == !breakWeapon), "保护物没有按实际破碎结果扣除");
                Check.That(!bot.HasBuffered<S.ItemUpgraded>(packet => packet.Item.UniqueID == weapon.UniqueID) &&
                    !bot.HasBuffered<S.RefineItem>(packet => packet.UniqueID == weapon.UniqueID), "同一试炼重复结算");
            }
        }

        return "双端验证旧配置默认保留武器、启用后破碎、保护物按量一次扣除、原属性和费用保持，以及整页保存重读";
    }
}
