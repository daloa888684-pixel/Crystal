using System.Drawing;
using System.Reflection;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Server.MirObjects.Monsters;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1953, "定点首领原地攻击与距离边界")]
    public static Task<string> StationaryBoss(string root, string evidence, CancellationToken token) =>
        FeedbackReport(root, evidence, token, nameof(StationaryBoss), 3);

    internal static void RulesStationaryBoss(Envir world, string report) => CheckFeedback(world, report, (player, _, rows) =>
    {
        var model = new MonsterInfo { Index = 91, Name = "验收定点首领", AI = 13, ViewRange = 3, CanPush = false, AttackSpeed = 1500 };
        var boss = MonsterObject.GetMonster(model);
        var position = new Point(player.CurrentLocation.X - 3, player.CurrentLocation.Y);
        boss.CurrentMap = player.CurrentMap;
        boss.CurrentLocation = position;
        boss.Node = new LinkedList<MapObject>().AddLast(boss);
        boss.Stats[Stat.MinDC] = boss.Stats[Stat.MaxDC] = 60;
        boss.CurrentMap.AddObject(boss);
        void Strike()
        {
            boss.ActionList.Clear();
            boss.AttackTime = boss.ActionTime = 0;
            boss.GetType().GetMethod("ProcessTarget", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(boss, null);
        }
        RecordContinuity(rows, "首领不能走也不能被推", () =>
            Check.That(boss is RedMoonEvil && !boss.Walk(MirDirection.Right) &&
                boss.Pushed(player, MirDirection.Left, 2) == 0 && boss.CurrentLocation == position, "位置改变"));
        RecordContinuity(rows, "第三格受到范围攻击", () =>
        {
            Strike();
            Check.That(boss.ActionList.Count(a => a.Type == DelayedType.Damage && a.Params[0] == player) == 1 &&
                boss.CurrentLocation == position, "边界没有攻击");
        });
        RecordContinuity(rows, "第四格不追击", () =>
        {
            player.CurrentMap.RemoveObject(player);
            player.CurrentLocation = new Point(position.X + 4, position.Y);
            player.CurrentMap.AddObject(player);
            Strike();
            Check.That(!boss.ActionList.Any(a => a.Type == DelayedType.Damage) && boss.CurrentLocation == position, "超范围攻击或追击");
        });
    });
}
