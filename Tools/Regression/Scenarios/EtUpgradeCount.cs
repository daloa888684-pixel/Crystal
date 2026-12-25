using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(188, "ET 装备升级次数、OK 框和旧强化持久化")]
    public static async Task<string> EtUpgradeCount(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET升级次数"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "et-upgrade-count");
        ulong firstWeapon;
        ulong secondWeapon;
        ulong boxWeapon;

        using (var first = await Join(1, port, true, token))
        using (var second = await Join(2, port, true, token))
        {
            firstWeapon = await Equip(first);
            secondWeapon = await Equip(second);
            await Reply(first, "@Native", "NATIVE");
            await first.Expect<S.RefreshItem>(token, packet => packet.Item.UniqueID == firstWeapon && packet.Item.StrengthenLevel == 2);
            await Reply(first, "@Read", "COUNT:2:0:2");
            await Reply(second, "@Read", "COUNT:0:0:0");
            await Reply(first, "@Raise", "WORN");
            await first.Expect<S.ItemInstanceDetails>(token, packet => packet.ItemId == firstWeapon && packet.EtUpgradeCount == 5);
            await Reply(first, "@Read", "COUNT:5:0:5");

            await Reply(first, "@Spare", "SPARE");
            boxWeapon = (await first.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Sword)).Item.UniqueID;
            uint guide = await OpenGuide(first, token);
            await first.Select(guide, "@Open", token);
            await first.Expect<S.ItemBox>(token, packet => packet.Mode == 1);
            await first.Send(new C.ItemBoxPut { UniqueID = boxWeapon }, token);
            await first.Expect<S.ItemBox>(token, packet => packet.Mode == 2 && packet.UniqueID == boxWeapon);
            await first.Expect<S.ItemInstanceDetails>(token, packet => packet.ItemId == boxWeapon && packet.EtUpgradeCount == 255);
            await first.Expect<S.ItemInstanceDetails>(token, packet => packet.ItemId == boxWeapon && packet.EtUpgradeCount == 251);
            await first.Expect<S.Chat>(token, packet => packet.Message == "QA-STARS-BOX:251");
            await Reply(second, "@Read", "COUNT:0:0:0");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var returning = await Join(1, port, false, token);
        using var unaffected = await Join(2, port, false, token);
        Check.That(returning.InitialEquipment[(int)EquipmentSlot.Weapon] is { } original && original.UniqueID == firstWeapon &&
            original.StrengthenLevel == 2 && unaffected.InitialEquipment[(int)EquipmentSlot.Weapon]?.UniqueID == secondWeapon,
            "星数覆盖改写了原生强化等级或装备编号");
        await returning.Expect<S.ItemInstanceDetails>(token, packet => packet.ItemId == firstWeapon && packet.EtUpgradeCount == 5);
        await returning.Expect<S.ItemInstanceDetails>(token, packet => packet.ItemId == boxWeapon && packet.EtUpgradeCount == 251);
        await Reply(returning, "@Read", "COUNT:5:0:5");
        await Reply(unaffected, "@Read", "COUNT:0:0:0");
        return "旧强化读回、单件和全身、OK 框星数钳制、双号隔离与重启装备原编号实测";

        async Task<ulong> Equip(Bot client)
        {
            ulong id = client.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            await client.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = id }, token);
            await client.Expect<S.EquipItem>(token, packet => packet.Success && packet.UniqueID == id);
            return id;
        }

        async Task Reply(Bot client, string page, string value)
        {
            uint guide = await OpenGuide(client, token);
            await client.Select(guide, page, token);
            var response = await client.Expect<S.Chat>(token, packet => packet.Message.StartsWith("QA-STARS-", StringComparison.Ordinal));
            Check.That(response.Message == "QA-STARS-" + value, "星数回包实际值 " + response.Message);
        }
    }
}
