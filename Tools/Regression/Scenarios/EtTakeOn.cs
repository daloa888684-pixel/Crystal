using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(154, "ET 穿戴前拦截、真实穿戴回调和装备查询")]
    public static async Task<string> EtTakeOn(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET穿戴"));
        await lab.Start(Lab.FirstPort, token, "et-take-on");
        using var player = await Join(1, Lab.FirstPort, true, token);
        using var observer = await Join(2, Lab.FirstPort, true, token);
        await WearAndCheck(player);
        await observer.Ping(token);
        Check.That(!observer.HasBuffered<S.Chat>(IsWearNotification), "其他玩家收到穿戴回调");
        await WearAndCheck(observer);
        return "两角色各实测准备穿戴拦截，未改变物品位置；成功武器触发原页、ET 通用页、位次页和字段，已穿戴查询与显示名一致";

        async Task WearAndCheck(Bot bot)
        {
            var sword = bot.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword);
            var armour = bot.Bag.Values.Single(item => item.ItemIndex == 34);
            uint npc = await OpenGuide(bot, token);
            await bot.Select(npc, "@CheckWear", token);
            await Chat(bot, "QA-ET-WEAR-NO-SWORD");
            await Chat(bot, "QA-ET-WEAR-NO-ARMOUR");
            await Chat(bot, "QA-ET-OLD-WEAR-NO");
            await Chat(bot, "QA-ET-OLD-SLOT-NO");
            await Chat(bot, "QA-ET-OLD-TYPE-EMPTY");

            await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Armour, UniqueID = armour.UniqueID }, token);
            await bot.Expect<S.EquipItem>(token, packet => packet.UniqueID == armour.UniqueID && !packet.Success);
            await Chat(bot, "QA-ET-BLOCK-验收拦截布甲");
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(IsWearNotification), "被拦截装备仍触发穿戴后页面");

            await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = sword.UniqueID }, token);
            await bot.Expect<S.EquipItem>(token, packet => packet.UniqueID == sword.UniqueID && packet.Success);
            foreach (string expected in new[] { "QA-OLD-EQUIP-RegressionSword", "QA-ET-POST-验收木剑-5",
                "QA-ET-GENERAL", "QA-ET-WEAPON-SLOT", "QA-ET-ALL-验收木剑-1" })
                await Chat(bot, expected);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(IsWearNotification), "同次穿戴误入衣服位或重复触发");

            npc = await OpenGuide(bot, token);
            await bot.Select(npc, "@CheckWear", token);
            await Chat(bot, "QA-ET-WEAR-HAS-SWORD");
            await Chat(bot, "QA-ET-WEAR-NO-ARMOUR");
            await Chat(bot, "QA-ET-OLD-WEAR-HAS");
            await Chat(bot, "QA-ET-OLD-SLOT-HAS");
            await Chat(bot, "QA-ET-OLD-TYPE-WEAPON");
        }

        Task<S.Chat> Chat(Bot bot, string text) => bot.Expect<S.Chat>(token, packet => packet.Message == text);

        static bool IsWearNotification(S.Chat packet) =>
            packet.Message.StartsWith("QA-OLD-EQUIP-", StringComparison.Ordinal) ||
            packet.Message.StartsWith("QA-ET-POST-", StringComparison.Ordinal) ||
            packet.Message.StartsWith("QA-ET-ALL-", StringComparison.Ordinal) ||
            packet.Message is "QA-ET-GENERAL" or "QA-ET-WEAPON-SLOT" or "QA-ET-ARMOUR-SLOT";
    }
}
