using System.Text;

/// <summary>
/// 界面套里的「图号对照.txt」（claude/gom-ui-parity）：界面编号 = 图库,图号。
/// 买来的版本图多大、几号都不用改，写一行就顶替自带的那张。
///   31000=ui_n,336          一张
///   31017-31019=ui_common,32  连着三张，从 32 号起
///   尺寸=随图                「图」文件夹里的编号图也不再卡尺寸
///   黑底透明=ui_n,Prguse      这几个图库是黑底图，纯黑当透明
/// </summary>
public sealed class ImageNumbers
{
    public const string FileName = "图号对照.txt";
    private const int MaximumBytes = 1024 * 1024, MaximumReports = 20, MaximumRange = 1000;

    private readonly Dictionary<int, (string Library, int Index)> _images = new();
    public IReadOnlyDictionary<int, (string Library, int Index)> Images => _images;
    public bool AnySize { get; private set; }
    public HashSet<string> BlackIsClear { get; } = new(StringComparer.OrdinalIgnoreCase);

    public static ImageNumbers Load(string path, Action<int, string> report)
    {
        try
        {
            if (new FileInfo(path).Length > MaximumBytes)
            {
                report(0, "文件超过 1MB，整份不用");
                return null;
            }
            return Parse(File.ReadAllLines(path, new UTF8Encoding(false, true)), report);
        }
        catch (DecoderFallbackException)
        {
            report(0, "编码不是 UTF-8，整份不用。用记事本另存为 UTF-8 再试");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            report(0, "文件读不出来，整份不用：" + error.Message);
        }
        return null;
    }

    public static ImageNumbers Parse(IReadOnlyList<string> lines, Action<int, string> report)
    {
        int reports = 0;
        void Report(int line, string text)
        {
            if (++reports < MaximumReports) report(line, text);
            else if (reports == MaximumReports) report(line, "错误太多，后面的不再逐条列出");
        }

        var known = new HashSet<int>(InterfaceImageIds.All.Select(id => id.Number));
        var file = new ImageNumbers();
        for (int i = 0; i < lines.Count; i++)
        {
            string row = lines[i];
            int comment = row.IndexOfAny([';', '；']);
            if (comment >= 0) row = row[..comment];
            row = row.Trim();
            if (row.Length == 0 || row[0] == '[') continue;
            int split = row.IndexOfAny(['=', '＝']);
            string key = split < 1 ? "" : row[..split].Trim(), value = split < 1 ? "" : row[(split + 1)..].Trim().Replace('，', ',');
            if (key == "尺寸")
            {
                if (value == "随图") file.AnySize = true;
                else Report(i + 1, "尺寸只能写 随图，跳过");
                continue;
            }
            if (key == "黑底透明")
            {
                foreach (string name in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) file.BlackIsClear.Add(name);
                continue;
            }

            string[] range = key.Split('-'), parts = value.Split(',');
            int last = 0;
            bool valid = range.Length is 1 or 2 && int.TryParse(range[0], out int first) & int.TryParse(range[^1], out last) &&
                last >= first && last - first < MaximumRange && parts.Length == 2 && parts[0].Trim().Length > 0;
            if (!valid || !int.TryParse(parts[1], out int index) || index is < 0 or > LayoutFile.MaximumImage)
            {
                Report(i + 1, "要写成 界面编号=图库,图号，连着几张写成 31017-31019=图库,起始图号，跳过这一行");
                continue;
            }
            first = int.Parse(range[0]);
            if (range.Length == 1 && !known.Contains(first))
            {
                Report(i + 1, $"没有 {first} 这个界面编号，对着《界面做图对照表》查，跳过这一行");
                continue;
            }
            // 连着写时中间的空号照样占一个图号，和按钮四态的排法一致
            for (int number = first; number <= last; number++)
                if (known.Contains(number) && !file._images.TryAdd(number, (parts[0].Trim(), index + number - first)))
                    Report(i + 1, $"{number} 前面写过了，用前面那个");
        }
        return file;
    }
}
