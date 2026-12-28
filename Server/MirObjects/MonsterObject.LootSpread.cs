using System.Drawing;
using System.Text;
using Server.MirEnvir;

namespace Server.MirObjects;

// 怪物掉落放不下时往外找地方。平时照旧掉在 4 格内（Settings.DropRange），只有 4 格内一个空位都没有才用到这里。
public static class LootSpread
{
    public const int DefaultRange = 10, HighestRange = 20;

    /// <summary>最远找到几格。不大于 Settings.DropRange 就等于关掉往外找。</summary>
    public static int Range { get; private set; } = DefaultRange;

    private static string IniPath => Path.Combine(Settings.ConfigPath, "LootSpread.ini");

    public static void Load()
    {
        try
        {
            if (!File.Exists(IniPath))
            {
                Directory.CreateDirectory(Settings.ConfigPath);
                File.WriteAllText(IniPath, $"""
                    ; 怪物死后周围站满了人、掉落放不下时，最远往外找几格。改完重启服务端生效。
                    ; 平时不受影响，照旧掉在 {Settings.DropRange} 格以内。填 0 = 不往外找，放不下的直接没了（老样子）。
                    [掉落]
                    最远格数={DefaultRange}

                    """, new UTF8Encoding(false));
                Range = DefaultRange;
                return;
            }

            string text = File.ReadLines(IniPath, Encoding.UTF8)
                .Select(line => line.Trim())
                .Where(line => !line.StartsWith(';') && !line.StartsWith('#'))
                .Select(line => line.Split('=', 2))
                .LastOrDefault(pair => pair.Length == 2 && pair[0].Trim() == "最远格数")?[1].Trim();
            if (int.TryParse(text, out int range) && range is >= 0 and <= HighestRange)
            {
                Range = range;
                return;
            }
            Range = DefaultRange;
            MessageQueue.Instance.Enqueue($"LootSpread.ini 的「最远格数」要填 0 到 {HighestRange} 的整数，现在是「{text}」，先按 {DefaultRange} 格算。");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Range = DefaultRange;
            MessageQueue.Instance.Enqueue($"LootSpread.ini 读取失败，掉落最远格数先按 {DefaultRange} 格算：{error.Message}");
        }
    }

    internal static bool Drop(ItemObject loot) => loot.Drop(Settings.DropRange) || DropFurther(loot);

    internal static bool DropFurther(ItemObject loot)
    {
        if (Range <= Settings.DropRange || loot.CurrentMap == null) return false;

        Point centre = loot.CurrentLocation;
        List<Point> cells = Reachable(loot.CurrentMap, centre);

        // 先找近处的空格，都有东西了再往上叠。能不能放、一格叠几件，还是按 ItemObject.Drop 原来的规矩。
        foreach (bool stack in new[] { false, true })
            foreach (Point cell in cells)
            {
                if (!stack && HasItem(loot.CurrentMap.GetCell(cell))) continue;
                loot.CurrentLocation = cell;
                if (loot.Drop(0)) return true;
            }

        loot.CurrentLocation = centre;
        return false;
    }

    private static bool HasItem(Cell cell)
    {
        if (cell.Objects == null) return false;
        for (int i = 0; i < cell.Objects.Count; i++)
            if (cell.Objects[i].Race == ObjectType.Item) return true;
        return false;
    }

    // 从怪物脚下一步一步走得到的格子，由近到远。不穿墙、不过关着的门，免得东西掉到捡不到的地方。
    private static List<Point> Reachable(Map map, Point centre)
    {
        int size = Range * 2 + 1;
        var seen = new bool[size, size];
        var cells = new List<Point> { centre };
        seen[Range, Range] = true;
        for (int next = 0; next < cells.Count; next++)
        {
            Point from = cells[next];
            for (int y = from.Y - 1; y <= from.Y + 1; y++)
                for (int x = from.X - 1; x <= from.X + 1; x++)
                {
                    int column = x - centre.X + Range, row = y - centre.Y + Range;
                    if (column < 0 || row < 0 || column >= size || row >= size || seen[column, row]) continue;
                    seen[column, row] = true;
                    if (map.ValidPoint(x, y) && map.CheckDoorOpen(new Point(x, y))) cells.Add(new Point(x, y));
                }
        }
        return cells;
    }

    // 一批最多记一条，写清楚谁、在哪、少了什么。
    internal static void ReportUnplaced(MonsterObject monster, Point origin, List<string> missing)
    {
        if (missing == null) return;
        string names = string.Join("、", missing.GroupBy(name => name).Take(10)
            .Select(same => same.Count() > 1 ? $"{same.Key}×{same.Count()}" : same.Key));
        MessageQueue.Instance.Enqueue($"掉落放不下｜{monster.Info.GameName}｜地图 {monster.CurrentMap?.Info.Title} {origin.X},{origin.Y}｜" +
            $"周围 {Math.Max(Range, Settings.DropRange)} 格都满了，没掉出来 {missing.Count} 件：{names}");
    }
}

public partial class MonsterObject
{
    private List<string> _unplacedLoot;

    private void NoteUnplacedLoot(string name) => (_unplacedLoot ??= []).Add(name);

    private void ReportUnplacedLoot()
    {
        LootSpread.ReportUnplaced(this, CurrentLocation, _unplacedLoot);
        _unplacedLoot = null;
    }
}
