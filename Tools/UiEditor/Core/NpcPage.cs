// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Text.RegularExpressions;

namespace UiEditor;

/// <summary>脚本里一段说话内容：[@页面] 下面的 #SAY 或 #ELSESAY。First 是第一行，Count 是行数。</summary>
public sealed record NpcSay(string Page, bool Else, int First, int Count)
{
    public override string ToString() => Page + (Else ? "（条件不满足时）" : "");
}

/// <summary>说话内容里的一个排版标签，记着它在哪一行、从第几个字开始。</summary>
public sealed record NpcElement(int Line, int Start, string Raw, NpcLayoutTag Tag)
{
    public string Type => Tag.Type;
    public string Key => $"{Line}/{Start}";
    public bool IsWindow => Type == "PANEL" || Type == "IMG" && Tag.GetBool("bg");
    public bool IsList => Tag.ListName() != null;
}

public enum NpcField { Text, Number, Flag, Image, Page, Item, Colour, Choice }

public sealed record NpcProperty(string Key, string Label, NpcField Kind, string Hint = "");

/// <summary>NPC 对话框排版标签的读和改。只换标签里的那一个属性，同一行别的字一个都不动。</summary>
public static class NpcPage
{
    public static readonly Regex Colon = new(@"<(?:ProgressBar|Countdown|InputText|InputNum|UserItem|Monster|ItemBox):", RegexOptions.IgnoreCase);

    public static List<NpcSay> Says(IReadOnlyList<string> lines)
    {
        var found = new List<NpcSay>();
        string page = "";
        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i].Trim();
            if (PageActions.IsHeader(lines[i])) page = line[1..^1];
            if (page.Length == 0 || !line.Equals("#SAY", StringComparison.OrdinalIgnoreCase) && !line.Equals("#ELSESAY", StringComparison.OrdinalIgnoreCase)) continue;
            int end = i + 1;
            while (end < lines.Count && !lines[end].TrimStart().StartsWith('#') && !PageActions.IsHeader(lines[end])) end++;
            while (end > i + 1 && lines[end - 1].Trim().Length == 0) end--;
            found.Add(new NpcSay(page, line.Length > 4, i + 1, end - i - 1));
        }
        return found;
    }

    public static List<NpcElement> Elements(IReadOnlyList<string> lines, NpcSay say)
    {
        var found = new List<NpcElement>();
        for (int i = say.First; i < say.First + say.Count; i++)
            if (!lines[i].TrimStart().StartsWith(';'))
                foreach (Match match in NpcLayout.TagRegex.Matches(lines[i]))
                    found.Add(new NpcElement(i, match.Index, match.Value, NpcLayout.ParseTag(match)));
        return found;
    }

    /// <summary>标签以外的普通文字，照引擎的规矩一行一行排。</summary>
    public static List<string> PlainLines(IReadOnlyList<string> lines, NpcSay say) =>
        lines.Skip(say.First).Take(say.Count).Where(l => !l.TrimStart().StartsWith(';'))
            .Select(l => (Had: NpcLayout.HasTag(l) || NpcAdvancedLayout.HasWidgets(l), Text: NpcAdvancedLayout.ExtractWidgets(NpcLayout.Extract(l, []), [])))
            .Where(l => !l.Had || !string.IsNullOrWhiteSpace(l.Text)).Select(l => l.Text).ToList();

    /// <summary>属性值里放不下 | 和尖括号，换成样子差不多的；<$变量> 原样留着。</summary>
    public static string Clean(string value) =>
        Regex.Replace(value.Replace("\r\n", "^").Replace('\n', '^'), @"<\$[^<>|]*>|[<>|]", m => m.Value switch { "<" => "＜", ">" => "＞", "|" => "｜", var variable => variable });

    /// <summary>改一个标签的几个属性；值是空的就去掉这个属性。返回改好的标签文字。</summary>
    public static string With(string raw, params (string Key, string Value)[] changes)
    {
        int bar = raw.IndexOf('|');
        var parts = raw[(bar + 1)..^1].Split('|').ToList();
        foreach (var (key, value) in changes)
        {
            int at = parts.FindLastIndex(p => p.IndexOf('=') is > 0 and var eq && p[..eq].Trim().Equals(key, StringComparison.OrdinalIgnoreCase));
            string clean = Clean(value);
            if (clean.Length == 0) { if (at >= 0) parts.RemoveAt(at); }
            else if (at >= 0) parts[at] = parts[at][..(parts[at].IndexOf('=') + 1)] + clean;
            else parts.Add(key + "=" + clean);
        }
        return raw[..(bar + 1)] + string.Join('|', parts) + ">";
    }

    public static void Change(ScriptDocument document, NpcElement element, params (string Key, string Value)[] changes) => Replace(document, element, With(element.Raw, changes));

    public static void Replace(ScriptDocument document, NpcElement element, string text)
    {
        string line = document.Lines[element.Line];
        if (string.CompareOrdinal(line, element.Start, element.Raw, 0, element.Raw.Length) != 0) throw new PatchConverter.UserException("脚本刚刚变过，请再点一次");
        line = line[..element.Start] + text + line[(element.Start + element.Raw.Length)..];
        if (text.Length == 0 && line.Trim().Length == 0) document.Lines.RemoveAt(element.Line);
        else document.Lines[element.Line] = line;
    }

    /// <summary>加在这一段最后，单独一行。返回新标签在哪一行。</summary>
    public static int Add(ScriptDocument document, NpcSay say, string tag)
    {
        document.Lines.Insert(say.First + say.Count, tag);
        return say.First + say.Count;
    }

    // ---------------- 在哪里、多大 ----------------

    public static Size WindowSize(IEnumerable<NpcElement> elements, Func<string, Size> image) => OwnWindow(elements, image) ?? new Size(440, 226);

    /// <summary>自己画的窗口有多大；还是老对话框（没写，或者底图找不到）返回 null，这时引擎会在左上角写 NPC 名字。</summary>
    public static Size? OwnWindow(IEnumerable<NpcElement> elements, Func<string, Size> image)
    {
        Size? size = null;
        foreach (var tag in elements.Where(e => e.IsWindow).Select(e => e.Tag))
        {
            var natural = tag.Type == "PANEL" ? new Size(440, 220) : image(tag.Get("img") ?? "");
            int width = tag.GetInt("width", natural.Width), height = tag.GetInt("height", natural.Height);
            if (width <= 0 || height <= 0) continue;
            size = new Size(Math.Clamp(width, NpcLayout.MinPanelWidth, NpcLayout.MaxPanelWidth), Math.Clamp(height, NpcLayout.MinPanelHeight, NpcLayout.MaxPanelHeight));
        }
        return size;
    }

    /// <summary>标签自己写的坐标。在滚动区里的从滚动区算起。</summary>
    public static Point Place(NpcElement element) => element.IsWindow ? Point.Empty : new Point(element.Tag.GetInt("x"), element.Tag.GetInt("y"));

    public static NpcElement? ListOf(NpcElement element, IEnumerable<NpcElement> all) =>
        element.Tag.InList() is { } name ? all.FirstOrDefault(e => string.Equals(e.Tag.ListName(), name, StringComparison.OrdinalIgnoreCase)) : null;

    // ---------------- 能放什么 ----------------

    public static readonly (string Name, string Tag)[] Palette =
    [
        ("窗口大小", "<Panel|width=560|height=400|pos=center|move=1>"), ("文字", "<Text|x=30|y=50|color=255|text=新的文字>"),
        ("按钮", "<Button|x=30|y=80|width=90|text=按钮|link=@Main>"), ("图片", "<Img|x=30|y=120|img=Prguse/0>"),
        ("物品图标", "<Img|x=30|y=160|item=木剑>"), ("动画", "<Img|x=80|y=160|img=Magic/0|frames=10|speed=100|blend=1>"),
        ("进度条", "<Img|x=30|y=200|img=条.png|value=<$LEVEL>|max=100>"), ("拉伸的框", "<Img|x=30|y=230|img=木框.png|grid=16|width=200|height=80>"),
        ("滚动区", "<Layout|list=列表|x=30|y=120|width=240|height=160>"), ("点击区", "<Layout|x=30|y=30|width=80|height=30|link=@Main>")
    ];

    private static readonly NpcProperty X = new("x", "左", NpcField.Number), Y = new("y", "上", NpcField.Number), Width = new("width", "宽", NpcField.Number), Height = new("height", "高", NpcField.Number),
        Link = new("link", "点了去", NpcField.Page), Tips = new("tips", "鼠标提示", NpcField.Text, "^ 换行"), Item = new("item", "指着看物品", NpcField.Item, "物品名或编号"),
        In = new("in", "放进滚动区", NpcField.Text, "滚动区的名字"), Colour = new("color", "颜色", NpcField.Colour, "0-255 或 #RRGGBB"), Size = new("size", "字号", NpcField.Number);

    private static readonly NpcProperty[] Window =
    [
        new("pos", "开在哪里", NpcField.Text, "center 正中，或 x,y"), new("move", "能拖动", NpcField.Flag), new("close", "关闭按钮", NpcField.Text, "0 不要，或 x,y")
    ];

    public static NpcProperty[] Properties(NpcElement element) => element switch
    {
        { Type: "PANEL" } => [Width, Height, .. Window, new("color", "底色", NpcField.Colour), new("bcolor", "边框颜色", NpcField.Colour)],
        { IsWindow: true } => [new("img", "底图", NpcField.Image), Width, Height, new("grid", "九宫格的边", NpcField.Text, "一个数或 左,上,右,下"), .. Window],
        { Type: "TEXT" } => [new("text", "文字", NpcField.Text), X, Y, Width, Colour, Size, new("bold", "加粗", NpcField.Flag), Link, Tips, Item, In],
        { Type: "BUTTON" } => [new("text", "文字", NpcField.Text), X, Y, Width, Height, new("nimg", "平时的图", NpcField.Image), new("mimg", "指上去的图", NpcField.Image), new("pimg", "按下的图", NpcField.Image),
            new("grid", "九宫格的边", NpcField.Text, "一个数或 左,上,右,下"), Colour, Size, Link, Tips, Item, In],
        { IsList: true } => [new("list", "名字", NpcField.Text), X, Y, Width, Height, new("bar", "右边的滑块", NpcField.Text, "0 不要")],
        { Type: "LAYOUT" } => [X, Y, Width, Height, Link, Tips, Item, In],
        _ => [new("img", "图片", NpcField.Image), new("item", "物品", NpcField.Item, "不写图片时画这样物品的图标"), X, Y, Link, Tips, In,
            new("frames", "动画：一共几张", NpcField.Number), new("speed", "动画：几毫秒一张", NpcField.Number), new("loop", "动画：放几遍", NpcField.Number, "0 一直放"),
            new("offset", "按图自带的位置", NpcField.Flag), new("blend", "发光（黑底变透明）", NpcField.Flag),
            new("value", "进度条：现在", NpcField.Text), new("max", "进度条：满了是", NpcField.Text), new("dir", "进度条：往哪边长", NpcField.Text, "right left up down"),
            new("grid", "九宫格的边", NpcField.Text, "一个数或 左,上,右,下"), Width, Height]
    };

    public static string NameOf(NpcElement element)
    {
        var tag = element.Tag;
        return element switch
        {
            { Type: "PANEL" } => "窗口", { IsWindow: true } => "窗口底图", { IsList: true } => "滚动区 " + tag.ListName(), { Type: "LAYOUT" } => "点击区",
            { Type: "TEXT" } => "文字 " + tag.Get("text"), { Type: "BUTTON" } => "按钮 " + tag.Get("text"),
            _ => (tag.Frames() > 1 ? "动画 " : tag.IsBar() ? "进度条 " : tag.Get("grid") != null ? "框 " : tag.Get("img") == null ? "物品 " + tag.Get("item") : "图片 ") + tag.Get("img")
        };
    }

    /// <summary>容易写错的地方。</summary>
    public static List<string> Problems(IReadOnlyList<string> lines, NpcSay say, Func<string, bool> imageExists)
    {
        var elements = Elements(lines, say);
        var found = new List<string>();
        void Say(NpcElement element, string what) => found.Add($"第 {element.Line + 1} 行 {NameOf(element).Trim()}：{what}");
        foreach (var element in elements)
        {
            var tag = element.Tag;
            if (tag.Get("in") is { Length: > 0 } name && ListOf(element, elements) == null) Say(element, $"没有叫「{name}」的滚动区，会直接放在窗口上");
            foreach (string key in new[] { "img", "nimg", "mimg", "pimg" })
                if (tag.Get(key) is { Length: > 0 } image && !image.Contains("<$"))
                {
                    if (NpcImageRef.Parse(image) == null) Say(element, $"图片 {image} 写法不对，要写 图库/编号 或 文件名.png");
                    else if (!imageExists(image)) Say(element, $"找不到图片 {image}");
                }
            if (tag.Get("grid") is { Length: > 0 } grid && NpcGrid.Parse(grid) == null) Say(element, "九宫格的边要写一个数，或者 左,上,右,下 四个数");
            if (element.IsWindow && tag.Get("pos") is { Length: > 0 } pos && tag.WindowPosition(new Size(200, 100), new Size(1024, 768)) == null) Say(element, $"开在哪里写的 {pos} 认不出，会放在左上角");
            if (element.IsWindow && tag.Get("close") == "0" && !lines.Skip(say.First).Take(say.Count).Any(l => l.Contains("@exit", StringComparison.OrdinalIgnoreCase))) Say(element, "没有关闭按钮，也没有去 @exit 的按钮，玩家只能按 Esc 或走开");
            if (tag.IsBar() && string.IsNullOrWhiteSpace(tag.Get("value"))) Say(element, "进度条没写 value，会是空的");
        }
        foreach (var many in elements.Where(e => e.IsList).GroupBy(e => e.Tag.ListName(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)) Say(many.Last(), "滚动区的名字重复了，只有第一个有用");
        if (elements.Count(e => e.IsList) > NpcLayoutExtras.MaxLists) found.Add($"一页最多 {NpcLayoutExtras.MaxLists} 个滚动区，后面的不会出来");
        return found;
    }
}
