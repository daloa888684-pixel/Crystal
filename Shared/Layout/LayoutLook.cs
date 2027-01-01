using System.Drawing;
using System.Globalization;

/// <summary>窗口默认停在屏幕哪一边。</summary>
public enum LayoutDock { None, TopLeft, Top, TopRight, Left, Center, Right, BottomLeft, Bottom, BottomRight }

/// <summary>布局文件另外加的部件，段名写成「状态/+名字」。</summary>
public enum LayoutPieceKind { None, Image, Animation, Text, Button, Gauge }

/// <summary>
/// 买来的界面里常改、原来的布局文件管不到的那些属性（claude/gom-ui-parity）：
/// 隐藏、文字颜色字体对齐、提示、窗口停靠，以及另外加的图、动画、文字、按钮和血条。
/// 一项没写就是空，用的人保留内置值。
/// </summary>
public sealed class LayoutLook
{
    public const string PiecePrefix = "+";
    public const int MaximumFrames = 200, MaximumText = 200;

    public int Line { get; private set; }
    public bool Hidden { get; private set; }
    public Color? Colour { get; private set; }
    public string FontName { get; private set; }
    public float FontSize { get; private set; }
    public bool Bold { get; private set; }
    /// <summary>空 = 没写，false = 不描边。</summary>
    public bool? OutLine { get; private set; }
    public Color? OutLineColour { get; private set; }
    /// <summary>0 左，1 中，2 右。</summary>
    public int? Align { get; private set; }
    public string Hint { get; private set; }
    public LayoutDock Dock { get; private set; }
    public Point Offset { get; private set; }

    public LayoutPieceKind Kind { get; private set; }
    public int Frames { get; private set; } = 1;
    public int Interval { get; private set; } = 100;
    /// <summary>放几遍，0 = 一直放。</summary>
    public int Times { get; private set; }
    public bool Blend { get; private set; }
    /// <summary>图按自己带的偏移摆（特效图常用），不写就按左上角摆。</summary>
    public bool UseOffset { get; private set; }
    /// <summary>垫在窗口自带的控件下面。空 = 没写。</summary>
    public bool? Under { get; private set; }
    public string Text { get; private set; }
    /// <summary>点了打开哪个自带窗口。</summary>
    public string Opens { get; private set; }
    /// <summary>点了触发哪一组的第几个预留按钮。</summary>
    public string TriggerGroup { get; private set; }
    public int TriggerSlot { get; private set; }
    /// <summary>血条跟着哪个数走。</summary>
    public string Value { get; private set; }
    /// <summary>从哪边开始满：下、上、左、右。</summary>
    public char Grow { get; private set; } = '下';
    /// <summary>只画图里的这一块，血蓝共用一张图时左右各取一半。</summary>
    public Rectangle? Part { get; private set; }

    public static readonly string[] TriggerGroups = ["左下", "右下", "背包", "人物", "查看", "小地图"];
    public static readonly string[] Values = ["生命", "魔法", "经验", "负重", "背包"];
    public static readonly string[] Windows = ["背包", "人物", "技能", "状态", "属性", "时装", "称号", "商城", "行会", "组队", "关系",
        "好友", "邮件", "排行", "任务", "大地图", "小地图", "内挂", "回收", "帮助", "设置", "菜单", "整理", "小退", "退出"];

    /// <summary>这些项的内容原样留着，中文逗号不换成英文的。</summary>
    internal static bool KeepsText(string key) => key is "文字" or "提示";

    /// <summary>认得就处理。返回空是写对了，返回字是哪里不对；handled 为假表示不是这里的项。</summary>
    internal string Set(string key, string value, int line, out bool handled)
    {
        handled = true;
        string problem = Read(key, value, ref handled);
        if (handled && Line == 0) Line = line;
        return problem;
    }

    private string Read(string key, string value, ref bool handled)
    {
        switch (key)
        {
            case "显示":
                if (!Switch(value, out bool shown)) return "显示要写 是 或 否，这一项不用";
                Hidden = !shown;
                return null;
            case "颜色":
                if (!TryColour(value, out var colour)) return "颜色要写成 #RRGGBB，或者 0 到 255 的传奇颜色号，这一项用内置的";
                Colour = colour;
                return null;
            case "字体":
            {
                string[] parts = value.Split(',');
                bool bold = parts.Length == 3 && parts[2].Trim() == "粗";
                if (parts.Length is < 2 or > 3 || parts.Length == 3 && !bold || parts[0].Trim().Length is 0 or > 32 ||
                    !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float size) || size is not (>= 5 and <= 48))
                    return "字体要写成 名字,大小 或 名字,大小,粗，大小 5 到 48，这一项用内置的";
                FontName = parts[0].Trim();
                FontSize = size;
                Bold = bold;
                return null;
            }
            case "描边":
                if (Switch(value, out bool line)) OutLine = line;
                else if (TryColour(value, out var edge))
                {
                    OutLine = true;
                    OutLineColour = edge;
                }
                else return "描边要写 是、否 或者颜色，这一项用内置的";
                return null;
            case "对齐":
                int align = Array.IndexOf(["左", "中", "右"], value);
                if (align < 0) return "对齐要写 左、中、右 其中一个，这一项用内置的";
                Align = align;
                return null;
            case "提示":
                if (!Words(value)) return $"提示最多 {MaximumText} 个字，这一项用内置的";
                Hint = value.Replace("\\n", "\n");
                return null;
            case "停靠":
                var dock = value switch
                {
                    "左上" => LayoutDock.TopLeft, "上中" => LayoutDock.Top, "右上" => LayoutDock.TopRight,
                    "左中" => LayoutDock.Left, "居中" => LayoutDock.Center, "右中" => LayoutDock.Right,
                    "左下" => LayoutDock.BottomLeft, "下中" => LayoutDock.Bottom, "右下" => LayoutDock.BottomRight,
                    _ => LayoutDock.None
                };
                if (dock == LayoutDock.None) return "停靠要写 左上、上中、右上、左中、居中、右中、左下、下中、右下 其中一个，这一项用内置的";
                Dock = dock;
                return null;
            case "偏移":
                if (!Numbers(value, 2, out int[] shift)) return "偏移要写成 横,竖 两个整数，这一项不用";
                Offset = new Point(shift[0], shift[1]);
                return null;

            case "类型":
                var kind = value switch
                {
                    "图" => LayoutPieceKind.Image, "动画" => LayoutPieceKind.Animation, "文字" => LayoutPieceKind.Text,
                    "按钮" => LayoutPieceKind.Button, "血条" => LayoutPieceKind.Gauge, _ => LayoutPieceKind.None
                };
                if (kind == LayoutPieceKind.None) return "类型要写 图、动画、文字、按钮、血条 其中一个，这一段不用";
                Kind = kind;
                return null;
            case "张数":
                if (!Whole(value, 1, MaximumFrames, out int frames)) return $"张数要写 1 到 {MaximumFrames} 的整数，这一项不用";
                Frames = frames;
                return null;
            case "间隔":
                if (!Whole(value, 20, 60_000, out int interval)) return "间隔要写 20 到 60000 毫秒，这一项不用";
                Interval = interval;
                return null;
            case "次数":
                if (!Whole(value, 0, 10_000, out int times)) return "次数要写 0 到 10000，0 是一直放，这一项不用";
                Times = times;
                return null;
            case "混合":
                if (!Switch(value, out bool blend)) return "混合要写 是 或 否，这一项不用";
                Blend = blend;
                return null;
            case "带偏移":
                if (!Switch(value, out bool offset)) return "带偏移要写 是 或 否，这一项不用";
                UseOffset = offset;
                return null;
            case "层":
                if (value is not ("底" or "顶")) return "层要写 底 或 顶，这一项不用";
                Under = value == "底";
                return null;
            case "文字":
                if (!Words(value)) return $"文字最多 {MaximumText} 个字，这一项不用";
                Text = value.Replace("\\n", "\n");
                return null;
            case "打开":
                if (!Windows.Contains(value)) return $"打开要写 {string.Join("、", Windows)} 其中一个，这一项不用";
                Opens = value;
                return null;
            case "触发":
            {
                string[] parts = value.Split(',');
                string group = parts[0].Trim();
                int most = MostSlots(group);
                if (parts.Length != 2 || most == 0 || !Whole(parts[1], 1, most, out int slot))
                    return "触发要写成 组,第几个。组有 左下、右下、背包（各 5 个）、人物、查看（各 3 个）、小地图（14 个），这一项不用";
                TriggerGroup = group;
                TriggerSlot = slot;
                return null;
            }
            case "数值":
                if (!Values.Contains(value)) return $"数值要写 {string.Join("、", Values)} 其中一个，这一项不用";
                Value = value;
                return null;
            case "起头":
                if (value is not ("下" or "上" or "左" or "右")) return "起头要写 下、上、左、右 其中一个，这一项不用";
                Grow = value[0];
                return null;
            case "取图":
                if (!Numbers(value, 4, out int[] part) || part[0] < 0 || part[1] < 0 || part[2] < 1 || part[3] < 1)
                    return "取图要写成 横,竖,宽,高 四个整数，这一项不用";
                Part = new Rectangle(part[0], part[1], part[2], part[3]);
                return null;
            default:
                handled = false;
                return null;
        }
    }

    /// <summary>每组留了几个预留按钮，和 GOM 一样多；不认识的组是 0。</summary>
    public static int MostSlots(string group) => group switch
    {
        "左下" or "右下" or "背包" => 5,
        "人物" or "查看" => 3,
        "小地图" => 14,
        _ => 0
    };

    /// <summary>加的部件缺了非写不可的项时说明缺什么。</summary>
    public string Missing(LayoutSection section) => Kind switch
    {
        LayoutPieceKind.None => "要写「类型」",
        LayoutPieceKind.Text => string.IsNullOrEmpty(Text) ? "要写「文字」" : null,
        LayoutPieceKind.Gauge => section.Images == null ? "要写「图」" : Value == null ? "要写「数值」" : null,
        _ => section.Images == null ? "要写「图」" : null
    };

    /// <summary>#RRGGBB，或者脚本里用的 0 到 255 传奇颜色号。</summary>
    public static bool TryColour(string value, out Color colour)
    {
        colour = Color.Empty;
        if (value.Length == 7 && value[0] == '#' &&
            int.TryParse(value.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
        {
            colour = Color.FromArgb(unchecked((int)0xFF000000) | rgb);
            return true;
        }
        if (!byte.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out byte number)) return false;
        colour = Color.FromArgb(NpcLayout.Palette[number]);
        return true;
    }

    private static bool Switch(string value, out bool on)
    {
        on = value == "是";
        return value is "是" or "否";
    }

    private static bool Words(string value) => value.Length is > 0 and <= MaximumText;

    private static bool Whole(string value, int minimum, int maximum, out int number) =>
        int.TryParse(value, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out number) &&
        number >= minimum && number <= maximum;

    private static bool Numbers(string value, int count, out int[] numbers)
    {
        string[] parts = value.Split(',');
        numbers = new int[count];
        if (parts.Length != count) return false;
        for (int i = 0; i < count; i++)
            if (!int.TryParse(parts[i], out numbers[i]) || Math.Abs((long)numbers[i]) > LayoutFile.MaximumCoordinate) return false;
        return true;
    }
}
