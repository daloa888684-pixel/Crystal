using System.Drawing;
using Client.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1504, "客户端地图走得通的范围")]
    public static Task<string> VerifyClientMapRegions(string root, string evidence, CancellationToken token)
    {
        // 点是能走，井号是不能走。右边一间屋子没有门，左上角和下面只有斜着能过。
        string[] map =
        [
            "..#...#...",
            "..#...#...",
            "##....####",
            "..........",
            "..........",
        ];
        var regions = new MapRegions(10, 5, (x, y) => map[y][x] == '.');
        Check.That(regions.Linked(new Point(3, 0), new Point(9, 4)), "走得通的两处认成走不通");
        Check.That(!regions.Linked(new Point(3, 0), new Point(8, 0)) && !regions.Linked(new Point(8, 1), new Point(0, 4)), "关死的屋子认成走得通");
        Check.That(regions.Linked(new Point(0, 0), new Point(3, 0)), "斜着绕得过去的认成走不通");
        Check.That(!regions.Linked(new Point(3, 0), new Point(2, 0)), "终点不能站，认成走得到");
        Check.That(regions.Linked(new Point(2, 1), new Point(4, 4)), "站在不能走的格子上，旁边有路却出不来");
        foreach (Point outside in new[] { new Point(-1, 0), new Point(0, -1), new Point(10, 0), new Point(0, 5) })
            Check.That(!regions.Linked(new Point(3, 0), outside) && !regions.Linked(outside, new Point(3, 0)), "地图外面的点没有挡住");

        var slant = new MapRegions(2, 2, (x, y) => x == y);
        Check.That(slant.Linked(new Point(0, 0), new Point(1, 1)), "斜着能走的地方认成走不通");

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var large = new MapRegions(1000, 1000, (x, y) => x != 500);
        Check.That(large.Linked(new Point(0, 0), new Point(499, 999)) && !large.Linked(new Point(0, 0), new Point(501, 0)), "大图的范围不对");
        return Task.FromResult($"走得通、隔开、斜着过、地图外和站在墙里都对，1000×1000 的图算一次 {clock.ElapsedMilliseconds} 毫秒");
    }
}
