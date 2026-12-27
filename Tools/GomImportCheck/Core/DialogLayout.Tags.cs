using System.Globalization;
using System.Text.RegularExpressions;

namespace GomImportCheck;

/// <summary>尖括号里的东西：文字按钮、图片、输入框、容器……</summary>
internal sealed partial class DialogLayout
{
    public const string Names = "TEXT|IMG|IMGEX|PLAYIMG|PLAYIMGEX|LAYOUT|LISTVIEW|MTEXT|NEWLINE|ITEMSHOW|USERITEM|ITEMBOX|INPUTTEXT|INPUTNUM|COUNTDOWN|PROGRESSBAR|MONSTER|LOOKS|DNITEMS|STATEITEM|NEWOPUI|IMGNUM|IMGCOUNTDOWN";
    private static readonly Regex Known = new($"^&?(?:{Names}):|^NEWLINE$", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);
    private static readonly Regex Shaped = new(@"^&[A-Za-z]+:|^[A-Za-z]{3,}:-?\d+:-?\d+", RegexOptions.Compiled);
    /// <summary>一页里有这些标签，或者文字按钮带着提示，就要按坐标排。只有文字和文字按钮的页，引擎自己会排，不动。</summary>
    public static readonly Regex Needed = new($@"<&?(?:{Names})\s*:|<(?!\$)(?:<\$[^<>]*>|[^<>|/])*\|(?:<\$[^<>]*>|[^<>])*/~?@", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    /// <summary>引擎身上的格子号，按 GOM 的位置号排。</summary>
    private static readonly int[] Slots = [1, 0, 3, 4, 2, 6, 5, 8, 7, 9, 10, 11, 12];
    /// <summary>GOM 自带的“必备补丁”，物品框的底图在里面。</summary>
    private const string BasePatch = "NewopUI";

    private bool _failed;
    private readonly List<string> _notes = [];

    private void Tag(string body, string? colour)
    {
        if (body is "C" or "c") { Flush(); _centre = true; return; }
        if (body is "/C" or "/c") { Flush(); _centre = false; return; }
        if (!Known.IsMatch(body) && !Shaped.IsMatch(body)) { Link(body, colour); return; }

        Flush();
        int from = _output.Count, gaps = Gaps.Count;
        _failed = false;
        _notes.Clear();
        var head = Regex.Match(body, @"^(&?)([A-Za-z]+):?(.*)$", RegexOptions.Singleline);
        string name = head.Groups[2].Value.ToUpperInvariant();
        Element(name, head.Groups[1].Length > 0, head.Groups[3].Value, colour, $"<{body}>");
        _inside = null;
        _notes.AddRange(Gaps.Skip(gaps).Select(g => $"{g.What}：{g.Note}"));
        Reports.Add(new($"<{head.Groups[2].Value}:>", _failed ? Outcome.No : name == "ITEMBOX" ? Outcome.Ok : Outcome.Auto, _line, $"<{body}>", string.Join(" ", _output.Skip(from)),
            _notes.Count > 0 ? string.Join("；", _notes.Distinct()) : "换成引擎的排版标签，坐标已经换算", _notes.Count > 0));
    }

    // ---------- <文字/@页面> ----------

    private void Link(string body, string? colour)
    {
        var parts = Regex.Match(body, @"^(.*?)/(~?@(?:<\$[^<>]*>|[^<>/])*)(?:/(.*))?$", RegexOptions.Singleline);
        string text = parts.Success ? parts.Groups[1].Value : body, style = parts.Groups[3].Value;
        string? to = parts.Success ? link(parts.Groups[2].Value, _line) : null;
        if (to != null) Moving(to, $"<{body}>");
        if (!parts.Success && Regex.Match(body, @"^(.*?)/((?:F|S|AUTO)COLOR\s*=.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline) is { Success: true } plain) (text, style) = (plain.Groups[1].Value, plain.Groups[2].Value);
        else if (!parts.Success && !text.Contains('{')) Lose("文字里的尖括号", $"<{body}>", "没有写去哪一页，也不是认得的标签，< 和 > 去掉了，字留着。GOM 多半也不显示它们，想显示就写成全角的＜＞");
        text = Regex.Replace(text, @"\{([A-Za-z]+\s*=[^{}]*)\}", m => { style += ";" + m.Groups[1].Value; return ""; });
        text = Regex.Replace(text, @"\{([^{}|/]*)[|/]([^{}]*)\}", m => { colour ??= Colour(Regex.Replace(m.Groups[2].Value, @"^[A-Za-z]+=|[,:;].*$", "")); return m.Groups[1].Value; });
        string tip = "";
        if (Cut(text, '|') is [var shown, var hint]) (text, tip) = (shown, Tip(hint, $"<{body}>"));
        var look = Styled(style);
        Write(text, look with { Colour = look.Colour ?? colour }, to, tip);
    }

    /// <summary>引擎载入脚本时就把能点的页定死了，页名、括号里的参数写成变量的，点了没反应。用逗号带参数的不算。</summary>
    public static bool Moves(string to) => to.Contains("<$") && (!to.Contains(',') || to.Contains('(') || to.IndexOf("<$", StringComparison.Ordinal) < to.IndexOf(','));
    public const string MovesNote = "去哪一页写成了变量，引擎只认脚本里写死的页，点了没反应。改成几个 #IF，每个里面写一个固定的页";
    private void Moving(string to, string whole)
    {
        if (!Moves(to)) return;
        Lose("去哪一页写成变量", whole, MovesNote);
        Reports.Add(new("<文字/@变量>", Outcome.Auto, _line, whole, "（照写，点了没反应）", MovesNote, true));
    }

    private Style Styled(string text)
    {
        string? One(string key) => Regex.Match(text, key + @"\s*=\s*([^;{}/,]+)", RegexOptions.IgnoreCase) is { Success: true } m ? m.Groups[1].Value.Trim() : null;
        string? auto = One("AUTOCOLOR");
        if (auto != null) Lose("文字自动变色", text, "文字留着，固定用第一个颜色");
        if (One("SIMPLENUM") == "1") Lose("大数字简写", text, "引擎不会把大数字简写成“万”“亿”，照原数显示");
        if (One("FNAME") is { } font && font is not ("宋体" or "SimSun")) Lose("指定字体", text, $"引擎的对话框只有一种字体，不能单独用 {font}");
        return new(Colour(auto ?? One("FCOLOR") ?? One("SCOLOR")), int.TryParse(One("FSIZE"), out int size) && size is > 0 and <= 72 && size != 9 ? size : 0, One("FBOLD") is "1");
    }

    /// <summary>| 后面的提示换成引擎的 tips=，看物品属性的换成 item=。提示里的颜色引擎没有，去掉，^ 换行照用。</summary>
    private string Tip(string text, string whole)
    {
        if (Regex.Match(text, @"^\s*ItemShow#([^#]*)", RegexOptions.IgnoreCase) is { Success: true } show)
        {
            string number = resolve(show.Groups[1].Value).Trim();
            if (int.TryParse(number, out int id) && database.Looks.TryGetValue(id, out var item)) return "|item=" + Safe(item.Name);
            Lose("鼠标指着看物品属性", whole, number.StartsWith('<') ? "物品编号写的是变量，不知道是哪个物品，指上去不出属性" : database.Looks.Count == 0 ? "没读到物品数据库，不知道这个编号是哪个物品，指上去不出属性" : $"物品数据库里没有编号 {number}，指上去不出属性");
            return "";
        }
        text = Regex.Replace(text, @"(?:^|(?<=\^))\d{1,3}#", "");
        text = Regex.Replace(text, @"\{([^{}|/]*)(?:\||/)[^{}]*\}", "$1").Trim();
        if (text.Length > NpcLayoutExtras.MaxTip) Lose("鼠标指着的提示", whole, $"提示太长，引擎只显示前 {NpcLayoutExtras.MaxTip} 个字");
        return text.Length == 0 ? "" : "|tips=" + tokens(Safe(text));
    }

    // ---------- <标签:参数> ----------

    private void Element(string name, bool pinned, string rest, string? colour, string whole)
    {
        // 点了去哪一页、颜色字号、在哪个容器里
        string? to = null;
        string style = "";
        if (Regex.Match(rest, @"^(.*?)/(~?@(?:<\$[^<>]*>|[^<>/{}])*)(.*)$", RegexOptions.Singleline) is { Success: true } click)
        {
            (rest, to, style) = (click.Groups[1].Value, link(click.Groups[2].Value, _line), click.Groups[3].Value);
            Moving(to, whole);
        }
        if (Regex.Match(rest, @"^(.*)\{([A-Za-z]+\s*=[^{}]*)\}$", RegexOptions.Singleline) is { Success: true } braces) (rest, style) = (braces.Groups[1].Value, style + ";" + braces.Groups[2].Value);
        if (Regex.Match(rest, @"^(.*)/((?:F|S|AUTO)COLOR\s*=[^/{}:]*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline) is { Success: true } tail) (rest, style) = (tail.Groups[1].Value, style + ";" + tail.Groups[2].Value);
        Box? box = null;
        string own = "";
        if (Regex.Match(rest, @"^(?:(#[^:~]*)(~)?(#[^:]*)?|~(#[^:]*))(?::|$)", RegexOptions.Singleline) is { Success: true } inside)
        {
            rest = rest[inside.Length..];
            own = inside.Groups[4].Success ? inside.Groups[4].Value : inside.Groups[3].Value;
            string parent = inside.Groups[1].Value;
            if (parent.Length > 1 && !_boxes.TryGetValue(parent, out box))
            {
                _failed = true;
                Lose("找不到外面的容器", whole, $"这一页里没有编号是 {parent} 的容器，不知道放在哪里，没有搬");
                return;
            }
        }
        _inside = box?.Inside;
        string hint = "";
        if (name is not ("TEXT" or "MTEXT") && Cut(rest, '|') is [var before, var after]) (rest, hint) = (before, after);
        var f = Cut(rest, ':', int.MaxValue);
        string F(int i) => i < f.Length ? resolve(f[i]).Trim() : "";
        int N(int i, int other = 0) => int.TryParse(F(i), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) ? n : other;
        var look = Styled(style);
        look = look with { Colour = look.Colour ?? colour };
        string tip = hint.Length > 0 && name != "ITEMSHOW" ? Tip(hint, whole) : "";
        if (tip.Length > 0 && name is "USERITEM" or "INPUTTEXT" or "INPUTNUM" or "COUNTDOWN" or "PROGRESSBAR" or "LISTVIEW") Lose("鼠标指着的提示", whole, "引擎的这种标签不能加提示，去掉了");
        if (_inside != null && name is "USERITEM" or "INPUTTEXT" or "INPUTNUM" or "COUNTDOWN" or "ITEMBOX") Lose("放不进滚动区", whole, "引擎的滚动区里只能放字、图、按钮，这一样固定放在窗口上，不会跟着滚");

        switch (name)
        {
            case "TEXT": Words(); return;
            case "MTEXT":
            {
                var parts = Cut(rest, ':', 4);
                if (parts.Length < 4) { Bad("参数不够"); return; }
                look = look with { Colour = Colour(resolve(parts[2])) ?? look.Colour };
                var rows = parts[3].Split('|').Select(r => r.Trim('\r', '\n')).ToList();
                while (rows.Count > 1 && rows[^1].Trim().Length == 0) rows.RemoveAt(rows.Count - 1);
                var (x, y) = Place(resolve(parts[0]), resolve(parts[1]), rows.Max(r => Width(r, look.Points)), rows.Count * metrics.Line, true);
                for (int i = 0; i < rows.Count; i++) Text(x, y.Plus(i * metrics.Line), rows[i], look, to, tip);
                return;
            }
            case "NEWLINE":
                if (box != null) (box.FlowX, box.FlowY) = (0, box.FlowY + metrics.Line); else NewLine();
                return;
            case "LAYOUT":
            {
                var (x, y) = Place(F(0), F(1), N(2, 50), N(3, 20));
                Own(x, y, N(2, 50), N(3, 20));
                if (to != null || tip.Length > 0) Add(x, y, N(2, 50), N(3, 20), $"<Layout{At(x, y)}|width={N(2, 50)}|height={N(3, 20)}{tip}{(to != null ? "|link=" + to : "")}>");
                return;
            }
            case "LISTVIEW":
            {
                var (x, y) = Place(F(0), F(1), N(2, 200), N(3, 100));
                if (Own(x, y, N(2, 200), N(3, 100)) is not { } list) return;
                (list.List, list.Gap, list.Across) = (true, N(4), N(6) == 1);
                // 放得下的照旧直接摆，放不下的才用滚动区
                if (list.Across || list.Inside != null || scrolls?.Contains(own) != true) return;
                if (!_scrolls.Contains(own) && _scrolls.Count >= NpcLayoutExtras.MaxLists) { Lose("滚动列表", whole, $"引擎一页最多 {NpcLayoutExtras.MaxLists} 个滚动区，这一个直接往下排了"); return; }
                _scrolls.Add(own);
                string plain = Regex.Replace(own, @"[^\w\-]", "");
                list.Scroll = plain.Length is > 0 and <= 20 && _scrolls.Count(s => Regex.Replace(s, @"[^\w\-]", "") == plain) == 1 ? plain : "列表" + _scrolls.Count.ToString(CultureInfo.InvariantCulture);
                Add(x, y, list.Width, list.Height, $"<Layout|list={list.Scroll}{At(x, y)}|width={list.Width}|height={list.Height}>");
                list.Inside = list;
                if (f.Length > 12) _notes.Add("滚动条用引擎自己画的，不用原来的图");
                return;
            }
            case "IMG": Picture(F(1).Length > 0 ? F(1) : "0", F(0), F(2), F(3), "图片", 4); return;
            case "IMGEX":
            {
                string library = pictures.Library(F(0));
                var (x, y) = Place(F(4), F(5), Size(library, F(1)).Width, Size(library, F(1)).Height);
                Button(x, y, library, F(1), F(2), F(3), "按钮", 6);
                return;
            }
            case "PLAYIMG" or "PLAYIMGEX":
            {
                int frames = N(2, 1);
                if (F(2).StartsWith('<')) Lose("动画", whole, "一共几张写的是变量，不知道要导哪几张，先放第一张不动的图");
                if (frames > NpcLayoutExtras.MaxFrames) Lose("动画", whole, $"引擎的动画最多 {NpcLayoutExtras.MaxFrames} 张，后面的不放了");
                frames = Math.Clamp(frames, 1, NpcLayoutExtras.MaxFrames);
                string moving = frames == 1 ? "" : $"|frames={frames}|speed={Math.Clamp(N(3, 100), NpcLayoutExtras.MinSpeed, NpcLayoutExtras.MaxSpeed)}" + (N(7) > 0 ? $"|loop={N(7)}" : "");
                if (N(6) == 1) moving += "|blend=1";
                if (frames > 1 && N(7) > 0) Lose("动画放完", whole, "GOM 放够次数就不见了，引擎停在最后一张");
                string library = pictures.Library(F(0));
                if (int.TryParse(F(1), out int start) && start >= 0) for (int i = 1; i < frames; i++) Use(library, (start + i).ToString(CultureInfo.InvariantCulture), "动画");
                else if (frames > 1) { moving = ""; Lose("动画", whole, "从哪一张开始写的是变量，不知道要导哪几张，先放一张不动的图"); }
                Picture(F(0), F(1), F(4), F(5), frames > 1 ? "动画第一张" : "图片", 8, moving);
                return;
            }
            case "LOOKS": Item(F(0), "", F(2), F(3), F(4), F(1) == "1"); return;
            case "ITEMSHOW":
                if (N(5) == 1) _notes.Add("灰的物品图标画不了，照正常的画");
                if (int.TryParse(F(0), out int id) && database.Looks.TryGetValue(id, out var item) && F(8) != "1") { tip = "|item=" + Safe(item.Name); Item(item.Looks.ToString(CultureInfo.InvariantCulture), item.Name, F(2), F(3), F(4), false, F(1)); }
                else
                {
                    _failed = true;
                    Lose("物品图标", whole, F(8) == "1" ? "这是称号图标，引擎没有对应的" : F(0).StartsWith('<') ? "物品编号写的是变量，不知道是哪个物品" : database.Looks.Count == 0 ? "没读到物品数据库，不知道这个编号是哪个物品、用哪张图" : $"物品数据库里没有编号 {F(0)}");
                }
                return;
            case "USERITEM":
            {
                if (!int.TryParse(F(0), out int place) || place < 0 || place >= Slots.Length || F(4) == "1")
                {
                    _failed = true;
                    Lose("身上的装备图标", whole, F(4) == "1" ? "引擎只能看自己的，不能看别人的" : $"位置 {F(0)} 引擎没有对应的格子");
                    return;
                }
                var (x, y) = Place(F(1), F(2), 43, 43);
                if (to != null) Lose("装备图标点了去别的页", whole, "引擎的装备图标不能点，要另外放一个按钮");
                Add(x, y, 43, 43, $"<UserItem:{Slots[place]}:{One(x)}:{One(y.Plus(_down))}>");
                return;
            }
            case "INPUTTEXT" or "INPUTNUM":
            {
                if (f.Length < 5) { Bad("参数不够"); return; }
                var (x, y) = Place(F(1), F(2), N(3), N(4));
                // 引擎要整整 13 项，后面没写的补上
                var all = Enumerable.Range(0, 13).Select(i => i < f.Length ? i is >= 10 and <= 11 ? tokens(f[i]) : tokens(F(i)) : i is 5 ? "-1" : i is 7 or 12 ? "255" : i is 8 or 9 ? "0" : i is 6 ? "-1" : " ").ToArray();
                (all[1], all[2]) = (One(x), One(y.Plus(_down)));
                foreach (int i in new[] { 7, 12 }) if (!all[i].StartsWith('<') && !Regex.IsMatch(all[i], @"^\d{1,3}$")) all[i] = "255";
                string made = $"<{(name == "INPUTNUM" ? "InputNum" : "InputText")}:{string.Join(':', all)}>";
                // 有一个输入框引擎不收，整页都出不来，先用引擎自己的规矩量一遍
                var tags = new List<NpcLayoutTag>();
                NpcAdvancedLayout.ExtractWidgets(made, tags);
                if (!made.Contains("<$") && (tags.Count != 1 || !EtNpcField.TryParse(tags[0], out _))) { Bad("引擎不收这个输入框（文字的编号只能 1 到 20，数字的 1 到 40，最多填 120 个字，颜色 0 到 255）"); return; }
                Add(x, y, N(3), N(4), made);
                return;
            }
            case "COUNTDOWN":
            {
                var (x, y) = Place(F(3), F(4), 60, 16);
                if (to != null) Lose("倒计时到点触发", whole, $"引擎的倒计时只显示，到点不会自己去 {to}。要在脚本里另外加 DELAYGOTO");
                if (F(5) != "2") _notes.Add("引擎只按秒显示，不会显示成 时:分:秒");
                Add(x, y, 60, 16, $"<Countdown:{tokens(F(0))}:{One(x)}:{One(y.Plus(_down))}:%d 秒:{Colour(F(2)) ?? "255"}>");
                return;
            }
            case "PROGRESSBAR":
            {
                string library = pictures.Library(F(2));
                var back = Size(library, F(3));
                var (x, y) = Place(F(0), F(1), Math.Max(back.Width, 180), Math.Max(back.Height, 14));
                if (Use(library, F(3), "进度条的底") is { } under) Add(x, y, under.Width, under.Height, $"<Img{At(x, y)}|img={Ref(library, F(3))}>");
                var fill = Use(library, F(4), "进度条的条");
                if (fill is { } bar)
                {
                    // 图导出来了：底、按多少画一截的条、字，各放各的
                    var (at, down) = (x.Plus(N(7)), y.Plus(N(8)));
                    string now = tokens(F(11)), most = tokens(F(10));
                    if (N(9) != 0)
                    {
                        if (long.TryParse(now, out long a) && long.TryParse(most, out long b)) (now, most) = ((a - N(9)).ToString(CultureInfo.InvariantCulture), (b - N(9)).ToString(CultureInfo.InvariantCulture));
                        else Lose("进度条的最小值", whole, $"引擎的进度条从 0 算起，原来从 {N(9)} 算起，条会长一点");
                    }
                    if (N(5) > 1) Lose("进度条的动画", whole, "进度条上的条原来会动，引擎只画第一张");
                    string way = F(12) switch { "1" => "|dir=left", "2" => "|dir=down", "3" => "|dir=up", _ => "" };
                    Add(at, down, bar.Width, bar.Height, $"<Img{At(at, down)}|img={Ref(library, F(4))}|value={now}|max={most}{way}{tip}>");
                    if (f.Length <= 16) return;
                    string words = f[16];
                    if (words.Contains("%r")) Lose("进度条的百分比", whole, "引擎算不出百分比，改成写 当前/最大");
                    words = Regex.Replace(words, "%r%?", "%p/%m").Replace("%p", F(11)).Replace("%m", F(10));
                    Text(x.Plus(N(14)), y.Plus(N(15)), words, new(Colour(F(13))), null);
                    return;
                }
                int width = Math.Clamp(fill?.Width ?? 180, 20, 480), height = Math.Clamp(fill?.Height ?? 14, 10, 40);
                _notes.Add("图还没导出来，先用引擎自己画的颜色条");
                Add(x.Plus(N(7)), y.Plus(N(8)), width, height, $"<ProgressBar:{tokens(F(11))}:{tokens(F(10))}:{One(x.Plus(N(7)))}:{One(y.Plus(N(8)).Plus(_down))}:{width}:{height}>");
                return;
            }
            case "ITEMBOX": _output.Add(tokens(whole)); _notes.Add("引擎有同名标签，参数顺序进游戏看一眼"); return;
            case "MONSTER": Lose("怪物外形", whole, "两边的怪物外形不是一套编号，画出来会是别的怪，没有搬"); break;
            default: Lose($"<{name}:> 标签", whole, "引擎没有这个标签"); break;
        }
        _failed = true;
        if (to != null) Write(Caption(to), new(), to);

        void Bad(string why) { _failed = true; Lose("写法不完整", whole, why + "，没有搬"); }

        Box? Own(Spot x, Spot y, int width, int height)
        {
            if (own.Length <= 1) return null;
            if (_inside == null) (_right, _bottom) = (Math.Max(_right, x.Number + width), Math.Max(_bottom, y.Number + _down + height));
            return _boxes[own] = new() { X = x.Number, Y = y.Number, Width = width, Height = height, Inside = _inside };
        }

        void Words()
        {
            var parts = Regex.Match(rest, @"^(.*?)(?::(\*?-?\d*|<\$[^<>]*>):(\*?-?\d*|<\$[^<>]*>)(?::([\d,]*))?)?$", RegexOptions.Singleline);
            string text = parts.Groups[1].Value;
            if (Cut(text, '|') is [var shown, var note]) (text, tip) = (shown, Tip(note, whole));
            // 一段字里有几种颜色的，拆成几段接着放
            var pieces = new List<(string Text, Style Style)>();
            int at = 0;
            foreach (Match m in Regex.Matches(text, @"\{([^{}|/]*)(?:/(?:F|S|AUTO)COLOR\s*=\s*([^{}/;,]+)[^{}]*|\|(\d{1,3}|[#$][0-9A-Fa-f]{6})[^{}]*)\}", RegexOptions.IgnoreCase))
            {
                if (m.Index > at) pieces.Add((text[at..m.Index], look));
                pieces.Add((m.Groups[1].Value, look with { Colour = Colour(m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value) ?? look.Colour }));
                at = m.Index + m.Length;
            }
            if (at < text.Length) pieces.Add((text[at..], look));
            int width = pieces.Sum(p => Width(p.Text, p.Style.Points));
            var (x, y) = Place(resolve(parts.Groups[2].Value), resolve(parts.Groups[3].Value), width, look.Points > 0 ? Pixels(look.Points) + 2 : 14, true);
            foreach (var (piece, one) in pieces)
            {
                Text(x, y, piece, one, to, tip);
                x = x.Plus(Width(piece, one.Points));
            }
        }

        (Spot, Spot) Place(string fx, string fy, int width, int height, bool words = false)
        {
            if (box is { List: true })
            {
                var spot = (new Spot(box.X + box.FlowX).Plus(Offset(fx)), new Spot(box.Y + box.FlowY).Plus(Offset(fy)));
                if (width <= 0 || height <= 0) { (width, height) = (width > 0 ? width : 40, height > 0 ? height : 40); _notes.Add("列表里一格多大要看图，现在按 40 点估的，导出图片再转一次就准了"); }
                if (box.Across) box.FlowX += width + box.Gap; else box.FlowY += height + box.Gap;
                if ((box.Across ? box.FlowX - box.Gap > box.Width : box.FlowY - box.Gap > box.Height) && box.Overflow++ == 0)
                {
                    string id = _boxes.FirstOrDefault(b => b.Value == box).Key ?? "";
                    Full.Add(id);
                    if (box.Scroll.Length == 0) Lose("滚动列表", whole, box.Across ? "引擎的滚动区只能上下滚，横着排的这一格开始放不下，接着往右排了，可能会盖住别的东西" : "这一格开始放不下，接着往下排了，可能会盖住别的东西");
                }
                return spot;
            }
            if (box != null)
            {
                if (fx is not ("" or "0") || fy is not ("" or "0")) return (One(fx, box.X, width, box.Width), One(fy, box.Y, height, box.Height));
                var flow = (new Spot(box.X + box.FlowX), new Spot(box.Y + box.FlowY));
                if (words) box.FlowX += width;
                return flow;
            }
            // 文字的坐标说明书写明是对话框里的坐标；图片这些不加 & 的，是在当前排到的位置上微调
            var (baseX, baseY) = pinned ? (0, 0) : words && fx.Length + fy.Length > 0 ? (metrics.ShiftX, metrics.ShiftY) : (_x, _y);
            var place = (One(fx, baseX, width, WindowWidth), One(fy, baseY, height, WindowHeight));
            if (!pinned && !words && _guess) Loose(whole);
            if (words && fx.Length + fy.Length == 0) _x += width;
            return place;

            int Offset(string text) => int.TryParse(text, out int n) ? n : 0;
            // 2026 年的写法：* 是居中，*30 是居中以后再往右 30
            static Spot One(string text, int from, int size, int all) =>
                text.Length == 0 ? from : int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) ? from + n
                : text[0] == '*' ? from + (all - size) / 2 + (int.TryParse(text[1..], out int more) ? more : 0) : new Spot(0, text) { More = from };
        }

        (int Width, int Height) Size(string library, string index) => int.TryParse(index, out int n) ? pictures.Peek(library, n) : (0, 0);

        (int Width, int Height)? Use(string library, string index, string what)
        {
            if (int.TryParse(index, out int n)) return n < 0 ? null : pictures.Use(library, n, what, file, page, _line);
            Lose("图片编号写的是变量", whole, $"{library} 里要用哪几张，工具不知道，要自己看脚本导");
            return null;
        }

        string Ref(string library, string index) => DialogPictures.Reference(library, tokens(index));

        void Picture(string libraryText, string index, string fx, string fy, string what, int more, string extra = "")
        {
            string library = pictures.Library(libraryText);
            var size = Size(library, index);
            var (x, y) = Place(fx, fy, size.Width, size.Height);
            Button(x, y, library, index, null, null, what, more, extra);
        }

        void Button(Spot x, Spot y, string library, string index, string? over, string? down, string what, int more, string extra = "")
        {
            var size = Use(library, index, what);
            // 鼠标移上去、按下去的图和平时一样的，不用再导
            if (over is { Length: > 0 } && over != index) Use(library, over, what + "，鼠标移上去"); else over = null;
            if (down is { Length: > 0 } && down != index) Use(library, down, what + "，按下去"); else down = null;
            Own(x, y, size?.Width ?? 0, size?.Height ?? 0);
            string? title = null;
            for (int i = more; i < f.Length; i++)
                if (f[i].TrimEnd().EndsWith('#')) title = f[i].Trim().TrimEnd('#');
            var parts = title?.Split(',') ?? [];
            string images = $"|nimg={Ref(library, index)}" + (over != null ? $"|mimg={Ref(library, over)}" : "") + (down != null ? $"|pimg={Ref(library, down)}" : "");
            if (to == null) Add(x, y, size?.Width ?? 0, size?.Height ?? 0, $"<Img{At(x, y)}|img={Ref(library, index)}{extra}{tip}>");
            // 会动的图做成能点的图，按钮不会动
            else if (size is { } big && extra.Length > 0) Add(x, y, big.Width, big.Height, $"<Img{At(x, y)}|img={Ref(library, index)}{extra}{tip}|link={to}>");
            else if (size == null)
            {
                // 图还没有：引擎画一个框当按钮，写上字，免得不知道点哪里
                string text = parts.Length > 0 ? parts[0] : Caption(to);
                Add(x, y, Math.Max(60, Width(text) + 16), 22, $"<Button{At(x, y)}{images}{tip}|text={tokens(Safe(text))}|link={to}>");
                return;
            }
            else Add(x, y, size.Value.Width, size.Value.Height, $"<Button{At(x, y)}{images}{tip}|link={to}>");
            if (parts.Length > 0) Text(x.Plus(Small(1)), y.Plus(Small(2)), parts[0], new(parts.Length > 3 ? Colour(parts[3]) : null), null);
            int Small(int i) => i < parts.Length && int.TryParse(parts[i], out int n) ? n : 0;
        }

        // 物品图标：图也是从物品图库导出来的。没有图就先写名字
        void Item(string looks, string called, string fx, string fy, string back, bool ground, string count = "")
        {
            if (!int.TryParse(looks, out int number) || number < 0) { _failed = true; Lose("物品图标", whole, "物品的外观编号写的是变量，不知道用哪张图"); return; }
            string library = (ground ? "DnItems" : "Items") + (number >= 10000 ? (number / 10000).ToString(CultureInfo.InvariantCulture) : "");
            var (x, y) = Place(fx, fy, 40, 40);
            if (int.TryParse(back, out int frame) && frame > 0 && Use(BasePatch, (frame == 1 ? 47 : frame).ToString(CultureInfo.InvariantCulture), "物品格子的底") is { } under)
                Add(x, y, under.Width, under.Height, $"<Img{At(x, y)}|img={Ref(BasePatch, (frame == 1 ? 47 : frame).ToString(CultureInfo.InvariantCulture))}>");
            string index = (number % 10000).ToString(CultureInfo.InvariantCulture);
            if (Use(library, index, called.Length > 0 ? $"物品图标：{called}" : "物品图标") is { } size)
            {
                // 图标放在 40×40 的格子中间
                Add(x.Plus(Math.Max(0, (40 - size.Width) / 2)), y.Plus(Math.Max(0, (40 - size.Height) / 2)), size.Width, size.Height, $"<Img{At(x.Plus(Math.Max(0, (40 - size.Width) / 2)), y.Plus(Math.Max(0, (40 - size.Height) / 2)))}|img={Ref(library, index)}{tip}{(to != null ? "|link=" + to : "")}>");
            }
            else Text(x, y.Plus(12), called.Length > 0 ? called : "物品", new("251"), to, tip);
            if (count.Length > 0 && count is not ("0" or "1")) Text(x.Plus(Math.Max(0, 38 - Width(count))), y.Plus(26), count, new("255"), null);
        }
    }

    private static string Caption(string to) => Regex.Replace(to, @"^~?@+|\(.*$", "") is { Length: > 0 } text ? text.Equals("exit", StringComparison.OrdinalIgnoreCase) ? "关闭" : text.Equals("main", StringComparison.OrdinalIgnoreCase) ? "返回" : text : "点这里";

    /// <summary>按分隔符拆开，尖括号和花括号里面的不算。</summary>
    private static string[] Cut(string text, char separator, int most = 2)
    {
        var parts = new List<string>();
        int depth = 0, from = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] is '<' or '{') depth++;
            else if (text[i] is '>' or '}' && depth > 0) depth--;
            else if (text[i] == separator && depth == 0 && parts.Count < most - 1) { parts.Add(text[from..i]); from = i + 1; }
        }
        parts.Add(text[from..]);
        return parts.ToArray();
    }
}
