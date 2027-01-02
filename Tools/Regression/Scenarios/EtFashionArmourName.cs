using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal sealed class EtFashionArmourNameFixture : FixtureProfile
{
    public override string Name => "et-fashion-armour-name";

    public override void Config() => File.WriteAllText(Path.Combine(Server.Settings.ConfigPath, "ExtraEquip.ini"),
        "[ExtraEquip]\nEnabled=True\n[Slot1]\nName=时装衣服\nTypes=FashionArmour\n");

    public override void World(Envir world)
    {
        var armour = Item(world, "样例布衣", ItemType.Armour);
        var fashion = Item(world, "样例时装衣", ItemType.FashionArmour);
        for (int id = 1; id <= 2; id++)
        {
            var role = Role(world, id, false, 44);
            role.Equipment[(int)EquipmentSlot.Armour] = world.CreateFreshItem(armour);
            if (id == 1) role.Equipment[ExtraEquipTable.BaseSlots] = world.CreateFreshItem(fashion);
        }
        world.SaveAccounts();
    }

    public override void Scripts() => GuideScript(OldGomPages.Script(
        ("读取", "", "MOV S$时装名 <$SDRESS>", "<$STR(S$时装名)>|<$DRESS>")));
}

internal static partial class Scenarios
{
    [Scenario(1621, "ET 时装衣服名称与普通衣服分开读取")]
    public static async Task<string> EtFashionArmourName(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "时装衣服变量"));
        await lab.Start(port, token, "et-fashion-armour-name");
        using var wearing = await Join(1, port, false, token);
        using var empty = await Join(2, port, false, token);
        await OldGomPages.Page(wearing, "读取", "样例时装衣|样例布衣", token);
        await OldGomPages.Page(empty, "读取", "|样例布衣", token);
        Check.That(new[] { wearing, empty }.All(role => role.Gold == Fixture.StartingGold && role.Bag.Count == 0),
            "读取时装名称后余额或背包变化");
        return "穿戴时装读模板名，空槽返回空字符串，普通衣服和账目保持原值";
    }
}
