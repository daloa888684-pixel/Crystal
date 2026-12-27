using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;

//NPC 排版标签的补充属性（feature: claude/npc-layout-more）：鼠标提示、物品属性、窗口位置和拖动、动画图、滚动区、自己图的进度条、九宫格底图。
//全是给原有标签加属性，不加新标签：没写这些属性的脚本和以前一样，老客户端看到了也只是不理。
//这里只放算法，客户端、服务端、界面编辑器共用一份。坐标和大小先夹在范围里再算，乱写也不会溢出。

/// <summary>九宫格的四条边：四个角原样画，边只往一个方向拉，中间两个方向都拉。</summary>
public readonly record struct NpcGrid(int Left, int Top, int Right, int Bottom)
{
    /// <summary>grid=10（四边一样）或 grid=左,上,右,下。认不出返回 null。</summary>
    public static NpcGrid? Parse(string value)
    {
        int[] n = NpcLayoutExtras.Numbers(value, 4);
        if (n == null || n.Any(x => x < 0 || x > 512)) return null;
        return n.Length switch { 1 => new(n[0], n[0], n[0], n[0]), 4 => new(n[0], n[1], n[2], n[3]), _ => null };
    }

    /// <summary>原图拆成最多九块，每块从哪里来、画到哪里去。边比图还大时按图缩，画的地方比两条边还小时把边挤小。</summary>
    public IEnumerable<(Rectangle From, Rectangle To)> Pieces(Size image, Size target)
    {
        if (image.Width <= 0 || image.Height <= 0 || target.Width <= 0 || target.Height <= 0) yield break;
        var (sx, dx) = Cuts(Left, Right, image.Width, target.Width);
        var (sy, dy) = Cuts(Top, Bottom, image.Height, target.Height);
        for (int row = 0; row < 3; row++)
            for (int column = 0; column < 3; column++)
            {
                var from = Rectangle.FromLTRB(sx[column], sy[row], sx[column + 1], sy[row + 1]);
                var to = Rectangle.FromLTRB(dx[column], dy[row], dx[column + 1], dy[row + 1]);
                if (from.Width > 0 && from.Height > 0 && to.Width > 0 && to.Height > 0) yield return (from, to);
            }
    }

    private static (int[] From, int[] To) Cuts(int first, int last, int image, int target)
    {
        first = Math.Min(first, image);
        last = Math.Min(last, image - first);
        int start = first, end = last;
        if (start + end > target)
        {
            start = target * first / (first + last);
            end = target - start;
        }
        return (new[] { 0, first, image - last, image }, new[] { 0, start, target - end, target });
    }
}

public static class NpcLayoutExtras
{
    public const int MaxTip = 300, MaxFrames = 200, MinSpeed = 20, MaxSpeed = 10000, MaxItems = 60, MaxLists = 4, MaxScroll = 20000;
    private const int MaxTipWidth = 80, MaxTipLines = 20;

    private static readonly Regex ItemPart = new(@"(?<=\|)\s*item\s*=(?<value>[^|<>]*)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // 只写了半截的标签也算，免得和脚本后面的 > 拼成一个
    private static readonly Regex Written = new(@"<\s*(?:(?:" + NpcLayout.TagNames + @")\s*\||(?:ProgressBar|Countdown|InputText|InputNum|UserItem|Monster|ItemBox)\s*:)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>玩家自己填的字里有没有排版标签。</summary>
    public static bool WritesTags(string text) =>
        !string.IsNullOrEmpty(text) && (Written.IsMatch(text) || NpcAdvancedLayout.HasRichText(text));

    /// <summary>玩家填的字里写了标签就换成全角括号，显示出来还是那几个字，不会变成图片和按钮。没写标签的一个字都不动。</summary>
    public static string PlainInput(string text) => !WritesTags(text) ? text :
        text.Replace('<', '＜').Replace('>', '＞').Replace('{', '｛').Replace('}', '｝').Replace('|', '｜');

    /// <summary>"3" 或 "3,4,5,6" 这样的整数；个数超过 most、有一个认不出就返回 null。</summary>
    internal static int[] Numbers(string value, int most)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 60) return null;
        string[] parts = value.Split(',', '，');
        if (parts.Length > most) return null;
        var numbers = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out numbers[i])) return null;
        return numbers;
    }

    private static Point? Pair(string value) => Numbers(value, 2) is { Length: 2 } n
        ? new Point(Math.Clamp(n[0], -4000, 4000), Math.Clamp(n[1], -4000, 4000)) : null;

    /// <summary>tips=提示，^ 换行。没写返回 null。</summary>
    public static string Tip(this NpcLayoutTag tag)
    {
        string text = tag.Get("tips");
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (text.Length > MaxTip) text = text[..MaxTip] + "…";
        return Wrap(text.Replace('^', '\n'));
    }

    /// <summary>一行最多 40 个汉字（字母数字算半个），最多 20 行：提示比屏幕宽就整个画不出来。</summary>
    private static string Wrap(string text)
    {
        var lines = new List<string>();
        foreach (var line in text.Split('\n'))
        {
            int start = 0, width = 0, space = -1;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == ' ') space = i;
                width += line[i] < 256 ? 1 : 2;
                if (width <= MaxTipWidth || i == start) continue;
                int cut = space > start && line[i] < 256 ? space + 1 : i;
                if (char.IsLowSurrogate(line[cut]) && cut - 1 > start) cut--;
                lines.Add(line[start..cut]);
                start = i = cut;
                i--;
                width = 0;
                space = -1;
            }
            lines.Add(line[start..]);
            if (lines.Count >= MaxTipLines) break;
        }
        return string.Join('\n', lines.Take(MaxTipLines));
    }

    /// <summary>item=物品编号。服务端发出来之前已经把名字换成编号。</summary>
    public static int ItemIndex(this NpcLayoutTag tag) => Math.Max(0, tag.GetInt("item"));

    /// <summary>服务端：把标签里的 item=物品名 换成编号，found 拿到每一个用到的编号。找不到的换成 0，一页最多 60 样。</summary>
    public static string ResolveItems(string line, Func<string, int> find, ICollection<int> found)
    {
        if (!NpcLayout.HasTag(line) || line.IndexOf("item", StringComparison.OrdinalIgnoreCase) < 0) return line;
        return NpcLayout.TagRegex.Replace(line, tag => ItemPart.Replace(tag.Value, part =>
        {
            string name = part.Groups["value"].Value.Trim();
            int index = name.Length == 0 ? 0 : find(name);
            if (index > 0 && !found.Contains(index))
            {
                if (found.Count >= MaxItems) index = 0;
                else found.Add(index);
            }
            return "item=" + index.ToString(CultureInfo.InvariantCulture);
        }));
    }

    // ---------- 窗口 ----------

    /// <summary>pos=center（或 居中）放屏幕正中；pos=x,y 从左上角算，负数从右边、下边往回算。算完总在屏幕里。没写或写错返回 null。</summary>
    public static Point? WindowPosition(this NpcLayoutTag tag, Size window, Size screen)
    {
        string value = tag.Get("pos")?.Trim();
        Point point;
        if (string.IsNullOrEmpty(value)) return null;
        if (value.Equals("center", StringComparison.OrdinalIgnoreCase) || value == "居中")
            point = new Point((screen.Width - window.Width) / 2, (screen.Height - window.Height) / 2);
        else if (Pair(value) is { } pair)
            point = new Point(pair.X < 0 ? screen.Width - window.Width + pair.X : pair.X, pair.Y < 0 ? screen.Height - window.Height + pair.Y : pair.Y);
        else return null;
        return Inside(point, window, screen);
    }

    public static Point Inside(Point point, Size window, Size screen) => new(
        Math.Clamp(point.X, 0, Math.Max(0, screen.Width - window.Width)),
        Math.Clamp(point.Y, 0, Math.Max(0, screen.Height - window.Height)));

    /// <summary>close=0 不要关闭按钮；close=x,y 放到别处（夹在面板里，按钮按 24×24 算）。返回 (要不要显示, 放哪里；null = 老地方)。</summary>
    public static (bool Shown, Point? At) CloseButton(this NpcLayoutTag tag, Size panel)
    {
        string value = tag.Get("close");
        if (!tag.GetBool("close", true)) return (false, null);
        return (true, Pair(value) is { } point ? Inside(point, new Size(24, 24), panel) : null);
    }

    // ---------- 动画 ----------

    public static int Frames(this NpcLayoutTag tag) => Math.Clamp(tag.GetInt("frames", 1), 1, MaxFrames);

    /// <summary>过了 elapsed 毫秒该放第几张（0 开始）。loop=0 一直放；放够 loop 遍停在最后一张。</summary>
    public static int FrameAt(this NpcLayoutTag tag, long elapsed)
    {
        int frames = tag.Frames();
        if (frames == 1 || elapsed <= 0) return 0;
        long step = elapsed / Math.Clamp(tag.GetInt("speed", 100), MinSpeed, MaxSpeed);
        int loop = Math.Max(0, tag.GetInt("loop"));
        return loop > 0 && step >= (long)loop * frames ? frames - 1 : (int)(step % frames);
    }

    /// <summary>往后数第 step 张：图库就是编号加 step；文件是把名字末尾的数字加上去，火01.png → 火02.png。名字不带数字的不会动。</summary>
    public static NpcImageRef Next(this NpcImageRef image, int step)
    {
        if (image == null || step <= 0) return image;
        if (!image.IsFile) return image.Index > int.MaxValue - step ? image : new NpcImageRef { Library = image.Library, Index = image.Index + step };
        var name = Regex.Match(image.File, @"^(.*?)(\d{1,6})(\.[^.\\]+)$");
        if (!name.Success) return image;
        string digits = name.Groups[2].Value;
        int number = int.Parse(digits, CultureInfo.InvariantCulture) + step;
        return new NpcImageRef { File = name.Groups[1].Value + number.ToString(CultureInfo.InvariantCulture).PadLeft(digits.Length, '0') + name.Groups[3].Value };
    }

    // ---------- 进度条 ----------

    /// <summary>写了 max 的图片是进度条：按 value/max 只画一部分。dir=right 从左往右长（默认），left / up / down 往那边长。</summary>
    public static bool IsBar(this NpcLayoutTag tag) => !string.IsNullOrWhiteSpace(tag.Get("max"));

    public static Rectangle BarPart(this NpcLayoutTag tag, Size size)
    {
        static long Read(string text) => long.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) ? n : 0;
        long max = Read(tag.Get("max")), value = Read(tag.Get("value"));
        double part = max <= 0 || value <= 0 ? 0 : value >= max ? 1 : (double)value / max;
        int width = (int)(size.Width * part), height = (int)(size.Height * part);
        return tag.Get("dir")?.Trim().ToLowerInvariant() switch
        {
            "left" => new Rectangle(size.Width - width, 0, width, size.Height),
            "up" => new Rectangle(0, size.Height - height, size.Width, height),
            "down" => new Rectangle(0, 0, size.Width, height),
            _ => new Rectangle(0, 0, width, size.Height)
        };
    }

    // ---------- 滚动区 ----------

    /// <summary>&lt;Layout|list=名字|x|y|width|height&gt; 是滚动区；别的标签写 in=名字 就放进去，坐标从滚动区左上角算。</summary>
    public static string ListName(this NpcLayoutTag tag) =>
        tag.Type == "LAYOUT" && tag.Get("list")?.Trim() is { Length: > 0 and <= 20 } name ? name : null;

    public static string InList(this NpcLayoutTag tag) =>
        tag.Type is "TEXT" or "IMG" or "BUTTON" or "LAYOUT" && tag.ListName() == null && !tag.GetBool("bg") && tag.Get("in")?.Trim() is { Length: > 0 } name ? name : null;

    /// <summary>滚动条上的滑块：从哪里开始、多长。内容不比框高时长度等于轨道。</summary>
    public static (int Start, int Length) Thumb(int track, int view, int content, int scroll)
    {
        if (track <= 0 || view <= 0 || content <= view) return (0, Math.Max(0, track));
        int length = Math.Clamp((int)((long)track * view / content), Math.Min(16, track), track);
        return ((int)((long)(track - length) * Math.Clamp(scroll, 0, content - view) / (content - view)), length);
    }
}
