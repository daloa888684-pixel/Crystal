using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(155, "ET 卸装拦截、换装原件和装备位回调")]
    public static async Task<string> EtTakeOff(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET卸装"));
        await lab.Start(Lab.FirstPort, token, "et-take-off");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        await Verify(first);
        await second.Ping(token);
        Check.That(!second.HasBuffered<S.Chat>(IsOffNotification), "另一角色收到卸装事件");
        await Verify(second);
        return "两角色各自验证锁定木剑不能脱下或被换下，衣服正常卸下，旧页和 ET 位置 0 的通用、分位、字段回调各一次";

        async Task Verify(Bot bot)
        {
            var sword = bot.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword);
            var armour = bot.Bag.Values.Single(item => item.ItemIndex == 34);
            var replacement = bot.Bag.Values.Single(item => item.ItemIndex == 35);
            int empty = Array.FindIndex(bot.InitialInventory, item => item == null);
            Check.That(empty >= 0, "隔离角色没有可卸装的背包位置");

            await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = sword.UniqueID }, token);
            await bot.Expect<S.EquipItem>(token, packet => packet.Success && packet.UniqueID == sword.UniqueID);
            await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Armour, UniqueID = armour.UniqueID }, token);
            await bot.Expect<S.EquipItem>(token, packet => packet.Success && packet.UniqueID == armour.UniqueID);

            await bot.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = empty, UniqueID = sword.UniqueID }, token);
            await bot.Expect<S.RemoveItem>(token, packet => !packet.Success && packet.UniqueID == sword.UniqueID);
            await Chat(bot, "QA-ET-OFF-BLOCK-验收木剑");
            await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = replacement.UniqueID }, token);
            await bot.Expect<S.EquipItem>(token, packet => !packet.Success && packet.UniqueID == replacement.UniqueID);
            await Chat(bot, "QA-ET-OFF-BLOCK-验收木剑");
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(IsOffNotification), "阻止后仍执行成功卸装回调");

            await bot.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = empty, UniqueID = armour.UniqueID }, token);
            await bot.Expect<S.RemoveItem>(token, packet => packet.Success && packet.UniqueID == armour.UniqueID);
            foreach (var expected in new[] { "QA-ET-OFF-ALLOW-验收拦截布甲", "QA-OLD-UNEQUIP-验收拦截布甲",
                "QA-ET-OFF-POST-验收拦截布甲-10", "QA-ET-OFF-GENERAL", "QA-ET-OFF-ARMOUR-SLOT", "QA-ET-OFF-ALL-验收拦截布甲-0" })
                await Chat(bot, expected);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(IsOffNotification), "同次卸装误入武器位或重复触发");
        }

        Task<S.Chat> Chat(Bot bot, string message) => bot.Expect<S.Chat>(token, packet => packet.Message == message);
        static bool IsOffNotification(S.Chat packet) =>
            packet.Message.StartsWith("QA-OLD-UNEQUIP-", StringComparison.Ordinal) ||
            packet.Message.StartsWith("QA-ET-OFF-", StringComparison.Ordinal);
    }
}
