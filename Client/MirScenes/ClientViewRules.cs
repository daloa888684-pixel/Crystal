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

    internal static bool HasCell<T>(T?[,]? cells, int width, int height, Point p) where T : class =>
        cells != null && p.X >= 0 && p.Y >= 0 && p.X < width && p.Y < height &&
        p.X < cells.GetLength(0) && p.Y < cells.GetLength(1) && cells[p.X, p.Y] != null;
}
