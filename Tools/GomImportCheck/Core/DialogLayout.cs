using System.Globalization;
using System.Text.RegularExpressions;

namespace GomImportCheck;

/// <summary>OPENMERCHANTBIGDLG 打开的大对话框。</summary>
/// <param name="Index">图片编号，-1 是认不出（写的是变量）。</param>
/// <param name="Width">九宫格拉伸到多大，0 是没写。</param>
/// <param name="Place">开在屏幕哪里，引擎的写法；空的是左上角。</param>
/// <param name="Close">关闭按钮，引擎的写法：0 不要，x,y 放到别处，空的是老地方。</param>
/// <param name="Panel">ADDDLG 挂在屏幕上的面板：字从底图的哪里开始。空的是普通的大对话框。</param>
public sealed record BigWindow(string Library, int Index, int Width, int Height, int Line, string Text, string Place = "", bool Move = false, string Close = "", (int X, int Y)? Panel = null);

/// <summary>窗口排版里转不过来，或者转了但少了东西的一处。</summary>
public sealed record WindowGap(string What, string File, string Page, int Line, string Text, string Note);

/// <summary>
/// 把 GOM 对话框的一页按坐标摆好，换成引擎的排版标签。
/// GOM 边读边排：普通文字从左上角开始一个接一个往右放，\ 换行；图片的坐标是在当前位置上微调，前面加 &amp; 的是从对话框左上角算。
/// 文字起点和行高，说明书没写，用的是公开的老客户端源码（FState.pas 的 DMerchantDlgDirectPaint）里的数：30,20，每行 16。
/// </summary>
internal sealed partial class DialogLayout(DialogPictures pictures, GomDatabase database, DialogLayout.Metrics metrics, BigWindow? window,
    Func<string, string> resolve, Func<string, string> tokens, Func<string, int, string> link, string file, string page, IReadOnlySet<string>? scrolls = null)
{
    /// <summary>GOM 的文字从哪里开始、一行多高，加上 M2 里“NPC 对话框文字坐标微调”。</summary>
    internal sealed record Metrics(int X = 30, int Y = 20, int Line = 16, int ShiftX = 0, int ShiftY = 0);

    /// <summary>引擎普通对话框的文字从 34 开始，GOM 从 20 开始，差的往下挪。大对话框两边都从图的左上角算，不用挪。</summary>
    private const int PlainShift = 14;
    private const int PlainWidth = 440, PlainHeight = 226, MostWidth = 1024, MostHeight = 768;
    private readonly int _down = window == null ? PlainShift : 0;

    public sealed record Report(string Name, Outcome Outcome, int Line, string Before, string After, string Note, bool Confirm);
    public List<Report> Reports { get; } = [];
    public List<WindowGap> Gaps { get; } = [];
    private int _right, _bottom;
    /// <summary>东西最多摆到右边、下边多少。</summary>
    public (int Right, int Bottom) Reach { get => (_right, _bottom); set => (_right, _bottom) = value; }

    // ---------- 一段话 ----------

    private List<string> _output = [];
    private int _x, _y, _line;
    private bool _centre, _guess;
    private readonly List<Run> _runs = [];
    private readonly Dictionary<string, Box> _boxes = new(StringComparer.OrdinalIgnoreCase);

    private sealed record Run(string Text, Style Style, string? Page, string Tip = "");
    private sealed record Style(string? Colour = null, int Points = 0, bool Bold = false);
    private sealed class Box { public int X, Y, Width, Height, FlowX, FlowY, Gap; public bool List, Across; public int Overflow; public string Scroll = ""; public Box? Inside; }

    /// <summary>放不下、要能滚动的列表。先量一遍，再排的时候才知道。</summary>
    public HashSet<string> Full { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>引擎一页最多几个滚动区。</summary>
    private readonly HashSet<string> _scrolls = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>现在放的东西在哪个滚动区里。</summary>
    private Box? _inside;
    /// <summary>这一页有没有关掉窗口的按钮。</summary>
    private bool _exit;
    private bool _named;
    public const string NameGap = "左上角写着 NPC 的名字";

    /// <summary>几段 #SAY 接着往下排。</summary>
    public List<string> Say(IReadOnlyList<(int Line, string Text)> lines)
    {
        _output = [];
        foreach (var (line, text) in Statements(lines)) { _line = line; Read(text); }
        Flush();
        return _output;
    }

    /// <summary>排到哪里了，连同每个容器里排到哪里。同一个 #IF 的两边从同一个地方开始，排完接着靠下的那边往下排。</summary>
    public sealed record Mark(int X, int Y, bool Centre, bool Guess, Dictionary<string, (int X, int Y)> Boxes)
    {
        public Mark Lower(Mark other)
        {
            var boxes = new Dictionary<string, (int X, int Y)>(Boxes, StringComparer.OrdinalIgnoreCase);
            foreach (var (name, at) in other.Boxes)
                if (!boxes.TryGetValue(name, out var mine) || (at.Y, at.X).CompareTo((mine.Y, mine.X)) > 0) boxes[name] = at;
            return ((other.Y, other.X).CompareTo((Y, X)) > 0 ? other : this) with { Guess = Guess || other.Guess, Boxes = boxes };
        }
    }

    public Mark Here
    {
        get => new(_x, _y, _centre, _guess, _boxes.ToDictionary(b => b.Key, b => (b.Value.FlowX, b.Value.FlowY), StringComparer.OrdinalIgnoreCase));
        set
        {
            (_x, _y, _centre, _guess) = (value.X, value.Y, value.Centre, value.Guess);
            foreach (var (name, box) in _boxes)
                if (value.Boxes.TryGetValue(name, out var at)) (box.FlowX, box.FlowY) = at;
        }
    }

    private int Left => window?.Panel?.X ?? metrics.X + metrics.ShiftX;
    public void Start() => (_x, _y) = (Left, window?.Panel?.Y ?? metrics.Y + metrics.ShiftY);

    /// <summary>一个标签可以分几行写，先接起来。</summary>
    private static IEnumerable<(int Line, string Text)> Statements(IReadOnlyList<(int Line, string Text)> lines)
    {
        for (int i = 0; i < lines.Count; i++)
        {
            var (line, text) = lines[i];
            while (Open(text) && i + 1 < lines.Count && text.Length < 4000) text += lines[++i].Text;
            yield return (line, text);
        }

        static bool Open(string text)
        {
            int depth = 0;
            foreach (char c in text) depth = c == '<' ? depth + 1 : c == '>' && depth > 0 ? depth - 1 : depth;
            return depth > 0 && Regex.IsMatch(text, @"<&?(MTEXT|TEXT|IMG|IMGEX|PLAYIMG|LISTVIEW|LAYOUT|INPUT\w+|PROGRESSBAR):[^<>]*$", RegexOptions.IgnoreCase);
        }
    }

    private static readonly Regex Inline = new(@"\G\{([^{}|/]*)/(?:F|S)COLOR\s*=\s*([^{}/;,]+)[^{}]*\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Auto = new(@"\G\{([^{}|]*)/AUTOCOLOR\s*=\s*([^{}/;,]+)[^{}]*\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Bar = new(@"\G\{([^{}|]+)\|(\d{1,3}|[#$][0-9A-Fa-f]{6})(?::[^{}|]*)*\}", RegexOptions.Compiled);
    private static readonly Regex Wrapped = new(@"\G\{(<(?!\$)(?:<\$[^<>]*>|[^<>])*>)[|/]([^{}]*)\}", RegexOptions.Compiled);

    private static readonly Regex Unfinished = new($@"\G<(?:&|(?:{Names})\s*:)[^<>\\]*", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private void Read(string text)
    {
        var plain = new System.Text.StringBuilder();
        for (int i = 0; i < text.Length;)
        {
            char c = text[i];
            if (c == '\\') { Put(); NewLine(); i++; continue; }
            if (c == '{')
            {
                if (Wrapped.Match(text, i) is { Success: true } wrapped) { Put(); Tag(wrapped.Groups[1].Value[1..^1], Colour(Regex.Replace(wrapped.Groups[2].Value, @"^[A-Za-z]+=|[,:;].*$", ""))); i += wrapped.Length; continue; }
                Match inline = Inline.Match(text, i), auto = Auto.Match(text, i), bar = Bar.Match(text, i);
                var found = inline.Success ? inline : auto.Success ? auto : bar;
                if (found.Success)
                {
                    Put();
                    if (auto.Success && !inline.Success) Lose("文字自动变色", found.Value, "文字留着，固定用第一个颜色");
                    Write(found.Groups[1].Value, new(Colour(found.Groups[2].Value)), null);
                    i += found.Length;
                    continue;
                }
            }
            if (c == '<')
            {
                int end = Close(text, i);
                if (end > i)
                {
                    string body = text[(i + 1)..end];
                    if (body.StartsWith('$')) { plain.Append(text, i, end - i + 1); i = end + 1; continue; }
                    Put();
                    Tag(body, null);
                    i = end + 1;
                    continue;
                }
                if (Unfinished.Match(text, i) is { Success: true } open) Lose("标签没写完", open.Value.Trim(), "少了收尾的 >，现在原样显示成一串字。照 GOM 的写法补上再转");
            }
            plain.Append(c);
            i++;
        }
        Put();

        void Put() { if (plain.Length > 0) Write(plain.ToString(), new(), null); plain.Clear(); }
    }

    /// <summary>和 text[start] 的 &lt; 配对的 &gt;，里面可以有 &lt;$变量&gt;。</summary>
    private static int Close(string text, int start)
    {
        for (int i = start + 1, depth = 1; i < text.Length; i++)
        {
            if (text[i] == '<') { if (i + 1 < text.Length && text[i + 1] == '$') depth++; else return -1; }
            else if (text[i] == '>' && --depth == 0) return i;
        }
        return -1;
    }

    // ---------- 普通文字 ----------

    private void Write(string text, Style style, string? to, string tip = "")
    {
        if (text.Length == 0) return;
        if (_runs.Count > 0 && _runs[^1] is { } last && last.Style == style && last.Page == to && to == null && tip.Length + last.Tip.Length == 0) _runs[^1] = last with { Text = last.Text + text };
        else _runs.Add(new(text, style, to, tip));
    }

    private void NewLine()
    {
        Flush();
        _x = Left;
        _y += metrics.Line;
        _guess = false;
    }

    /// <summary>把攒着的文字写出来，位置往右走。</summary>
    private void Flush()
    {
        if (_runs.Count == 0) return;
        int width = _runs.Sum(r => Width(r.Text, r.Style.Points)), x = _x;
        if (_centre) x = Math.Max(0, (WindowWidth - width) / 2);
        var runs = _runs.ToList();
        _runs.Clear();
        foreach (var run in runs)
        {
            Text(x, _y, run.Text, run.Style, run.Page, run.Tip);
            x += Width(run.Text, run.Style.Points);
            if (_guess && run != runs[^1]) Loose(run.Text);
            _guess |= run.Text.Contains("<$");
        }
        _x = x;
    }

    /// <summary>变量显示出来有多长，现在不知道，它后面的东西只能估一个位置。</summary>
    private void Loose(string text) => Reports.Add(new("变量后面的位置", Outcome.Auto, _line, text, "（字照放，位置是估的）", "变量显示出来多长现在不知道，按 6 个字母估的，它后面的字可能要左右挪一点", true));

    /// <summary>宋体 9 号字：汉字 12 点宽，字母数字 6 点。</summary>
    private static int Width(string text, int points = 0)
    {
        text = Regex.Replace(text, @"<\$[^<>]*>", "aaaaaa");
        int half = text.Sum(c => c <= 0xFF ? 1 : 2);
        return points <= 0 ? half * 6 : half * Pixels(points) / 2;
    }
    private static int Pixels(int points) => (int)Math.Round(points * 4 / 3.0);
    private int WindowWidth => window == null ? PlainWidth : window.Width > 0 ? window.Width : _known?.Width ?? PlainWidth;
    private int WindowHeight => window == null ? PlainHeight : window.Height > 0 ? window.Height : _known?.Height ?? PlainHeight;

    /// <summary>
    /// 一段字。前面的空格换成坐标：两边的字体不同，空格宽度不一样，靠空格对齐会歪。
    /// 中间连着三个以上空格的，也拆成两段各放各的。
    /// </summary>
    private void Text(Spot x, Spot y, string text, Style style, string? to, string tip = "")
    {
        int at = 0;
        foreach (Match part in to != null ? Regex.Matches(text.TrimEnd(' ', '\u3000'), @".+") : Regex.Matches(text, @"(?:[^ \u3000]|[ \u3000]{1,2}(?=[^ \u3000]))+"))
        {
            string word = part.Value.TrimStart(' ', '\u3000');
            if (word.Length == 0) continue;
            at = Width(text[..(part.Index + part.Length - word.Length)], style.Points);
            string shown = tokens(Safe(word));
            int width = Width(word, style.Points), height = style.Points > 0 ? Pixels(style.Points) + 2 : 14;
            Add(x.Plus(at), y, width, height, $"<Text{At(x.Plus(at), y)}{Look(style)}{(to != null ? "|underline=1" : "")}{tip}|text={shown}{(to != null ? "|link=" + to : "")}>");
        }
    }

    private static string Look(Style style) => (style.Colour != null ? "|color=" + style.Colour : "") + (style.Points > 0 ? "|size=" + Pixels(style.Points) : "") + (style.Bold ? "|bold=1" : "");

    /// <summary>| 和尖括号在引擎的标签里有别的意思，换成全角。</summary>
    private static string Safe(string text)
    {
        var kept = new List<string>();
        text = Regex.Replace(text, @"<\$[^<>]*>", m => { kept.Add(m.Value); return "\u0001"; });
        text = text.Replace('|', '｜').Replace('<', '＜').Replace('>', '＞');
        int next = 0;
        return Regex.Replace(text, "\u0001", _ => kept[next++]);
    }

    /// <summary>色号照用，引擎的调色板和 GOM 是同一份。$BBGGRR 换成 #RRGGBB。</summary>
    private static string? Colour(string? text)
    {
        text = text?.Trim() ?? "";
        if (Regex.IsMatch(text, @"^\d{1,3}$")) return int.Parse(text, CultureInfo.InvariantCulture) <= 255 ? text : null;
        if (Regex.Match(text, @"^\$([0-9A-Fa-f]{2})([0-9A-Fa-f]{2})([0-9A-Fa-f]{2})$") is { Success: true } m) return $"#{m.Groups[3].Value}{m.Groups[2].Value}{m.Groups[1].Value}";
        return Regex.IsMatch(text, "^#[0-9A-Fa-f]{6}$") ? text : null;
    }

    // ---------- 坐标 ----------

    /// <summary>一个坐标。写的是变量、又不用加别的数时，原样交给引擎去换。</summary>
    private readonly record struct Spot(int Value, string? Variable = null)
    {
        public static implicit operator Spot(int value) => new(value);
        public Spot Plus(int more) => Variable == null ? new(Value + more) : more == 0 ? this : new(Value, Variable) { More = More + more };
        public int More { get; init; }
        public int Number => Value + More;
    }

    private string At(Spot x, Spot y) => _inside is { } area ? $"|in={area.Scroll}|x={One(x.Plus(-area.X))}|y={One(y.Plus(-area.Y))}" : $"|x={One(x)}|y={One(y.Plus(_down))}";
    private string One(Spot spot)
    {
        if (spot.Variable == null) return spot.Value.ToString(CultureInfo.InvariantCulture);
        if (spot.More != 0) Lose("坐标写的是变量", spot.Variable, $"引擎的坐标不能写算式，差 {spot.More} 点，要自己在脚本里先加好");
        return tokens(spot.Variable);
    }

    private void Add(Spot x, Spot y, int width, int height, string tag)
    {
        _output.Add(tag);
        _exit |= tag.Contains("|link=@exit>", StringComparison.OrdinalIgnoreCase);
        if (_inside != null) return;
        // 引擎在大窗口的左上角写 NPC 的名字，有字放在那里会叠在一起
        if (window is { Panel: null } && !_named && tag.StartsWith("<Text|") && x.Number < 105 && x.Number + width > 35 && y.Number < 25 && y.Number + height > 5)
        {
            _named = true;
            Lose(NameGap, tag, "引擎会在大窗口的左上角写 NPC 的名字（大约 35,5 到 105,25），和这里的字叠在一起。位置没有动，挪了就和底图对不上，进游戏看一眼，嫌乱就把这几个字往右或往下挪");
        }
        _right = Math.Max(_right, x.Number + width);
        _bottom = Math.Max(_bottom, y.Number + _down + height);
        if (x.Number + width > MostWidth || y.Number + _down + height > MostHeight) Lose("摆到窗口外面去了", tag, $"引擎的对话框最大 {MostWidth}×{MostHeight}，超出的看不到");
    }

    private void Lose(string what, string text, string note) => Gaps.Add(new(what, file, page, _line, text, note));

    // ---------- 底图 ----------

    private (int Width, int Height)? _known;

    /// <summary>先登记底图，居中一类的坐标要用它的大小。</summary>
    public void Open()
    {
        if (window is { Index: >= 0 }) _known = pictures.Use(window.Library, window.Index, window.Panel == null ? "大对话框底图" : "面板底图", file, page, window.Line);
    }

    /// <summary>
    /// 窗口的底：有图用图；没图先用引擎自己画的框，按里面的东西定大小，图放进去以后自动换成图。
    /// 普通对话框不用底，装不下时才换成大一点的框。
    /// </summary>
    public List<string> Frame()
    {
        // 面板多半就是一个小图标，图没导出来时按里面的东西给个小框
        if (window is { Panel: not null, Width: 0 })
        {
            var (library, index, size) = (window.Library, window.Index, $"<Panel|width={Math.Clamp(_right + 6, 40, MostWidth)}|height={Math.Clamp(_bottom + 6, 24, MostHeight)}>");
            string back = index < 0 ? "" : $"<Img|bg=1|img={DialogPictures.Reference(library, index.ToString(CultureInfo.InvariantCulture))}>";
            return back.Length == 0 ? [] : _known != null ? [back] : [size, back];
        }
        int width = Math.Clamp(Math.Max(window == null ? PlainWidth : 300, _right + 20), 200, MostWidth), height = Math.Clamp(Math.Max(window == null ? PlainHeight : 200, _bottom + 20), 100, MostHeight);
        if (window == null) return _right <= PlainWidth && _bottom <= PlainHeight - 30 ? [] : [$"<Panel|width={width}|height={height}>"];
        string picture = window.Index < 0 ? "" : $"<Img|bg=1|img={DialogPictures.Reference(window.Library, window.Index.ToString(CultureInfo.InvariantCulture))}>";
        string close = window.Close;
        if (close == "0" && !_exit)
        {
            close = "";
            Lose("关闭按钮", window.Text, "原来的窗口不要关闭按钮，可这一页没有关掉窗口的按钮（@exit），先留着右上角的，免得关不掉");
        }
        string more = (window.Place.Length > 0 ? "|pos=" + window.Place : "") + (window.Move ? "|move=1" : "") + (close.Length > 0 ? "|close=" + close : "");
        if (window.Width > 0)
        {
            // 九宫格：说明书没写四边留多少，按图的三分之一算
            (width, height) = (Math.Clamp(window.Width, 200, MostWidth), Math.Clamp(window.Height, 100, MostHeight));
            if (_known is not { } small) return picture.Length == 0 ? [$"<Panel|width={width}|height={height}{more}>"] : [$"<Panel|width={width}|height={height}{more}>", $"{picture[..^1]}|grid=8|width={width}|height={height}{more}>"];
            return [$"{picture[..^1]}|grid={small.Width / 3},{small.Height / 3},{small.Width / 3},{small.Height / 3}|width={width}|height={height}{more}>"];
        }
        if (picture.Length > 0) picture = $"{picture[..^1]}{more}>";
        return _known != null ? [picture] : picture.Length == 0 ? [$"<Panel|width={width}|height={height}{more}>"] : [$"<Panel|width={width}|height={height}{more}>", picture];
    }
}
