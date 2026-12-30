using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects.Monsters
{
    public class ConquestArcher : TownArcher
    {
        public ConquestObject Conquest;
        public int ArcherIndex;

        // 城防仍用 AI 80 和原有守兵存档。只给近战卫士的专用怪物设置这个副类型。
        public const byte MeleeGuardEffect = byte.MaxValue;

        protected override bool CanMove
        {
            get { return Route.Count > 0 && !Dead && Envir.Time > MoveTime && Envir.Time > ActionTime && Envir.Time > ShockTime; }
        }

        protected internal ConquestArcher(MonsterInfo info) : base(info)
        {
            if (info.Effect == MeleeGuardEffect) AttackRange = 1;
        }

        protected override void ProcessTarget()
        {
            // 停战或易主后不能继续打上一次选中的守方。
            if (Target != null && Conquest?.CanDamageDefence(Target) != true) Target = null;
            base.ProcessTarget();
        }

        public override bool IsAttackTarget(MonsterObject attacker) { return false; }

        public override void Die()
        {
            base.Die();
        }
        
        protected override void FindTarget()
        {
            if (Conquest?.WarIsOn != true) return;
            for (int d = 0; d <= Math.Min(Info.ViewRange, AttackRange); d++)
            {
                for (int y = CurrentLocation.Y - d; y <= CurrentLocation.Y + d; y++)
                {
                    if (y < 0) continue;
                    if (y >= CurrentMap.Height) break;

                    for (int x = CurrentLocation.X - d; x <= CurrentLocation.X + d; x += Math.Abs(y - CurrentLocation.Y) == d ? 1 : d * 2)
                    {
                        if (x < 0) continue;
                        if (x >= CurrentMap.Width) break;

                        Cell cell = CurrentMap.GetCell(x, y);
                        if (!cell.Valid || cell.Objects == null) continue;

                        for (int i = 0; i < cell.Objects.Count; i++)
                        {
                            MapObject ob = cell.Objects[i];
                            switch (ob.Race)
                            {
                                case ObjectType.Player:
                                    if (!Conquest.CanDamageDefence(ob) || !ob.IsAttackTarget(this)) continue;
                                    if (ob.Hidden && (!CoolEye || Level < ob.Level)) continue;
                                    Target = ob;
                                    return;
                                default:
                                    continue;
                            }
                        }
                    }
                }
            }
        }

        public override int Attacked(HumanObject attacker, int damage, DefenceType type = DefenceType.ACAgility, bool damageWeapon = true)
        {
            if (Conquest?.CanDamageDefence(attacker) != true) return 0;

            return base.Attacked(attacker, damage, type, damageWeapon);
        }
        public override int Attacked(MonsterObject attacker, int damage, DefenceType type = DefenceType.ACAgility)
        {
            if (Conquest?.CanDamageDefence(attacker) != true) return 0;

            return base.Attacked(attacker, damage, type);
        }

        public override void ApplyPoison(Poison p, MapObject Caster = null, bool NoResist = false, bool ignoreDefence = true)
        {
            if (Conquest?.CanDamageDefence(p.Owner ?? Caster) != true) return;

            base.ApplyPoison(p, Caster, NoResist, ignoreDefence);
        }
    }
}
