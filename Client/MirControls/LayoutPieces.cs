using System.Runtime.CompilerServices;
using Client.MirGraphics;
using Client.MirNetwork;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirSounds;
using C = ClientPackets;
using Font = System.Drawing.Font;

namespace Client.MirControls;

/// <summary>
/// 布局文件里「隐藏、颜色、字体、停靠」这些项，和另外加的图、动画、文字、按钮、血条（claude/gom-ui-parity）。
/// 只管看得见的样子。按钮点了做什么由服务端决定，客户端只报是哪个预留位。
/// </summary>
internal static class LayoutPieces
{
    private sealed class Window
    {
        public readonly Dictionary<string, (LayoutSection Section, MirControl Control)> Pieces = new(StringComparer.Ordinal);
        public LayoutLook Docked;
    }

    private static readonly ConditionalWeakTable<MirControl, Window> Windows = new();
    private static readonly List<(MirControl Window, LayoutLook Look)> Waiting = new();
    private static readonly List<MirControl> Live = new();

    /// <summary>自带控件的样子。改过什么记进 changes，还原时倒着放回去。</summary>
    internal static void SetLook(MirControl control, LayoutLook look, List<Action> changes, Action<int, string> problem)
    {
        if (look.Line == 0) return;
        if (look.Hidden)
        {
            control.LayoutHidden = true;
            changes.Add(() => control.LayoutHidden = false);
        }
        if (look.Hint != null)
        {
            string old = control.Hint;
            control.Hint = look.Hint;
            changes.Add(() => control.Hint = old);
        }
        if (look.Colour == null && look.FontName == null && look.OutLine == null && look.Align == null) return;
        var label = control as MirLabel ?? (control as MirButton)?.TextLabel;
        if (label == null)
        {
            problem(look.Line, "这个控件没有文字，颜色、字体、描边、对齐这几项跳过");
            return;
        }
        if (look.Colour is { } colour)
        {
            var old = label.ForeColour;
            label.ForeColour = colour;
            changes.Add(() => label.ForeColour = old);
        }
        if (look.FontName != null)
        {
            var old = label.Font;
            try
            {
                label.Font = new Font(look.FontName, look.FontSize, look.Bold ? FontStyle.Bold : FontStyle.Regular);
                changes.Add(() => label.Font = old);
            }
            // 有的字体只有粗体，要平常的会报错
            catch (ArgumentException) { problem(look.Line, $"「{look.FontName}」这个字体没有{(look.Bold ? "粗体" : "平常体")}，这一项用原来的字体"); }
        }
        if (look.OutLine is { } outline)
        {
            bool old = label.OutLine;
            var edge = label.OutLineColour;
            label.OutLine = outline;
            if (look.OutLineColour is { } line) label.OutLineColour = line;
            changes.Add(() =>
            {
                label.OutLine = old;
                label.OutLineColour = edge;
            });
        }
        if (look.Align is { } align)
        {
            var old = label.DrawFormat;
            label.DrawFormat = old & ~(TextFormatFlags.HorizontalCenter | TextFormatFlags.Right) |
                (align == 1 ? TextFormatFlags.HorizontalCenter : align == 2 ? TextFormatFlags.Right : TextFormatFlags.Left);
            changes.Add(() => label.DrawFormat = old);
        }
    }

    #region 停靠
    /// <summary>
    /// 各窗口的代码摆完自己以后再停靠，所以留到下一帧。能拖的窗口只摆第一次，之后玩家拖到哪算哪；
    /// 固定在屏幕上的（底栏、聊天框、小地图）每次重排都按文件。
    /// </summary>
    internal static void Dock(MirControl window, LayoutLook look)
    {
        if (look.Dock == LayoutDock.None) return;
        var state = Windows.GetOrCreateValue(window);
        if (window.Movable && state.Docked != null && !LayoutStore.Reloading) return;
        state.Docked = look;
        if (!Waiting.Contains((window, look))) Waiting.Add((window, look));
    }

    /// <summary>窗口自己把位置重设了（腰带横竖切换），下次照文件再停靠一遍。</summary>
    internal static void DockAgain(MirControl window)
    {
        if (Windows.TryGetValue(window, out var state)) state.Docked = null;
    }

    internal static Point DockPoint(LayoutDock dock, Point offset, Size window, Size screen)
    {
        int column = ((int)dock - 1) % 3, row = ((int)dock - 1) / 3;
        int x = column == 0 ? 0 : column == 1 ? (screen.Width - window.Width) / 2 : screen.Width - window.Width;
        int y = row == 0 ? 0 : row == 1 ? (screen.Height - window.Height) / 2 : screen.Height - window.Height;
        // 整个跑到屏幕外就再也点不到，至少留一条边在里面
        return new Point(Math.Clamp(x + offset.X, 20 - window.Width, screen.Width - 20),
            Math.Clamp(y + offset.Y, 20 - window.Height, screen.Height - 20));
    }
    #endregion

    #region 另外加的部件
    /// <summary>按当前状态增减部件。同一段没变就留着，动画不会从头放。</summary>
    internal static void Arrange(MirControl window, IReadOnlyList<(string Name, LayoutSection Section)> wanted,
        Func<LayoutSection, Action<int, string>, MLibrary> library, Action<int, string> problem)
    {
        if (wanted.Count == 0 && !Windows.TryGetValue(window, out _)) return;
        var state = Windows.GetOrCreateValue(window);
        foreach (string name in state.Pieces.Keys.ToArray())
        {
            var (section, control) = state.Pieces[name];
            if (!control.IsDisposed && wanted.Any(w => w.Name == name && w.Section == section)) continue;
            control.Dispose();
            Live.Remove(control);
            state.Pieces.Remove(name);
        }
        int bottom = 0;
        foreach (var (name, section) in wanted)
        {
            if (state.Pieces.ContainsKey(name)) continue;
            if (section.Look.Missing(section) is { } missing)
            {
                problem(section.Line, $"「{name}」{missing}，跳过这一段");
                continue;
            }
            MLibrary images = null;
            if (section.Images != null && (images = library(section, problem)) == null) continue;
            var control = Create(window, section, images);
            state.Pieces[name] = (section, control);
            Live.Add(control);
            if (section.Look.Under != true) continue;
            window.Controls.Remove(control);
            window.Controls.Insert(bottom++, control);
        }
    }

    private static MirControl Create(MirControl window, LayoutSection section, MLibrary library)
    {
        var look = section.Look;
        var place = section.Location ?? Point.Empty;
        int index = section.Images?[0] ?? -1;
        MirControl control;
        switch (look.Kind)
        {
            case LayoutPieceKind.Text:
                var label = new LayoutText(look.Text) { Parent = window, NotControl = true, OutLine = look.OutLine ?? true };
                label.AutoSize = section.Size == null;
                control = label;
                break;
            case LayoutPieceKind.Gauge:
                control = new LayoutGauge(library, index, look) { Parent = window, NotControl = true };
                control.Size = library.GetSize(index);
                break;
            case LayoutPieceKind.Button:
                var button = new MirButton { Parent = window, Library = library, Index = index, Sound = SoundList.ButtonA };
                if (section.Images.Length > 1) button.HoverIndex = section.Images[1];
                if (section.Images.Length > 2) button.PressedIndex = section.Images[2];
                if (section.Images.Length > 3) button.DisabledIndex = section.Images[3];
                if (look.Text != null)
                {
                    button.Text = look.Text;
                    button.CenterText = true;
                }
                button.Click += (_, _) => Press(look);
                control = button;
                break;
            default:
                // 一张图也走动画控件，混合和偏移只写一份
                var picture = new LayoutAnimation(look.Times)
                {
                    Parent = window, Library = library, Index = index, NotControl = true, UseOffSet = look.UseOffset,
                    Blending = look.Blend, BlendingRate = 1F, AnimationCount = look.Frames, AnimationDelay = look.Interval,
                    Animated = look.Kind == LayoutPieceKind.Animation && look.Frames > 1
                };
                control = picture;
                break;
        }
        if (section.Size is { } size)
        {
            if (control is MirImageControl image) image.AutoSize = false;
            control.Size = size;
        }
        control.Location = place;
        if (look.Kind is LayoutPieceKind.Text or LayoutPieceKind.Button) SetLook(control, look, new List<Action>(), (_, _) => { });
        else if (look.Hint != null)
        {
            control.Hint = look.Hint;
            control.NotControl = false;
        }
        control.LayoutHidden = look.Hidden;
        return control;
    }

    /// <summary>每帧叫一次：补做停靠，换文字。</summary>
    internal static void Process()
    {
        LayoutStore.Watch();
        for (int i = 0; i < Waiting.Count; i++)
        {
            var (window, look) = Waiting[i];
            if (window.IsDisposed) continue;
            window.Location = DockPoint(look.Dock, look.Offset, window.Size, new Size(Settings.ScreenWidth, Settings.ScreenHeight));
            if (MirScene.ActiveScene is GameScene scene) scene.SavedWindows?.Docked(window);
        }
        Waiting.Clear();
        if (Live.Count == 0 || Environment.TickCount64 < _nextRefresh) return;
        // 主循环一秒能转上千圈，文字和血条 30 毫秒看一次就够
        _nextRefresh = Environment.TickCount64 + 30;
        for (int i = Live.Count - 1; i >= 0; i--)
        {
            if (Live[i].IsDisposed) Live.RemoveAt(i);
            else if (Live[i] is LayoutText text && text.Visible) text.Refresh();
            else if (Live[i] is LayoutGauge gauge && gauge.Visible) gauge.Refresh();
        }
    }

    private static long _nextPress, _nextRefresh;

    private static void Press(LayoutLook look)
    {
        var scene = GameScene.Scene;
        if (scene == null || MirScene.ActiveScene != scene) return;
        if (look.Opens != null) scene.OpenFromLayout(look.Opens);
        if (look.TriggerGroup == null || CMain.Time < _nextPress) return;
        _nextPress = CMain.Time + 200;
        Network.Enqueue(new C.GomPanelButtonClick { Panel = LayoutValues.Panel(look.TriggerGroup), Slot = (byte)look.TriggerSlot });
    }
    #endregion
}

/// <summary>放够遍数就不见的动画；0 遍是一直放。</summary>
internal sealed class LayoutAnimation : MirAnimatedControl
{
    private int _left;

    internal LayoutAnimation(int times)
    {
        _left = times;
        Loop = true;
        AfterAnimation += (_, _) =>
        {
            if (_left > 0 && --_left == 0) Visible = false;
        };
    }
}

/// <summary>带 {等级} 这类空的文字，数变了才重画。</summary>
internal sealed class LayoutText : MirLabel
{
    private readonly string _template;

    internal LayoutText(string template)
    {
        _template = template;
        Refresh();
    }

    internal void Refresh()
    {
        string text = LayoutValues.Fill(_template);
        if (Text != text) Text = text;
    }
}

/// <summary>按数值只画一部分的图：血球、蓝球、经验条、负重条。可以是动的。</summary>
internal sealed class LayoutGauge : MirControl
{
    private readonly MLibrary _library;
    private readonly int _index;
    private readonly LayoutLook _look;

    internal LayoutGauge(MLibrary library, int index, LayoutLook look)
    {
        _library = library;
        _index = index;
        _look = look;
    }

    /// <summary>整块取图区域里，按比例该画哪一块，以及画在离左上角多远。</summary>
    internal static (Rectangle Source, Point Shift) Slice(Rectangle whole, char grow, double ratio)
    {
        ratio = double.IsNaN(ratio) ? 0 : Math.Clamp(ratio, 0, 1);
        // 有一点点就至少画一条线，免得残血看着像没血
        int tall = ratio == 0 ? 0 : Math.Max(1, (int)(whole.Height * ratio)), wide = ratio == 0 ? 0 : Math.Max(1, (int)(whole.Width * ratio));
        return grow switch
        {
            '上' => (new Rectangle(whole.X, whole.Y, whole.Width, tall), Point.Empty),
            '左' => (new Rectangle(whole.X, whole.Y, wide, whole.Height), Point.Empty),
            '右' => (new Rectangle(whole.Right - wide, whole.Y, wide, whole.Height), new Point(whole.Width - wide, 0)),
            _ => (new Rectangle(whole.X, whole.Bottom - tall, whole.Width, tall), new Point(0, whole.Height - tall)),
        };
    }

    private (int Frame, Rectangle Source, Point Shift) Now()
    {
        int frame = _index + (_look.Frames > 1 ? (int)(CMain.Time / _look.Interval % _look.Frames) : 0);
        var whole = new Rectangle(Point.Empty, _library.GetSize(frame));
        if (_look.Part is { } part) whole.Intersect(part);
        var (source, shift) = Slice(whole, _look.Grow, LayoutValues.Ratio(_look.Value));
        return (frame, source, shift);
    }

    private (int, Rectangle, Point) _drawn;

    /// <summary>界面那一层画好后是存着的，没人说要重画就一直用旧的。换帧、涨落时说一声。</summary>
    internal void Refresh()
    {
        if (GameScene.User == null) return;
        var now = Now();
        if (now == _drawn) return;
        _drawn = now;
        Redraw();
    }

    protected internal override void DrawControl()
    {
        if (GameScene.User == null) return;
        var (frame, source, shift) = Now();
        if (source.Width <= 0 || source.Height <= 0) return;
        var point = DisplayLocation;
        point.Offset(shift);
        if (_look.UseOffset) point.Offset(_library.GetOffSet(frame));
        bool old = DXManager.Blending;
        if (_look.Blend) DXManager.SetBlend(true, 1F);
        try { _library.Draw(frame, source, point, Color.White, false); }
        finally { if (_look.Blend) DXManager.SetBlend(old); }
    }
}

/// <summary>布局文件里能用的数：都是客户端本来就知道的自己的数。</summary>
internal static class LayoutValues
{
    internal static GomPanel Panel(string group) => group switch
    {
        "左下" => GomPanel.BottomLeft,
        "右下" => GomPanel.BottomRight,
        "人物" => GomPanel.Character,
        "查看" => GomPanel.Inspect,
        "小地图" => GomPanel.MiniMap,
        _ => GomPanel.Bag
    };

    internal static double Ratio(string name)
    {
        var user = GameScene.User;
        if (user == null) return 0;
        return name switch
        {
            "生命" => Part(user.HP, user.Stats?[Stat.HP] ?? 0),
            "魔法" => Part(user.MP, user.Stats?[Stat.MP] ?? 0),
            "经验" => user.MaxExperience > 0 ? user.Experience / (double)user.MaxExperience : 1,
            "负重" => Part(user.CurrentBagWeight, user.Stats?[Stat.BagWeight] ?? 0),
            "背包" => user.Inventory is { Length: > 0 } bag ? bag.Count(i => i != null) / (double)bag.Length : 0,
            _ => 0
        };
    }

    private static double Part(double now, double most) => most > 0 ? now / most : 0;

    /// <summary>把 {名字} 换成现在的数。不认识的原样留着，一眼看得出写错了。</summary>
    internal static string Fill(string template)
    {
        if (template.IndexOf('{') < 0) return template;
        var text = new System.Text.StringBuilder();
        for (int at = 0; at < template.Length;)
        {
            int open = template.IndexOf('{', at), close = open < 0 ? -1 : template.IndexOf('}', open);
            if (close < 0)
            {
                text.Append(template, at, template.Length - at);
                break;
            }
            text.Append(template, at, open - at);
            string name = template[(open + 1)..close];
            text.Append(Word(name) ?? template[open..(close + 1)]);
            at = close + 1;
        }
        return text.ToString();
    }

    private static string Word(string name)
    {
        if (name == "时间") return CMain.Now.ToString("HH:mm");
        var user = GameScene.User;
        var scene = GameScene.Scene;
        if (user == null || scene == null) return Known.Contains(name) ? "" : null;
        return name switch
        {
            "名字" => user.Name,
            "等级" => user.Level.ToString(),
            "行会" => user.GuildName ?? "",
            "生命" => user.HP.ToString(),
            "最大生命" => user.Stats[Stat.HP].ToString(),
            "生命百分比" => $"{Ratio("生命"):0%}",
            "魔法" => user.MP.ToString(),
            "最大魔法" => user.Stats[Stat.MP].ToString(),
            "魔法百分比" => $"{Ratio("魔法"):0%}",
            "经验百分比" => $"{Ratio("经验"):0.##%}",
            "负重" => user.CurrentBagWeight.ToString(),
            "最大负重" => user.Stats[Stat.BagWeight].ToString(),
            "背包空格" => (user.Inventory?.Count(i => i == null) ?? 0).ToString(),
            "金币" => GameScene.Gold.ToString("###,###,##0"),
            "元宝" => GameScene.Credit.ToString("###,###,##0"),
            "地图" => scene.MapControl?.Title ?? "",
            "坐标" => $"{user.CurrentLocation.X}:{user.CurrentLocation.Y}",
            "攻击模式" => scene.MainDialog?.AModeLabel?.Text ?? "",
            _ => scene.CurrencyText(name) ?? (Known.Contains(name) ? "0" : null)
        };
    }

    private static readonly HashSet<string> Known = ["名字", "等级", "行会", "生命", "最大生命", "生命百分比", "魔法", "最大魔法", "魔法百分比",
        "经验百分比", "负重", "最大负重", "背包空格", "金币", "元宝", "地图", "坐标", "攻击模式",
        "声望", "泡点", "灵符", "金刚石", "荣誉值"];
}
