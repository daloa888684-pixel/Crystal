using Client.MirControls;
using Client.MirGraphics;
using Client.MirNetwork;
using Client.MirSounds;
using SlimDX;
using C = ClientPackets;
using S = ServerPackets;

namespace Client.MirScenes.Dialogs
{
    /// <summary>
    /// 主界面常驻按钮（feature: claude/main-buttons）。服务端 Configs\MainButtons.ini 配的按钮，常驻在主界面上。
    /// 这个控件铺满整个屏幕但自己不接鼠标：只有鼠标在某个按钮上时才算“在这个控件上”，地图照样能点。
    /// 它在 GameScene 里紧跟在主界面（MainDialog）后面创建，所以背包、人物、NPC 对话这些窗口会盖在按钮上面。
    /// 按钮：图片按钮（图库 + 编号）或文字按钮（程序画底色和边框）。右上角角标（* = 红点）、闪烁、底部倒计时。
    /// 点按钮只把按钮名发给服务端，跑什么脚本由服务端决定。
    /// </summary>
    public sealed class MainButtonBar : MirControl
    {
        private sealed class Entry
        {
            public MainButtonInfo Info;
            public MirControl Control;      //MirButton（图片）或 MirLabel（文字）
            public MirLabel BadgeLabel, TimeLabel;
            public long EndTime;            //倒计时结束的 CMain.Time，0 = 没有
            public int LastShownSeconds = int.MinValue;
            public Color BaseBack;
            public bool Expired;
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private static readonly Color ButtonBorder = Color.FromArgb(255, 200, 160, 90);
        private MainButtonLayout _layout = new MainButtonLayout();
        private bool _enabled;
        private int _layoutWidth, _layoutHeight, _layoutMainTop;
        private long _nextFlash;
        private bool _flashOn;
        private long _nextClick;

        public MainButtonBar()
        {
            Location = Point.Empty;
            Size = new Size(Settings.ScreenWidth, Settings.ScreenHeight);
            DrawControlTexture = false;
            Visible = true;
        }

        /// <summary>只有鼠标在某个可见按钮上才算在这个控件上，空白处让给地图。</summary>
        public override bool IsMouseOver(Point p)
        {
            if (!Visible || Controls == null) return false;
            for (int i = 0; i < Controls.Count; i++)
                if (Controls[i] != null && Controls[i].IsMouseOver(p)) return true;
            return false;
        }

        #region 收表

        public void Receive(S.MainButtonList p)
        {
            Clear();

            _enabled = p.Enabled;
            _layout = p.Layout ?? new MainButtonLayout();

            if (_enabled && p.Buttons != null)
            {
                foreach (MainButtonInfo info in p.Buttons)
                {
                    Entry entry = Create(info);
                    if (entry != null) _entries.Add(entry);
                }
            }

            DoLayout();
            Process();
        }

        private void Clear()
        {
            foreach (Entry entry in _entries)
                if (entry.Control != null && !entry.Control.IsDisposed)
                    entry.Control.Dispose();
            _entries.Clear();
        }

        private static MLibrary FindLibrary(string name)
        {
            switch ((name ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "PRGUSE": return Libraries.Prguse;
                case "PRGUSE2": return Libraries.Prguse2;
                case "PRGUSE3": return Libraries.Prguse3;
                case "UI_32BIT": return Libraries.UI_32bit;
                case "BUFFICON": return Libraries.BuffIcon;
                case "HELP": return Libraries.Help;
                case "TITLE": return Libraries.Title;
                case "MAGICON": return Libraries.MagIcon;
                case "MAGICON2": return Libraries.MagIcon2;
                case "ITEMS": return Libraries.Items;
                case "STATEITEMS": case "STATEITEM": return Libraries.StateItems;
                default: return null;
            }
        }

        private Entry Create(MainButtonInfo info)
        {
            Entry entry = new Entry { Info = info };
            MLibrary library = info.Index >= 0 ? FindLibrary(info.Library) : null;
            //选了别的版本的整套界面：那套里有这个图库、这张图就用它，图上自带边框，不再另画（claude/gom-ui-parity）
            MLibrary skin = info.Index >= 0 ? InterfaceImages.Current?.Pictures?.Find((info.Library ?? string.Empty).Trim()) : null;
            if (skin != null && skin.GetSize(info.Index).IsEmpty) skin = null;
            library = skin ?? library;
            Color textColour = Color.FromArgb(info.TextColour);

            if (library != null)
            {
                MirButton button = new MirButton
                {
                    Parent = this,
                    Library = library,
                    Index = info.Index,
                    HoverIndex = info.HoverIndex,
                    PressedIndex = info.PressIndex,
                    Border = skin == null,
                    BorderColour = ButtonBorder,
                    Sound = SoundList.ButtonA,
                    Hint = info.Hint,
                };

                if (info.Width > 0 && info.Height > 0)
                {
                    button.AutoSize = false;
                    button.Size = new Size(info.Width, info.Height);
                }

                if (!string.IsNullOrEmpty(info.Text))
                {
                    button.Text = info.Text;
                    button.FontColour = textColour;
                }

                entry.Control = button;
            }
            else
            {
                //文字按钮（或图库名写错、图片编号 -1 都退回文字按钮）
                entry.BaseBack = Color.FromArgb(info.BackColour);
                MirLabel label = new FramedLabel
                {
                    Parent = this,
                    Size = new Size(info.Width > 0 ? info.Width : _layoutDefaultWidth(), info.Height > 0 ? info.Height : _layoutDefaultHeight()),
                    DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak,
                    BackColour = entry.BaseBack,
                    Border = true,
                    BorderColour = ButtonBorder,
                    ForeColour = textColour,
                    OutLine = true,
                    Text = string.IsNullOrEmpty(info.Text) ? info.Name : info.Text,
                    Font = new Font(Settings.FontName, 9F, FontStyle.Bold),
                    Sound = SoundList.ButtonA,
                    Hint = info.Hint,
                };
                label.MouseEnter += (o, e) => { if (!label.IsDisposed) label.BackColour = Lighten(entry.BaseBack); };
                label.MouseLeave += (o, e) => { if (!label.IsDisposed) label.BackColour = entry.BaseBack; };
                entry.Control = label;
            }

            Size size = entry.Control.Size;

            entry.BadgeLabel = new MirLabel
            {
                Parent = entry.Control,
                NotControl = true,
                AutoSize = true,
                BackColour = Color.FromArgb(255, 200, 20, 20),
                DrawControlTexture = true,
                ForeColour = Color.White,
                Font = new Font(Settings.FontName, 7F, FontStyle.Bold),
                Visible = false,
            };

            entry.TimeLabel = new MirLabel
            {
                Parent = entry.Control,
                NotControl = true,
                Location = new Point(0, Math.Max(0, size.Height - 14)),
                Size = new Size(size.Width, 14),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.Yellow,
                OutLine = true,
                Font = new Font(Settings.FontName, 7F),
                Visible = false,
            };

            SetBadge(entry, info.Badge);

            if (info.Seconds >= 0)
                entry.EndTime = CMain.Time + info.Seconds * 1000L;

            string name = info.Name;
            entry.Control.Click += (o, e) =>
            {
                if (CMain.Time < _nextClick) return;
                _nextClick = CMain.Time + 300;
                Network.Enqueue(new C.MainButtonClick { Name = name });
            };

            return entry;
        }

        private int _layoutDefaultWidth() => Math.Max(8, (int)_layout.Width);
        private int _layoutDefaultHeight() => Math.Max(8, (int)_layout.Height);

        private static Color Lighten(Color c) =>
            Color.FromArgb(c.A, Math.Min(255, c.R + 40), Math.Min(255, c.G + 30), Math.Min(255, c.B + 15));

        private static void SetBadge(Entry entry, string badge)
        {
            MirLabel label = entry.BadgeLabel;
            if (string.IsNullOrEmpty(badge))
            {
                label.Visible = false;
                return;
            }

            Size size = entry.Control.Size;
            bool dot = badge == "*";
            //* = 只显示一个红点（MirLabel 没字不画，所以用“●”）
            label.Text = dot ? "●" : badge;
            label.ForeColour = dot ? Color.Red : Color.White;
            label.BackColour = dot ? Color.Empty : Color.FromArgb(255, 200, 20, 20);
            label.OutLine = dot;
            int w = Math.Min(label.Size.Width, size.Width);
            label.Location = new Point(Math.Max(0, size.Width - w - 1), dot ? -2 : 1);
            label.Visible = true;
        }

        #endregion

        #region 排列

        /// <summary>
        /// 自动排列：右下（默认）从屏幕右边、主界面上方开始往左排，满一行往上换行；
        /// 左下从左边往右排、往上换行；右上 / 左上 / 上中 往下换行。写了 X/Y 的按钮单独放。
        /// </summary>
        private void DoLayout()
        {
            _layoutWidth = Settings.ScreenWidth;
            _layoutHeight = Settings.ScreenHeight;
            Size = new Size(Settings.ScreenWidth, Settings.ScreenHeight);

            int mainTop = Settings.ScreenHeight;
            if (GameScene.Scene?.MainDialog != null && !GameScene.Scene.MainDialog.IsDisposed)
                mainTop = GameScene.Scene.MainDialog.Location.Y;
            _layoutMainTop = mainTop;

            const int margin = 8;
            int perLine = Math.Max(1, (int)_layout.PerLine);
            int spacing = _layout.Spacing;

            List<Entry> auto = _entries.Where(x => !x.Info.HasPos).ToList();

            //一格多大：按这一批里最大的按钮算，排出来整齐
            int cellW = auto.Count == 0 ? _layout.Width : auto.Max(x => x.Control.Size.Width);
            int cellH = auto.Count == 0 ? _layout.Height : auto.Max(x => x.Control.Size.Height);

            int lines = (auto.Count + perLine - 1) / perLine;
            int widest = Math.Min(perLine, auto.Count);

            for (int i = 0; i < auto.Count; i++)
            {
                int along = i % perLine;   //这一行(列)里第几个
                int line = i / perLine;    //第几行(列)

                int col = _layout.Vertical ? line : along;
                int row = _layout.Vertical ? along : line;

                int x, y;
                switch (_layout.Anchor)
                {
                    case 1: //左下：从左往右，往上换行
                        x = margin + col * (cellW + spacing);
                        y = mainTop - margin - cellH - row * (cellH + spacing);
                        break;
                    case 2: //右上：从右往左，往下换行（小地图在右上角，一般要配 OffsetY 或 OffsetX 让开）
                        x = Settings.ScreenWidth - margin - cellW - col * (cellW + spacing);
                        y = margin + row * (cellH + spacing);
                        break;
                    case 3: //左上
                        x = margin + col * (cellW + spacing);
                        y = margin + row * (cellH + spacing);
                        break;
                    case 4: //上方居中
                        {
                            int count = _layout.Vertical ? lines : widest;
                            int total = count * cellW + Math.Max(0, count - 1) * spacing;
                            x = (Settings.ScreenWidth - total) / 2 + col * (cellW + spacing);
                            y = margin + row * (cellH + spacing);
                        }
                        break;
                    default: //右下：从右往左，往上换行
                        x = Settings.ScreenWidth - margin - cellW - col * (cellW + spacing);
                        y = mainTop - margin - cellH - row * (cellH + spacing);
                        break;
                }

                Entry entry = auto[i];
                Size size = entry.Control.Size;
                //比格子小的按钮放在格子中间
                entry.Control.Location = new Point(
                    x + _layout.OffsetX + (cellW - size.Width) / 2,
                    y + _layout.OffsetY + (cellH - size.Height) / 2);
            }

            foreach (Entry entry in _entries.Where(x => x.Info.HasPos))
            {
                Size size = entry.Control.Size;
                int x = entry.Info.X >= 0 ? entry.Info.X : Settings.ScreenWidth + entry.Info.X - size.Width;
                int y = entry.Info.Y >= 0 ? entry.Info.Y : Settings.ScreenHeight + entry.Info.Y - size.Height;
                entry.Control.Location = new Point(x, y);
            }
        }

        #endregion

        #region 每帧

        public void Process()
        {
            //“摄影模式”隐藏主界面时按钮跟着藏
            MainDialog main = GameScene.Scene?.MainDialog;
            if (main != null && !main.IsDisposed && Visible != main.Visible) Visible = main.Visible;

            if (_entries.Count == 0) return;

            //换了分辨率或者主界面挪了位置，重新排
            int mainTop = GameScene.Scene?.MainDialog != null ? GameScene.Scene.MainDialog.Location.Y : Settings.ScreenHeight;
            if (_layoutWidth != Settings.ScreenWidth || _layoutHeight != Settings.ScreenHeight || _layoutMainTop != mainTop)
                DoLayout();

            bool flashTick = false;
            if (CMain.Time >= _nextFlash)
            {
                _nextFlash = CMain.Time + 450;
                _flashOn = !_flashOn;
                flashTick = true;
            }

            foreach (Entry entry in _entries)
            {
                if (entry.Control == null || entry.Control.IsDisposed) continue;

                if (flashTick)
                {
                    if (entry.Info.Flash)
                    {
                        entry.Control.BorderColour = _flashOn ? Color.Gold : ButtonBorder;
                        if (entry.Control is MirLabel label && MouseControl != label)
                            label.BackColour = _flashOn ? Lighten(Lighten(entry.BaseBack)) : entry.BaseBack;
                    }
                }

                if (entry.EndTime > 0 && !entry.Expired)
                {
                    int left = (int)Math.Max(0, (entry.EndTime - CMain.Time + 999) / 1000);
                    if (left != entry.LastShownSeconds)
                    {
                        entry.LastShownSeconds = left;
                        if (left <= 0)
                        {
                            entry.Expired = true;
                            entry.TimeLabel.Visible = false;
                            if (entry.Info.HideOnEnd) entry.Control.Visible = false;
                        }
                        else
                        {
                            entry.TimeLabel.Text = TimeText(left);
                            entry.TimeLabel.Visible = true;
                        }
                    }
                }
            }
        }

        public static string TimeText(int seconds)
        {
            seconds = Math.Max(0, seconds);
            return seconds >= 3600
                ? string.Format("{0}:{1:00}:{2:00}", seconds / 3600, seconds / 60 % 60, seconds % 60)
                : string.Format("{0:00}:{1:00}", seconds / 60, seconds % 60);
        }

        #endregion

        private sealed class FramedLabel : MirLabel
        {
            private static readonly Color Shadow = Color.FromArgb(255, 16, 10, 4);
            private static readonly Color BevelLight = Color.FromArgb(255, 150, 120, 70);
            private static readonly Color BevelDark = Color.FromArgb(255, 40, 26, 12);

            private Rectangle _paintedBounds;
            private Vector2[] _outline, _goldEdge, _topLeft, _bottomRight;

            protected override void DrawBorder()
            {
                if (!Border) return;

                Rectangle bounds = DisplayRectangle;
                if (bounds.Width < 6 || bounds.Height < 6)
                {
                    base.DrawBorder();
                    return;
                }

                if (_paintedBounds != bounds)
                {
                    _paintedBounds = bounds;
                    _outline = Outline(bounds, 0);
                    _goldEdge = Outline(bounds, 1);

                    var topLeft = new Vector2(bounds.Left + 2, bounds.Top + 2);
                    var topRight = new Vector2(bounds.Right - 3, bounds.Top + 2);
                    var bottomLeft = new Vector2(bounds.Left + 2, bounds.Bottom - 3);
                    var bottomRight = new Vector2(bounds.Right - 3, bounds.Bottom - 3);
                    _topLeft = new[] { bottomLeft, topLeft, topRight };
                    _bottomRight = new[] { bottomLeft, bottomRight, topRight };
                }

                DXManager.Sprite.Flush();
                DXManager.Line.Draw(_outline, Shadow);
                DXManager.Line.Draw(_goldEdge, BorderColour);
                DXManager.Line.Draw(_topLeft, BevelLight);
                DXManager.Line.Draw(_bottomRight, BevelDark);
            }

            private static Vector2[] Outline(Rectangle bounds, int inset)
            {
                float left = bounds.Left + inset, right = bounds.Right - 1 - inset;
                float top = bounds.Top + inset, bottom = bounds.Bottom - 1 - inset;
                return new[]
                {
                    new Vector2(left, top), new Vector2(right, top), new Vector2(right, bottom),
                    new Vector2(left, bottom), new Vector2(left, top)
                };
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _entries.Clear();
            base.Dispose(disposing);
        }
    }
}
