using System.Globalization;

/// <summary>导入时把版本里的图库序号换成库名，客户端不用读取顺序表。</summary>
public readonly record struct HeadIconCommand(byte Slot, string Library, ushort Image,
    short OffsetX = 0, short OffsetY = 0, ushort Frames = 1, ushort FrameMilliseconds = 300, bool HasPlacement = false)
{
    public const string ListFile = "EffectImageList.txt";
    public const int SlotCount = 10;
    public bool Clear => string.IsNullOrEmpty(Library);

    public static bool ValidLibrary(string name) => name is { Length: > 0 and <= 128 } &&
        name.All(c => char.IsLetterOrDigit(c) || c is '_' or '-');

    public static bool TryRead(string[] args, Func<int, string> lookup, bool allowMapped,
        out HeadIconCommand command, out string problem)
    {
        command = default;
        problem = "SETICON 应写位置、图库号、图号和可选的偏移、动画参数，或写位置和 -1 清除。";
        if (args.Length is < 2 or > 10) return false;
        problem = "SETICON 位置必须是 0 到 9 的整数。";
        if (!byte.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out byte slot) || slot >= SlotCount)
            return false;
        if (args.Length == 2)
        {
            problem = "SETICON 两个参数时第二个只能写 -1，清除这个位置。";
            if (args[1] != "-1") return false;
            command = new(slot, "", 0);
            problem = "";
            return true;
        }

        problem = "SETICON 图号必须是 0 到 65535 的整数。";
        if (!ushort.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out ushort image)) return false;
        string library;
        if (allowMapped && args[1].StartsWith("LIB:", StringComparison.OrdinalIgnoreCase))
        {
            library = args[1][4..];
            problem = "SETICON 库名无效，只能填写客户端已有的库名。";
        }
        else
        {
            problem = "SETICON 图库号必须是从 0 开始的整数。";
            if (!int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out int index)) return false;
            problem = $"SETICON 找不到有效图库，请核对 {ListFile} 第 {(long)index + 1} 行。";
            string row = lookup(index)?.Trim().Trim('"').Replace('\\', '/') ?? "";
            library = row[(row.LastIndexOf('/') + 1)..];
            int dot = library.LastIndexOf('.');
            if (dot >= 0 && library[dot..].ToLowerInvariant() is ".wil" or ".wzl" or ".wix" or ".wzx" or ".lib" or ".pak")
                library = library[..dot];
        }
        if (!ValidLibrary(library)) return false;
        short x = 0, y = 0;
        ushort frames = 1, interval = 300;
        if (args.Length > 3)
        {
            problem = "SETICON 偏移须为有符号整数，帧数及帧间隔须为正整数，连续图号不能超过 65535。";
            if (!short.TryParse(args[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out x) ||
                (args.Length > 4 && !short.TryParse(args[4], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out y)) ||
                (args.Length > 5 && !ushort.TryParse(args[5], NumberStyles.None, CultureInfo.InvariantCulture, out frames)) ||
                (args.Length > 7 && !ushort.TryParse(args[7], NumberStyles.None, CultureInfo.InvariantCulture, out interval)) ||
                !ValidAnimation(image, frames, interval))
                return false;

            problem = "SETICON 暂支持普通播放、所有人可见以及默认算法，这三项须填 0 或省略。";
            if ((args.Length > 6 && args[6] != "0") || (args.Length > 8 && args[8] != "0") ||
                (args.Length > 9 && args[9] != "0"))
                return false;
        }
        command = new(slot, library, image, x, y, frames, interval, args.Length > 3);
        problem = "";
        return true;
    }

    public static bool ValidAnimation(ushort first, ushort frames, ushort interval) =>
        frames > 0 && interval > 0 && first + frames - 1 <= ushort.MaxValue;

    public int FrameAt(long elapsedMilliseconds) =>
        Frames <= 1 ? Image : Image + (int)(Math.Max(0, elapsedMilliseconds) / FrameMilliseconds % Frames);

    public string Script
    {
        get
        {
            if (Clear) return $"SETICON {Slot} -1";
            string start = $"SETICON {Slot} LIB:{Library} {Image}";
            return HasPlacement ? start + FormattableString.Invariant($" {OffsetX} {OffsetY} {Frames} 0 {FrameMilliseconds}") : start;
        }
    }
}
