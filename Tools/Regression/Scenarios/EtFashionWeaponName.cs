// SPDX-License-Identifier: GPL-3.0-only
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal sealed class EtFashionWeaponNameFixture : FixtureProfile
{
    public override string Name => "et-fashion-weapon-name";

    public override void Config() => File.WriteAllText(Path.Combine(Server.Settings.ConfigPath, "ExtraEquip.ini"),
        "[ExtraEquip]\nEnabled=True\n[Slot1]\nName=时装武器\nTypes=FashionWeapon\n");

    public override void World(Envir world)
    {
        var weapon = Item(world, "样例普通刀", ItemType.Weapon);
        var fashion = Item(world, "样例时装刃", ItemType.FashionWeapon);
        for (int id = 1; id <= 2; id++)
        {
            var role = Role(world, id, false, 44);
            role.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(weapon);
            if (id == 1) role.Equipment[ExtraEquipTable.BaseSlots] = world.CreateFreshItem(fashion);
        }
        world.SaveAccounts();
    }

    public override void Scripts() => GuideScript(OldGomPages.Script(
        ("读取", "", "MOV S$时装名 <$SWEAPON>", "<$STR(S$时装名)>|<$WEAPON>")));
}

internal static partial class Scenarios
{
    [Scenario(1614, "ET 时装武器名称与普通武器分开读取")]
    public static async Task<string> EtFashionWeaponName(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "时装武器变量"));
        await lab.Start(port, token, "et-fashion-weapon-name");
        using (var wearing = await Join(1, port, false, token))
        {
            await OldGomPages.Page(wearing, "读取", "样例时装刃|样例普通刀", token);
            Check.That(wearing.Gold == Fixture.StartingGold && wearing.Bag.Count == 0, "读取时装名称后余额或背包变化");
        }
        using (var empty = await Join(2, port, false, token))
        {
            await OldGomPages.Page(empty, "读取", "|样例普通刀", token);
            Check.That(empty.Gold == Fixture.StartingGold && empty.Bag.Count == 0, "读取空槽后余额或背包变化");
        }
        await lab.Stop();
        return "时装位读取模板名称，空位返回空字符串，普通武器和金币、背包保留";
    }
}
