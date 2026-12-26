using System.Drawing;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    // A player's pre-teleport script can itself run NPC actions synchronously.
    [ThreadStatic] private static bool _movingEtTargets;

    private static void MoveEtTargets(PlayerObject caster, List<string> tokens)
    {
        if (_movingEtTargets || caster?.CurrentMap is not Map map || caster.Dead || caster.Node == null) return;
        Point origin = caster.CurrentLocation;
        int landing = 0;
        string Arg(int i) => tokens[i].ToUpperInvariant() switch
        {
            "<$X>" => origin.X.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "<$Y>" => origin.Y.ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ => ScriptVars.ReplaceTokens(caster, tokens[i])
        };
        if (!TryPoint(caster, Arg(1), Arg(2), out Point center) || !map.ValidPoint(center) ||
            !TryScriptInt(caster, Arg(3), 0, 999, out int range) ||
            !TryScriptInt(caster, Arg(4), 0, 2, out int kind) ||
            !TryScriptInt(caster, Arg(5), 0, int.MaxValue, out int limit) ||
            !TryScriptInt(caster, Arg(6), 0, ushort.MaxValue, out int maxLevel) ||
            !TryScriptInt(caster, Arg(7), 0, 1, out int idle) ||
            (tokens.Count == 9 && !TryScriptInt(caster, Arg(8), 0, 2, out landing))) return;

        bool Eligible(MapObject actor)
        {
            if (actor is not (PlayerObject or MonsterObject) || actor == caster || actor.CurrentMap != map ||
                actor.Node == null || actor.Dead || !Functions.InRange(actor.CurrentLocation, center, range) ||
                actor.InTrapRock) return false;
            if (actor is MonsterObject monster)
                return kind != 1 && monster.Master == null && monster.Info.CanPush &&
                    (maxLevel == 0 || monster.Level <= maxLevel) &&
                    (idle == 0 || (monster.Target == null && monster.LastHitTime <= Envir.Time));
            return kind != 0 && actor is PlayerObject other && !other.Observer &&
                other.Connection?.Connected == true && !map.Info.NoRecall && !map.Info.NoTeleport &&
                map.GetSafeZone(other.CurrentLocation) == null;
        }

        // Inspect nearby cells for small areas. For a map-wide pull avoid walking millions
        // of empty cells. Collect first: Teleport removes and re-inserts the same objects.
        IEnumerable<MapObject> Candidates()
        {
            if (kind == 1) return map.Players;
            int width = range * 2 + 1;
            if (width * width > Envir.Objects.Count) return Envir.Objects;
            return Nearby();
        }

        IEnumerable<MapObject> Nearby()
        {
            for (int y = Math.Max(0, center.Y - range); y <= Math.Min(map.Height - 1, center.Y + range); y++)
            for (int x = Math.Max(0, center.X - range); x <= Math.Min(map.Width - 1, center.X + range); x++)
            {
                if (!map.ValidPoint(x, y)) continue;
                foreach (var actor in map.GetCell(x, y).Objects) yield return actor;
            }
        }

        Point anchor = landing == 2 ? origin : center;
        var destinations = new List<Point>(8);
        if (landing == 1)
        {
            if (!CanStackHere()) return;
            destinations.Add(center);
        }
        else
            for (int dir = 0; dir < 8; dir++)
            {
                if (landing == 2 && dir is 3 or 4 or 5) continue;
                Point spot = Functions.PointMove(anchor, (MirDirection)dir, 1);
                if (map.ValidPoint(spot) && map.CheckDoorOpen(spot)) destinations.Add(spot);
            }

        bool StillHere() => caster.Node != null && !caster.Dead && caster.CurrentMap == map && caster.CurrentLocation == origin;
        // Stacking permits combatants, never scenery or an NPC. Avoid iterating an
        // ever-growing stack on every monster; recheck when player scripts run.
        bool CanStackHere() => map.ValidPoint(center) && map.CheckDoorOpen(center) &&
            !map.GetCell(center).Objects.Any(o => o.Blocking && o is not (PlayerObject or MonsterObject));
        bool CanLand(MapObject target, Point spot)
        {
            if (spot == target.CurrentLocation || !map.ValidPoint(spot) || !map.CheckDoorOpen(spot)) return false;
            if (target is PlayerObject && map.GetSafeZone(spot) != null) return false;
            return landing == 1 || IsScriptWalkable(map, spot);
        }

        _movingEtTargets = true;
        try
        {
            var targets = Candidates().Where(Eligible)
                .OrderBy(actor => Functions.MaxDistance(center, actor.CurrentLocation)).ThenBy(actor => actor.ObjectID).ToArray();
            int moved = 0;
            foreach (var actor in targets)
            {
                if (!StillHere() || destinations.Count == 0 || (limit > 0 && moved >= limit)) break;
                if (!Eligible(actor) || destinations.Contains(actor.CurrentLocation)) continue;
                int index = destinations.FindIndex(spot => CanLand(actor, spot));
                if (index < 0) continue;
                Point destination = destinations[index];
                Point source = actor.CurrentLocation;
                bool success = actor is PlayerObject other
                    ? other.RequestEtTeleport(map, destination, "吸附", stillEligible: () => StillHere() &&
                        other.CurrentLocation == source && Eligible(other) && CanLand(other, destination) &&
                        (landing != 1 || CanStackHere()))
                    : actor.Teleport(map, destination, false);
                if (landing == 1 && actor is PlayerObject && !CanStackHere()) break;
                if (!success) continue;
                moved++;
                if (landing != 1) destinations.RemoveAt(index);
            }
        }
        finally
        {
            _movingEtTargets = false;
        }
    }
}
