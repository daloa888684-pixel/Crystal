// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing.Drawing2D;

namespace UiEditor.App;

internal sealed class BuiltInCanvas : Panel
{
    private readonly Pictures _pictures;
    private readonly Dictionary<int, Bitmap> _numbers = [];
    private BuiltInPictures? _skin;
    private BuiltInDocument? _document;
    private float _scale = 1;
    private Rectangle _bounds;
    private Point _anchor, _down, _delta;
    private BuiltInPart? _drag;
    private string _selection = "窗口";
    public int Frame { get; set; }
    public bool Outlines { get; set; } = true;
    public bool ShowLocks { get; set; }
    public event Func<string, bool>? Pick;
    public event Action<string, Point>? MovePart;
    public event Action<Point>? PreviewPosition;

    public BuiltInCanvas(Pictures pictures)
    {
        _pictures = pictures;
        AutoScroll = true;
        TabStop = true;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(29, 34, 42);
        SetStyle(ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
    }

    public void SetSkin(BuiltInPictures? skin)
    {
        foreach (var bitmap in _numbers.Values) bitmap.Dispose();
        _numbers.Clear();
        _skin = skin;
        Invalidate();
    }

    public Bitmap? Preview(PanelPicture entry)
    {
        if (_skin?.Get(entry.Number) is { } image)
        {
            if (!_numbers.TryGetValue(entry.Number, out var bitmap)) _numbers.Add(entry.Number, bitmap = Pictures.Convert(image));
            return bitmap;
        }
        return entry.Library == "单页" ? null : _pictures.Get(entry.Reference);
    }

    public void Bind(BuiltInDocument document, string selection, Size screen, int percent, bool wholeScreen)
    {
        _document = document;
        _selection = selection;
        var area = document.Parts[0].Bounds;
        _anchor = Point.Empty;
        if (wholeScreen)
        {
            _anchor = document.Panel.Key switch
            {
                "MainDialog" => new((screen.Width - area.Width) / 2, screen.Height - area.Height),
                "MiniMapDialog" => new(screen.Width - area.Width, 0),
                "ChatDialog" => new((screen.Width - 1024) / 2 + 230, screen.Height - area.Height - 30),
                "ChatControlBar" => new((screen.Width - 1024) / 2 + 230, screen.Height - area.Height - 97),
                _ => new((screen.Width - area.Width) / 2, (screen.Height - area.Height) / 2)
            };
            area = new(Point.Empty, screen);
        }
        else
        {
            foreach (var part in document.Parts.Where(Shown)) area = Rectangle.Union(area, part.Bounds);
        }
        _bounds = area;
        _scale = percent > 0 ? percent / 100f : Math.Clamp(Math.Min((ClientSize.Width - 44f) / area.Width,
            (ClientSize.Height - 52f) / area.Height), .1f, 4f);
        AutoScrollMinSize = percent == 0 ? Size.Empty :
            new Size((int)Math.Ceiling(area.Width * _scale) + 40, (int)Math.Ceiling(area.Height * _scale) + 48);
        Invalidate();
    }

    private bool Shown(BuiltInPart p) => p.Visible && (ShowLocks || !p.Key.StartsWith("LockBar[") || p.Key == _selection);
    private Point Origin => new(
        Math.Max(20, (ClientSize.Width - (int)(_bounds.Width * _scale)) / 2) + AutoScrollPosition.X,
        Math.Max(24, (ClientSize.Height - (int)(_bounds.Height * _scale)) / 2) + AutoScrollPosition.Y);

    private Rectangle ScreenBounds(Rectangle r)
    {
        Point origin = Origin;
        int X(int x) => origin.X + (int)Math.Round((x + _anchor.X - _bounds.X) * _scale);
        int Y(int y) => origin.Y + (int)Math.Round((y + _anchor.Y - _bounds.Y) * _scale);
        return Rectangle.FromLTRB(X(r.Left), Y(r.Top), X(r.Right), Y(r.Bottom));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_document == null) return;
        var g = e.Graphics;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        var border = new Rectangle(Origin, new((int)(_bounds.Width * _scale), (int)(_bounds.Height * _scale)));
        using var background = new SolidBrush(Color.FromArgb(42, 50, 62));
        using var edge = new Pen(Color.FromArgb(84, 98, 116));
        using var box = new Pen(Color.FromArgb(130, 130, 187, 209));
        using var slot = new SolidBrush(Color.FromArgb(50, 0, 0, 0));
        using var active = new Pen(Color.FromArgb(78, 222, 199), 2);
        g.FillRectangle(background, border);
        g.DrawRectangle(edge, border);
        Rectangle selected = default;
        foreach (var part in _document.Parts.Where(Shown))
        {
            var area = part.Bounds;
            if (_drag == part) area.Offset(_delta);
            var dest = ScreenBounds(area);
            if (!dest.IntersectsWith(e.ClipRectangle)) continue;
            Bitmap? bitmap = null;
            if (part.HasPicture)
            {
                int id = part.PictureIndex(Frame);
                var picture = BuiltInPictures.Find(_document.Panel.Group, part.Library, id);
                bitmap = picture == null ? _pictures.Get($"{part.Library}/{id}") : Preview(picture);
                if (bitmap != null)
                {
                    // 控件大小决定点击范围。画原图时不拉伸透明边。
                    var image = ScreenBounds(new Rectangle(area.Location, bitmap.Size));
                    g.DrawImage(bitmap, image, 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel);
                }
            }
            if (part.IsCell) g.FillRectangle(slot, dest);
            if (Outlines || bitmap == null && !part.IsWindow) g.DrawRectangle(box, dest);
            if (bitmap == null && !part.IsWindow && dest.Height >= 12 && dest.Width >= 12)
            {
                string label = part.IsCell ? part.Caption[2..^2] : part.Caption;
                TextRenderer.DrawText(g, label, Font, dest, part.IsCell ? Color.Silver : Color.WhiteSmoke,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
            if ((part.Lock != null || part.PictureLock != null) && (dest.Width >= 12 || part.Key == _selection))
                DrawLock(g, dest.Location);
            if (part.Key == _selection) selected = dest;
        }
        if (!selected.IsEmpty) g.DrawRectangle(active, selected);
    }

    private static void DrawLock(Graphics g, Point p)
    {
        using var pen = new Pen(Color.Gold, 2);
        g.FillRectangle(Brushes.Black, p.X - 2, p.Y - 3, 13, 14);
        g.DrawArc(pen, p.X + 1, p.Y - 1, 6, 8, 180, 180);
        g.FillRectangle(Brushes.Gold, p.X, p.Y + 3, 9, 6);
    }

    private BuiltInPart? Hit(Point p) => _document?.Parts.LastOrDefault(part => Shown(part) && ScreenBounds(part.Bounds).Contains(p));

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || Hit(e.Location) is not { } part) return;
        Focus();
        if (Pick?.Invoke(part.Key) == false || !part.Movable) return;
        part = _document!.Part(part.Key);
        _drag = part;
        _down = e.Location;
        _delta = Point.Empty;
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag == null)
        {
            Cursor = Hit(e.Location)?.Movable == true ? Cursors.SizeAll : Cursors.Default;
            return;
        }
        _delta = new((int)Math.Round((e.X - _down.X) / _scale), (int)Math.Round((e.Y - _down.Y) / _scale));
        PreviewPosition?.Invoke(new(_drag.Bounds.X + _delta.X, _drag.Bounds.Y + _delta.Y));
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_drag == null || e.Button != MouseButtons.Left) return;
        var part = _drag;
        var offset = _delta;
        _drag = null;
        Capture = false;
        if (!offset.IsEmpty) MovePart?.Invoke(part.Key, new(part.Bounds.X + offset.X, part.Bounds.Y + offset.Y));
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && _drag != null)
        {
            PreviewPosition?.Invoke(_drag.Bounds.Location);
            _drag = null;
            Invalidate();
        }
    }

    protected override bool IsInputKey(Keys key) =>
        (key & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(key);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_document?.Part(_selection) is not { Movable: true } part) return;
        int step = e.Shift ? 10 : 1;
        var delta = e.KeyCode switch
        {
            Keys.Left => new Size(-step, 0), Keys.Right => new Size(step, 0),
            Keys.Up => new Size(0, -step), Keys.Down => new Size(0, step), _ => Size.Empty
        };
        if (delta.IsEmpty) return;
        e.Handled = true;
        MovePart?.Invoke(_selection, part.Bounds.Location + delta);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) SetSkin(null);
        base.Dispose(disposing);
    }
}
