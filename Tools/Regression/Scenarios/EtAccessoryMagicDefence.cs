// SPDX-License-Identifier: GPL-3.0-only
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal sealed class EtAccessoryMagicDefenceFixture : FixtureProfile
{
    public override string Name => "et-accessory-magic-defence";

    public override void World(Envir world)
    {
        var necklace = Item(world, "核对用项链", ItemType.Necklace);
        var role = Role(world, 1, false, 44);
        role.Equipment[(int)EquipmentSlot.Necklace] = world.CreateFreshItem(necklace);
        world.SaveAccounts();
    }

    public override void Scripts() => GuideScript(OldGomPages.Script(
        ("查魔御", "CHECKITEMADDVALUE 项链 魔御 = 2", "", ""),
        ("查物防", "CHECKITEMADDVALUE 项链 防御 = 0", "", ""),
        ("改魔御", "", "CHANGEITEMADDVALUE 项链 魔御 + 2", "完成")));
}

internal static partial class Scenarios
{
    [Scenario(1613, "ET 迁入项链魔御只读写魔御")]
    public static async Task<string> EtAccessoryMagicDefence(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "项链魔御"));
        await lab.Start(port, token, "et-accessory-magic-defence");
        using var bot = await Join(1, port, false, token);
        ulong necklace = bot.InitialEquipment[(int)EquipmentSlot.Necklace]!.UniqueID;
        await OldGomPages.Page(bot, "查魔御", "N", token);
        await OldGomPages.Page(bot, "改魔御", "完成", token);
        await OldGomPages.Page(bot, "查魔御", "Y", token);
        await OldGomPages.Page(bot, "查物防", "Y", token);
        Check.That(bot.Gold == Fixture.StartingGold && bot.Bag.Count == 0 &&
            bot.InitialEquipment[(int)EquipmentSlot.Necklace]?.UniqueID == necklace, "金币、背包或项链编号变化");
        await lab.Stop();
        return "项链附加魔御从 0 到 2，物防仍为 0，金币、背包和项链唯一编号一致";
    }
}
