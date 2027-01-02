// SPDX-License-Identifier: GPL-3.0-only
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal sealed class EtSkillAliasFixture : FixtureProfile
{
    public override string Name => "et-skill-alias";

    public override void World(Envir world)
    {
        Role(world, 1, false, 55).Class = MirClass.Taoist;
        Role(world, 2, false, 55).Class = MirClass.Warrior;
        foreach (var skill in new[] { Spell.Purification, Spell.Entrapment })
        {
            world.MagicInfoList.RemoveAll(magic => magic.Spell == skill);
            world.MagicInfoList.Add(new MagicInfo { Name = skill.ToString(), Spell = skill, Level1 = 40, BaseCost = 8 });
        }
        world.SaveAccounts();
    }

    public override void Scripts() => GuideScript("""
        [@Main]
        #SAY
        <学净化/@LearnP> <删净化/@RemoveP>
        <学捕绳/@LearnE> <删捕绳/@RemoveE>

        [@LearnP]
        #ACT
        GIVESKILL Purification 1

        [@RemoveP]
        #ACT
        REMOVESKILL Purification

        [@LearnE]
        #ACT
        GIVESKILL Entrapment 1

        [@RemoveE]
        #ACT
        REMOVESKILL Entrapment
        """);
}

internal static partial class Scenarios
{
    [Scenario(1672, "转换的两个旧技能名实学实删")]
    public static async Task<string> EtSkillReferenceAliases(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "两个技能旧名"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "et-skill-alias");
        using var taoist = await Join(1, port, false, token);
        using var warrior = await Join(2, port, false, token);
        await LearnAndRemove(taoist, Spell.Purification, "@LearnP", "@RemoveP");
        await LearnAndRemove(warrior, Spell.Entrapment, "@LearnE", "@RemoveE");
        return "道士、战士用转换命令实学实删，各自仍使用原生技能编号与参数，钱物一致";

        async Task LearnAndRemove(Bot bot, Spell spell, string learn, string remove)
        {
            uint gold = bot.Gold, credit = bot.Credit;
            var bag = bot.Bag.Keys.Order().ToArray();
            await bot.Select(await OpenGuide(bot, token), learn, token);
            var added = await bot.Expect<S.NewMagic>(token, packet => packet.Magic.Spell == spell);
            Check.That(added.Magic.Level == 1 && added.Magic.BaseCost == 8, "转换改变了现有技能参数");
            await Task.Delay(400, token);
            await bot.Select(await OpenGuide(bot, token), remove, token);
            await bot.Expect<S.RemoveMagic>(token);
            Check.That(bot.Gold == gold && bot.Credit == credit && bag.SequenceEqual(bot.Bag.Keys.Order()),
                "转换后的学删命令改变了钱物");
        }
    }
}
