using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(176, "绑定、标色及单双格物品框脚本逐项回归")]
    public static async Task<string> ScriptItemInstanceBox(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "实例绑定和物品框"));
        const int port = Lab.FirstPort;
        const int nameColor = unchecked((int)0xFF4C0FA3);
        await lab.Start(port, token, "script-instance-box");
        ulong firstSword;
        ulong secondSword;
        ulong secondPotion;
        using (var first = await Join(1, port, true, token))
        using (var second = await Join(2, port, true, token, multiItemBox: true))
        {
            firstSword = await EquipSword(first);
            secondSword = await EquipSword(second);


            await Reply(first, "@ReadClear", "QA-INSTANCE-EMPTY");
            await Reply(first, "@SetBound", "QA-INSTANCE-SET");
            await first.Expect<S.ItemInstanceDetails>(token,
                packet => packet.ItemId == firstSword && packet.NameColor == nameColor && packet.BoundTo == first.Name);
            await Reply(first, "@ReadBound", "QA-INSTANCE-BOUND");
            await Reply(second, "@ReadClear", "QA-INSTANCE-EMPTY");

            await Select(second, "@OpenMulti");
            await second.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 1 && packet.Items.SequenceEqual(new ulong[2]));
            secondPotion = second.Bag.Values.Single(item => item.ItemIndex == Fixture.Potion).UniqueID;
            int free = Array.FindIndex(second.InitialInventory, item => item == null);
            Check.That(free >= 0, "多格物品框验收没有可用背包格");
            await second.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = free, UniqueID = secondSword }, token);
            await second.Expect<S.RemoveItem>(token, packet => packet.Success && packet.UniqueID == secondSword);
            await second.Send(new C.ItemBoxSlotPut { Slot = 0, UniqueID = secondSword }, token);
            await second.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 2 && packet.Items[0] == secondSword);
            await second.Send(new C.ItemBoxSlotPut { Slot = 1, UniqueID = secondPotion }, token);
            await second.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 2 && packet.Items[1] == secondPotion);
            await Select(second, "@ReturnFirst");
            await second.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 2 && packet.Items[0] == 0);
            await second.Send(new C.ItemBoxSlotPut { Slot = 0, UniqueID = secondSword }, token);
            await second.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 2 && packet.Items[0] == secondSword);
            await Select(second, "@TakeSecond");
            await second.Expect<S.DeleteItem>(token, packet => packet.UniqueID == secondPotion);
            await second.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 2 && packet.Items[1] == 0);
            await Select(second, "@CloseBox");
            await second.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 0);
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var first = await Join(1, port, false, token))
        {

            await Reply(first, "@ReadBound", "QA-INSTANCE-BOUND");
            await Reply(first, "@ClearBound", "QA-INSTANCE-CLEARED");
            await Reply(first, "@ReadClear", "QA-INSTANCE-EMPTY");
            int free = Array.FindIndex(first.InitialInventory, item => item == null);
            Check.That(free >= 0, "单格物品框验收没有可用背包格");
            await first.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = free, UniqueID = firstSword }, token);
            await first.Expect<S.RemoveItem>(token, packet => packet.Success && packet.UniqueID == firstSword);
            await OpenSingle(first, firstSword);
            await Reply(first, "@SetDropLock", "QA-INSTANCE-DROP-LOCKED");
            await Select(first, "@CloseBox");
            await first.Expect<S.ItemBox>(token, packet => packet.Mode == 0);
            await first.Send(new C.DropItem { UniqueID = firstSword, Count = 1 }, token);
            await first.Expect<S.DropItem>(token, packet => packet.UniqueID == firstSword && !packet.Success);
            // 放回同一编号，以服务端的物品框回包确认丢弃被拒绝后仍保留原件。
            await OpenSingle(first, firstSword);
            await Reply(first, "@ClearDropLock", "QA-INSTANCE-DROP-UNLOCKED");
            await Select(first, "@ReturnFirst");
            await first.Expect<S.ItemBox>(token, packet => packet.Mode == 2 && packet.UniqueID == 0);
            await Reply(first, "@ReadEmpty", "QA-INSTANCE-BOX-EMPTY");
            await Select(first, "@CloseBox");
            await first.Expect<S.ItemBox>(token, packet => packet.Mode == 0);

            await first.Send(new C.DropItem { UniqueID = firstSword, Count = 1 }, token);
            await first.Expect<S.DropItem>(token, packet => packet.UniqueID == firstSword && packet.Success);
            var ground = await first.Expect<S.ObjectItem>(token, packet => packet.Name == "验收木剑");
            await Place(first, ground.Location.X, ground.Location.Y, token);
            await first.PickUp(token);
            await first.Expect<S.GainedItem>(token, packet => packet.Item.UniqueID == firstSword);
        }

        await lab.Stop();
        var saved = ReadAccounts(lab);
        var firstItems = saved.Single(p => p.AccountID == "QaAccount001").Characters.Single().Items;
        var secondItems = saved.Single(p => p.AccountID == "QaAccount002").Characters.Single().Items;
        Check.That(firstItems.Count(item => item.UniqueID == firstSword) == 1 &&
            secondItems.Count(item => item.UniqueID == secondSword) == 1 &&
            secondItems.All(item => item.UniqueID != secondPotion), "停服存档中退框、拾取或收取编号错误");
        return "双角色共核对十五条命令，绑定与颜色重启保持，物品标记可设置和清除，禁丢解除后正常拾回原编号，单双格退回或收取按原编号持久化";

        async Task<ulong> EquipSword(Bot player)
        {
            ulong id = player.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            await player.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = id }, token);
            await player.Expect<S.EquipItem>(token, packet => packet.Success && packet.UniqueID == id);
            return id;
        }

        async Task OpenSingle(Bot player, ulong sword)
        {
            await Select(player, "@OpenSingle");
            await player.Expect<S.ItemBox>(token, packet => packet.Mode == 1);
            await player.Send(new C.ItemBoxPut { UniqueID = sword }, token);
            await player.Expect<S.ItemBox>(token, packet => packet.Mode == 2 && packet.UniqueID == sword);
            await Message(player, "QA-INSTANCE-WEAPON");
        }

        async Task Reply(Bot player, string page, string expected)
        {
            await Select(player, page);
            await Message(player, expected);
        }

        async Task Select(Bot player, string page)
        {
            uint npc = await OpenGuide(player, token);
            await player.Select(npc, page, token);
        }

        async Task Message(Bot player, string expected)
        {
            var message = await player.Expect<S.Chat>(token, packet => packet.Message.StartsWith("QA-INSTANCE-", StringComparison.Ordinal));
            Check.That(message.Message == expected, $"预期 {expected}，实际 {message.Message}");
        }
    }
}
