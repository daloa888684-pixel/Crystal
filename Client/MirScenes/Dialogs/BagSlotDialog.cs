using Client.MirControls;

namespace Client.MirScenes.Dialogs
{
    /// <summary>
    /// 背包侧边专属格（claude/bag-side-slots）：背包窗口旁边的一排专属格。
    /// 跟着背包走：背包打开就贴在背包旁边显示，背包关掉一起关；服务器没开专属栏、身上专属格也是空的就不显示。
    /// 格子就是装备格（MirItemCell，GridType = Equipment，下标 24 以后），所以拿起背包里的物品点格子放进去、
    /// 点格子里的物品取回背包、双击背包里的专属物品自动放进去，都和穿脱装备一样走服务器，属性也和装备一样算。
    /// 界面全部用程序画（不依赖素材图），以后有美术图可以换成 MirImageControl 背景和格子底图。
    /// </summary>
    public sealed class BagSlotDialog : MirControl
    {
        private const int CellWidth = 44, NamedColumnWidth = 112, RowHeight = 42, TopHeight = 28, Padding = 8;

        private readonly MirGridType GridType;
        private readonly CharacterDialog Owner;
        private readonly MirLabel TitleLabel;
        private readonly MirControl[] Frames = new MirControl[BagSlotTable.MaxSlots];
        private readonly MirLabel[] NameLabels = new MirLabel[BagSlotTable.MaxSlots];
        private readonly MirItemCell[] Cells = new MirItemCell[BagSlotTable.MaxSlots];

        private InventoryDialog _inventory;
        private string _layoutKey = string.Empty;
        private readonly ClientRules.BagPanelState _panel = new();

        public BagSlotDialog(CharacterDialog owner, MirGridType gridType)
        {
            Owner = owner;
            GridType = gridType;

            BackColour = Color.FromArgb(235, 24, 20, 16);
            Border = true;
            BorderColour = Color.FromArgb(255, 150, 120, 70);
            DrawControlTexture = true;
            Sort = true;
            Size = new Size(Padding * 2 + CellWidth, TopHeight + RowHeight + Padding);

            TitleLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(0, 5),
                Size = new Size(Size.Width, 18),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.Gold,
                Font = new Font(Settings.FontName, 9F, FontStyle.Bold),
                Text = BagSlotTable.Current.Title,
                NotControl = true,
            };

            for (int i = 0; i < BagSlotTable.MaxSlots; i++)
            {
                //格子底框：先建，画在格子下面
                Frames[i] = new MirControl
                {
                    Parent = this,
                    Size = new Size(38, 34),
                    BackColour = Color.FromArgb(255, 40, 32, 22),
                    Border = true,
                    BorderColour = Color.FromArgb(255, 120, 95, 55),
                    DrawControlTexture = true,
                    NotControl = true,
                    Visible = false,
                };

                Cells[i] = new MirItemCell
                {
                    ItemSlot = BagSlotTable.BaseIndex + i,
                    GridType = gridType,
                    Parent = this,
                    Visible = false,
                };

                NameLabels[i] = new MirLabel
                {
                    Parent = this,
                    Size = new Size(NamedColumnWidth - 46, 34),
                    DrawFormat = TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak,
                    ForeColour = Color.FromArgb(255, 230, 200, 140),
                    NotControl = true,
                    Visible = false,
                };
            }

            //只有人物自己的专属栏跟着背包显示；英雄面板也建一份格子，只是为了 Grid 下标不为空，永远不显示
            if (gridType == MirGridType.Equipment && GameScene.Scene != null)
            {
                _inventory = GameScene.Scene.InventoryDialog;
                if (_inventory != null)
                {
                    _inventory.BeforeDraw += Inventory_BeforeDraw;
                    _inventory.VisibleChanged += Inventory_VisibleChanged;
                }
            }
        }

        /// <summary>专属格，下标 0 = 身上装备下标 24。给 CharacterDialog.Grid 用。</summary>
        public MirItemCell GetCell(int index)
        {
            return index >= 0 && index < Cells.Length ? Cells[index] : null;
        }

        private static bool Covered
        {
            get
            {
                var scene = GameScene.Scene;
                return scene?.TrustMerchantDialog?.Visible == true || scene?.StorageDialog?.Visible == true ||
                       scene?.TradeDialog?.Visible == true || scene?.GuestTradeDialog?.Visible == true;
            }
        }

        // 窗口打开后立即让出鼠标，不等背包的下一次绘制。
        public override bool Visible
        {
            get => base.Visible && _inventory?.Visible == true && !Covered;
            set => base.Visible = value;
        }

        public override void Hide()
        {
            _panel.SetExpanded(false);
            base.Visible = false;
        }

        public override void Show()
        {
            _panel.SetExpanded(true);
            UpdatePanel();
        }

        private void Inventory_VisibleChanged(object sender, EventArgs e)
        {
            if (!_inventory.Visible) UpdatePanel();
        }

        private void Inventory_BeforeDraw(object sender, EventArgs e) => UpdatePanel();

        private void UpdatePanel()
        {
            bool open = _inventory is { IsDisposed: false, Visible: true };
            bool show = _panel.Update(open, open && ShouldShow(), Covered);
            if (show != base.Visible) _redrawLater = true;
            base.Visible = show;
            if (Visible) RefreshLayout();
        }

        //专属栏是在画背包的中途打开的，这一帧的重画标记会被盖掉，下一轮再补画一次，不然要等鼠标动了才看得见。
        private bool _redrawLater;
        public void RedrawIfOpenedLate()
        {
            if (!_redrawLater) return;
            _redrawLater = false;
            Redraw();
        }

        private bool SlotVisible(BagSlotTable t, int i)
        {
            return t.IsSlotOpen(BagSlotTable.BaseIndex + i) || Cells[i].Item != null;
        }

        /// <summary>背包开着，并且服务器开了专属格（或者专属格里还放着东西，总开关关了也要能取回来）才显示。</summary>
        private bool ShouldShow()
        {
            if (GridType != MirGridType.Equipment || Owner == null || Owner.IsDisposed) return false;
            if (GameScene.Scene == null || GameScene.Scene.CharacterDialog != Owner) return false;
            if (_inventory == null || _inventory.IsDisposed || !_inventory.Visible) return false;

            BagSlotTable t = BagSlotTable.Current;
            for (int i = 0; i < Cells.Length; i++)
                if (SlotVisible(t, i)) return true;
            return false;
        }

        /// <summary>贴在背包旁边，按当前配置排格子：只显示开着的格子和还放着东西的格子。有变化才重排。</summary>
        public void RefreshLayout()
        {
            BagSlotTable t = BagSlotTable.Current;
            int columns = Math.Max(1, Math.Min(4, (int)t.Columns));
            bool showNames = columns <= 2;
            int columnWidth = showNames ? NamedColumnWidth : CellWidth;

            System.Text.StringBuilder key = new System.Text.StringBuilder();
            key.Append(t.Title).Append('|').Append(columns).Append('|');
            for (int i = 0; i < Cells.Length; i++)
            {
                BagSlot slot = t.Slots[i];
                key.Append(SlotVisible(t, i) ? '1' : '0').Append(t.IsSlotOpen(BagSlotTable.BaseIndex + i) ? 'o' : 'c').Append(slot?.Name).Append('|');
            }

            if (key.ToString() != _layoutKey)
            {
                _layoutKey = key.ToString();

                int shown = 0;
                for (int i = 0; i < Cells.Length; i++)
                {
                    bool visible = SlotVisible(t, i);
                    Frames[i].Visible = visible;
                    Cells[i].Visible = visible;
                    NameLabels[i].Visible = visible && showNames;
                    if (!visible) continue;

                    int col = shown % columns, row = shown / columns;
                    Point p = new Point(Padding + col * columnWidth, TopHeight + row * RowHeight);
                    Frames[i].Location = new Point(p.X - 1, p.Y - 1);
                    Cells[i].Location = new Point(p.X, p.Y);
                    NameLabels[i].Location = new Point(p.X + 42, p.Y - 1);

                    string name = t.Slots[i]?.Name ?? ("专属" + (i + 1));
                    bool open = t.IsSlotOpen(BagSlotTable.BaseIndex + i);
                    NameLabels[i].Text = open ? name : name + "（已关闭）";
                    NameLabels[i].ForeColour = open ? Color.FromArgb(255, 230, 200, 140) : Color.DarkGray;
                    shown++;
                }

                int usedColumns = Math.Max(1, Math.Min(columns, shown));
                int rows = Math.Max(1, (shown + columns - 1) / columns);
                int width = Math.Max(Padding * 2 + usedColumns * columnWidth - (showNames ? 0 : 4), 64);
                Size = new Size(width, TopHeight + rows * RowHeight + Padding - 6);
                TitleLabel.Size = new Size(width, 18);
                TitleLabel.Text = t.Title;
            }

            //贴在背包右边（或左边），放不下就换另一边
            Point invLoc = _inventory.Location;
            Size invSize = _inventory.Size;
            int right = invLoc.X + invSize.Width, left = invLoc.X - Size.Width;
            int x = t.RightSide ? right : left;
            if (t.RightSide && x + Size.Width > Settings.ScreenWidth) x = left;
            if (!t.RightSide && x < 0) x = right;
            int y = Math.Max(0, Math.Min(invLoc.Y + 30, Settings.ScreenHeight - Size.Height));
            Point loc = new Point(x, y);
            if (Location != loc) Location = loc;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _inventory != null)
            {
                _inventory.BeforeDraw -= Inventory_BeforeDraw;
                _inventory.VisibleChanged -= Inventory_VisibleChanged;
            }
            _inventory = null;
            base.Dispose(disposing);
        }
    }
}
