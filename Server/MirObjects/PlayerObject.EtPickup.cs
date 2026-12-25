using System.Drawing;

namespace Server.MirObjects;

public partial class PlayerObject
{
    internal void PickUpFromScript(Point center, int radius)
    {
        var map = CurrentMap;
        if (Dead || PickupBlockedByScript || map == null || radius < 0 || radius > Globals.DataRange ||
            !map.ValidPoint(center) || !Functions.InRange(CurrentLocation, center, Globals.DataRange) ||
            InSafeZone && !Settings.RangePickupInSafeZone) return;

        var targets = new List<ItemObject>();
        for (int y = center.Y - radius; y <= center.Y + radius; y++)
        {
            for (int x = center.X - radius; x <= center.X + radius; x++)
            {
                var point = new Point(x, y);
                if (!map.ValidPoint(point) || !Functions.InRange(CurrentLocation, point, Globals.DataRange))
                    continue;
                var objects = map.GetCell(point)?.Objects;
                if (objects == null) continue;
                foreach (MapObject obj in objects)
                    if (obj is ItemObject item && item.Item != null) targets.Add(item);
            }
        }

        bool blocked = false;
        foreach (var target in targets)
            if (CanRangePickup(target, ref blocked))
                RangePickupItem(target, scripted: true);
    }
}
