using System.Globalization;

/// <summary>只接受静态单图或按位置清除。导入时把版本的 WIL 序号换成库名，客户端不用打开顺序表。</summary>
public readonly record struct HeadIconCommand(byte Slot, string Library, ushort Image)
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
        problem = "SETICON 只支持 位置 图库号 图号，或 位置 -1 清除，带偏移、动画等参数的写法请另核。";
        if (args.Length is not (2 or 3)) return false;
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
            if (dot >= 0 && library[dot..].ToLowerInvariant() is ".wil" or ".wzl" or ".wix" or ".wzx" or ".lib")
                library = library[..dot];
        }
        if (!ValidLibrary(library)) return false;
        command = new(slot, library, image);
        problem = "";
        return true;
    }

    public string Script => Clear ? $"SETICON {Slot} -1" : $"SETICON {Slot} LIB:{Library} {Image}";
}
