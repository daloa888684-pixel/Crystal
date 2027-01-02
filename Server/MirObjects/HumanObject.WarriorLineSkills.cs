using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class HumanObject
{
    // 沿正前方的通行格逐格结算，每个目标只判定一次，墙体或地图边缘结束。
    private void WarriorLineStrike(UserMagic magic, (int Targets, int FollowPercent) options)
    {
        int damage = Math.Max(0, magic.GetDamage(GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC])));
        int followDamage = (int)((long)damage * options.FollowPercent / 100);
        var struck = new HashSet<uint>();
        bool trained = false;
        int range = Math.Clamp((int)magic.Info.Range, 1, 9);

        for (int step = 1; step <= range && struck.Count < options.Targets; step++)
        {
            var point = Functions.PointMove(CurrentLocation, Direction, step);
            if (!CurrentMap.ValidPoint(point) || !CurrentMap.CheckDoorOpen(point)) break;
            foreach (MapObject target in CurrentMap.GetCell(point).Objects.ToArray())
            {
                if (target.Race is not (ObjectType.Monster or ObjectType.Player) || target.Dead ||
                    !target.IsAttackTarget(this) || target.IsFriendlyTarget(this)) continue;

                if (!struck.Add(target.ObjectID)) continue;
                int hit = struck.Count == 1 ? damage : followDamage;
                trained |= target.Attacked(this, hit, DefenceType.AC, false) > 0;
                if (struck.Count == options.Targets) break;
            }
        }

        if (trained) LevelMagic(magic);
    }
}
