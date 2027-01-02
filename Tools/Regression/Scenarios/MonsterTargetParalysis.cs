// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class MonsterTargetParalysisFixture : FixtureProfile
{
    public override string Name => "monster-target-paralysis";

    public override void World(Envir world)
    {
        var map = world.MapInfoList[0];
        map.Respawns.Clear();
        world.MagicInfoList.RemoveAll(magic => magic.Spell == Spell.FireBall);
        world.MagicInfoList.Add(new MagicInfo { Name = "FireBall", Spell = Spell.FireBall, Level1 = 1, BaseCost = 3, Range = 9 });
        var wizard = Role(world, 1, false, 32);
        wizard.Class = MirClass.Wizard;
        wizard.CurrentLocation = wizard.BindLocation = new Point(19, 18);
        wizard.MP = 30;
        wizard.Magics.Add(new UserMagic(Spell.FireBall));
        var target = new MonsterInfo
        {
            Index = ++world.MonsterIndex, Name = "麻痹验收木桩", Image = Monster.Hen, AI = 151, Level = 1,
            MoveSpeed = ushort.MaxValue, AttackSpeed = ushort.MaxValue
        };
        target.Stats[Stat.HP] = 1500;
        world.MonsterInfoList.Add(target);
        foreach (int x in new[] { 20, 22 })
            map.Respawns.Add(new RespawnInfo { MonsterIndex = target.Index, Count = 1, Delay = 1,
                RespawnIndex = ++world.RespawnIndex, Location = new Point(x, 18) });
        world.SaveAccounts();
    }

    public override void Scripts() => DefaultScript("""
        [@main]
        #SAY
        样例

        [@MagicAttack]
        #ACT
        M.MAKEPOSION 5 3
        """);
}

internal static partial class Scenarios
{
    [Scenario(1600, "实际受击怪物麻痹后恢复")]
    public static async Task<string> MonsterTargetParalysis(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "受击怪物麻痹"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "monster-target-paralysis");
        using var wizard = await Join(1, port, false, token);
        await wizard.Until(() => wizard.Monsters.Values.Count(mob => mob.Name == "麻痹验收木桩") == 2, token);
        var hit = wizard.Monsters.Values.Single(mob => mob.Name == "麻痹验收木桩" && mob.Location.X == 20);
        var other = wizard.Monsters.Values.Single(mob => mob.Name == "麻痹验收木桩" && mob.Location.X == 22);
        uint gold = wizard.Gold, credit = wizard.Credit;
        var bag = wizard.Bag.Keys.Order().ToArray();
        await wizard.Send(new C.Magic { ObjectID = wizard.ObjectId, Spell = Spell.FireBall,
            Direction = MirDirection.Right, TargetID = hit.ObjectID, Location = hit.Location, SpellTargetLock = true }, token);
        await wizard.Expect<S.Magic>(token, packet => packet.Spell == Spell.FireBall && packet.TargetID == hit.ObjectID && packet.Cast, 4);
        bool ForHit(S.ObjectPoisoned packet) => packet.ObjectID == hit.ObjectID;
        await wizard.Expect<S.ObjectPoisoned>(token, packet => ForHit(packet) && packet.Poison == PoisonType.Paralysis, 5);
        await wizard.Expect<S.ObjectPoisoned>(token, packet => ForHit(packet) && packet.Poison == PoisonType.None, 6);
        Check.That(!wizard.HasBuffered<S.ObjectPoisoned>(packet => packet.ObjectID == other.ObjectID && packet.Poison != PoisonType.None),
            "没有受击的木桩也出现了状态");
        Check.That(wizard.Gold == gold && wizard.Credit == credit && bag.SequenceEqual(wizard.Bag.Keys.Order()),
            "怪物麻痹改变了角色钱物");
        return "只给当前受击怪物三秒麻痹，到期恢复，旁边怪物及角色钱物一致";
    }
}
