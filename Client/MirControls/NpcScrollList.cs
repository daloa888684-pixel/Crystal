using Client.MirGraphics;
using SlimDX.Direct3D9;

namespace Client.MirControls
{
    /// <summary>
    /// NPC 排版里的滚动区（claude/npc-layout-more）：里面的东西超出框的部分裁掉，滚轮或拖右边的滑块往下看。
    /// 没写进框里的部分画不出来，也点不到。
    /// </summary>
    public sealed class NpcScrollList : MirControl
    {
        private const int BarWidth = 8, WheelStep = 40;

        private readonly List<(MirControl Control, Point Home)> _items = new();
        private readonly MirControl _track, _thumb;
        private int _content;

        public string Name;
        public int Scroll { get; private set; }
        public int MaxScroll => Math.Max(0, _content - Size.Height);

        /// <summary>正在画哪个滚动区。混色画法会让显卡重新记一遍状态，画之前要先把裁剪收起来。</summary>
        private static Rectangle? _clip;

        public NpcScrollList(Size size, bool bar)
        {
            Size = size;
            MouseWheel += (_, e) => Wheel(e);
            if (!bar) return;

            _track = new MirControl
            {
                Parent = this, Visible = false, DrawControlTexture = true, BackColour = Color.FromArgb(160, 20, 14, 8),
                Location = new Point(size.Width - BarWidth, 0), Size = new Size(BarWidth, size.Height)
            };
            _track.MouseWheel += (_, e) => Wheel(e);
            _track.Click += (_, _) => ScrollTo(Scroll + (CMain.MPoint.Y < _thumb.DisplayLocation.Y ? -Size.Height : Size.Height));
            _thumb = new MirControl
            {
                Parent = this, Visible = false, DrawControlTexture = true, BackColour = Color.FromArgb(230, 200, 160, 100),
                Location = _track.Location, Size = new Size(BarWidth, size.Height), Movable = true
            };
            _thumb.MouseWheel += (_, e) => Wheel(e);
            _thumb.OnMoving += (_, _) =>
            {
                int room = Size.Height - _thumb.Size.Height;
                if (room > 0) ScrollTo((int)((long)Math.Clamp(_thumb.Location.Y, 0, room) * MaxScroll / room), true);
            };
        }

        public void Add(MirControl control)
        {
            Point home = control.Location;
            control.Parent = this;
            control.MouseWheel += (_, e) => Wheel(e);
            _items.Add((control, home));
            _content = Math.Min(NpcLayoutExtras.MaxScroll, Math.Max(_content, home.Y + control.Size.Height));
        }

        /// <summary>东西都放好以后调一次。</summary>
        public void Finish(int scroll)
        {
            if (_track != null)
            {
                // 滑块要压在内容上面
                _track.BringToFront();
                _thumb.BringToFront();
                _track.Visible = _thumb.Visible = MaxScroll > 0;
            }
            ScrollTo(scroll);
        }

        private void Wheel(MouseEventArgs e) =>
            ScrollTo(Scroll - e.Delta / SystemInformation.MouseWheelScrollDelta * WheelStep);

        private void ScrollTo(int value, bool dragging = false)
        {
            Scroll = Math.Clamp(value, 0, MaxScroll);
            foreach (var (control, home) in _items)
                if (!control.IsDisposed) control.Location = new Point(home.X, home.Y - Scroll);
            if (_thumb == null) return;

            var (start, length) = NpcLayoutExtras.Thumb(Size.Height, Size.Height, _content, Scroll);
            if (_thumb.Size.Height != length) _thumb.Size = new Size(BarWidth, length);
            _thumb.Location = new Point(Size.Width - BarWidth, dragging ? Math.Clamp(_thumb.Location.Y, 0, Size.Height - length) : start);
        }

        public override void Draw()
        {
            if (IsDisposed || !Visible || Size.Width <= 0 || Size.Height <= 0) return;

            OnBeforeShown();
            BeforeDrawControl();
            var screen = new Rectangle(0, 0, Settings.ScreenWidth, Settings.ScreenHeight);
            var area = Rectangle.Intersect(DisplayRectangle, screen);
            if (area.Width > 0 && area.Height > 0)
                try
                {
                    // 画别的东西时可能换过画布，换一次裁剪范围就没了，所以每样都重新设
                    foreach (var control in Controls.ToArray())
                    {
                        if (control == null || control.IsDisposed || !control.DisplayRectangle.IntersectsWith(area)) continue;
                        SetClip(area);
                        control.Draw();
                    }
                }
                finally
                {
                    SetClip(null);
                }
            AfterDrawControl();
            OnShown();
        }

        private static void SetClip(Rectangle? area)
        {
            DXManager.Sprite.Flush();
            if (area is { } rectangle) DXManager.Device.ScissorRect = rectangle;
            DXManager.Device.SetRenderState(RenderState.ScissorTestEnable, area != null);
            _clip = area;
        }

        /// <summary>切换混色方式：开关混色会让显卡把当前状态记下来，记的时候不能带着裁剪，不然整个画面都会被裁。</summary>
        internal static void SetBlend(bool value, float rate = 1F)
        {
            var clip = _clip;
            if (clip != null) SetClip(null);
            DXManager.SetBlend(value, rate);
            if (clip != null) SetClip(clip);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _items.Clear();
            base.Dispose(disposing);
        }
    }
}
