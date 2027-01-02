// SPDX-License-Identifier: GPL-3.0-only
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class EtCustomItemValueFixture : FixtureProfile
{
    public override string Name => "et-custom-item-value";

    public override void World(Envir world)
    {
        var sword = Item(world, "核对用短剑", ItemType.Weapon);
        var role = Role(world, 1, false, 44, sword);
        role.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(sword);
        world.SaveAccounts();
    }

    public override void Scripts() => GuideScript(OldGomPages.Script(
        ("设值", "", "SETCUSTOMITEMLINE 武器 0 8 254 0 None 样例属性\nMOV S$验收槽 1", "完成"),
        ("首值", "CHECKCUSTOMITEMVALUE <$STR(S$验收槽)> 0 > 3", "", ""),
        ("等于", "CHECKCUSTOMITEMVALUE 1 0 = 8 0", "", ""),
        ("小于", "CHECKCUSTOMITEMVALUE 1 0 < 3", "", ""),
        ("取反", "NOT CHECKCUSTOMITEMVALUE 1 0 < 3", "", ""),
        ("缺行", "NOT CHECKCUSTOMITEMVALUE 1 3 = 0", "", ""),
        ("空位", "NOT CHECKCUSTOMITEMVALUE 4 0 = 0", "", ""),
        ("次值", "NOT CHECKCUSTOMITEMVALUE 1 0 = 8 1", "", ""),
        ("开框", "", "OPENITEMBOX @框里", "完成"),
        ("框里", "", "SETCUSTOMITEMLINE -1 0 4 254 0 None 样例属性\n#IF\nCHECKCUSTOMITEMVALUE -1 0 = 4\n#ACT", "通过")));
}

internal static partial class Scenarios
{
    [Scenario(1612, "ET 自定义装备首值判断和缺值处理")]
    public static async Task<string> EtCustomItemValue(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "自定义值"));
        await lab.Start(port, token, "et-custom-item-value");
        using var bot = await Join(1, port, false, token);
        ulong bagId = bot.InitialInventory[0]!.UniqueID;
        ulong wornId = bot.InitialEquipment[(int)EquipmentSlot.Weapon]!.UniqueID;
        await OldGomPages.Page(bot, "设值", "完成", token);
        await OldGomPages.Page(bot, "首值", "Y", token);
        await OldGomPages.Page(bot, "等于", "Y", token);
        await OldGomPages.Page(bot, "小于", "N", token);
        await OldGomPages.Page(bot, "取反", "Y", token);
        foreach (string unavailable in new[] { "缺行", "空位", "次值" })
            await OldGomPages.Stops(bot, unavailable, token);

        await OldGomPages.Page(bot, "开框", "完成", token);
        await bot.Expect<S.ItemBox>(token, p => p.Mode == 1);
        await bot.Send(new C.ItemBoxPut { UniqueID = bagId }, token);
        await bot.Expect<S.ItemBox>(token, p => p.Mode == 2 && p.UniqueID == bagId);
        await bot.Expect<S.Chat>(token, p => p.Message == "QA-框里-通过");

        Check.That(bot.Gold == Fixture.StartingGold && bot.Bag.Count == 1 && bot.Bag.ContainsKey(bagId) &&
            bot.InitialEquipment[(int)EquipmentSlot.Weapon]?.UniqueID == wornId, "金币或装备编号变化");
        await lab.Stop();
        return "穿戴位、运行时位置和物品框按实物比较；缺行、空位、次值跳过，金币和装备编号一致";
    }
}
