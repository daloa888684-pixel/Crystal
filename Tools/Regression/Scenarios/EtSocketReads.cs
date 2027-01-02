// SPDX-License-Identifier: GPL-3.0-only
using Server;
using Server.MirEnvir;

namespace Regression;

internal sealed class EtSocketReadsFixture : FixtureProfile
{
    public override string Name => "et-socket-reads";

    public override void Config() =>
        File.WriteAllText(Path.Combine(Settings.ConfigPath, "GomIds.txt"), "物品 124 样例晶石\n");

    public override void World(Envir world)
    {
        var weapon = Item(world, "打孔样例刃", ItemType.Weapon);
        var crystal = Item(world, "样例晶石", ItemType.Socket, i => i.Shape = 1);
        var role = Role(world, 1, false, 44);
        var blade = world.CreateFreshItem(weapon);
        blade.SetSlotSize(2);
        blade.Slots[0] = world.CreateFreshItem(crystal);
        role.Equipment[(int)EquipmentSlot.Weapon] = blade;
        world.SaveAccounts();
    }

    public override void Scripts() => GuideScript(OldGomPages.Script(
        ("初值", "", "MOV S24 777\nMOV S25 原值", "好"),
        ("空孔已开", "CHECKDRILLHOLE 1 1", "", ""),
        ("未开", "NOT CHECKDRILLHOLE 1 2", "", ""),
        ("检测空孔", "CHECKSOCKETABLEITEM 1 1 S24 S25", "", ""),
        ("检测已镶", "CHECKSOCKETABLEITEM 1 0 S24 S25", "", ""),
        ("读值", "", "", "<$STR(S24)>:<$STR(S25)>")));
}

internal static partial class Scenarios
{
    [Scenario(1616, "ET 孔位和宝石编号只读核对")]
    public static async Task<string> EtSocketReads(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "孔位查询"));
        await lab.Start(port, token, "et-socket-reads");
        using var bot = await Join(1, port, false, token);
        await OldGomPages.Page(bot, "初值", "好", token);
        await OldGomPages.Page(bot, "空孔已开", "Y", token);
        await OldGomPages.Page(bot, "未开", "Y", token);
        await OldGomPages.Page(bot, "检测空孔", "N", token);
        await OldGomPages.Page(bot, "读值", "777:原值", token);
        await OldGomPages.Page(bot, "检测已镶", "Y", token);
        await OldGomPages.Page(bot, "读值", "124:样例晶石", token);
        Check.That(bot.Gold == Fixture.StartingGold && bot.Bag.Count == 0, "读孔后金币或背包不一致");
        return "空孔已开、不写变量；未开孔判断正确；有实物的孔读到对照编号和名字，金币及背包保留";
    }
}
