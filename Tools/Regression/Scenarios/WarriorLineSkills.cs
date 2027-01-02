// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Reflection;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal class SunChaserFixture : FixtureProfile
{
    public override string Name => "warrior-sun-chaser";
    protected virtual Spell Skill => Spell.SunChaserSword;
    public override void Config() => File.WriteAllText("Configs/MonsterRarity.ini", "[General]\nEnabled=False\n");

    public override void World(Envir world)
    {
        var caster = Role(world, 1, false, 44);
        var emptyMana = Role(world, 3, false, 44);
        caster.CurrentLocation = caster.BindLocation = new Point(19, 18);
        emptyMana.CurrentLocation = emptyMana.BindLocation = new Point(19, 18);
        caster.HP = emptyMana.HP = 500;
        caster.MP = 40;
        emptyMana.MP = 1;
        typeof(Envir).GetMethod("FillMagicInfoList", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(world, null);
        var skill = world.MagicInfoList.Single(info => info.Spell == Skill);
        skill.DelayBase = 4500;
        emptyMana.Magics.Add(new UserMagic(Skill));

        var blade = Item(world, "验收练习剑", ItemType.Weapon, item =>
            item.Stats[Stat.MinDC] = item.Stats[Stat.MaxDC] = 70);
        caster.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(blade);
        var monster = new MonsterInfo { Index = ++world.MonsterIndex, Name = "剑技验收靶",
            Image = Monster.Hen, AI = 151, ViewRange = 0, Level = 1, MoveSpeed = ushort.MaxValue, AttackSpeed = ushort.MaxValue };
        monster.Stats[Stat.HP] = 1500;
        world.MonsterInfoList.Add(monster);
        foreach (int x in new[] { 20, 22 })
            world.MapInfoList[0].Respawns.Add(new RespawnInfo { MonsterIndex = monster.Index, Count = 1,
                Delay = 1, RespawnIndex = ++world.RespawnIndex, Location = new Point(x, 18) });
        world.SaveAccounts();
    }

    public override void Scripts() => GuideScript(OldGomPages.Script(
        ("学剑", "", $"GIVESKILL {Skill} 0", "完成"),
        ("升一重", $"CHECKSKILL {Skill} = 0 1", $"TAKEGOLD 7\nSKILLLEVEL {Skill} = 1 1", ""),
        ("查重", $"CHECKSKILL {Skill} = 1 1", "", "")));
}

internal sealed class SkySplitterFixture : SunChaserFixture
{
    public override string Name => "warrior-sky-splitter";
    protected override Spell Skill => Spell.SkySplitter;
}

internal static partial class Scenarios
{
    [Scenario(1632, "逐日剑法学升、打怪、耗蓝和重登")]
    public static Task<string> SunChaserSword(string root, string evidence, CancellationToken token) =>
        WarriorLineSkill(root, evidence, token, "warrior-sun-chaser", Spell.SunChaserSword, 7, true);

    [Scenario(1633, "开天斩学升、单目标、耗蓝与重登")]
    public static Task<string> SkySplitter(string root, string evidence, CancellationToken token) =>
        WarriorLineSkill(root, evidence, token, "warrior-sky-splitter", Spell.SkySplitter, 8, false);

    private static async Task<string> WarriorLineSkill(string root, string evidence, CancellationToken token,
        string fixture, Spell skill, int cost, bool follow)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "方向剑技"));
        await lab.Start(port, token, fixture);
        using (var caster = await Join(1, port, false, token))
        using (var empty = await Join(3, port, false, token))
        {
            await caster.Until(() => caster.Monsters.Values.Count(mob => mob.Name == "剑技验收靶") == 2, token);
            uint[] dummies = caster.Monsters.Values.Where(mob => mob.Name == "剑技验收靶")
                .OrderBy(mob => mob.Location.X).Select(mob => mob.ObjectID).ToArray();

            await OldGomPages.Page(caster, "学剑", "完成", token);
            var learned = await caster.Expect<S.NewMagic>(token, packet => packet.Magic.Spell == skill);
            Check.That(learned.Magic.BaseCost == cost && learned.Magic.Icon == ClientMagic.NoIcon, "技能耗蓝或无素材标记不符");
            await OldGomPages.Page(caster, "升一重", "Y", token);
            await OldGomPages.Page(caster, "升一重", "N", token);
            Check.That(caster.Gold == Fixture.StartingGold - 7, "同一次升重多扣费用");

            // A freshly learned spell uses the normal uptime-based cooldown check.
            await Task.Delay(4700, token);
            await caster.Ping(token);
            int mana = caster.Mana;
            Check.That(caster.Location == new Point(19, 18) && caster.Monsters[dummies[0]].Location == new Point(20, 18) &&
                caster.Monsters[dummies[1]].Location == new Point(22, 18), "两个固定靶与角色必须同一条直线");
            await empty.Expect<S.HealthChanged>(token, packet => packet.MP == 1);
            await Cast(empty, MirDirection.Right);
            await empty.Ping(token);
            Check.That(!empty.HasBuffered<S.Magic>(packet => packet.Spell == skill && packet.Cast), "法力不足仍发出施法成功回包");

            await Cast(caster, MirDirection.Right);
            await caster.Expect<S.Magic>(token, packet => packet.Spell == skill && packet.Cast);
            var hit = await caster.Expect<S.DamageIndicator>(token, packet => packet.ObjectID == dummies[0] && packet.Damage < 0);
            await caster.Expect<S.HealthChanged>(token, packet => packet.MP == mana - cost);
            if (follow)
            {
                var second = await caster.Expect<S.DamageIndicator>(token, packet => packet.ObjectID == dummies[1] && packet.Damage < 0);
                Check.That(second.Damage > hit.Damage, "后续命中没有降低伤害");
            }
            else
            {
                await caster.Ping(token);
                Check.That(!caster.HasBuffered<S.DamageIndicator>(packet => packet.ObjectID == dummies[1] && packet.Damage < 0), "单目标截断后仍击中第二只");
            }

            await Task.Delay(2100, token);
            await Cast(caster, MirDirection.Right);
            await caster.Ping(token);
            Check.That(!caster.HasBuffered<S.Magic>(packet => packet.Spell == skill && packet.Cast), "技能冷却尚未结束仍施放");
            Check.That(!caster.HasBuffered<S.HealthChanged>(packet => packet.MP == mana - cost * 2), "冷却中扣了第二次法力");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var back = await Join(1, port, false, token);
        await OldGomPages.Page(back, "查重", "Y", token);
        Check.That(back.Gold == Fixture.StartingGold - 7, "重登后费用或重数不符");
        return "真实学招、升重两次点击只收一次，直线打怪，冷却及法力不足不扣不打，重登保留重数";

        Task Cast(Bot bot, MirDirection direction) => bot.Send(new C.Magic
        {
            ObjectID = bot.ObjectId, Direction = direction, Spell = skill, Location = bot.Location
        }, token);
    }
}
