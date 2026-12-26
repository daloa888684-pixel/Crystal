using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(143, "精炼失败保留武器、开启破碎与保护物")]
    public static async Task<string> RefineFailure(string root, string evidence, CancellationToken token)
    {
        foreach (string profile in new[] { "refine-keep", "refine-break", "refine-partial" })
        {
            bool breakWeapon = profile != "refine-keep", singleStack = profile == "refine-partial";
            await using var lab = new Lab(root, Path.Combine(evidence, profile));
            await lab.Start(Lab.FirstPort, token, profile);
            using var first = await Join(1, Lab.FirstPort, false, token);
            using var second = await Join(2, Lab.FirstPort, false, token);
            await Verify(first, protectedRole: true);
            await Verify(second, protectedRole: false);
            first.Dispose();
            second.Dispose();
            await lab.Stop();
            var rows = ReadAccounts(lab).OrderBy(r => r.AccountID).ToArray();
            Check.That(rows.Length == 2 && rows.All(a => a.Gold == 767 && a.Credit == 0), "试炼重复扣款");
            for (int i = 0; i < 2; i++)
            {
                var items = rows[i].Characters.Single().Items;
                Check.That(items.Count(x => x.ItemIndex == Fixture.Sword) == (i == 1 && breakWeapon ? 0 : 1) &&
                    items.All(x => x.ItemIndex != 33) && items.Where(x => x.ItemIndex == Fixture.Potion).Sum(x => x.Count)
                        == (singleStack ? 1 : !breakWeapon && i == 0 ? 2 : 0), "试炼后保护物、项链或武器存档不符");
            }

            async Task Verify(Bot bot, bool protectedRole)
            {
                var weapon = bot.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword);
                var protection = bot.Bag.Values.Where(item => item.ItemIndex == Fixture.Potion).Select(item => item.UniqueID).ToArray();
                Check.That(protection.Length == (singleStack ? 1 : protectedRole ? 2 : 0) &&
                    protection.Sum(id => (int)bot.Bag[id].Count) == (singleStack ? protectedRole ? 3 : 1 : protectedRole ? 2 : 0),
                    "试炼前保护物数量不符");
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
                if (singleStack)
                    Check.That(bot.Bag[protection.Single()].Count == 1, "保护物不足时扣了道具或单堆多扣");
                else
                    Check.That(protection.All(id => bot.Bag.ContainsKey(id) == !breakWeapon), "保护物没有按实际破碎结果扣除");
                Check.That(!bot.HasBuffered<S.ItemUpgraded>(packet => packet.Item.UniqueID == weapon.UniqueID) &&
                    !bot.HasBuffered<S.RefineItem>(packet => packet.UniqueID == weapon.UniqueID), "同一试炼重复结算");
            }
        }

        return "双端验证旧配置默认保留武器、启用后破碎、保护物两件散装与三件单堆均扣二，数量不足一件不扣、原属性和费用保持，以及整页保存重读";
    }
}
