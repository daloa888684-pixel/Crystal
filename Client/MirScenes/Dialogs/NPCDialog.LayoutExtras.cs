using Client.MirControls;

namespace Client.MirScenes.Dialogs
{
    /// <summary>
    /// NPC 排版标签的补充属性（feature: claude/npc-layout-more）：
    ///   tips=文字（^ 换行）      鼠标指上去出提示，Text / Img / Button / Layout 都能写
    ///   item=物品名或编号        鼠标指上去看物品属性；Img 不写 img 时直接画这样物品的图标
    ///   Panel 或 Img bg=1 上：pos=center 或 x,y｜move=1 能拖｜close=0 不要关闭按钮，close=x,y 换地方
    ///   Img 上：frames=张数 speed=毫秒 loop=遍数 offset=1 blend=1 动画；max= value= dir= 进度条；grid=左,上,右,下 九宫格
    ///   &lt;Layout|list=名字|x|y|width|height&gt; 滚动区，别的标签写 in=名字 放进去
    /// </summary>
    public sealed partial class NPCDialog
    {
        private readonly Dictionary<string, NpcScrollList> _layoutLists = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, (Rectangle Area, int Scroll)> _layoutScrolls = new(StringComparer.OrdinalIgnoreCase);
        private NpcLayoutTag _layoutWindow;
        private string _layoutPlaced;
        private bool _layoutPlacePending;
        private Point _layoutPlacedAt; //上次自动摆到哪里；还在那里就是玩家没拖过

        // 按钮先做事再 GOTO 回来时，服务端会先发一页空的，窗口关一下又开。这一小会儿里算没关过。
        private const long LayoutKeepTime = 1000;
        private long _layoutKeepUntil;
        private uint _layoutKeepNpc;

        /// <summary>窗口开着，或者刚被一页空的关掉、又是同一个 NPC 来的页。</summary>
        private bool LayoutSameWindow => Visible || CMain.Time < _layoutKeepUntil && GameScene.NPCID == _layoutKeepNpc;

        /// <summary>换页之前：记住滚到哪里，窗口的设置回到原来的样子。</summary>
        private void LayoutWindowReset()
        {
            if (Visible || !LayoutSameWindow) _layoutScrolls.Clear();
            if (Visible)
                foreach (var pair in _layoutLists)
                    _layoutScrolls[pair.Key] = (new Rectangle(pair.Value.Location, pair.Value.Size), pair.Value.Scroll);
            _layoutLists.Clear();

            _layoutWindow = null;
            Movable = false;
            CloseButton.Visible = true;
        }

        private void LayoutWindowBegin(bool empty)
        {
            if (empty)
            {
                // 玩家自己关的窗口已经不是 Visible，不会走到这里来记
                if (Visible)
                {
                    _layoutKeepUntil = CMain.Time + LayoutKeepTime;
                    _layoutKeepNpc = GameScene.NPCID;
                }
                return;
            }

            bool same = LayoutSameWindow;
            _layoutKeepUntil = 0;
            foreach (var tag in _layoutTags)
                if (tag.Type == "PANEL" || tag.Type == "IMG" && tag.GetBool("bg")) _layoutWindow = tag;

            string wanted = _layoutWindow?.Get("pos")?.Trim();
            bool move = _layoutWindow?.GetBool("move") == true;
            Movable = move;
            string place = string.IsNullOrEmpty(wanted) && !move ? null : wanted ?? "";

            // 同一个窗口里翻页，玩家拖到哪里就留在哪里；位置写得不一样、或者刚打开，才重新摆
            _layoutPlacePending = place != null && !(same && place == _layoutPlaced);
            if (place == null && _layoutPlaced != null) Location = Point.Empty;
            _layoutPlaced = place;
        }

        /// <summary>窗口大小定下来以后：摆位置和关闭按钮。</summary>
        private void LayoutWindowApply()
        {
            if (_layoutWindow == null || _panel != null) return;

            var (shown, at) = _layoutWindow.CloseButton(_layoutPanelSize);
            CloseButton.Visible = shown;
            if (at is { } close) CloseButton.Location = close;

            if (_layoutPlaced == null) return;
            var screen = new Size(Settings.ScreenWidth, Settings.ScreenHeight);
            var home = _layoutWindow.WindowPosition(Size, screen) ?? Point.Empty;
            if (!Movable || _layoutPlacePending || Location == _layoutPlacedAt)
                Location = home;
            else Location = NpcLayoutExtras.Inside(Location, Size, screen);
            _layoutPlacedAt = home;
            if (Movable) GameScene.Scene?.SavedWindows?.PlaceNpc(this, home);
            _layoutPlacePending = false;
        }

        // ---------- 滚动区 ----------

        /// <summary>先把滚动区建好，这样东西写在滚动区前面也放得进去。</summary>
        private void LayoutListsBegin()
        {
            foreach (var tag in _layoutTags)
            {
                string name = tag.ListName();
                if (name == null || _layoutLists.Count >= NpcLayoutExtras.MaxLists || _layoutLists.ContainsKey(name)) continue;
                var size = new Size(Math.Clamp(tag.GetInt("width", 200), 20, NpcLayout.MaxPanelWidth),
                    Math.Clamp(tag.GetInt("height", 120), 20, NpcLayout.MaxPanelHeight));
                _layoutLists[name] = new NpcScrollList(size, tag.GetBool("bar", true))
                {
                    Name = name,
                    Location = new Point(Math.Clamp(tag.GetInt("x"), 0, NpcLayout.MaxPanelWidth), Math.Clamp(tag.GetInt("y"), 0, NpcLayout.MaxPanelHeight))
                };
            }
        }

        /// <summary>轮到这个标签时才放上窗口，前后次序和别的标签一样。</summary>
        private MirControl CreateLayoutList(NpcLayoutTag tag)
        {
            if (!_layoutLists.TryGetValue(tag.ListName(), out var list) || list.Parent != null) return null;
            list.Parent = this;
            return list;
        }

        private void LayoutListsEnd()
        {
            foreach (var pair in _layoutLists)
            {
                var area = new Rectangle(pair.Value.Location, pair.Value.Size);
                pair.Value.Finish(_layoutScrolls.TryGetValue(pair.Key, out var before) && before.Area == area ? before.Scroll : 0);
            }
        }

        // ---------- 提示和物品 ----------

        /// <summary>挂上提示、物品属性，写了 in= 的放进滚动区。返回 true = 滚轮已经归滚动区管。</summary>
        private bool LayoutHook(MirControl control, NpcLayoutTag tag)
        {
            if (control is NpcScrollList) return true;

            if (tag.Tip() is { } tip)
            {
                control.Hint = tip;
                control.NotControl = false;
            }

            if (LayoutItem(tag) is { } info)
            {
                control.NotControl = false;
                UserItem item = null;
                control.MouseEnter += (_, _) => GameScene.Scene.CreateItemLabel(item ??= new UserItem(info)
                {
                    MaxDura = info.Durability, CurrentDura = info.Durability,
                    Count = (ushort)Math.Clamp(tag.GetInt("count", 1), 1, ushort.MaxValue)
                });
                control.MouseLeave += (_, _) => GameScene.Scene.DisposeItemLabel();
                control.Disposing += (_, _) =>
                {
                    if (item != null && GameScene.HoverItem == item) GameScene.Scene.DisposeItemLabel();
                };
            }

            if (tag.InList() is not { } name || !_layoutLists.TryGetValue(name, out var list)) return false;
            list.Add(control);
            return true;
        }

        private static ItemInfo LayoutItem(NpcLayoutTag tag)
        {
            int index = tag.Type is "TEXT" or "IMG" or "BUTTON" or "LAYOUT" ? tag.ItemIndex() : 0;
            return index == 0 ? null : GameScene.ItemInfoList.FirstOrDefault(info => info.Index == index);
        }

        private static NpcImageRef LayoutItemImage(NpcLayoutTag tag) =>
            string.IsNullOrWhiteSpace(tag.Get("img")) && LayoutItem(tag) is { } info ? new NpcImageRef { Library = "Items", Index = info.Image } : null;
    }
}
