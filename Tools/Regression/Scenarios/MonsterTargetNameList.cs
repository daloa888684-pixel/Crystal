// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class MonsterTargetNameFixture : FixtureProfile
{
    public override string Name => "monster-target-name";

    public override void World(Envir world)
    {
        var map = world.MapInfoList[0];
        map.Respawns.Clear();
        var wizard = Role(world, 1, false, 32);
        wizard.Class = MirClass.Wizard;
        wizard.CurrentLocation = wizard.BindLocation = new Point(19, 18);
        wizard.MP = 30;
        typeof(Envir).GetMethod("FillMagicInfoList", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(world, null);
        wizard.Magics.Add(new UserMagic(Spell.FireBall));
        for (int index = 1; index <= 2; index++)
        {
            var creature = new MonsterInfo { Index = ++world.MonsterIndex, Name = $"样例名单怪[{index}]", Image = Monster.Hen,
                AI = 151, ViewRange = 0, Level = 1, MoveSpeed = ushort.MaxValue, AttackSpeed = ushort.MaxValue };
            creature.Stats[Stat.HP] = 1500;
            world.MonsterInfoList.Add(creature);
            map.Respawns.Add(new RespawnInfo { MonsterIndex = creature.Index, Count = 1, Delay = 1,
                RespawnIndex = ++world.RespawnIndex, Location = new Point(18 + index * 2, 18) });
        }
        string listDirectory = Path.Combine(Settings.EnvirPath, "QuestDiary");
        Directory.CreateDirectory(listDirectory);
        File.WriteAllText(Path.Combine(listDirectory, "样例名单.txt"), "; 只列第一只\n样例名单怪[1]\n");
        world.SaveAccounts();
    }

    public override void Scripts() => DefaultScript("""
        [@main]
        #SAY
        样例

        [@MagicAttack]
        #IF
        M.CHECKNAMELIST ..\QuestDiary\样例名单.txt
        #ACT
        LOCALMESSAGE "QA-MOB:IN" System
        #ELSEACT
        LOCALMESSAGE "QA-MOB:OUT" System
        """);
}

internal static partial class Scenarios
{
    [Scenario(1599, "当前受击怪物核对原名单")]
    public static async Task<string> MonsterTargetNameList(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "受击怪物名单"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "monster-target-name");
        using var wizard = await Join(1, port, false, token);
        await wizard.Until(() => wizard.Monsters.Values.Count(mob => mob.Location.Y == 18 && mob.Location.X is 20 or 22) == 2, token);
        uint gold = wizard.Gold, credit = wizard.Credit;
        var bag = wizard.Bag.Keys.Order().ToArray();
        await Cast(20, "QA-MOB:IN");
        await Task.Delay(1600, token);
        await Cast(22, "QA-MOB:OUT");
        Check.That(wizard.Gold == gold && wizard.Credit == credit && bag.SequenceEqual(wizard.Bag.Keys.Order()),
            "名单查询改变了角色钱物");
        return "两只同显示名的怪真实受击，仅名单中精确编号成立，钱包及背包一致";

        async Task Cast(int x, string expected)
        {
            var mob = wizard.Monsters.Values.Single(item => item.Location.X == x && item.Location.Y == 18);
            await wizard.Send(new C.Magic { ObjectID = wizard.ObjectId, Spell = Spell.FireBall,
                Direction = MirDirection.Right, TargetID = mob.ObjectID, Location = mob.Location, SpellTargetLock = true }, token);
            await wizard.Expect<S.Magic>(token, packet => packet.Spell == Spell.FireBall && packet.TargetID == mob.ObjectID && packet.Cast, 4);
            await wizard.Expect<S.Chat>(token, packet => packet.Message == expected, 5);
        }
    }
}
