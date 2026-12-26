using System.Drawing;
using System.Runtime.CompilerServices;
using Server.MirObjects;

namespace Server.MirEnvir
{
    internal static class MonsterFireZones
    {
        private sealed record Zone(SpellObject Visual, PlayerObject Caster, int Damage, bool Percent, int Radius, long End)
        {
            public long NextTick;
        }

        private static readonly ConditionalWeakTable<Map, List<Zone>> Zones = new();

        public static void Add(Map map, Point location, int effect, int seconds, int damage, bool percent, int radius, PlayerObject caster)
        {
            List<Zone> list = Zones.GetValue(map, _ => new());
            if (list.Count >= 32) return;
            var visual = new SpellObject
            {
                CurrentMap = map, CurrentLocation = location, CastLocation = location, Show = true,
                Decoration = true, ScriptVisualOnly = true,
                Spell = effect switch
                {
                    1 => Spell.DigOutZombie,
                    4 => Spell.TrapHexagon,
                    8 => Spell.MapLightning,
                    16 => Spell.MapLava,
                    _ => Spell.FireWall
                }
            };
            map.AddObject(visual);
            visual.Spawned();
            list.Add(new Zone(visual, caster, damage, percent, radius, Envir.Main.Time + seconds * 1000L));
        }

        public static void Process(Map map)
        {
            if (!Zones.TryGetValue(map, out List<Zone> list)) return;
            long now = Envir.Main.Time;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                Zone zone = list[i];
                if (now >= zone.End)
                {
                    map.RemoveObject(zone.Visual);
                    zone.Visual.Despawn();
                    list.RemoveAt(i);
                    continue;
                }
                if (now < zone.NextTick) continue;
                zone.NextTick = now + 1000;
                Damage(map, zone);
            }
            if (list.Count == 0) Zones.Remove(map);
        }

        private static void Damage(Map map, Zone zone)
        {
            Point point = zone.Visual.CurrentLocation;
            for (int y = Math.Max(0, point.Y - zone.Radius); y <= Math.Min(map.Height - 1, point.Y + zone.Radius); y++)
                for (int x = Math.Max(0, point.X - zone.Radius); x <= Math.Min(map.Width - 1, point.X + zone.Radius); x++)
                {
                    Cell cell = map.GetCell(x, y);
                    if (cell?.Objects == null || cell.Objects.Count == 0 || map.GetSafeZone(new Point(x, y)) != null) continue;
                    foreach (MapObject target in cell.Objects.ToArray())
                    {
                        if (target.Dead || target == zone.Caster || target.Race is not (ObjectType.Player or ObjectType.Monster)) continue;
                        if (target is PlayerObject { GMNeverDie: true } or MonsterObject { Master: not null }) continue;
                        if (EtElementCatalog.Resist(target, Stat.EtResistFireWall)) continue;
                        int amount = zone.Percent ? (int)Math.Max(1, (long)target.MaxHealth * Math.Min(100, zone.Damage) / 100) : zone.Damage;
                        if (target is PlayerObject player && !player.GMNeverDie) player.ChangeHP(-amount);
                        if (target is MonsterObject monster && monster.Master == null)
                        {
                            if (zone.Caster?.Node != null && zone.Caster.CurrentMap == map)
                                monster.Attacked(zone.Caster, amount, DefenceType.None, false);
                            else
                                monster.ChangeHP(-amount);
                        }
                    }
                }
        }
    }
}
