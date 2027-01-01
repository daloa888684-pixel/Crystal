using Client.MirControls;
using Client.MirGraphics;
using Client.MirNetwork;
using C = ClientPackets;
using S = ServerPackets;

namespace Client.MirScenes.Dialogs
{
    /// <summary>
    /// 脚本面板（claude/script-panels）：同一个对话框类，换成挂在屏幕上的样子。字、图、按钮的写法和 NPC 对话一模一样，
    /// 只是底图、位置由脚本定，没有名字、关闭和翻页，点的链接只回给这个面板。服务端见 Server/MirEnvir/ScriptPanels.cs。
    /// </summary>
    public sealed partial class NPCDialog
    {
        private const int ClickGap = 250; //比服务端默认的 200 长一点，点快了在这边就不发，不会点了没反应
        private S.ScriptPanel _panel, _panelNext;
        private bool _panelPlaced, _panelImage;
        private Point _panelHome, _panelOffset;
        private long _panelClick, _panelShown;

        internal static NPCDialog CreatePanel(GameScene scene) => new() { Parent = scene, SkinPanel = InterfacePanel.None, Visible = false, Sort = false };

        internal string PanelName => _panel?.Name;
        internal S.ScriptPanel PanelFrame => _panel;
        /// <summary>挂在别的窗口上的面板；null = 挂在屏幕上。</summary>
        internal bool PanelOnWindow => _panel != null && _panel.Anchor != ScriptPanelPlace.Screen;

        internal void ShowPanel(S.ScriptPanel frame)
        {
            // 鼠标正按在这个面板上，等松开再换，不然这一下就白点了
            if (_panel != null && Pressed())
            {
                _panelNext = frame;
                return;
            }
            _panelNext = null;
            bool same = _panel == frame;
            if (!same && (_panel == null || _panel.Instance != frame.Instance || _panel.Anchor != frame.Anchor || frame.Reset)) _panelPlaced = false;
            if (!same) _panelShown = CMain.Time;
            _panel = frame;
            HideTooltip(); // 旧的字没了，它带出来的说明也收掉
            BigButtons.Clear();
            BigButtonDialog.Hide();
            NewText(GameScene.Scene.RenderCurrencySpeech(frame.Lines), preservePosition: same);
            if (!PanelOnWindow) Visible = true;
        }

        /// <summary>泡点、灵符这些数变了：里面写了数的面板重画一遍。</summary>
        internal void RefreshCurrency()
        {
            if (_panel != null && _panelNext == null && GameScene.HasCurrency(_panel.Lines)) ShowPanel(_panel);
        }

        private NpcImageRef LayoutImage(string value)
        {
            var image = NpcImageRef.Parse(value);
            if (image != null) image.SkinFirst = _panel != null;
            return image;
        }

        private bool Pressed()
        {
            if (Moving) return true;
            for (var control = ActiveControl; control != null; control = control.Parent)
                if (control == this) return true;
            return false;
        }

        private Rectangle PanelTextArea()
        {
            int width = PanelLibrary(out var library) ? library.GetTrueSize(_panel.Image).Width - _panel.TextX : 0;
            return new Rectangle(_panel.TextX, _panel.TextY, Math.Max(width, 420), 0);
        }

        private bool PanelLibrary(out MLibrary library)
        {
            library = _panel.Image < 0 ? null : NpcLayoutAssets.GetLibrary(_panel.Library, skinFirst: true);
            return library != null && !library.GetTrueSize(_panel.Image).IsEmpty;
        }

        /// <summary>排好字以后：换上自己的底图，收起对话框才有的东西，摆到位。</summary>
        private void PanelApply()
        {
            MirControl[] extras = [CloseButton, HelpButton, UpButton, DownButton, PositionBar, QuestButton, NameLabel];
            foreach (var extra in extras) extra.Visible = false;

            _panelImage = PanelLibrary(out var library);
            if (_panelImage)
            {
                Library = library;
                Index = _panel.Image;
                Size = library.GetTrueSize(_panel.Image);
            }
            else
            {
                if (_panel.Image >= 0 && MissingImages.Add(_panel.Library + "/" + _panel.Image))
                    CMain.SaveError($"脚本面板「{_panel.Name}」的底图 {_panel.Library}/{_panel.Image} 找不到，只显示上面的字和按钮");
                Index = -1;
                if (!HasCustomPanel)
                {
                    var used = Rectangle.Empty;
                    // 面板这时可能还没亮出来，不能拿 Visible 判断。文字行按整行占宽，算它里面的字
                    foreach (var control in Controls)
                        if (!extras.Contains(control) && control != BigButtonDialog && !TextLabel.Contains(control))
                            used = Rectangle.Union(used, new Rectangle(control.Location, control.Size));
                    foreach (var label in TextLabel)
                        if (label is { IsDisposed: false } && !string.IsNullOrWhiteSpace(label.Text))
                            used = Rectangle.Union(used, new Rectangle(label.Location, new Size(
                                TextRenderer.MeasureText(CMain.Graphics, label.Text, label.Font).Width, label.Size.Height)));
                    Size = new Size(Math.Max(1, used.Right), Math.Max(1, used.Bottom));
                }
            }
            DrawImage = _panelImage;
            Movable = _panel.Movable;
            Sort = false;
            PlacePanel();
            Redraw();
        }

        private static readonly HashSet<string> MissingImages = new(StringComparer.OrdinalIgnoreCase);

        private void PlacePanel()
        {
            if (PanelOnWindow)
            {
                var written = new Point(_panel.X, _panel.Y);
                if (!_panelPlaced || written != _panelHome) _panelOffset = written;
                _panelHome = written;
                _panelPlaced = true;
                FollowPanel();
                return;
            }

            var home = new Point(Fit(_panel.X, Size.Width, _panel.ScreenWidth, Settings.ScreenWidth), Fit(_panel.Y, Size.Height, _panel.ScreenHeight, Settings.ScreenHeight));
            if (!_panelPlaced || home != _panelHome) Location = home;
            _panelHome = home;
            _panelPlaced = true;
        }

        /// <summary>脚本按小画面写的坐标搬到大画面：在左边的不动，在中间的跟着居中，在右边的贴着右边。整个跑到画面外的拉回来。</summary>
        internal static int Fit(int at, int size, int written, int screen)
        {
            if (written > 0 && written != screen)
            {
                int middle = at + size / 2;
                if (middle * 3 > written * 2) at += screen - written;
                else if (middle * 3 > written) at += (screen - written) / 2;
            }
            return at >= screen ? Math.Max(0, screen - size) : at + size <= 0 ? 0 : at;
        }

        /// <summary>每一帧：等着换的内容换上；挂在窗口上的跟着窗口走、跟着开关。</summary>
        internal void FollowPanel()
        {
            if (_panelNext != null && !Pressed()) ShowPanel(_panelNext);
            if (!PanelOnWindow) return;

            bool shown = Anchor(_panel.Anchor, out var window, out var origin);
            if (Visible != shown) Visible = shown;
            if (!shown) return;
            if (Moving) _panelOffset = new Point(Location.X - origin.X, Location.Y - origin.Y);
            else
            {
                var target = new Point(origin.X + _panelOffset.X, origin.Y + _panelOffset.Y);
                if (Location != target) Location = target;
            }

            var order = Parent.Controls;
            int mine = order.IndexOf(this), below = order.IndexOf(window);
            if (mine >= below) return;
            order.RemoveAt(mine);
            order.Insert(below, this);
            Parent.Redraw();
        }

        private static bool Anchor(byte place, out MirControl window, out Point origin)
        {
            var scene = GameScene.Scene;
            var self = scene.CharacterDialog;
            bool page = true;
            window = null;
            switch (place)
            {
                case ScriptPanelPlace.Character: window = self; break;
                case ScriptPanelPlace.Equipment: window = self; page = self?.CharacterPage.Visible == true; break;
                case ScriptPanelPlace.State: window = self; page = self?.StatePage.Visible == true; break;
                case ScriptPanelPlace.Attributes: window = self; page = self?.StatusPage.Visible == true; break;
                case ScriptPanelPlace.Skills: window = self; page = self?.SkillPage.Visible == true; break;
                case ScriptPanelPlace.Bag: window = scene.InventoryDialog; break;
                case ScriptPanelPlace.ChatLeft:
                case ScriptPanelPlace.ChatRight: window = scene.MainDialog; break;
                case ScriptPanelPlace.Shop: window = scene.GameShopDialog; break;
                case ScriptPanelPlace.Inspect: window = scene.InspectDialog; break;
                case ScriptPanelPlace.BigMap: window = scene.BigMapDialog; break;
            }
            origin = window?.DisplayLocation ?? Point.Empty;
            // 聊天框右边那一段从聊天框的右边沿算起
            if (place == ScriptPanelPlace.ChatRight && scene.ChatDialog != null)
                origin.X = scene.ChatDialog.DisplayLocation.X + scene.ChatDialog.Size.Width;
            return window is { Visible: true } && page;
        }

        /// <summary>没有底图的面板，空白的地方要让给地图，只有字和按钮接鼠标。按钮摆在底图外面也点得到。</summary>
        public override bool IsMouseOver(Point p)
        {
            if (_panel == null) return base.IsMouseOver(p);
            if (!Visible || Controls == null) return false;
            if (Moving || (_panelImage || HasCustomPanel) && DisplayRectangle.Contains(p)) return true;
            for (int i = 0; i < Controls.Count; i++)
                if (Controls[i]?.IsMouseOver(p) == true) return true;
            return false;
        }

        private void PanelClicked(string action)
        {
            if (string.IsNullOrEmpty(action) || CMain.Time < _panelClick) return;
            _panelClick = CMain.Time + ClickGap;
            Network.Enqueue(new C.ScriptPanelClick { Name = _panel.Name, Instance = _panel.Instance, Link = action });
        }

        internal void ClosePanel()
        {
            LayoutClear();
            _tooltipPanel?.Dispose();
            _tooltipPanel = null;
            Dispose();
        }
    }
}
