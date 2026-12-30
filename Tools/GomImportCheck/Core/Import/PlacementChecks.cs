using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;

namespace GomImportCheck.Import;

public sealed partial class ImportChecks
{
    internal Dictionary<int, NPCInfo> NpcTargets { get; } = [];
    internal Dictionary<int, RespawnInfo> SpawnTargets { get; } = [];
    public Locations Positions { get; } = new();
    public Locations Unplaced { get; } = new();

    private sealed record Spot(string Map, string Kind, string Name, string File, int Line, Point Original, int Index, bool Npc);

    private IEnumerable<Spot> Spots(SourceLocations source, bool readOnly)
    {
        for (int i = 0; i < source.Npcs.Count; i++)
        {
            var row = source.Npcs[i];
            if (readOnly || NpcTargets.ContainsKey(i))
                yield return new(row.Map, "NPC", row.Name, row.Table, row.Line, new(row.X, row.Y), i, true);
        }
        for (int i = 0; i < source.Spawns.Count; i++)
        {
            var row = source.Spawns[i];
            if (readOnly || SpawnTargets.ContainsKey(i))
                yield return new(row.Map, row.Guard ? "守卫" : "刷怪", row.Name, row.Table, row.Line, new(row.X, row.Y), i, false);
        }
    }

    // 只在副本中移动导入的记录。底板原来的人、刷怪、出口和出生格只用来避让。
    private void CheckSpots(ScanResult scan, ImportResult? moved, Map land, string map, IEnumerable<Spot> records,
        string[] npcs, string[] spawns)
    {
        var occupied = records.Select(r => r.Original).ToHashSet();
        if (moved != null && Envir.Main.MapInfoList.Find(m => m.FileName.Equals(map, StringComparison.OrdinalIgnoreCase)) is { } info)
        {
            occupied.UnionWith(Envir.Main.NPCInfoList.Where(n => n.MapIndex == info.Index).Select(n => n.Location));
            occupied.UnionWith(info.Respawns.Select(s => s.Location));
            occupied.UnionWith(info.Movements.Select(m => m.Source));
            occupied.UnionWith(info.SafeZones.Where(s => s.StartPoint).Select(s => s.Location));
        }
        foreach (var spot in records)
        {
            var point = spot.Original;
            var source = scan.Sources;
            if (!land.ValidPoint(point))
            {
                bool outside = point.X < 0 || point.X >= land.Width || point.Y < 0 || point.Y >= land.Height;
                string where = $"{spot.File} 第 {spot.Line} 行，{spot.Kind}“{spot.Name}”，地图 {map}（{point.X},{point.Y}）" +
                    (outside ? $"超出 {land.Width}×{land.Height} 的地图范围" : "是障碍格");
                if (Nearest(land, point, occupied) is not { } next)
                {
                    string why = where + "，没有可站的空格，保留原记录，请检查地图。";
                    Unplaced.Add(why);
                    moved?.Remarks.Add(new(spot.Kind, spot.Name, why, false));
                    continue;
                }

                occupied.Add(next);
                string text = $"{where}，{(moved == null ? "试搬时可挪" : "已挪")}到（{next.X},{next.Y}）。";
                Positions.Add(text);
                if (moved == null) continue;
                moved.Remarks.Add(new(spot.Kind, spot.Name, text, false));
                if (spot.Npc)
                {
                    NpcTargets[spot.Index].Location = next;
                    source.Npcs[spot.Index] = source.Npcs[spot.Index] with { X = next.X, Y = next.Y };
                }
                else SpawnTargets[spot.Index].Location = next;

                // 另存的导入表与实际写进数据库的坐标保持一致。
                string[] rows = spot.Npc ? npcs : spawns;
                int at = spot.Npc ? spot.Index + 1 : spot.Index, column = spot.Npc ? 3 : 1;
                string[] cells = rows[at].Split(',');
                cells[column] = next.X.ToString();
                cells[column + 1] = next.Y.ToString();
                rows[at] = string.Join(',', cells);
            }
            if (spot.Npc && source.BuyScripts.Contains(source.Npcs[spot.Index].Script))
                _shopsOnLand.Add((spot.File, spot.Line));
        }
    }

    private void UncheckedSpots(IEnumerable<Spot> records, ImportResult? moved)
    {
        foreach (var spot in records)
        {
            string text = $"{spot.File} 第 {spot.Line} 行，{spot.Kind}“{spot.Name}”，{spot.Map}.map 缺失或读不出，未改原坐标。";
            Unplaced.Add(text);
            moved?.Remarks.Add(new(spot.Kind, spot.Name, text, false));
        }
    }

    private static Point? Nearest(Map land, Point from, HashSet<Point> occupied)
    {
        if (land.Width <= 0 || land.Height <= 0 || land.WalkableCells.Count == 0) return null;
        int x = Math.Clamp(from.X, 0, land.Width - 1), y = Math.Clamp(from.Y, 0, land.Height - 1);
        var edge = new Point(x, y);
        if (land.ValidPoint(edge) && !occupied.Contains(edge)) return edge;
        // 沿地图内的格子找，同距离按 X、Y 顺序。用原坐标量距离，图外的中心也一样。
        double best = double.PositiveInfinity;
        Point? result = null;
        double baseDistance = ((double)x - from.X) * (x - (double)from.X) + ((double)y - from.Y) * (y - (double)from.Y);
        for (int i = Math.Max(0, x - 2); i <= Math.Min(land.Width - 1, x + 2); i++)
            for (int j = Math.Max(0, y - 2); j <= Math.Min(land.Height - 1, y + 2); j++)
                if (land.ValidPoint(i, j)) Consider(new Point(i, j));
        // 窗口外至少有一个方向离投影格三格。能确定最近时，不用遍历整张图。
        if (best < baseDistance + 9) return result;
        best = double.PositiveInfinity;
        result = null;
        foreach (var p in land.WalkableCells) Consider(p);
        return result;

        void Consider(Point p)
        {
            double dx = (double)p.X - from.X, dy = (double)p.Y - from.Y, distance = dx * dx + dy * dy;
            if (distance >= best || occupied.Contains(p)) return;
            best = distance;
            result = p;
        }
    }
}
