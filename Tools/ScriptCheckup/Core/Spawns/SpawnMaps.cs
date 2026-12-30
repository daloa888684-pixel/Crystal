// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers;
using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;

namespace ScriptCheckup;

// 左闭右开。刷怪范围和视野都包含边界，不能把负坐标加减后变成超大的正数。
internal readonly record struct SpawnBox(long Left, long Top, long Right, long Bottom)
{
    public static SpawnBox Around(Point p, int radius) =>
        new((long)p.X - radius, (long)p.Y - radius, (long)p.X + radius + 1, (long)p.Y + radius + 1);
    public SpawnBox Intersect(SpawnBox b) => new(Math.Max(Left, b.Left), Math.Max(Top, b.Top),
        Math.Min(Right, b.Right), Math.Min(Bottom, b.Bottom));
    public long Area => Math.Max(0, Right - Left) * Math.Max(0, Bottom - Top);
}

internal sealed class SpawnGrid
{
    // 前缀和按列存。一次读图后，任意刷怪范围与落点视野相交的可走格数只需查四个位置。
    private readonly int[] _walk;
    private readonly int _stride;
    public int Width { get; }
    public int Height { get; }

    internal SpawnGrid(int width, int height, IEnumerable<Point> cells)
    {
        Width = width;
        Height = height;
        _stride = height + 1;
        _walk = new int[checked((width + 1) * _stride)];
        foreach (var point in cells) _walk[(point.X + 1) * _stride + point.Y + 1] = 1;
        for (int x = 1; x <= width; x++)
        {
            int sum = 0;
            for (int i = x * _stride + 1, end = i + height; i < end; i++)
            {
                sum += _walk[i];
                _walk[i] = sum + _walk[i - _stride];
            }
        }
    }

    public bool Contains(Point p) => (uint)p.X < (uint)Width && (uint)p.Y < (uint)Height;

    public long Count(SpawnBox b)
    {
        long left = Math.Max(b.Left, 0), top = Math.Max(b.Top, 0);
        long right = Math.Min(b.Right, Width), bottom = Math.Min(b.Bottom, Height);
        if (left >= right || top >= bottom) return 0;
        int a = (int)left * _stride, c = (int)right * _stride;
        return _walk[c + (int)bottom] - _walk[a + (int)bottom] - _walk[c + (int)top] + _walk[a + (int)top];
    }

    public static SpawnGrid Read(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists) throw new FileNotFoundException("缺少地图文件");
        if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || !file.Extension.Equals(".map", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("没有使用普通 .map 文件");
        using var input = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is < 20 or > 96 * 1024 * 1024) throw new InvalidDataException("地图大小超出读取范围");
        int length = (int)input.Length;
        var bytes = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            input.ReadExactly(bytes, 0, length);
            Validate(bytes.AsSpan(0, length));
        }
        finally { ArrayPool<byte>.Shared.Return(bytes); }

        // 和导入工具一样，只给空地图加载地形，不挂接原图的 NPC、刷怪、矿区或脚本。
        var terrain = new Map(new MapInfo { FileName = file.FullName[..^4], Title = file.Name });
        if (!terrain.Load() || terrain.Width <= 0 || terrain.Height <= 0) throw new InvalidDataException("引擎未能读取地形");
        return new(terrain.Width, terrain.Height, terrain.WalkableCells);
    }

    // 先核对引擎各版地图头和格数，避免损坏的宽高使读取器分配过大的数组。
    internal static void Validate(ReadOnlySpan<byte> data)
    {
        byte type = MapFileFormat.Detect(data);
        (int at, int header, int size) = type switch
        {
            0 => (0, 52, 12), 1 => (21, 54, 15), 2 => (0, 52, 14), 3 => (0, 52, 36),
            4 => (31, 64, 12), 5 => (22, 28, 14), 6 => (16, 40, 20), 7 => (21, 54, 15),
            100 => (4, 8, 26), _ => throw new InvalidDataException("地图格式不支持")
        };
        if (data.Length < header) throw new InvalidDataException("地图头不完整");
        int mask = type is 1 or 4 ? BitConverter.ToInt16(data[(at + 2)..]) : 0;
        int width = BitConverter.ToInt16(data[at..]) ^ mask;
        int height = BitConverter.ToInt16(data[(at + (type is 1 or 4 or 7 ? 4 : 2))..]) ^ mask;
        long count = (long)width * height;
        if (width <= 0 || height <= 0 || count > 4_194_304) throw new InvalidDataException("地图宽高超出检查范围");
        if (type == 5) header += 3 * ((width + 1) / 2) * (height / 2);
        if (header + count * size > data.Length) throw new InvalidDataException("格子数据不完整");
    }
}