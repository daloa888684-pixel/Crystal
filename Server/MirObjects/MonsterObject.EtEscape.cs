using System.Drawing;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class MonsterObject
{
    // One immutable route per NPC command. Only the cursor and timeout are per monster.
    private sealed class EscapeRun(Map map, string name, Point[] route, long stalledAt)
    {
        internal readonly Map Map = map;
        internal readonly string Name = name;
        internal readonly Point[] Route = route;
        internal int Next;
        internal long StalledAt = stalledAt;
    }

    private EscapeRun _escape;
    internal string EscapeName => _escape?.Name;

    internal void StartEscape(Map map, string name, Point[] route)
    {
        _escape = new EscapeRun(map, name, route, Envir.Time + 120_000);
    }

    private bool ProcessEscape()
    {
        if (_escape is not { } run || Dead || DieNextTurn) return false;
        if (!EtSpawnControl.CanWithdraw(this) || CurrentMap != run.Map)
        {
            _escape = null;
            Broadcast(new ServerPackets.ObjectName { ObjectID = ObjectID, Name = Name });
            return false;
        }

        Target = null;
        if (CurrentLocation == run.Route[^1] || Envir.Time >= run.StalledAt)
        {
            EtSpawnControl.Withdraw(this);
            return true;
        }
        if (Frozen || !CanMove) return true;

        Point next = run.Route[run.Next];
        if (CurrentLocation != next)
        {
            // Never bypass Walk. If knocked off the route, first return to the next waypoint.
            if (Functions.MaxDistance(CurrentLocation, next) == 1)
                Walk(Functions.DirectionFromPoint(CurrentLocation, next));
            else
                MoveTo(next);
            if (Dead || Node == null || !EtSpawnControl.CanWithdraw(this) || CurrentMap != run.Map) return true;
            if (CurrentLocation != next)
            {
                MoveTime = Math.Max(MoveTime, Envir.Time + 300);
                return true;
            }
        }
        run.StalledAt = Envir.Time + 120_000;
        if (++run.Next == run.Route.Length) EtSpawnControl.Withdraw(this);
        return true;
    }
}
