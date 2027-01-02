using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(193, "ET 装备永久元素、OK 框与基础值隔离")]
    public static async Task<string> EtPermanentItemElements(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "ET永久装备元素"));
        await lab.Start(port, token, "et-permanent-elements");
        ulong firstSword, secondSword, spareSword;
        using (var first = await Join(1, port, true, token))
        using (var second = await Join(2, port, true, token))
        {
            firstSword = await Equip(first);
            secondSword = await Equip(second);
            await Select(first, "@Empty");
            await Reply(first, "EMPTY");
            await Select(second, "@Empty");
            await Reply(second, "EMPTY");

            await Select(first, "@SetElements");
            await Reply(first, "SET");
            await VerifyMain(first);
            await Select(second, "@Empty");
            await Reply(second, "EMPTY");

            await Select(second, "@SetElements");
            await Reply(second, "SET");
            await Select(second, "@Reduce");
            await Reply(second, "REDUCED");
            await VerifyMain(first);

            await Select(second, "@Spare");
            await Reply(second, "SPARE");
            spareSword = (await second.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Sword)).Item.UniqueID;
            await Select(second, "@OpenBox");
            await second.Expect<S.ItemBox>(token, packet => packet.Mode == 1);
            await second.Send(new C.ItemBoxPut { UniqueID = spareSword }, token);
            await second.Expect<S.ItemBox>(token, packet => packet.Mode == 2 && packet.UniqueID == spareSword);
            await second.Expect<S.RefreshItem>(token, packet => packet.Item.UniqueID == spareSword && packet.Item.AddedStats[Stat.HPRatePercent] == 4);
            await Reply(second, "BOX");
            await Reply(second, "BOX-VALUES:3:2:9:0");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var afterA = await Join(1, port, false, token);
        using var afterB = await Join(2, port, false, token);
        Check.That(afterA.InitialEquipment[(int)EquipmentSlot.Weapon]?.UniqueID == firstSword &&
            afterB.InitialEquipment[(int)EquipmentSlot.Weapon]?.UniqueID == secondSword, "持久化改动更换了装备编号");
        var savedSpare = afterB.Bag[spareSword];
        Check.That(savedSpare.AddedStats[Stat.HPRatePercent] == 4 &&
            afterB.InitialEquipment[(int)EquipmentSlot.Weapon]?.AddedStats[Stat.HPRatePercent] == 0,
            "备用武器和身穿武器的元素串档");
        await VerifyMain(afterA);
        await Select(afterB, "@Reduce");
        await Reply(afterB, "REDUCED");
        return "双角色实测 SETNEWITEMVALUE、CHECKNEWITEMVALUE、CHECKITEMADDVALUEEX 及原生附加值读写，装备基础值、永久元素、负幸运、物品框和重启编号各自独立";

        async Task<ulong> Equip(Bot role)
        {
            ulong item = role.Bag.Values.Single(entry => entry.ItemIndex == Fixture.Sword).UniqueID;
            await role.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = item }, token);
            await role.Expect<S.EquipItem>(token, packet => packet.Success && packet.UniqueID == item);
            return item;
        }

        async Task Select(Bot role, string page) =>
            await role.Select(await OpenGuide(role, token), page, token);

        async Task Reply(Bot role, string expected)
        {
            var chat = await role.Expect<S.Chat>(token, packet => packet.Message.StartsWith("QA-ET-ELEM-", StringComparison.Ordinal));
            Check.That(chat.Message == "QA-ET-ELEM-" + expected, $"元素脚本实际回包 {chat.Message}，应为 QA-ET-ELEM-{expected}");
        }

        async Task VerifyMain(Bot role)
        {
            await Select(role, "@ReadElements");
            await Reply(role, "VALUES:12:6:0");
            await Reply(role, "READ");
            await Reply(role, "CURSE-EXCLUDED");
        }
    }
}
