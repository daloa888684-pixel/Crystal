using System.Drawing;

namespace Client.MirObjects
{
    // 一张图里哪些地方互相走得通。只看地面，不看站着的人和怪，进图后算一次。
    // 走不到的地方不用再把整张图找一遍。
    internal sealed class MapRegions
    {
        private readonly int _width, _height;
        private readonly int[] _region;

        internal MapRegions(int width, int height, Func<int, int, bool> open)
        {
            _width = width;
            _height = height;
            _region = new int[width * height];

            var todo = new Stack<int>();
            int count = 0;
            for (int i = 0; i < _region.Length; i++) _region[i] = open(i % width, i / width) ? -1 : 0;
            for (int i = 0; i < _region.Length; i++)
            {
                if (_region[i] != -1) continue;
                _region[i] = ++count;
                todo.Push(i);
                while (todo.TryPop(out int at))
                {
                    int left = Math.Max(at % width - 1, 0), right = Math.Min(at % width + 1, width - 1);
                    int top = Math.Max(at / width - 1, 0), bottom = Math.Min(at / width + 1, height - 1);
                    for (int y = top; y <= bottom; y++)
                        for (int x = left; x <= right; x++)
                        {
                            int next = y * width + x;
                            if (_region[next] != -1) continue;
                            _region[next] = count;
                            todo.Push(next);
                        }
                }
            }
        }

        internal bool Contains(Point point) => point.X >= 0 && point.Y >= 0 && point.X < _width && point.Y < _height;

        internal bool Linked(Point from, Point to)
        {
            if (!Contains(from) || !Contains(to)) return false;
            int goal = At(to);
            if (goal == 0) return false;

            // 人有时会站在标成不能走的格子上，看看旁边哪一格能出去。
            for (int y = Math.Max(from.Y - 1, 0); y <= Math.Min(from.Y + 1, _height - 1); y++)
                for (int x = Math.Max(from.X - 1, 0); x <= Math.Min(from.X + 1, _width - 1); x++)
                    if (_region[y * _width + x] == goal) return true;
            return false;
        }

        private int At(Point point) => _region[point.Y * _width + point.X];
    }
}
