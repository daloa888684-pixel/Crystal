// SPDX-License-Identifier: GPL-3.0-only
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal class SkillRankFixture : FixtureProfile
{
    public override string Name => "skill-ranks";

    public override void World(Envir world)
    {
        var pages = Item(world, "样例残页", ItemType.CraftingMaterial, i => i.StackSize = 200);
        foreach (var spell in new[] { Spell.Thrusting, Spell.FlamingSword })
            if (world.MagicInfoList.All(m => m.Spell != spell))
                world.MagicInfoList.Add(new MagicInfo { Name = spell.ToString(), Spell = spell, Level1 = 1 });
        for (int id = 1; id <= 3; id++)
        {
            var role = Role(world, id, false, 44, pages);
            role.Inventory[0].Count = (ushort)(id == 2 ? 9 : 115);
            if (id != 3) role.Magics.Add(new UserMagic(Spell.Thrusting) { Level = 2, Experience = 17 });
            role.Magics.Add(new UserMagic(Spell.FlamingSword) { Level = 3, Experience = 12 });
        }
        world.SaveAccounts();
    }

    public override void Scripts()
    {
        const string take = "TAKEITEM 样例残页 10\n";
        const string add = "SKILLLEVEL Thrusting + 1 1";
        GuideScript(OldGomPages.Script(
            ("刺杀", "", "TAKE 样例残页 10\n" + add, "好"),
            ("首重", "CHECKSKILL Thrusting = 0 1", take + "SKILLLEVEL Thrusting = 1 1", ""),
            ("连档", "", take + add + "\nLOCALMESSAGE \"QA-连档-好\" System\n#IF\nCHECKSKILL Thrusting = 2 1\n#ACT\n" + take + add, "多扣"),
            ("接页", "", take + add + "\nGOTO @后档", "好"),
            ("后档", "", take + add, "多扣"),
            ("烈火", "", take + "SKILLLEVEL FlamingSword = 1 1", "好"),
            ("核对", "CHECKSKILL Thrusting >= 0 1 N10 N11", "CHANGETRANPOINT Thrusting + 0", "-<$STR(N10)>-<$STR(N11)>"),
            ("另招", "CHECKSKILL FlamingSword = 3 0 N12 N13", "", "-<$STR(N12)>-<$STR(N13)>"),
            ("缺件", "", "TAKEGOLD 7\nTAKE 样例残页 10\n" + add, "好"),
            ("合计", "", "TAKEGOLD 7\nTAKE 样例残页 100\n" + take + add, "好"),
            ("错招", "", take + "SKILLLEVEL 没有这招 + 1 1", "好"),
            ("越界", "", take + "SKILLLEVEL Thrusting = 11 1", "好"),
            ("错档", "", take + "SKILLLEVEL Thrusting + 1 2", "好"),
            ("原重", "", take + "SKILLLEVEL Thrusting = 1 1", "好"),
            ("先升", "", add + "\nTAKEITEM 样例残页 10", "好"),
            ("重复", "", take + add + "\n" + add, "好")));
    }
}

internal sealed class SkillRankBudgetFixture : SkillRankFixture
{
    public override string Name => "skill-rank-budget";

    public override void Config() => File.WriteAllText(Path.Combine(Server.Settings.ConfigPath, "ScriptLimits.ini"),
        "[Limits]\nStepLimit=100\n");

    public override void Scripts()
    {
        const string upgrade = "TAKEGOLD 7\nSKILLLEVEL Thrusting + 1 1";
        static string Checks(int count) => string.Join("\n", Enumerable.Repeat("CHECKSKILL Thrusting = 0 1", count));
        GuideScript(OldGomPages.Script(
            ("不足", Checks(98), upgrade, ""),
            ("恰好", Checks(97), upgrade, ""),
            ("查重", "CHECKSKILL Thrusting >= 0 1 N10 N11", "", "-<$STR(N11)>")));
    }
}

internal static partial class Scenarios
{
    [Scenario(1611, "技能升重先核对步数和费用")]
    public static async Task<string> SkillRankBudget(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string report = Path.Combine(evidence, "升重步数");
        await using var lab = new Lab(root, report);
        await lab.Start(port, token, "skill-rank-budget");
        using var bot = await Join(1, port, false, token);

        await OldGomPages.Stops(bot, "不足", token);
        await OldGomPages.Page(bot, "查重", "Y-0", token);
        Check.That(bot.Gold == Fixture.StartingGold, "步数不足时扣了金币");

        // 升重正好用完步数，后面的回执不再执行；另开一页读回。
        await OldGomPages.Stops(bot, "恰好", token);
        await OldGomPages.Page(bot, "查重", "Y-1", token);
        Check.That(bot.Gold == Fixture.StartingGold - 7, "步数刚好足够时应只扣一次费用");
        Check.That(bot.Bag.GetValueOrDefault(bot.InitialInventory[0]!.UniqueID)?.Count == 115, "不应扣除材料");
        await lab.Stop();
        OldGomPages.Logs(Path.Combine(report, $"server-{port}.log"), "RegressionGuide.txt", "SKILLLEVEL", "超过 100 步");
        return "步数不足时金币和零重都保留，恰好足够时只扣一次费用并升一重，物品保留";
    }
    [Scenario(1610, "技能重数、残页和角色存盘同批恢复及重试")]
    public static async Task<string> SkillRankSave(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "升重存盘"));
        await lab.Start(port, token, "skill-ranks");
        ulong original;
        async Task Verify(Bot bot, int rank)
        {
            await OldGomPages.Page(bot, "核对", $"Y-2-{rank}", token);
            Check.That(bot.Gold == Fixture.StartingGold && bot.Bag.GetValueOrDefault(original)?.Count == 115 - rank * 10,
                "重数、残页、金币或原物编号未一起恢复");
        }
        using (var bot = await Join(1, port, false, token))
        {
            original = bot.InitialInventory[0]!.UniqueID;
            using var held = HoldVariableBatchFile(Path.Combine(lab.NodeDirectory(port), Envir.AccountPath));
            await OldGomPages.Page(bot, "首重", "Y", token);
            await Verify(bot, 1);
            await lab.RequestConfiguration(port, "rank-save", "QA-RANK-BLOCKED", token);
            await lab.PowerOff(port, token);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var again = await Join(1, port, false, token))
        {
            await Verify(again, 0);
            await OldGomPages.Page(again, "首重", "Y", token);
            await Verify(again, 1);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var back = await Join(1, port, false, token);
        await Verify(back, 1);
        return "存盘受阻后读回零重和原叠115张，重试后读回一重和105张，金币不变";
    }

    [Scenario(1609, "技能按重数逐级收料、满重保留材料及重启读回")]
    public static async Task<string> SkillRanks(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string report = Path.Combine(evidence, "技能按重数");
        await using var lab = new Lab(root, report);
        await lab.Start(port, token, "skill-ranks");

        async Task Read(Bot bot, int rank)
        {
            await OldGomPages.Page(bot, "核对", $"Y-2-{rank}", token);
            var magic = await bot.Expect<S.MagicLeveled>(token, m => m.Spell == Spell.Thrusting, 3);
            Check.That(magic.Level == 2 && magic.Experience == 17, "强化动了普通等级或熟练度");
        }
        static void Balance(Bot bot, ulong unique, int left)
        {
            Check.That(bot.Gold == Fixture.StartingGold && bot.Bag.TryGetValue(unique, out var stack) && stack.Count == left,
                $"金币或原残页数不一致，应余 {left} 张");
        }

        ulong original;
        using (var first = await Join(1, port, false, token))
        {
            original = first.InitialInventory[0]!.UniqueID;
            await Read(first, 0);
            await OldGomPages.Page(first, "首重", "Y", token);
            Balance(first, original, 105);
            await Read(first, 1);
            await OldGomPages.Page(first, "首重", "N", token);
            foreach (string invalid in new[] { "合计", "错招", "越界", "错档", "原重", "先升", "重复" })
            {
                await OldGomPages.Stops(first, invalid, token);
                Balance(first, original, 105);
            }
            await Read(first, 1);
            for (int rank = 2; rank <= 10; rank++)
            {
                await OldGomPages.Page(first, rank switch { 2 => "连档", 3 => "接页", _ => "刺杀" }, "好", token);
                Balance(first, original, 115 - 10 * rank);
                await Read(first, rank);
            }
            await OldGomPages.Stops(first, "刺杀", token);
            Balance(first, original, 15);
            await OldGomPages.Page(first, "另招", "Y-3-0", token);
            await OldGomPages.Page(first, "烈火", "好", token);
            Balance(first, original, 5);
        }
        using (var second = await Join(2, port, false, token))
        {
            await OldGomPages.Stops(second, "缺件", token);
            Balance(second, second.InitialInventory[0]!.UniqueID, 9);
            await Read(second, 0);
        }
        using (var missing = await Join(3, port, false, token))
        {
            await OldGomPages.Stops(missing, "刺杀", token);
            Balance(missing, missing.InitialInventory[0]!.UniqueID, 115);
            await OldGomPages.Page(missing, "核对", "N-0-0", token);
        }
        await lab.Stop();
        OldGomPages.Logs(Path.Combine(report, $"server-{port}.log"), "RegressionGuide.txt", "SKILLLEVEL", "重数");
        Check.That(ReadAccounts(lab).Single(a => a.AccountID == "QaAccount001").Characters.Single().Items
            .Any(i => i.UniqueID == original && i.Count == 5), "存盘时残页编号或数量不符");
        await lab.Start(port, token, "resume-node");
        using var back = await Join(1, port, false, token);
        await Read(back, 10);
        await OldGomPages.Page(back, "另招", "Y-3-1", token);
        Balance(back, original, 5);
        return "两招分别十重和一重，普通等级及熟练度保留，金币不变，原叠115张剩5张，重启一致";
    }
}
