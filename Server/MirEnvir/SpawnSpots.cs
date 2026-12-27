using System.Drawing;

namespace Server.MirEnvir;

/// <summary>
/// 在一块方形里给怪找落点。先随机试几次，和以前一样快。墙多的图可能次次落空，
/// 这时把能站的格子列出来再挑，只要有一格能站，就不会少刷。
/// </summary>
internal sealed class SpawnSpots(Map map, Point center, int radius)
{
    private const int QuickTries = 16;

    private readonly int _radius = Math.Max(0, radius);
    private List<Point> _open;

    /// <summary>整块地方一格都不能走。多半是坐标写错了，和站满了人不是一回事。</summary>
    public bool NoGround => _open is { Count: 0 };

    /// <summary>avoidBlockers：站着人或怪的格子不要。</summary>
    public bool TryNext(bool avoidBlockers, out Point spot)
    {
        var random = Envir.Main.Random;
        for (int i = 0; i < QuickTries; i++)
        {
            spot = new Point(center.X + random.Next(-_radius, _radius + 1), center.Y + random.Next(-_radius, _radius + 1));
            if (map.ValidPoint(spot) && !(avoidBlockers && Blocked(spot))) return true;
        }

        _open ??= Ground();
        spot = Point.Empty;
        if (_open.Count == 0) return false;

        int start = random.Next(_open.Count);
        for (int i = 0; i < _open.Count; i++)
        {
            spot = _open[(start + i) % _open.Count];
            if (!avoidBlockers || !Blocked(spot)) return true;
        }
        return false;
    }

    private List<Point> Ground()
    {
        var cells = new List<Point>();
        long right = Math.Min(map.Width - 1, (long)center.X + _radius), bottom = Math.Min(map.Height - 1, (long)center.Y + _radius);
        for (int x = (int)Math.Max(0, (long)center.X - _radius); x <= right; x++)
        for (int y = (int)Math.Max(0, (long)center.Y - _radius); y <= bottom; y++)
            if (map.ValidPoint(x, y)) cells.Add(new Point(x, y));
        return cells;
    }

    private bool Blocked(Point point) => map.GetCell(point).Objects?.Any(target => target.Blocking) == true;
}
