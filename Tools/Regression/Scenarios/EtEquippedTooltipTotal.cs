// SPDX-License-Identifier: GPL-3.0-only
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class EtEquippedTooltipTotalFixture : FixtureProfile
{
    public override string Name => "et-equipped-tooltip-total";

    public override void World(Envir world)
    {
        var sword = Item(world, "样例长剑", ItemType.Weapon);
        var armour = Item(world, "样例衣服", ItemType.Armour);
        var role = Role(world, 1, false, 44, sword);
        role.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(sword);
        role.Equipment[(int)EquipmentSlot.Armour] = world.CreateFreshItem(armour);
        world.SaveAccounts();
    }

    public override void Scripts() => GuideScript("""
        [@Main]
        #SAY
        首页内容
        <同列/@ReadRow> <合计/@ReadAll> <绑定生命/@ReadBound> <其它号/@ReadOther>
        <设置/@Setup> <装框/@OpenBox>

        [@Setup]
        #ACT
        SETCUSTOMITEMLINE 武器 6 11 254 0 8 样例点数
        SETCUSTOMITEMLINE 衣服 6 13 254 1 8 样例比例
        SETCUSTOMITEMLINE 衣服 7 17 254 0 8 样例点数
        SETCUSTOMITEMLINE 武器 7 43 254 0 9 另一分类
        SETCUSTOMITEMLINE 武器 2 50 254 0 6 样例生命
        LOCALMESSAGE "QA-TOTAL:已设置" System

        [@OpenBox]
        #ACT
        OPENITEMBOX @Inside

        [@Inside]
        #ACT
        SETCUSTOMITEMLINE -1 6 76 254 0 8 框里样例
        LOCALMESSAGE "QA-TOTAL:框内已设置" System

        [@ReadRow]
        #ACT
        GETHUMCUSTOMITEMVALUE 6 8 N$装备点数 N$装备比例
        GOTO @Result

        [@ReadAll]
        #ACT
        GETHUMCUSTOMITEMVALUE -1 8 N$装备点数 N$装备比例
        GOTO @Result

        [@ReadBound]
        #ACT
        GETHUMCUSTOMITEMVALUE -1 6 N$装备点数 N$装备比例
        GOTO @Result

        [@ReadOther]
        #ACT
        GETHUMCUSTOMITEMVALUE 6 9 N$装备点数 N$装备比例
        GOTO @Result

        [@Result]
        #ACT
        LOCALMESSAGE "QA-TOTAL:<$STR(N$装备点数)>|<$STR(N$装备比例)>" System
        """);
}

internal static partial class Scenarios
{
    [Scenario(1590, "ET 穿戴自定义属性分开计固定与比例")]
    public static async Task<string> EtEquippedTooltipTotal(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "穿戴自定义属性"));
        await lab.Start(port, token, "et-equipped-tooltip-total");
        ulong armour;
        using (var bot = await Join(1, port, false, token))
        {
            armour = bot.InitialEquipment[(int)EquipmentSlot.Armour]!.UniqueID;
            ulong spare = bot.InitialInventory[0]!.UniqueID;
            await CheckTotal(bot, "@ReadRow", "0|0");
            await CheckTotal(bot, "@Setup", "已设置");
            await CheckTotal(bot, "@ReadRow", "11|13");
            await CheckTotal(bot, "@ReadAll", "28|13");
            await CheckTotal(bot, "@ReadBound", "50|0");
            await CheckTotal(bot, "@ReadOther", "0|0");

            await bot.Select(await OpenGuide(bot, token), "@OpenBox", token);
            await bot.Expect<S.ItemBox>(token, p => p.Mode == 1);
            await bot.Send(new C.ItemBoxPut { UniqueID = spare }, token);
            await bot.Expect<S.ItemBox>(token, p => p.Mode == 2 && p.UniqueID == spare);
            await bot.Expect<S.Chat>(token, p => p.Message == "QA-TOTAL:框内已设置");
            await CheckTotal(bot, "@ReadRow", "11|13");

            await bot.Send(new C.RemoveItem { Grid = MirGridType.Inventory, UniqueID = armour, To = 2 }, token);
            await bot.Expect<S.RemoveItem>(token, packet => packet.Success && packet.UniqueID == armour);
            await CheckTotal(bot, "@ReadAll", "11|0");
            await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, UniqueID = armour, To = (int)EquipmentSlot.Armour }, token);
            await bot.Expect<S.EquipItem>(token, packet => packet.Success && packet.UniqueID == armour);
            Check.That(bot.Gold == Fixture.StartingGold && bot.Bag.ContainsKey(spare), "金币或备用装备变化");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var returned = await Join(1, port, false, token);
        Check.That(returned.InitialEquipment[(int)EquipmentSlot.Armour]?.UniqueID == armour, "重开后装备不是同一实例");
        await CheckTotal(returned, "@ReadAll", "28|13");
        return "固定值与百分比分开累计，筛选行号和绑定类型，排除未穿装备和框内实物，重登后保持一致";

        async Task CheckTotal(Bot bot, string page, string expected)
        {
            await bot.Select(await OpenGuide(bot, token), page, token);
            var message = await bot.Expect<S.Chat>(token, packet => packet.Message.StartsWith("QA-TOTAL:", StringComparison.Ordinal));
            Check.That(message.Message == "QA-TOTAL:" + expected, $"{page} 实际得到 {message.Message}，应为 {expected}");
        }
    }
}
