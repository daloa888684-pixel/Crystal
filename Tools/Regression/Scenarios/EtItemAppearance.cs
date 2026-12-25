using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(172, "ET 单件装备外观、实物图标和模板隔离")]
    public static async Task<string> EtItemAppearance(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET单件装备外观"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "et-item-fields");
        ulong id;
        using (var actor = await Join(1, port, true, token))
        using (var watcher = await Join(2, port, true, token))
        {
            id = actor.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            ulong otherId = watcher.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            await Equip(actor, id);
            ulong armour = actor.Bag.Values.Single(item => item.ItemIndex == 34).UniqueID;
            await Equip(actor, armour, EquipmentSlot.Armour);
            await Equip(watcher, otherId);
            await Read(actor, "320:4:320:4");

            await Open(actor, "@ApplyAppearance");
            await actor.Expect<S.Chat>(token, p => p.Message == "QA-ITEM-APPEARANCE-DONE");
            await actor.Expect<S.ItemInstanceDetails>(token, p => p.ItemId == id && p.LooksOverride == 325 && p.ShapeOverride == 7);
            await actor.Expect<S.ItemInstanceDetails>(token, p => p.ItemId == id && p.LooksOverride == 325 && p.ShapeOverride == 8);
            await watcher.Expect<S.PlayerUpdate>(token, p => p.ObjectID == actor.ObjectId && p.Weapon == 8 && p.Armour == 5);
            await Read(actor, "325:8:320:4");
            await Read(watcher, "320:4:320:4");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var actor = await Join(1, port, false, token))
        using (var watcher = await Join(2, port, false, token))
        {
            await actor.Expect<S.ItemInstanceDetails>(token, p => p.ItemId == id && p.LooksOverride == 325 && p.ShapeOverride == 8);
            await watcher.Expect<S.ObjectPlayer>(token, p => p.ObjectID == actor.ObjectId && p.Weapon == 8 && p.Armour == 5);
            await Read(actor, "325:8:320:4");

            int slot = Array.FindIndex(actor.InitialInventory, p => p == null);
            Check.That(slot >= 0, "卸装前没有可用背包格");
            await actor.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = slot, UniqueID = id }, token);
            await actor.Expect<S.RemoveItem>(token, p => p.Success && p.UniqueID == id);
            await actor.Send(new C.DropItem { UniqueID = id, Count = 1 }, token);
            await actor.Expect<S.DropItem>(token, p => p.Success && p.UniqueID == id);
            var drop = await actor.Expect<S.ObjectItem>(token, p => p.Image == 325 && p.Name.Contains("验收木剑", StringComparison.Ordinal));
            await Place(actor, drop.Location.X, drop.Location.Y, token);
            await actor.PickUp(token);
            await actor.Expect<S.GainedItem>(token, p => p.Item.UniqueID == id);
            Check.That(actor.Bag.ContainsKey(id), "拾回的武器编号不一致");
            await Equip(actor, id);

            await Open(actor, "@ResetAppearance");
            await actor.Expect<S.Chat>(token, p => p.Message == "QA-ITEM-APPEARANCE-RESET");
            await watcher.Expect<S.PlayerUpdate>(token, p => p.ObjectID == actor.ObjectId && p.Weapon == 4 && p.Armour == 2);
            await Read(actor, "320:4:320:4");
            await Read(watcher, "320:4:320:4");
        }

        return "双开核对单件覆盖、旁观模型、真实落地及拾回原编号、重启和恢复模板，另一件同模板装备保留原值";

        async Task Open(Bot player, string page)
        {
            uint npc = await OpenGuide(player, token);
            await player.Select(npc, page, token);
        }

        async Task Read(Bot player, string values)
        {
            await Open(player, "@ReadAppearance");
            var reply = await player.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-ITEM-VALUES:", StringComparison.Ordinal));
            Check.That(reply.Message == $"QA-ITEM-VALUES:{values}", $"外观读回不符，应为 {values}，实际 {reply.Message}");
        }

        async Task Equip(Bot player, ulong item, EquipmentSlot slot = EquipmentSlot.Weapon)
        {
            await player.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)slot, UniqueID = item }, token);
            await player.Expect<S.EquipItem>(token, p => p.Success && p.UniqueID == item);
        }
    }
}
