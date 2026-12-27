// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace UiEditor.App;

/// <summary>中间那块画布：按游戏分辨率画整个屏幕，上面能点、拖、拉大小。</summary>
internal sealed class CanvasView : ScrollableControl
{
    private enum Grip { None, Move, Left = 4, Right = 8, Top = 16, Bottom = 32, Band = 64, WindowMove = 128, WindowSize = 256 }

    private readonly Session _session;
    private readonly Pictures _pictures;
    private FrameRenderer _renderer;
    private Bitmap? _screen;
    private Bitmap? _backdrop;
    private float _zoom = 1;

    private Grip _grip;
    private Point _start, _last;
    private bool _moved, _clickedSelected;
    private readonly Dictionary<UiControl, Rectangle> _origin = [];
    private (int X, int Y, int Width, int Height) _windowOrigin;
    private readonly List<(bool Vertical, int At)> _guides = [];
    private Rectangle _band;

    public event Action<Point, string>? FileDropped;
    public event Action<Point>? Pointed;

    public CanvasView(Session session, Pictures pictures)
    {
        _session = session;
        _pictures = pictures;
        _renderer = new FrameRenderer(pictures, session.ClientFont);
        DoubleBuffered = true;
        AutoScroll = true;
        AllowDrop = true;
        BackColor = Color.FromArgb(38, 40, 44);
        SetStyle(ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true || e.Data?.GetDataPresent(typeof(string)) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) =>
        {
            var at = ToUnits(PointToClient(new Point(e.X, e.Y)));
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) FileDropped?.Invoke(at, files[0]);
            else if (e.Data?.GetData(typeof(string)) is string command) ControlDropped?.Invoke(at, command);
        };
    }

    public event Action<Point, string>? ControlDropped;

    public Size GameScreen => _session.Options.Screen;

    public float Zoom
    {
        get => _zoom;
        set { _zoom = value; Layout2(); }
    }

    public void SetBackdrop(string path)
    {
        _backdrop?.Dispose();
        _backdrop = null;
        if (path.Length > 0 && File.Exists(path)) using (var image = Image.FromFile(path)) _backdrop = new Bitmap(image);
        Redraw();
    }

    public void Reset()
    {
        _renderer.Dispose();
        _pictures.Clear();
        _renderer = new FrameRenderer(_pictures, _session.ClientFont);
        Redraw();
    }

    public void Layout2()
    {
        AutoScrollMinSize = new Size((int)(GameScreen.Width * _zoom) + 40, (int)(GameScreen.Height * _zoom) + 40);
        Redraw();
    }

    public void Redraw()
    {
        _screen?.Dispose();
        _screen = null;
        Invalidate();
    }

    /// <summary>把当前窗口滚到中间。</summary>
    public void ShowWindow()
    {
        if (_session.Window is not { } window) return;
        var (bounds, _) = FrameRenderer.Place(window, GameScreen);
        AutoScrollPosition = new Point((int)((bounds.X + bounds.Width / 2) * _zoom) + 20 - ClientSize.Width / 2, (int)((bounds.Y + bounds.Height / 2) * _zoom) + 20 - ClientSize.Height / 2);
    }

    // ---------------- 坐标 ----------------

    private Point Origin => new(
        Math.Max(20, (ClientSize.Width - (int)(GameScreen.Width * _zoom)) / 2) + AutoScrollPosition.X,
        Math.Max(20, (ClientSize.Height - (int)(GameScreen.Height * _zoom)) / 2) + AutoScrollPosition.Y);

    private Point ToUnits(Point client)
    {
        if (_session.Window is not { } window) return Point.Empty;
        var (bounds, scale) = FrameRenderer.Place(window, GameScreen);
        var origin = Origin;
        return new Point((int)Math.Floor(((client.X - origin.X) / _zoom - bounds.X) / scale), (int)Math.Floor(((client.Y - origin.Y) / _zoom - bounds.Y) / scale));
    }

    private Rectangle ToClient(Rectangle box, UiWindow window)
    {
        var (bounds, scale) = FrameRenderer.Place(window, GameScreen);
        var screen = FrameRenderer.Scale(box, scale, bounds.Location);
        var origin = Origin;
        return Rectangle.FromLTRB(origin.X + (int)(screen.Left * _zoom), origin.Y + (int)(screen.Top * _zoom), origin.X + (int)(screen.Right * _zoom), origin.Y + (int)(screen.Bottom * _zoom));
    }

    // ---------------- 画 ----------------

    protected override void OnPaint(PaintEventArgs e)
    {
        _screen ??= DrawScreen();
        var origin = Origin;
        e.Graphics.InterpolationMode = _zoom >= 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        e.Graphics.DrawImage(_screen, new Rectangle(origin.X, origin.Y, (int)(_screen.Width * _zoom), (int)(_screen.Height * _zoom)));
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Default;
        if (_session.Window is not { } window) return;

        if (_session.Options.Grid && _zoom >= 1) DrawGrid(e.Graphics, window);
        foreach (var control in window.Controls.Where(c => c.Refused != null && _session.IsVisible(c)))
            Outline(e.Graphics, ToClient(control.Bounds, window), Color.Red, DashStyle.Dash);

        var selected = _session.Selected;
        foreach (var control in selected)
        {
            var box = ToClient(control.Bounds, window);
            Outline(e.Graphics, box, control.Movable ? Color.DeepSkyBlue : Color.Orange, DashStyle.Solid);
            if (selected.Count == 1 && control.Movable) foreach (var (_, handle) in Handles(box)) DrawHandle(e.Graphics, handle);
        }
        if (selected.Count == 0 && window.Editable)
        {
            var box = ToClient(new Rectangle(0, 0, window.Width, window.Height), window);
            Outline(e.Graphics, box, Color.FromArgb(170, Color.DeepSkyBlue), DashStyle.Dot);
            DrawHandle(e.Graphics, Corner(box));
        }

        using var guide = new Pen(Color.Magenta);
        var frame = ToClient(new Rectangle(0, 0, window.Width, window.Height), window);
        foreach (var (vertical, at) in _guides)
        {
            var line = ToClient(vertical ? new Rectangle(at, 0, 1, 1) : new Rectangle(0, at, 1, 1), window);
            if (vertical) e.Graphics.DrawLine(guide, line.X, frame.Top, line.X, frame.Bottom);
            else e.Graphics.DrawLine(guide, frame.Left, line.Y, frame.Right, line.Y);
        }
        if (_grip == Grip.Band && _moved)
        {
            using var fill = new SolidBrush(Color.FromArgb(50, Color.DeepSkyBlue));
            e.Graphics.FillRectangle(fill, _band);
            e.Graphics.DrawRectangle(Pens.DeepSkyBlue, _band);
        }
    }

    private Bitmap DrawScreen()
    {
        var bitmap = new Bitmap(GameScreen.Width, GameScreen.Height, PixelFormat.Format32bppRgb);
        using var graphics = Graphics.FromImage(bitmap);
        if (_backdrop != null) graphics.DrawImage(_backdrop, 0, 0, GameScreen.Width, GameScreen.Height);
        else
        {
            graphics.Clear(Color.FromArgb(58, 66, 52));
            using var brush = new SolidBrush(Color.FromArgb(64, 73, 57));
            for (int y = 0; y * 32 < GameScreen.Height; y++)
                for (int x = y % 2; x * 48 < GameScreen.Width; x += 2) graphics.FillRectangle(brush, x * 48, y * 32, 48, 32);
        }
        if (_session.Window is not { } window) return bitmap;

        // 同一页里一起打开的别的窗口画淡一点，看得出会不会互相挡住
        foreach (var other in _session.Analysis.Windows.Where(w => w != window && w.Page == window.Page && w.Id != window.Id && w.Refused == null))
        {
            var (place, size) = FrameRenderer.Place(other, GameScreen);
            _renderer.Draw(graphics, other, place, size, _session.IsVisible);
            using var veil = new SolidBrush(Color.FromArgb(120, 40, 44, 40));
            graphics.FillRectangle(veil, Rectangle.Inflate(place, 1, 1));
        }
        var (bounds, scale) = FrameRenderer.Place(window, GameScreen);
        _renderer.Draw(graphics, window, bounds, scale, _session.IsVisible);
        return bitmap;
    }

    private void DrawGrid(Graphics graphics, UiWindow window)
    {
        using var pen = new Pen(Color.FromArgb(40, 255, 255, 255));
        for (int x = 0; x <= window.Width; x += 10)
        {
            var at = ToClient(new Rectangle(x, window.Top, 1, window.Height - window.Top), window);
            graphics.DrawLine(pen, at.X, at.Top, at.X, at.Bottom);
        }
        for (int y = window.Top; y <= window.Height; y += 10)
        {
            var at = ToClient(new Rectangle(0, y, window.Width, 1), window);
            graphics.DrawLine(pen, at.Left, at.Y, at.Right, at.Y);
        }
    }

    private static void Outline(Graphics graphics, Rectangle box, Color color, DashStyle style)
    {
        using var pen = new Pen(color) { DashStyle = style };
        graphics.DrawRectangle(pen, box.X - 1, box.Y - 1, box.Width + 1, box.Height + 1);
    }

    private static void DrawHandle(Graphics graphics, Rectangle handle)
    {
        graphics.FillRectangle(Brushes.White, handle);
        graphics.DrawRectangle(Pens.DodgerBlue, handle);
    }

    private static Rectangle Corner(Rectangle box) => new(box.Right - 3, box.Bottom - 3, 8, 8);

    private static IEnumerable<(Grip, Rectangle)> Handles(Rectangle box)
    {
        foreach (var (grip, x, y) in new[]
        {
            (Grip.Left | Grip.Top, 0, 0), (Grip.Top, 1, 0), (Grip.Right | Grip.Top, 2, 0), (Grip.Left, 0, 1),
            (Grip.Right, 2, 1), (Grip.Left | Grip.Bottom, 0, 2), (Grip.Bottom, 1, 2), (Grip.Right | Grip.Bottom, 2, 2)
        })
        {
            if ((x == 1 && box.Width < 24) || (y == 1 && box.Height < 24)) continue;
            yield return (grip, new Rectangle(box.X + box.Width * x / 2 - 4, box.Y + box.Height * y / 2 - 4, 7, 7));
        }
    }

    // ---------------- 鼠标 ----------------

    /// <summary>几乎铺满窗口的底图：没选中时拖它当作框选，免得一拖就把底图带走。</summary>
    private static bool IsBackground(UiControl control) =>
        control.Command == "UIIMAGE" && (long)control.Bounds.Width * control.Bounds.Height * 10 >= (long)control.Window.Width * (control.Window.Height - control.Window.Top) * 8;

    private UiControl? Hit(Point units) => _session.Window?.Controls.LastOrDefault(c => _session.IsVisible(c) && c.Bounds.Contains(units));

    private Grip GripAt(Point client)
    {
        if (_session.Window is not { } window) return Grip.None;
        var selected = _session.Selected;
        if (selected is [{ Movable: true } single])
            foreach (var (grip, handle) in Handles(ToClient(single.Bounds, window)).Reverse())
                if (Rectangle.Inflate(handle, 2, 2).Contains(client)) return grip;
        if (selected.Count == 0 && window.Editable && Rectangle.Inflate(Corner(ToClient(new Rectangle(0, 0, window.Width, window.Height), window)), 2, 2).Contains(client)) return Grip.WindowSize;
        return Grip.None;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (_session.Window is not { } window || e.Button is not (MouseButtons.Left or MouseButtons.Right)) return;
        _start = _last = e.Location;
        _moved = false;
        _clickedSelected = false;
        var units = ToUnits(e.Location);
        var hit = Hit(units);
        if (e.Button == MouseButtons.Right)
        {
            if (hit != null && !_session.Selection.Contains(hit.Line)) _session.Select([hit.Line]);
            return;
        }

        bool many = ModifierKeys.HasFlag(Keys.Control) || ModifierKeys.HasFlag(Keys.Shift);
        _grip = GripAt(e.Location);
        if (_grip == Grip.None)
        {
            if (hit != null && many) { _session.Select([hit.Line], true); return; }
            if (hit != null && _session.Selection.Contains(hit.Line)) { _grip = Grip.Move; _clickedSelected = true; }
            else if (hit != null && !IsBackground(hit)) { _session.Select([hit.Line]); _grip = Grip.Move; }
            else if (hit == null && !window.Hud && units is { Y: >= 0 and < 30, X: >= 0 } && units.X < window.Width && window.Movable) { _session.Select([]); _grip = Grip.WindowMove; }
            else _grip = Grip.Band;
        }
        _origin.Clear();
        foreach (var control in _session.Selected.Where(c => c.Movable)) _origin.Add(control, control.Bounds);
        _windowOrigin = (window.X, window.Y, window.Width, window.Height);
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_session.Window is not { } window) return;
        var units = ToUnits(e.Location);
        Pointed?.Invoke(units);
        if (e.Button != MouseButtons.Left || _grip == Grip.None)
        {
            Cursor = CursorFor(GripAt(e.Location), Hit(units));
            return;
        }
        if (!_moved && Math.Abs(e.X - _start.X) < 3 && Math.Abs(e.Y - _start.Y) < 3) return;
        _moved = true;
        _last = e.Location;
        var (_, scale) = FrameRenderer.Place(window, GameScreen);
        int dx = (int)Math.Round((e.X - _start.X) / _zoom / scale), dy = (int)Math.Round((e.Y - _start.Y) / _zoom / scale);
        _guides.Clear();

        switch (_grip)
        {
            case Grip.Band:
                _band = Rectangle.FromLTRB(Math.Min(_start.X, e.X), Math.Min(_start.Y, e.Y), Math.Max(_start.X, e.X), Math.Max(_start.Y, e.Y));
                Invalidate();
                return;
            case Grip.WindowMove:
                (window.X, window.Y) = (_windowOrigin.X + dx, _windowOrigin.Y + dy);
                break;
            case Grip.WindowSize:
                window.Width = Math.Max(1, _windowOrigin.Width + dx);
                window.Height = Math.Max(1, _windowOrigin.Height + dy);
                break;
            case Grip.Move:
                MoveSelected(window, dx, dy);
                break;
            default:
                ResizeSelected(window, dx, dy);
                break;
        }
        Redraw();
    }

    private void MoveSelected(UiWindow window, int dx, int dy)
    {
        if (_origin.Count == 0) return;
        if (ModifierKeys.HasFlag(Keys.Shift)) { if (Math.Abs(dx) > Math.Abs(dy)) dy = 0; else dx = 0; }
        var all = _origin.Values.Aggregate(Rectangle.Union);
        var moved = all;
        moved.Offset(dx, dy);
        moved.X += Snap(window, true, moved.Left, moved.Left + moved.Width / 2, moved.Right);
        moved.Y += Snap(window, false, moved.Top, moved.Top + moved.Height / 2, moved.Bottom);
        moved = Workspace.Fit(moved, window);
        foreach (var (control, box) in _origin) control.Bounds = Workspace.Fit(new Rectangle(box.X + moved.X - all.X, box.Y + moved.Y - all.Y, box.Width, box.Height), window);
    }

    private void ResizeSelected(UiWindow window, int dx, int dy)
    {
        if (_origin.Count != 1) return;
        var (control, box) = _origin.First();
        int left = box.Left, top = box.Top, right = box.Right, bottom = box.Bottom;
        if (_grip.HasFlag(Grip.Left)) { left += dx; left += Snap(window, true, left); left = Math.Clamp(left, 0, right - 1); }
        if (_grip.HasFlag(Grip.Right)) { right += dx; right += Snap(window, true, right); right = Math.Clamp(right, left + 1, window.Width); }
        if (_grip.HasFlag(Grip.Top)) { top += dy; top += Snap(window, false, top); top = Math.Clamp(top, window.Top, bottom - 1); }
        if (_grip.HasFlag(Grip.Bottom)) { bottom += dy; bottom += Snap(window, false, bottom); bottom = Math.Clamp(bottom, top + 1, window.Height); }
        if (ModifierKeys.HasFlag(Keys.Shift) && box is { Width: > 0, Height: > 0 } && (_grip & (Grip.Left | Grip.Right)) != 0 && (_grip & (Grip.Top | Grip.Bottom)) != 0)
        {
            int height = Math.Max(1, (int)Math.Round((right - left) * (double)box.Height / box.Width));
            if (_grip.HasFlag(Grip.Top)) top = Math.Max(window.Top, bottom - height); else bottom = Math.Min(window.Height, top + height);
        }
        control.Bounds = Rectangle.FromLTRB(left, top, right, bottom);
    }

    /// <summary>靠近别的控件的边、中线，或者窗口的边、中线时吸过去。按住 Alt 不吸。</summary>
    private int Snap(UiWindow window, bool vertical, params int[] edges)
    {
        if (ModifierKeys.HasFlag(Keys.Alt)) return 0;
        int reach = Math.Max(2, (int)(5 / _zoom)), best = int.MaxValue, line = 0;
        if (_session.Options.Snap)
        {
            var targets = new List<int> { vertical ? 0 : window.Top, vertical ? window.Width : window.Height, vertical ? window.Width / 2 : (window.Top + window.Height) / 2 };
            foreach (var control in window.Controls.Where(c => !_origin.ContainsKey(c) && _session.IsVisible(c)))
            {
                var box = control.Bounds;
                targets.AddRange(vertical ? [box.Left, box.Left + box.Width / 2, box.Right] : [box.Top, box.Top + box.Height / 2, box.Bottom]);
            }
            foreach (int target in targets)
                foreach (int edge in edges)
                    if (Math.Abs(target - edge) < Math.Abs(best)) (best, line) = (target - edge, target);
            if (Math.Abs(best) <= reach) { _guides.Add((vertical, line)); return best; }
        }
        return _session.Options.Grid ? (int)Math.Round(edges[0] / 5.0) * 5 - edges[0] : 0;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var grip = _grip;
        _grip = Grip.None;
        _guides.Clear();
        Capture = false;
        if (e.Button != MouseButtons.Left || _session.Window is not { } window) return;

        if (!_moved)
        {
            // 点一下底图就选中它，点空白就取消选中
            if (grip == Grip.Band) _session.Select(Hit(ToUnits(e.Location)) is { } hit ? [hit.Line] : []);
            else if (_clickedSelected && _session.Selection.Count > 1 && Hit(ToUnits(e.Location)) is { } one) _session.Select([one.Line]);
            Invalidate();
            return;
        }
        switch (grip)
        {
            case Grip.Band:
                var inside = window.Controls.Where(c => _session.IsVisible(c) && _band.Contains(ToClient(c.Bounds, window))).Select(c => c.Line).ToList();
                _session.Select(ModifierKeys.HasFlag(Keys.Control) ? inside.Concat(_session.Selection).Distinct().ToList() : inside);
                Invalidate();
                break;
            case Grip.WindowMove:
                var (x, y) = (window.X, window.Y);
                _session.Edit("", d => { d.SetToken(window.Line, 5, x.ToString()); d.SetToken(window.Line, 6, y.ToString()); return null; });
                break;
            case Grip.WindowSize:
                ResizeWindow(window, window.Width, window.Height);
                break;
            case Grip.Move or Grip.Left or Grip.Right or Grip.Top or Grip.Bottom or (Grip.Left | Grip.Top) or (Grip.Left | Grip.Bottom) or (Grip.Right | Grip.Top) or (Grip.Right | Grip.Bottom):
                var changes = _origin.Keys.Select(c => (Control: c, c.Bounds)).ToList();
                _session.Edit("", d => { foreach (var (control, bounds) in changes) Workspace.SetBounds(d, control, bounds); return null; });
                break;
        }
    }

    /// <summary>拉窗口大小：引擎能收多大就停在多大，也不会小到装不下里面的控件。</summary>
    private void ResizeWindow(UiWindow window, int width, int height)
    {
        var tokens = window.Tokens.ToArray();
        int right = window.Controls.Select(c => c.Bounds.Right).DefaultIfEmpty(1).Max(), bottom = window.Controls.Select(c => c.Bounds.Bottom).DefaultIfEmpty(1).Max();
        if (LimitFinder.Range(tokens, 2, null, true) is { } across) width = Math.Clamp(Math.Max(width, right), across.Min, across.Max);
        if (LimitFinder.Range(tokens, 3, null, true) is { } down) height = Math.Clamp(Math.Max(height, bottom), down.Min, down.Max);
        _session.Edit("", d => { d.SetToken(window.Line, 2, width.ToString()); d.SetToken(window.Line, 3, height.ToString()); return null; });
    }

    private static Cursor CursorFor(Grip grip, UiControl? hit) => grip switch
    {
        Grip.Left or Grip.Right => Cursors.SizeWE,
        Grip.Top or Grip.Bottom => Cursors.SizeNS,
        Grip.Left | Grip.Top or Grip.Right | Grip.Bottom or Grip.WindowSize => Cursors.SizeNWSE,
        Grip.Right | Grip.Top or Grip.Left | Grip.Bottom => Cursors.SizeNESW,
        _ => hit is { Movable: true } && !IsBackground(hit) ? Cursors.SizeAll : Cursors.Default
    };

    /// <summary>按住 Ctrl 滚轮缩放。</summary>
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (ModifierKeys.HasFlag(Keys.Control)) ZoomAsked?.Invoke(e.Delta > 0 ? 1 : -1);
        else base.OnMouseWheel(e);
    }

    public event Action<int>? ZoomAsked;

    protected override void OnScroll(ScrollEventArgs se)
    {
        base.OnScroll(se);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _screen?.Dispose();
            _backdrop?.Dispose();
            _renderer.Dispose();
        }
        base.Dispose(disposing);
    }
}
