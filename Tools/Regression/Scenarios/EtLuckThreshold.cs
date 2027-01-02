using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1589, "人物幸运严格大于九")]
    public static async Task<string> EtLuckThreshold(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "幸运阈值"));
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", """
            [@Main]
            #SAY
            <幸运九/@Nine> <幸运十/@Ten> <当前幸运/@ReadLuck>

            [@Nine]
            #ACT
            CHANGEITEMADDVALUE 武器 Luck = 9
            GOTO @ReadLuck

            [@Ten]
            #ACT
            CHANGEITEMADDVALUE 武器 Luck = 10
            GOTO @ReadLuck

            [@ReadLuck]
            #IF
            CHECKLUCKYPOINT > 9
            #ACT
            LOCALMESSAGE "QA-LUCK:达到" System
            #ELSEACT
            LOCALMESSAGE "QA-LUCK:未达到" System
            """));
        using var bot = await Join(1, Lab.FirstPort, true, token);
        ulong weapon = bot.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
        await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = weapon }, token);
        await bot.Expect<S.EquipItem>(token, packet => packet.Success && packet.UniqueID == weapon);
        var otherItems = bot.Bag.Values.Select(item => (item.UniqueID, item.Count)).OrderBy(item => item.UniqueID).ToArray();
        uint gold = bot.Gold, credit = bot.Credit;

        await CheckCondition("@Nine", 9, false);
        await CheckCondition("@Ten", 10, true);
        Check.That(bot.Gold == gold && bot.Credit == credit &&
            otherItems.SequenceEqual(bot.Bag.Values.Select(item => (item.UniqueID, item.Count)).OrderBy(item => item.UniqueID)),
            "幸运检查改变了其他物品或钱");
        return "同一武器穿戴后，幸运 9 不成立，幸运 10 成立，钱包和其他物品一致";

        async Task CheckCondition(string route, int luck, bool shouldPass)
        {
            uint npc = await OpenGuide(bot, token);
            await bot.Select(npc, route, token);
            var item = await bot.Expect<S.RefreshItem>(token, packet => packet.Item.UniqueID == weapon &&
                packet.Item.AddedStats[Stat.Luck] == luck);
            var result = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-LUCK:", StringComparison.Ordinal));
            string expected = shouldPass ? "QA-LUCK:达到" : "QA-LUCK:未达到";
            Check.That(result.Message == expected, $"装备幸运 {item.Item.AddedStats[Stat.Luck]}：实际收到 {result.Message}");
        }
    }
}
