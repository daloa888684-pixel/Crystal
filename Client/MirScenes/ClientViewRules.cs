#nullable enable
using System.Collections.Generic;
using System.Drawing;

namespace Client.MirScenes;

internal static class ClientViewRules
{
    // 首次打开成员页之前没有完整的职位列表，等成员页请求完整数据。
    internal static bool InsertRank(List<GuildRank>? ranks, GuildRank rank)
    {
        if (ranks == null || ranks.Count == 0) return false;
        int index = ranks.Count > 1 ? ranks.Count - 1 : 1;
        ranks.Insert(index, rank);
        ranks[^1].Index = ranks.Count - 1;
        return true;
    }

    internal static int RankLineHeight(int height) => System.Math.Max(14, height);

    internal static bool HasCell<T>(T?[,]? cells, int width, int height, Point p) where T : class =>
        cells != null && p.X >= 0 && p.Y >= 0 && p.X < width && p.Y < height &&
        p.X < cells.GetLength(0) && p.Y < cells.GetLength(1) && cells[p.X, p.Y] != null;
}

/// <summary>只在图标更新时计算位置，缺图库或图号不占空位，同一库的同一张缺图只记一次。</summary>
internal sealed class HeadIconLayout
{
    private readonly HashSet<string> _missing = new(System.StringComparer.OrdinalIgnoreCase);

    internal static bool Visible(bool hidden, bool dead) => !hidden && !dead;

    internal static int Bottom(int y, bool hasTitle, string[]? lines, Color colour, System.Func<string, Color, int> measure)
    {
        y -= hasTitle ? 68 : 38;
        // 末行已经在原坐标内，只给它上面的文字腾出位置。
        if (lines != null)
            for (int i = lines.Length - 2; i >= 0; i--)
                y -= ClientViewRules.RankLineHeight(measure(lines[i], colour));
        return y;
    }

    internal (HeadIconCommand Icon, Point Offset)[] Arrange(HeadIconCommand[] icons,
        System.Func<HeadIconCommand, Size> measure, System.Action<string> log)
    {
        if (icons.Length == 0) return [];
        var row = new List<(HeadIconCommand Icon, Point Offset)>(icons.Length);
        int width = 0;
        foreach (var icon in icons)
        {
            Size size = measure(icon);
            if (size.Width <= 0 || size.Height <= 0)
            {
                if (_missing.Add($"{icon.Library}/{icon.Image}"))
                    log($"头顶图标｜客户端图库 {icon.Library} 找不到图号 {icon.Image}，已跳过。");
                continue;
            }

            if (icon.HasPlacement)
            {
                row.Add((icon, new Point(icon.OffsetX, icon.OffsetY)));
                continue;
            }

            if (width != 0) width += 2;
            row.Add((icon, new Point(width, -size.Height)));
            width += size.Width;
        }
        for (int i = 0; i < row.Count; i++)
        {
            var (icon, offset) = row[i];
            if (!icon.HasPlacement) row[i] = (icon, new Point(offset.X - width / 2, offset.Y));
        }
        return row.ToArray();
    }
}
