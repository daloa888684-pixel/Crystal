using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(197, "原生穿戴、持久、扩展位与背包专属格脚本")]
    public static async Task<string> NpcEquipmentSlots(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "装备与专属格脚本"));
        await lab.Start(Lab.FirstPort, token, "npc-equipment-slots");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        ulong sword = first.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
        ulong otherSword = second.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
        ulong medal = first.Bag.Values.Single(item => item.ItemIndex == Fixture.EquipmentMedal).UniqueID;
        ulong originalPotion = first.Bag.Values.Single(item => item.ItemIndex == Fixture.Potion).UniqueID;

        await Page(first, "@Empty", "EMPTY");
        await Page(second, "@Empty", "EMPTY");
        await Select(first, "@Sword");
        await first.Expect<S.EquipItem>(token, packet => packet.Success && packet.UniqueID == sword);
        await Select(first, "@Medal");
        await first.Expect<S.EquipItem>(token, packet => packet.Success && packet.UniqueID == medal);
        await Select(second, "@Sword");
        await second.Expect<S.EquipItem>(token, packet => packet.Success && packet.UniqueID == otherSword);
        await Page(first, "@Extra", "EXTRA");
        await Page(second, "@Empty", "EMPTY");
        await Page(first, "@Original", "ORIGINAL");

        await Select(first, "@Dura");
        await first.Expect<S.RefreshItem>(token, packet => packet.Item.UniqueID == sword &&
            packet.Item.CurrentDura == 22000 && packet.Item.MaxDura == 24000);
        await Page(first, "@DuraRead", "DURA");
        await Page(first, "@DuraNegative", "LOWER");
        await Page(second, "@Original", "ORIGINAL");

        await Select(first, "@Give");
        var granted = await first.Expect<S.GainedItem>(token, packet =>
            packet.Item.ItemIndex == Fixture.Potion && packet.Item.UniqueID != originalPotion);
        ulong potion = granted.Item.UniqueID;
        await first.Expect<S.EquipItem>(token, packet => packet.Success && packet.UniqueID == potion);
        await Page(first, "@BagRead", "BAG");
        await Page(first, "@BagNegative", "WRONG-BAG-REJECTED");
        await Page(first, "@BagRead", "BAG");
        await Page(second, "@Empty", "EMPTY");

        first.Dispose();
        second.Dispose();
        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var returning = await Join(1, Lab.FirstPort, false, token);
        using var other = await Join(2, Lab.FirstPort, false, token);
        var weapon = returning.InitialEquipment[(int)EquipmentSlot.Weapon];
        Check.That(weapon?.UniqueID == sword && weapon.CurrentDura == 22000 && weapon.MaxDura == 24000 &&
            returning.InitialEquipment[ExtraEquipTable.BaseSlots]?.UniqueID == medal &&
            returning.InitialEquipment[BagSlotTable.BaseIndex]?.UniqueID == potion &&
            returning.Bag.ContainsKey(originalPotion), "停服回读的持久和三个物品编号不符");
        Check.That(other.InitialEquipment[(int)EquipmentSlot.Weapon]?.UniqueID == otherSword &&
            other.InitialEquipment[BagSlotTable.BaseIndex] == null && other.InitialEquipment[ExtraEquipTable.BaseSlots] == null,
            "另一角色装备被改动");
        await Page(returning, "@DuraRead", "DURA");
        await Page(returning, "@Extra", "EXTRA");
        await Page(returning, "@BagRead", "BAG");
        await Page(returning, "@Take", "REMOVED");
        await returning.Expect<S.DeleteItem>(token, packet => packet.UniqueID == potion && packet.Count == 1);
        await Page(other, "@Original", "ORIGINAL");
        return "双账号实测十条原生装备和专属格脚本，验证当前及最大持久、无效修改拒绝、原编号和重启回读。";

        async Task Select(Bot bot, string key) =>
            await bot.Select(await OpenGuide(bot, token), key, token);

        async Task Page(Bot bot, string key, string expected)
        {
            await Select(bot, key);
            var answer = await bot.Expect<S.Chat>(token, packet =>
                packet.Message.StartsWith("QA-EQUIP-", StringComparison.Ordinal));
            Check.That(answer.Message == $"QA-EQUIP-{expected}", $"脚本 {key} 返回了 {answer.Message}");
        }
    }
}
