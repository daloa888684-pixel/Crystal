// SPDX-License-Identifier: GPL-3.0-only
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal sealed class EtSocketMoveFixture : FixtureProfile
{
    public override string Name => "et-socket-move";

    public override void World(Envir world)
    {
        var weapon = Item(world, "转移样例刃", ItemType.Weapon);
        var crystal = Item(world, "转移样例石", ItemType.Socket, i => i.Shape = 1);
        Item(world, "不同样例石", ItemType.Socket, i => i.Shape = 1);
        var filler = Item(world, "验收占位件", ItemType.Nothing);
        var role = Role(world, 1, false, 44, crystal);
        var wearing = world.CreateFreshItem(weapon);
        wearing.SetSlotSize(1);
        role.Equipment[(int)EquipmentSlot.Weapon] = wearing;
        var full = Role(world, 2, false, 44);
        var fullWeapon = world.CreateFreshItem(weapon);
        fullWeapon.SetSlotSize(1);
        fullWeapon.Slots[0] = world.CreateFreshItem(crystal);
        full.Equipment[(int)EquipmentSlot.Weapon] = fullWeapon;
        for (int i = 0; i < full.Inventory.Length; i++)
            full.Inventory[i] = world.CreateFreshItem(filler);

        var withoutGem = Role(world, 3, false, 44);
        var emptySocket = world.CreateFreshItem(weapon);
        emptySocket.SetSlotSize(1);
        withoutGem.Equipment[(int)EquipmentSlot.Weapon] = emptySocket;

        var feeShort = Role(world, 4, false, 44, crystal);
        var anotherSocket = world.CreateFreshItem(weapon);
        anotherSocket.SetSlotSize(1);
        feeShort.Equipment[(int)EquipmentSlot.Weapon] = anotherSocket;
        feeShort.AccountInfo.Gold = 6;

        world.SaveAccounts();
    }

    public override void Scripts() => GuideScript(OldGomPages.Script(
        ("放入", "", "ETSOCKETMOVE IN 1 0 转移样例石", "好"),
        ("拆下", "", "ETSOCKETMOVE OUT 1 0 转移样例石", "好"),
        ("错石", "", "ETSOCKETMOVE OUT 1 0 不同样例石", "好"),
        ("费用混合", "", "TAKEGOLD 7\nETSOCKETMOVE IN 1 0 转移样例石", "好"),
        ("核对", "CHECKSOCKETABLEITEM 1 0 S24 S25", "", "")));
}

internal static partial class Scenarios
{
    [Scenario(1617, "ET 镶嵌实物转移、空包和满包守恒")]
    public static async Task<string> EtSocketMove(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "宝石实物转移"));
        await lab.Start(port, token, "et-socket-move");
        ulong gem;
        using (var owner = await Join(1, port, false, token))
        {
            gem = owner.InitialInventory[0]!.UniqueID;
            await OldGomPages.Stops(owner, "费用混合", token);
            await OldGomPages.Page(owner, "放入", "好", token);
            await owner.Expect<S.EquipSlotItem>(token, p => p.Success && p.UniqueID == gem);
            await OldGomPages.Page(owner, "核对", "Y", token);
            for (int i = 0; i < 10; i++) await OldGomPages.Stops(owner, "放入", token);
            await OldGomPages.Stops(owner, "错石", token);
            await OldGomPages.Page(owner, "拆下", "好", token);
            await owner.Expect<S.RemoveSlotItem>(token, p => p.Success && p.UniqueID == gem);
            await OldGomPages.Page(owner, "放入", "好", token);
            await owner.Expect<S.EquipSlotItem>(token, p => p.Success && p.UniqueID == gem);
            Check.That(owner.Gold == Fixture.StartingGold, "镶拆流程改变了金币");
        }
        using (var full = await Join(2, port, false, token))
        {
            var original = full.InitialEquipment[(int)EquipmentSlot.Weapon]!.Slots[0].UniqueID;
            await OldGomPages.Stops(full, "拆下", token);
            await OldGomPages.Page(full, "核对", "Y", token);
            Check.That(full.InitialEquipment[(int)EquipmentSlot.Weapon]!.Slots[0].UniqueID == original &&
                full.Gold == Fixture.StartingGold, "满包拆除改变了宝石或金币");
        }

        using (var empty = await Join(3, port, false, token))
        {
            await OldGomPages.Stops(empty, "放入", token);
            await OldGomPages.Page(empty, "核对", "N", token);
            Check.That(empty.Bag.Count == 0 && empty.Gold == Fixture.StartingGold, "空包请求改变了金币或物品");
        }
        using (var feeShort = await Join(4, port, false, token))
        {
            ulong original = feeShort.InitialInventory[0]!.UniqueID;
            await OldGomPages.Stops(feeShort, "费用混合", token);
            await OldGomPages.Page(feeShort, "核对", "N", token);
            Check.That(feeShort.Gold == 6 && feeShort.Bag.ContainsKey(original), "差 1 金币仍收走了钱或宝石");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var again = await Join(1, port, false, token);
        Check.That(again.InitialEquipment[(int)EquipmentSlot.Weapon]!.Slots[0].UniqueID == gem &&
            again.InitialInventory.All(item => item?.UniqueID != gem) && again.Gold == Fixture.StartingGold,
            "读回的宝石实物、金币或背包不符");
        return "原实物编号先镶后拆，十次再镶、错石、满包及有费用的混合段均拒绝，重启后宝石唯一且金币一致";
    }
}
