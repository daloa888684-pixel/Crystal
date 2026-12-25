using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(179, "ET 装备打孔、宝石数量及清除旧升级")]
    public static async Task<string> EtEquipmentSockets(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET装备打孔和宝石"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "et-equipment-sockets");

        ulong weaponId;
        ulong gemId;
        using (var first = await Join(1, port, false, token))
        using (var second = await Join(2, port, false, token))
        {
            UserItem weapon = Weapon(first);
            UserItem gem = first.Bag.Values.Single(item => item.ItemIndex == 35);
            weaponId = weapon.UniqueID;
            gemId = gem.UniqueID;
            Check.That(weapon.Slots.Length == 0 && weapon.GemCount == 2 && weapon.AddedStats[Stat.MaxDC] == 7,
                "测试武器未正确加载旧升级与孔数");
            await Reply(first, "@ReadStones", "QA-ET-GEMS:0:0:0:0:0");
            await Reply(first, "@SkipHole", "QA-ET-GEMS-SKIP");
            await first.Ping(token);
            Check.That(!first.HasBuffered<S.ItemSlotSizeChanged>(p => p.UniqueID == weaponId), "跳孔被错误打开");

            await Reply(first, "@OpenFirst", "QA-ET-GEMS-FIRST");
            await first.Expect<S.ItemSlotSizeChanged>(token, p => p.UniqueID == weaponId && p.SlotSize == 1);
            await first.Send(new C.EquipSlotItem { Grid = MirGridType.Inventory, UniqueID = gemId,
                GridTo = MirGridType.Socket, To = 0, ToUniqueID = weaponId }, token);
            await first.Expect<S.EquipSlotItem>(token, p => p.Success && p.UniqueID == gemId && p.To == 0);
            await Reply(first, "@ReadStones", "QA-ET-GEMS:1:1:0:1:1");
            await Reply(second, "@ReadStones", "QA-ET-GEMS:0:0:0:0:0");

            await Reply(first, "@OpenNext", "QA-ET-GEMS-NEXT");
            await first.Expect<S.ItemSlotSizeChanged>(token, p => p.UniqueID == weaponId && p.SlotSize == 2);
            await Reply(first, "@CloseNext", "QA-ET-GEMS-CLOSE-ANY");
            await first.Expect<S.ItemSlotSizeChanged>(token, p => p.UniqueID == weaponId && p.SlotSize == 1);
            await Reply(first, "@CloseFirst", "QA-ET-GEMS-CLOSE-FIRST");
            await first.Ping(token);
            Check.That(!first.HasBuffered<S.ItemSlotSizeChanged>(p => p.UniqueID == weaponId), "已镶宝石的孔被关闭");
            await Reply(first, "@ClearUpgrade", "QA-ET-GEMS-CLEARED");
            var cleared = await first.Expect<S.RefreshItem>(token, p => p.Item.UniqueID == weaponId &&
                p.Item.GemCount == 0 && p.Item.AddedStats[Stat.MaxDC] == 0);
            Check.That(cleared.Item.Slots.Single().UniqueID == gemId, "清除旧升级同时清除了实物镶嵌件");
            await Reply(first, "@ReadStones", "QA-ET-GEMS:1:1:0:1:1");

            ulong secondWeapon = Weapon(second).UniqueID;
            int free = Array.FindIndex(second.InitialInventory, item => item == null);
            Check.That(free >= 0, "OK 框打孔验收没有背包空格");
            await second.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = free, UniqueID = secondWeapon }, token);
            await second.Expect<S.RemoveItem>(token, p => p.Success && p.UniqueID == secondWeapon);
            await Select(second, "@OpenSocketBox");
            await second.Expect<S.ItemBox>(token, p => p.Mode == 1);
            await second.Send(new C.ItemBoxPut { UniqueID = secondWeapon }, token);
            await second.Expect<S.ItemBox>(token, p => p.Mode == 2 && p.UniqueID == secondWeapon);
            await second.Expect<S.Chat>(token, p => p.Message == "QA-ET-GEMS-READY");
            await Reply(second, "@DrillBox", "QA-ET-GEMS-BOX-OPEN");
            await second.Expect<S.ItemSlotSizeChanged>(token, p => p.UniqueID == secondWeapon && p.SlotSize == 1);
            await Reply(second, "@CloseBoxHole", "QA-ET-GEMS-BOX-CLOSE");
            await second.Expect<S.ItemSlotSizeChanged>(token, p => p.UniqueID == secondWeapon && p.SlotSize == 0);
            await Select(second, "@CloseSocketBox");
            await second.Expect<S.ItemBox>(token, p => p.Mode == 0);
            await second.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = secondWeapon }, token);
            await second.Expect<S.EquipItem>(token, p => p.Success && p.UniqueID == secondWeapon);
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var first = await Join(1, port, false, token))
        using (var second = await Join(2, port, false, token))
        {
            var weapon = Weapon(first);
            var unaffected = Weapon(second);
            Check.That(weapon.UniqueID == weaponId && weapon.Slots.Single().UniqueID == gemId &&
                weapon.GemCount == 0 && weapon.AddedStats[Stat.MaxDC] == 0, "已镶武器重启后未读回原编号和升级状态");
            Check.That(unaffected.UniqueID != weaponId && unaffected.GemCount == 2 &&
                unaffected.AddedStats[Stat.MaxDC] == 7 && unaffected.Slots.Length == 0, "另一角色同款武器被改动");
            await Reply(first, "@ReadStones", "QA-ET-GEMS:1:1:0:1:1");
            await Reply(second, "@ReadStones", "QA-ET-GEMS:0:0:0:0:0");
        }
        return "双开实测装备和 OK 框逐孔开关、已镶孔保护、实际镶嵌与指定宝石计数、旧升级清除和重启原编号，同款装备互不影响";

        static UserItem Weapon(Bot player) => player.InitialEquipment[(int)EquipmentSlot.Weapon] ??
            throw new InvalidOperationException("测试角色没有装备武器");

        async Task Select(Bot player, string page)
        {
            uint npc = await OpenGuide(player, token);
            await player.Select(npc, page, token);
        }

        async Task Reply(Bot player, string page, string text)
        {
            await Select(player, page);
            await player.Expect<S.Chat>(token, p => p.Message == text);
        }
    }
}
