using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(184, "ET 按编号和位置移除装备及收取物品框")]
    public static async Task<string> EtRemoveItems(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET道具收取"));
        await lab.Start(Lab.FirstPort, token, "et-remove-items");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        ulong weapon = first.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
        ulong other = second.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
        await first.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = weapon }, token);
        await first.Expect<S.EquipItem>(token, packet => packet.Success && packet.UniqueID == weapon);
        await Reply("@Spare", "SPARE");
        ulong spare = (await first.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Sword)).Item.UniqueID;
        await Reply("@Scope", $"SCOPE:{weapon}:{weapon}");
        await Reply("@Name", $"NAME:{weapon}");
        Check.That(!first.HasBuffered<S.DeleteItem>(packet => packet.UniqueID == weapon || packet.UniqueID == spare),
            "指定编号的范围或名称不符时改变了物品");

        await Reply("@Bag", "BAG");
        await first.Expect<S.DeleteItem>(token, packet => packet.UniqueID == spare && packet.Count == 1);
        Check.That(!first.HasBuffered<S.DeleteItem>(packet => packet.UniqueID == weapon), "背包匹配错删了穿戴的武器");
        await Reply("@Equipped", "EQUIPPED");
        await first.Expect<S.DeleteItem>(token, packet => packet.UniqueID == weapon && packet.Count == 1);

        await Reply("@Spare", "SPARE");
        ulong submitted = (await first.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Sword)).Item.UniqueID;
        uint npc = await OpenGuide(first, token);
        await first.Select(npc, "@Open", token);
        await first.Expect<S.ItemBox>(token, packet => packet.Mode == 1);
        await first.Send(new C.ItemBoxPut { UniqueID = submitted }, token);
        await first.Expect<S.ItemBox>(token, packet => packet.Mode == 2 && packet.UniqueID == submitted);
        await first.Expect<S.Chat>(token, packet => packet.Message == "QA-ET-REMOVE-BOX");
        await first.Expect<S.DeleteItem>(token, packet => packet.UniqueID == submitted && packet.Count == 1);
        await first.Expect<S.ItemBox>(token, packet => packet.Mode == 2 && packet.UniqueID == 0);
        npc = await OpenGuide(first, token);
        await first.Select(npc, "@Take", token);
        await first.Expect<S.Chat>(token, packet => packet.Message == "窗口里的东西收不了。"); // 没收到，后面的动作不能照跑
        await first.Ping(token);
        Check.That(!first.HasBuffered<S.Chat>(packet => packet.Message == "QA-ET-REMOVE-BOX"), "没收到东西，后面的动作还是跑了");
        await second.Ping(token);
        Check.That(!first.HasBuffered<S.DeleteItem>(packet => packet.UniqueID == submitted) &&
            !second.HasBuffered<S.DeleteItem>(packet => packet.UniqueID == other), "重复收取或影响了另一角色");

        first.Dispose();
        second.Dispose();
        await lab.Stop();
        var saved = ReadAccounts(lab);
        var firstItems = saved.Single(account => account.AccountID == "QaAccount001").Characters.Single().Items;
        var secondItems = saved.Single(account => account.AccountID == "QaAccount002").Characters.Single().Items;
        Check.That(firstItems.All(item => item.ItemIndex != Fixture.Sword) &&
            secondItems.Count(item => item.UniqueID == other) == 1,
            "停服存档中仍有已收取物品或另一角色原件未保留");
        return "两个角色实测按编号和名称限定、背包前缀与装备位置、OK 框仅收一次，停服存档核对原编号";

        async Task Reply(string page, string marker)
        {
            uint npc = await OpenGuide(first, token);
            await first.Select(npc, page, token);
            var acknowledgement = await first.Expect<S.Chat>(token,
                packet => packet.Message.StartsWith("QA-ET-REMOVE-", StringComparison.Ordinal));
            Check.That(acknowledgement.Message == "QA-ET-REMOVE-" + marker, "收到错误的道具收取回包 " + acknowledgement.Message);
        }
    }
}
