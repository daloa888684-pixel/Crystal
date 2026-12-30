using System.Drawing;

namespace Client.MirScenes
{
    // 画面上放不下的文字和窗口怎么排。只算位置，不碰控件。
    internal static class ClientText
    {
        // 太长的切成几行，每行不超过给定宽度。原来就有的换行保留。
        internal static List<string> Rows(string text, int width, Func<string, int> measure)
        {
            var rows = new List<string>();
            foreach (string line in (text ?? string.Empty).ReplaceLineEndings("\n").Split('\n'))
            {
                string rest = line;
                while (rest.Length > 1 && measure(rest) > width)
                {
                    int fits = 1, over = rest.Length;
                    while (over - fits > 1)
                    {
                        int middle = (fits + over) / 2;
                        if (measure(rest[..middle]) <= width) fits = middle;
                        else over = middle;
                    }
                    if (char.IsHighSurrogate(rest[fits - 1])) fits += fits > 1 ? -1 : 1;
                    if (fits >= rest.Length) break;

                    // 英文尽量在空格处断开。
                    int space = rest.LastIndexOf(' ', fits - 1, fits);
                    if (space > fits / 2) fits = space + 1;
                    rows.Add(rest[..fits].TrimEnd());
                    rest = rest[fits..];
                }
                rows.Add(rest);
            }
            return rows;
        }

        // 一列放不下就另起一列。给每一行的上下位置，返回它在第几列、那一列里的高度。
        internal static (int Column, int Top)[] Columns(IReadOnlyList<(int Top, int Bottom)> rows, int height)
        {
            var places = new (int, int)[rows.Count];
            int column = 0, start = 0;
            foreach (int i in Enumerable.Range(0, rows.Count).OrderBy(x => rows[x].Top))
            {
                if (rows[i].Bottom - start > height && rows[i].Top > start)
                {
                    column++;
                    start = rows[i].Top;
                }
                places[i] = (column, rows[i].Top - start);
            }
            return places;
        }

        // 窗口里面的大小和画面不一样时，把鼠标位置换算成画面上的位置。
        internal static Point ToScene(Point mouse, Size window, Size scene)
        {
            if (window.Width <= 0 || window.Height <= 0 || window == scene) return mouse;
            return new Point(mouse.X * scene.Width / window.Width, mouse.Y * scene.Height / window.Height);
        }

        // 和服务端的行会名规则一样：中文、英文、数字、下划线、横线，3 到 20 个字。
        internal static bool GuildLetter(char c) =>
            char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or >= '\u3400' and <= '\u4dbf' or >= '\u4e00' and <= '\u9fff';

        internal static bool GuildName(string name, int limit = 20) =>
            name?.Trim() is { Length: >= 3 } value && value.Length <= limit && value.All(GuildLetter);
    }
}
