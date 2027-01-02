// SPDX-License-Identifier: GPL-3.0-only
using Server;
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal sealed class EtTitleWearFixture : FixtureProfile
{
    public override string Name => "et-title-wear";

    public override void Config()
    {
        File.WriteAllText(Path.Combine(Settings.ConfigPath, "RebirthTitle.ini"), "[Title]\nEnabled=True\nOnlyActiveStats=True\n");
        File.WriteAllText(Path.Combine(Settings.ConfigPath, "Titles.txt"),
            "11|样例旧称|#ffffff|HP:9||1\n12|样例新称|#ffffff|HP:15||0\n");
    }

    public override void World(Envir world)
    {
        var voucher = Item(world, "样例凭证", ItemType.CraftingMaterial);
        Role(world, 1, false, 44, voucher);
        world.SaveAccounts();
    }

    public override void Scripts() => GuideScript(OldGomPages.Script(
        ("旧称", "", "CONFERTITLE 11", "好"),
        ("材料不足", "", "TAKEGOLD 7\nTAKEITEM 样例凭证 2\nCONFERTITLE 12 1", "好"),
        ("佩戴格式有误", "", "TAKEGOLD 7\nCONFERTITLE 12 2", "好"),
        ("晋升", "", "TAKEGOLD 7\nTAKEITEM 样例凭证 1\nCONFERTITLE 12 1", "好")));
}

internal static partial class Scenarios
{
    [Scenario(1615, "ET 称号授予佩戴、持有加成和收费核对")]
    public static async Task<string> EtTitleWear(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "称号授佩"));
        await lab.Start(port, token, "et-title-wear");
        using (var bot = await Join(1, port, false, token))
        {
            await OldGomPages.Page(bot, "旧称", "好", token);
            await Panel(bot, 11, 9);
            foreach (string invalid in new[] { "材料不足", "佩戴格式有误" })
            {
                await OldGomPages.Stops(bot, invalid, token);
                Check.That(bot.Gold == Fixture.StartingGold && bot.Bag.Count == 1, "失败分支改变了金币或材料");
                await Panel(bot, 11, 9);
            }
            await OldGomPages.Page(bot, "晋升", "好", token);
            await Panel(bot, 12, 24);
            await OldGomPages.Stops(bot, "晋升", token);
            Check.That(bot.Gold == Fixture.StartingGold - 7 && bot.Bag.Count == 0, "金币或凭证没有只扣一次");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var back = await Join(1, port, false, token);
        await Panel(back, 12, 24);
        Check.That(back.Gold == Fixture.StartingGold - 7 && back.Bag.Count == 0, "重登的金币或背包不符");
        return "授予并切换到新称号，未佩戴旧称按配置继续加成。不足和错误格式未收费，成功只扣一次，重启读回一致";

        async Task Panel(Bot bot, int index, int health)
        {
            await bot.Chat("@称号", token);
            var panel = await bot.Expect<S.UserExtraInfo>(token, data => data.OpenDialog);
            Check.That(panel.Entries.Single(e => e.Kind == 0 && e.Active).Index == index && panel.ExtraStats[Stat.HP] == health,
                "当前称号或合计持有加成不符");
        }
    }
}
