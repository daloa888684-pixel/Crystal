using System.Drawing;
using System.Text;

/// <summary>一段布局：没写或写错的项都是空，用的人保留内置值。</summary>
public sealed class LayoutSection
{
    public int Line { get; init; }
    public CombatNames Combat { get; init; }
    public int LocationLine { get; internal set; }
    public Point? Location { get; internal set; }
    public int SizeLine { get; internal set; }
    public Size? Size { get; internal set; }
    public string Library { get; internal set; }
    /// <summary>普通、悬停、按下、禁用，写几个有几个。</summary>
    public int[] Images { get; internal set; }
    public int ImageLine { get; internal set; }
    public Point? GridOrigin { get; internal set; }
    public int GridStepLine { get; internal set; }
    public Size GridStep { get; internal set; }
    public int GridColumns { get; internal set; }
    public int? Pages { get; internal set; }
    /// <summary>隐藏、颜色、停靠和另外加的部件这些项。没写就都是空。</summary>
    public LayoutLook Look { get; } = new();

    public Point GridCell(int index) => new(GridOrigin!.Value.X + index % GridColumns * GridStep.Width,
        GridOrigin.Value.Y + index / GridColumns * GridStep.Height);
}

/// <summary>
/// 窗口布局文件（claude/ui-layout-files）。一个窗口一个 UTF-8 文本，只写坐标、大小和图号。
/// 哪一项写坏只丢那一项，报中文原因和行号，不会抛异常。
/// </summary>
public sealed class LayoutFile
{
    public const int MaximumBytes = 256 * 1024, MaximumCoordinate = 4096, MaximumImage = 1_000_000;
    private const int MaximumReports = 20;

    private readonly Dictionary<string, LayoutSection> _sections = new(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, LayoutSection> Sections => _sections;

    public LayoutSection Find(string name) => _sections.GetValueOrDefault(name);

    /// <summary>整份读不出来（太大、编码不对、被占用）返回 null。</summary>
    public static LayoutFile Load(string path, Action<int, string> report)
    {
        try
        {
            if (new FileInfo(path).Length > MaximumBytes)
            {
                report(0, "文件超过 256KB，整份不用");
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

    public static LayoutFile Parse(IReadOnlyList<string> lines, Action<int, string> report)
    {
        int reports = 0;
        void Report(int line, string text)
        {
            if (++reports < MaximumReports) report(line, text);
            else if (reports == MaximumReports) report(line, "错误太多，后面的不再逐条列出");
        }

        var file = new LayoutFile();
        var grids = new List<(LayoutSection Section, Dictionary<string, int> Seen)>();
        LayoutSection section = null;
        Dictionary<string, int> seen = null;
        bool skipping = false;

        for (int i = 0; i < lines.Count; i++)
        {
            int number = i + 1;
            string row = lines[i];
            int comment = row.IndexOfAny([';', '；']);
            if (comment >= 0) row = row[..comment];
            row = row.Trim();
            if (row.Length == 0) continue;

            if (row[0] == '[')
            {
                string name = row[^1] == ']' ? row[1..^1].Trim() : string.Empty;
                section = null;
                skipping = true;
                if (name.Length == 0) Report(number, "段名要写成 [名字]，这一段不用");
                else if (file._sections.ContainsKey(name)) Report(number, $"「{name}」前面写过了，这一段不用");
                else
                {
                    file._sections[name] = section = new LayoutSection
                    {
                        Line = number,
                        Combat = name == CombatNames.Section ? new CombatNames() : null
                    };
                    seen = new Dictionary<string, int>();
                    grids.Add((section, seen));
                    skipping = false;
                }
                continue;
            }

            if (skipping) continue;
            int split = row.IndexOfAny(['=', '＝']);
            if (section == null || split < 1)
            {
                Report(number, section == null ? "这一行不在任何一段里，跳过" : "看不懂，要写成 名称=数值，跳过这一行");
                continue;
            }

            string key = row[..split].Trim(), value = row[(split + 1)..].Trim();
            if (!LayoutLook.KeepsText(key)) value = value.Replace('，', ',');
            if (!seen.TryAdd(key, number))
            {
                Report(number, $"「{key}」在这一段写了两遍，用前面那个");
                continue;
            }
            string problem = section.Combat != null ? section.Combat.Set(key, value) : Set(section, key, value, number);
            if (problem != null) Report(number, problem);
        }

        foreach (var (item, keys) in grids)
        {
            int count = (item.GridOrigin.HasValue ? 1 : 0) + (item.GridColumns > 0 ? 1 : 0) + (item.GridStep.Width > 0 ? 1 : 0);
            if (count is 0 or 3) continue;
            item.GridOrigin = null;
            int line = keys.Where(k => k.Key is "起点" or "每行" or "间距").Min(k => k.Value);
            Report(line, "格子排列要把 起点、每行、间距 三项都写对，这一组用内置的");
        }
        return file;
    }

    private static string Set(LayoutSection section, string key, string value, int line)
    {
        int x, y;
        switch (key)
        {
            case "位置":
                if (!Pair(value, -MaximumCoordinate, out x, out y)) return "位置要写成 横,竖 两个整数，这一项用内置的";
                section.LocationLine = line;
                section.Location = new Point(x, y);
                return null;
            case "大小":
                if (value == "随图") return null;
                if (!Pair(value, 1, out x, out y)) return "大小要写成 宽,高 两个正整数，或者写 随图，这一项用内置的";
                section.SizeLine = line;
                section.Size = new Size(x, y);
                return null;
            case "图":
                string[] parts = value.Split(',');
                var images = new int[parts.Length - 1];
                bool valid = parts.Length is >= 2 and <= 5 && parts[0].Trim().Length > 0;
                for (int i = 0; valid && i < images.Length; i++)
                    valid = int.TryParse(parts[i + 1], out images[i]) && images[i] is >= -1 and <= MaximumImage;
                if (!valid) return "图要写成 图库,普通 或 图库,普通,悬停,按下,禁用，没有图的状态写 -1，这一项用内置的";
                section.Library = parts[0].Trim();
                section.Images = images;
                section.ImageLine = line;
                return null;
            case "起点":
                if (!Pair(value, -MaximumCoordinate, out x, out y)) return "起点要写成 横,竖 两个整数";
                section.LocationLine = line;
                section.GridOrigin = new Point(x, y);
                return null;
            case "每行":
                if (!int.TryParse(value, out x) || x is < 1 or > 100) return "每行要写 1 到 100 的整数";
                section.GridColumns = x;
                return null;
            case "间距":
                if (!Pair(value, 1, out x, out y)) return "间距要写成 横,竖 两个正整数";
                section.GridStepLine = line;
                section.GridStep = new Size(x, y);
                return null;
            case "页数":
                if (value is not ("1" or "2")) return "页数只能写 1 或 2，这一项用内置的";
                section.Pages = value[0] - '0';
                return null;
            default:
                string problem = section.Look.Set(key, value, line, out bool handled);
                return handled ? problem : $"不认识「{key}」，跳过";
        }
    }

    private static bool Pair(string value, int minimum, out int x, out int y)
    {
        x = y = 0;
        string[] parts = value.Split(',');
        return parts.Length == 2 && int.TryParse(parts[0], out x) && int.TryParse(parts[1], out y) &&
            x >= minimum && y >= minimum && x <= MaximumCoordinate && y <= MaximumCoordinate;
    }
}
