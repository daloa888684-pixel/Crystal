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
            "11|样例旧称|#ffffff|HP:9||1\n12|样例新称|#ffffff|HP:15||0\n13|样例免费称|#ffffff|EtDamageBoost:5,EtPhysicalAbsorb:2,EtMagicAbsorb:3,HPRatePercent:4,MPRatePercent:6||1|1|1\n");
    }

    public override void World(Envir world)
    {
        var voucher = Item(world, "样例凭证", ItemType.CraftingMaterial);
        Role(world, 1, false, 44, voucher);
        Role(world, 2, false, 44);
        world.SaveAccounts();
    }

    public override void Scripts() => GuideScript(OldGomPages.Script(
        ("旧称", "", "CONFERTITLE 11 1", "好"),
        ("只可免费", "", "TAKEGOLD 7\nTAKEITEM 样例凭证 1\nCONFERTITLE 13 1", "好"),
        ("免费授予", "", "CONFERTITLE 13 1", "好"),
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
            using var observer = await Join(2, port, false, token);
            await OldGomPages.Stops(bot, "只可免费", token);
            Check.That(bot.Gold == Fixture.StartingGold && bot.Bag.Count == 1, "仅免费称号扣了金币或材料");
            await OldGomPages.Page(bot, "免费授予", "好", token);
            var look = await observer.Expect<S.ObjectExtraUpdate>(token, data => data.TitleIndex == 13);
            Check.That(look.TitleName.Length == 0, "仅图形标题仍显示了头顶文字");
            await Panel(bot, 13, 0);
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
        return "只限免费称号的付费分支保持材料和金币，免费授予后隐藏头顶文字，五种加成保持。普通晋升仅扣一次，重启后仍一致";

        async Task Panel(Bot bot, int index, int health)
        {
            await bot.Chat("@称号", token);
            var panel = await bot.Expect<S.UserExtraInfo>(token, data => data.OpenDialog);
            Check.That(panel.Entries.Single(e => e.Kind == 0 && e.Active).Index == index && panel.ExtraStats[Stat.HP] == health &&
                panel.ExtraStats[Stat.EtDamageBoost] == 5 && panel.ExtraStats[Stat.EtPhysicalAbsorb] == 2 &&
                panel.ExtraStats[Stat.EtMagicAbsorb] == 3 && panel.ExtraStats[Stat.HPRatePercent] == 4 &&
                panel.ExtraStats[Stat.MPRatePercent] == 6, $"当前称号预期 {index}，应有生命 {health}，实收属性 {string.Join("、", panel.ExtraStats.Values.Select(x => $"{x.Key}={x.Value}"))}");
        }
    }
}
