using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(194, "ET 元素到期、卸装和小退清除")]
    public static async Task<string> EtTimedItemElements(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "ET限时元素"));
        await lab.Start(port, token, "et-timed-elements");
        using var first = await Join(1, port, true, token);
        using var second = await Join(2, port, true, token);
        ulong item = first.Bag.Values.Single(entry => entry.ItemIndex == Fixture.Sword).UniqueID;
        ulong otherItem = second.Bag.Values.Single(entry => entry.ItemIndex == Fixture.Sword).UniqueID;
        await Equip(first, item);
        await Equip(second, otherItem);

        await Page(first, "@Apply", "APPLIED");
        await Page(second, "@Initial", "INITIAL");
        await WaitForExpiry();
        await Page(first, "@Expired", "EXPIRED");

        await Page(first, "@Legacy", "LEGACY");
        await WaitForExpiry();
        await Page(first, "@Expired", "EXPIRED");

        await Page(first, "@Worn", "WORN");
        int slot = Array.FindIndex(first.InitialInventory, entry => entry == null);
        Check.That(slot >= 0, "卸下装备测试需要空背包格");
        await first.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = slot, UniqueID = item }, token);
        await first.Expect<S.RemoveItem>(token, packet => packet.Success && packet.UniqueID == item);
        await Page(first, "@Unequipped", "UNEQUIPPED");
        await Equip(first, item);
        await Page(first, "@BackOn", "BACK-ON");

        await Page(first, "@RelogPrep", "RELOG-PREP");
        await second.Expect<S.ObjectPlayer>(token, packet => packet.ObjectID == first.ObjectId);
        first.Dispose();
        await second.Expect<S.ObjectRemove>(token, packet => packet.ObjectID == first.ObjectId);
        using var returning = await Join(1, port, false, token);
        Check.That(returning.InitialEquipment[(int)EquipmentSlot.Weapon]?.UniqueID == item, "小退后装备原编号不符");
        await Page(returning, "@AfterLogin", "RELOGGED");
        await Page(second, "@Initial", "INITIAL");
        await Page(returning, "@OnlineTimed", "ONLINE-STARTED");
        await WaitForExpiry();
        await Page(returning, "@AfterLogin", "RELOGGED");
        await Page(returning, "@HighHealth", "HIGH-HEALTH");
        await Page(second, "@Initial", "INITIAL");
        await Page(returning, "@ClearHighHealth", "CLEAR-HEALTH");
        await Page(returning, "@GuaranteedDrop", "DROP-RATE");
        await DefeatFixtureChicken(returning, token);
        await returning.Until(() => returning.Drops.Values.Any(drop => drop.Name == "验收药水"), token);
        return "双账号实测限时、永久值叠加、原装备卸下再穿、非法时间、小退清除、高生命比例及实际掉落";

        Task WaitForExpiry() => Task.Delay(TimeSpan.FromMilliseconds(2250), token);

        async Task Equip(Bot role, ulong itemId)
        {
            await role.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = itemId }, token);
            await role.Expect<S.EquipItem>(token, packet => packet.Success && packet.UniqueID == itemId);
        }

        async Task Page(Bot role, string page, string expected)
        {
            await role.Select(await OpenGuide(role, token), page, token);
            var result = await role.Expect<S.Chat>(token, packet => packet.Message.StartsWith("QA-ET-TIMED-", StringComparison.Ordinal));
            Check.That(result.Message == "QA-ET-TIMED-" + expected, $"限时元素实际回包 {result.Message}，应为 {expected}");
        }
    }
}
