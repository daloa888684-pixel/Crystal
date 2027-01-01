using Client.MirControls;
using Client.MirGraphics;
using Client.MirNetwork;
using Client.MirObjects;
using Client.MirSounds;
using C = ClientPackets;

namespace Client.MirScenes.Dialogs
{
    public sealed class InventoryDialog : MirImageControl
    {
        public MirImageControl WeightBar;
        public MirImageControl[] LockBar = new MirImageControl[10];
        public MirItemCell[] Grid;
        public MirItemCell[] QuestGrid;

        public MirButton CloseButton, ItemButton, ItemButton2, QuestButton, AddButton, DelItemButton;
        public MirLabel GoldLabel, WeightLabel;

        private enum BagPage { Items, Items2, Quest }
        private BagPage _page;
        // 这几个按钮的图由程序切换，布局文件不能改
        private static readonly string[] CodeImages = { nameof(ItemButton), nameof(ItemButton2), nameof(QuestButton), nameof(DelItemButton), nameof(WeightBar) };
        private BagLayoutKind _serverLayout, _layout;
        private InterfaceImageId _pageImage;
        private BagShape _shape = BagLayouts.Shape(BagLayoutKind.TwoPages);
        private bool _playerMayChoose, _patchMissing, _stitched;
        private bool _singlePage;
        private bool _expanded;
        // 现在的样子是照布局文件摆的
        private bool _fromFile;
        private string _arranged;
        private readonly MirControl[] _slotFrames = new MirControl[80];
        private readonly MirLabel _sortButton, _layoutButton;

        private bool _deleteMode;
        private Size _binSize;
        private MirImageControl _deleteCursorIcon;
        public bool DeleteMode => _deleteMode;

        public InventoryDialog()
        {
            SkinPanel = InterfacePanel.Bag;
            Index = 196;
            Library = Libraries.Title;
            Movable = true;
            Sort = true;
            Visible = false;

            WeightBar = new MirImageControl
            {
                Index = 24,
                Library = Libraries.Prguse,
                Location = new Point(182, 217),
                Parent = this,
                DrawImage = false,
                NotControl = true,
            };

            ItemButton = new MirButton
            {
                SkinPanel = InterfacePanel.Bag,
                Index = 197,
                Library = Libraries.Title,
                Location = new Point(6, 7),
                Parent = this,
                Size = new Size(72, 23),
                Sound = SoundList.ButtonA,
            };
            ItemButton.Click += Button_Click;

            ItemButton2 = new MirButton
            {
                SkinPanel = InterfacePanel.Bag,
                Index = 738,
                Library = Libraries.Title,
                Location = new Point(76, 7),
                Parent = this,
                Size = new Size(72, 23),
                Sound = SoundList.ButtonA,
            };
            ItemButton2.Click += Button_Click;

            QuestButton = new MirButton
            {
                SkinPanel = InterfacePanel.Bag,
                Index = 739,
                Library = Libraries.Title,
                Location = new Point(146, 7),
                Parent = this,
                Size = new Size(72, 23),
                Sound = SoundList.ButtonA,
            };
            QuestButton.Click += Button_Click;

            AddButton = new MirButton
            {
                SkinPanel = InterfacePanel.Bag,
                Index = 483,
                HoverIndex = 484,
                PressedIndex = 485,
                Library = Libraries.Title,
                Location = new Point(235, 5),
                Parent = this,
                Size = new Size(72, 23),
                Sound = SoundList.ButtonA,
                Visible = false,
            };
            AddButton.Click += (o1, e) =>
            {
                int openLevel = (GameScene.User.Inventory.Length - 46) / 4;
                int openGold = (1000000 + openLevel * 1000000);
                MirMessageBox messageBox = new MirMessageBox(GameLanguage.ClientTextMap.GetLocalization((ClientTextKeys.ExtraSlots4), openGold), MirMessageBoxButtons.OKCancel);

                messageBox.OKButton.Click += (o, a) =>
                {
                    Network.Enqueue(new C.Chat { Message = "@ADDINVENTORY" });
                };
                messageBox.Show();
            };

            CloseButton = new MirButton
            {
                SkinPanel = InterfacePanel.Bag,
                HoverIndex = 361,
                Index = 360,
                Location = new Point(289, 3),
                Library = Libraries.Prguse2,
                Parent = this,
                PressedIndex = 362,
                Sound = SoundList.ButtonA,
            };
            CloseButton.Click += (o, e) => Hide();

            DelItemButton = new MirButton
            {
                SkinPanel = InterfacePanel.Bag,
                Index = 366,
                HoverIndex = 367,
                PressedIndex = 368,
                Location = new Point(291, 212),
                Library = Libraries.Prguse2,
                Parent = this,
                Sound = SoundList.ButtonA,
            };
            DelItemButton.Click += DelItemButton_Click;

            _deleteCursorIcon = new MirImageControl
            {
                SkinPanel = InterfacePanel.Bag,
                Parent = GameScene.Scene,
                Library = Libraries.Prguse2,
                Index = 366,
                NotControl = true,
                Visible = false
            };

            GoldLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(40, 212),
                Size = new Size(111, 14),
                Sound = SoundList.Gold,
            };
            GoldLabel.Click += (o, e) =>
            {
                if (GameScene.SelectedCell == null)
                    GameScene.PickedUpGold = !GameScene.PickedUpGold && GameScene.Gold > 0;
            };


            _sortButton = new MirLabel
            {
                Parent = this,
                Location = new Point(151, 210),
                Size = new Size(29, 17),
                Text = "整理",
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.Gold,
                BackColour = Color.FromArgb(255, 70, 50, 25),
                Border = true,
                BorderColour = Color.FromArgb(255, 150, 120, 70),
            };
            _sortButton.Click += (_, _) => SortBag();

            _layoutButton = new MirLabel
            {
                Parent = this,
                Location = new Point(219, 9),
                Size = new Size(15, 17),
                Text = "换",
                Hint = "换一种背包排列",
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.Gold,
                BackColour = Color.FromArgb(255, 70, 50, 25),
                Border = true,
                BorderColour = Color.FromArgb(255, 150, 120, 70),
                Visible = false,
            };
            _layoutButton.Click += LayoutButton_Click;

            Grid = new MirItemCell[BagLayouts.Cells];

            // 先按顺序建好全部格框再建格子，每行几格都不会互相盖住边线
            for (int i = 0; i < _slotFrames.Length; i++)
            {
                _slotFrames[i] = new MirControl
                {
                    Parent = this,
                    Size = new Size(37, 33),
                    Border = true,
                    BorderColour = Color.FromArgb(255, 110, 88, 60),
                    DrawControlTexture = true,
                    NotControl = true,
                    Visible = false,
                };
            }

            for (int x = 0; x < 8; x++)
            {
                for (int y = 0; y < 10; y++)
                {
                    int idx = 8 * y + x;
                    Grid[idx] = new MirItemCell
                    {
                        ItemSlot = 6 + idx,
                        GridType = MirGridType.Inventory,
                        Library = Libraries.Items,
                        Parent = this,
                        Location = new Point(x * 36 + 9 + x, y % 5 * 32 + 37 + y % 5),
                    };

                    if (idx >= 40)
                        Grid[idx].Visible = false;
                }
            }

            QuestGrid = new MirItemCell[8 * 5];

            for (int x = 0; x < 8; x++)
            {
                for (int y = 0; y < 5; y++)
                {
                    QuestGrid[8 * y + x] = new MirItemCell
                    {
                        ItemSlot = 8 * y + x,
                        GridType = MirGridType.QuestInventory,
                        Library = Libraries.Items,
                        Parent = this,
                        Location = new Point(x * 36 + 9 + x, y * 32 + 37 + y),
                        Visible = false
                    };
                }
            }

            WeightLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(268, 212),
                Size = new Size(26, 14)
            };
            WeightBar.BeforeDraw += WeightBar_BeforeDraw;

            for (int i = 0; i < LockBar.Length; i++)
            {
                LockBar[i] = new MirImageControl
                {
                    SkinPanel = InterfacePanel.Bag,
                    Index = 307,
                    Library = Libraries.Prguse2,
                    Location = new Point(9 + i % 2 * 148, 37 + i / 2 * 33),
                    Parent = this,
                    DrawImage = true,
                    NotControl = true,
                    Visible = false,
                };
            }

        }

        void Button_Click(object sender, EventArgs e)
        {
            // Ctrl + Left-click: move selected item to the tab's bag without switching tabs.
            if (GameScene.SelectedCell != null &&
                e is MouseEventArgs me &&
                me.Button == MouseButtons.Left &&
                (Control.ModifierKeys & Keys.Control) == Keys.Control)
            {
                if (sender == ItemButton)
                {
                    TryMoveSelectedInventoryItem(false);
                }
                else if (sender == ItemButton2)
                {
                    TryMoveSelectedInventoryItem(true);
                }
                return;
            }

            if (GameScene.User.Inventory.Length == 46 && sender == ItemButton2)
            {
                MirMessageBox messageBox = new MirMessageBox(GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.ExtraSlots8), MirMessageBoxButtons.OKCancel);

                messageBox.OKButton.Click += (o, a) =>
                {
                    Network.Enqueue(new C.Chat { Message = "@ADDINVENTORY" });
                };
                messageBox.Show();
            }
            else
            {
                if (sender == ItemButton)
                {
                    RefreshInventory();
                }
                else if (sender == ItemButton2)
                {
                    RefreshInventory2();
                }
                else if (sender == QuestButton)
                {
                    ShowQuestItems();
                }
            }
        }

        private void ShowQuestItems()
        {
            _page = BagPage.Quest;
            Reset();
            ArrangePage();
            _sortButton.Visible = false;
            ItemButton.Index = 737;
            ItemButton2.Index = GameScene.User.Inventory.Length == 46 ? 169 : 738;
            QuestButton.Index = 198;
            foreach (var cell in QuestGrid) cell.Visible = true;
        }

        /// <summary>服务端下发的排列；允许自选时，玩家自己挑过的优先。</summary>
        public void SetLayout(BagLayoutKind server, bool playerMayChoose)
        {
            _serverLayout = server;
            _playerMayChoose = playerMayChoose;
            UseLayout();
        }

        private void UseLayout()
        {
            var wanted = _playerMayChoose && BagLayouts.IsKnown(Settings.BagLayout) ? (BagLayoutKind)Settings.BagLayout : _serverLayout;
            bool patch = HasPatchLayout();
            if (wanted == BagLayoutKind.Patch && !patch)
            {
                if (!_patchMissing) CMain.SaveError($"配置报错｜{LayoutStore.DirectoryName}\\{BagLayouts.File}.txt｜背包设成了用自带布局，但没有这个文件或里面没有「{BagLayouts.PatchState}/」开头的段，先按两页显示");
                _patchMissing = true;
                wanted = BagLayoutKind.TwoPages;
            }
            else _patchMissing = false;

            bool single = wanted == BagLayoutKind.Patch
                ? LayoutStore.Find(BagLayouts.File).Find(BagLayouts.PatchState + "/窗口")?.Pages != 2
                : wanted != BagLayoutKind.TwoPages;
            bool changed = _layout != wanted || _singlePage != single;
            _layout = wanted;
            _singlePage = single;
            ItemButton2.Visible = !single;
            _layoutButton.Visible = _playerMayChoose;
            if (GameScene.User == null) return;
            // 布局文件可能刚改过，有文件时每次都重新摆
            if (!changed && _arranged != null && !_fromFile && LayoutStore.Find(BagLayouts.File) == null) return;

            _arranged = null;
            if (_page == BagPage.Quest) ShowQuestItems();
            else if (_page == BagPage.Items2 && !single) RefreshInventory2();
            else RefreshInventory();
        }

        /// <summary>整理按钮做的事，布局文件里另加的按钮写 打开=整理 也走这里。</summary>
        internal void SortBag()
        {
            if (GameScene.SelectedCell == null)
                Network.Enqueue(new C.Chat { Message = "@整理背包" });
        }

        private static bool HasPatchLayout() =>
            LayoutStore.Find(BagLayouts.File)?.Sections.Keys.Any(key => key.StartsWith(BagLayouts.PatchState + "/")) == true;

        private void LayoutButton_Click(object sender, EventArgs e)
        {
            if (GameScene.SelectedCell != null || !_playerMayChoose) return;
            int next = ((int)_layout + 1) % BagLayouts.Count;
            if (next == (int)BagLayoutKind.Patch && !HasPatchLayout()) next = 0;
            Settings.BagLayout = next;
            UseLayout();
        }

        public override void Show()
        {
            if (!Visible) UseLayout();
            base.Show();
        }

        /// <summary>布局文件改了，照现在这一页重摆。</summary>
        internal void Relayout()
        {
            _arranged = null;
            ArrangePage();
        }

        private void ArrangePage()
        {
            bool quest = _page == BagPage.Quest;
            bool expanded = _singlePage && !quest;
            string state = quest ? BagLayouts.QuestState : BagLayouts.State(_layout);
            var file = LayoutStore.Find(BagLayouts.File);
            if (_arranged == state && file == null && !_fromFile) return;

            LayoutStore.Restore(this);
            _arranged = state;
            _expanded = expanded;
            var window = file?.Find(state + "/窗口") ?? file?.Find(LayoutStore.AnyState + "窗口");
            bool ownArt = LayoutStore.HasImages(window);
            Arrange(expanded, ownArt, window?.Size != null, file != null);
            _fromFile = LayoutStore.Apply(this, BagLayouts.File, state, expanded ? 0 : 40, CodeImages) > 0;
            if (_fromFile)
            {
                if (ownArt && window.Size == null) AutoSize = true;
                if (Unusable(quest) is { } wrong)
                {
                    // 搬别的版本的整套界面时，自带但对方没有的按钮常常落在外面，不为它退掉整个背包
                    bool keep = InterfaceImages.Current?.AnySize == true;
                    LayoutStore.Problem(BagLayouts.File, window?.Line ?? 0, $"「{state}」{wrong}，{(keep ? "照样摆上了；不要它就写 显示=否" : "这个排列整个用内置的样子")}");
                    if (!keep)
                    {
                        LayoutStore.Clear(this);
                        Arrange(expanded, false, false, false);
                        _fromFile = false;
                    }
                }
            }
            KeepOnScreen();
        }

        /// <summary>照文件摆完以后还能不能用。能用返回空，不能用返回原因。</summary>
        private string Unusable(bool quest)
        {
            if (Size.Width > Settings.ScreenWidth || Size.Height > Settings.ScreenHeight)
                return $"的窗口 {Size.Width}×{Size.Height} 比屏幕 {Settings.ScreenWidth}×{Settings.ScreenHeight} 还大";

            var area = new Rectangle(Point.Empty, Size);
            bool Outside(MirControl control) =>
                !area.Contains(control.Location.X + control.Size.Width / 2, control.Location.Y + control.Size.Height / 2);
            var cells = quest ? QuestGrid : Grid;
            int cell = Array.FindIndex(cells, Outside);
            if (cell >= 0) return $"的第 {(_expanded ? cell : cell % 40) + 1} 格在窗口（{Size.Width}×{Size.Height}）外面，点不到";
            foreach (var (name, button) in new[] { ("物品一", ItemButton), ("物品二", ItemButton2), ("任务", QuestButton), ("关闭", CloseButton) })
                if (!button.LayoutHidden && Outside(button) && !(_singlePage && button == ItemButton2)) return $"的「{name}」按钮在窗口（{Size.Width}×{Size.Height}）外面，点不到";
            return null;
        }

        /// <summary>内置的样子。后三个是布局文件有没有给底图、给大小，有没有布局文件。</summary>
        private void Arrange(bool expanded, bool ownArt, bool ownSize, bool file)
        {
            var shape = BagLayouts.Shape(expanded ? _layout : BagLayoutKind.TwoPages);
            // 文件给了整张底图就用它；没给就拿两页的底图拼；两页底图尺寸不对才用程序画
            // 自带布局的格子可能挪了地方，拼出来会对不上，所以也用程序画
            _stitched = expanded && !ownArt && !ownSize && !(file && _layout == BagLayoutKind.Patch) &&
                Settings.StitchBagArt && CanStitch();
            // 只替换三种固定排列。单独指定的布局底图或尺寸仍优先。
            _pageImage = expanded && !ownArt && !ownSize && InterfaceImages.Current != null
                ? InterfaceImageIds.SinglePage(_layout) : default;
            if (_pageImage.Number != 0 && !InterfaceImages.Current.Has(_pageImage))
                _pageImage = default;
            bool painted = expanded && !ownArt && !_stitched && _pageImage.Number == 0;

            AutoSize = !expanded;
            DrawImage = !expanded || ownArt;
            DrawControlTexture = painted;
            BackColour = painted ? Color.FromArgb(255, 24, 20, 16) : Color.Empty;
            Border = painted;
            BorderColour = Color.FromArgb(255, 150, 120, 70);
            // 搬来的单页底图多大，窗口就多大
            if (expanded) Size = _pageImage.Number != 0 && InterfaceImages.Current?.SizeOf(_pageImage) is { } page ? page : shape.Size;
            _shape = shape;

            int right = shape.ExtraWidth, down = shape.ExtraHeight;
            CloseButton.Location = new Point(289 + right, 3);
            AddButton.Location = new Point(235 + right, 5);
            QuestButton.Location = new Point(_singlePage ? 76 : 146, 7);
            _layoutButton.Location = new Point(219 + right, 9);
            GoldLabel.Location = new Point(40, 212 + down);
            WeightLabel.Location = new Point(268 + right, 212 + down);
            WeightBar.Location = new Point(182 + right, 217 + down);
            DelItemButton.Location = new Point(291 + right, 212 + down);
            _sortButton.Location = new Point(151 + right, 210 + down);
            for (int i = 0; i < Grid.Length; i++)
            {
                Grid[i].Location = shape.Cell(expanded ? i : i % 40);
                _slotFrames[i].Location = Grid[i].Location;
            }

            for (int i = 0; i < LockBar.Length; i++)
                LockBar[i].Location = new Point(9 + i % 2 * 148, 37 + i / 2 * 33);
        }

        /// <summary>拖动时按这个大小挡在屏幕里。单页的底图是拼的，不能按原来那张图算。</summary>
        public override Size TrueSize => AutoSize ? base.TrueSize : Size;

        #region 底图拼接
        // 两页底图横着分三段、竖着分三段：有格子的部分按一格 37×33 重复，标签和金币那几段原样保留。
        private const int GridTop = BagShape.OriginY, GridBottom = GridTop + 5 * BagShape.StepY;
        private const int GridSplit = BagShape.OriginX + 7 * BagShape.StepX, TopSplit = 219, BottomSplit = 151, Filler = 16;

        private bool CanStitch()
        {
            var size = Library?.GetSize(Index) ?? Size.Empty;
            return size.Width is >= 306 and <= 330 && size.Height is >= 226 and <= 250;
        }

        private void DrawStitched()
        {
            var image = Library.GetSize(Index);
            int right = _shape.ExtraWidth, height = image.Height;
            // 顶边和底边：右半截挪过去，中间用一小条补满
            Band(0, GridTop, 0, TopSplit);
            Band(GridBottom, height - GridBottom, _shape.ExtraHeight, BottomSplit);
            for (int row = 0; row < _shape.Rows; row += 5)
            {
                int rows = Math.Min(5, _shape.Rows - row), y = GridTop + row * BagShape.StepY, h = rows * BagShape.StepY;
                Piece(0, GridTop, GridSplit, h, 0, y);
                for (int column = 7; column < _shape.Columns - 1; column += 7)
                    Piece(BagShape.OriginX, GridTop, Math.Min(7, _shape.Columns - 1 - column) * BagShape.StepX, h,
                        BagShape.OriginX + column * BagShape.StepX, y);
                Piece(GridSplit, GridTop, image.Width - GridSplit, h, GridSplit + right, y);
            }

            void Band(int top, int h, int move, int split)
            {
                Piece(0, top, split, h, 0, top + move);
                for (int x = 0; x < right; x += Filler)
                    Piece(split, top, Math.Min(Filler, right - x), h, split + x, top + move);
                Piece(split, top, image.Width - split, h, split + right, top + move);
            }

            void Piece(int x, int y, int w, int h, int toX, int toY) =>
                Library.Draw(Index, new Rectangle(x, y, w, h),
                    new Point(DisplayLocation.X + toX, DisplayLocation.Y + toY), Color.White, false);
        }

        protected internal override void DrawControl()
        {
            base.DrawControl();
            if (_pageImage.Number != 0 && InterfaceImages.Current?.TryDrawPage(_pageImage, DisplayLocation) == true) return;
            if (_stitched) DrawStitched();
        }
        #endregion

        #region 摆在屏幕里
        /// <summary>和别的窗口并排：右边放得下就贴右边，放不下就靠屏幕右边并错开到它下面。</summary>
        public void PlaceBeside(MirControl window, int top)
        {
            int x = window.Size.Width + 5;
            if (x + Size.Width <= Settings.ScreenWidth)
            {
                Location = new Point(x, top);
                return;
            }
            int below = top + window.Size.Height + 5;
            Location = new Point(Math.Max(0, Settings.ScreenWidth - Size.Width),
                Math.Clamp(below, 0, Math.Max(0, Settings.ScreenHeight - Size.Height)));
        }

        /// <summary>单页背包比较大，盖住了要一起用的小窗口就让开。两页背包保持原来的摆法。</summary>
        public void AvoidCovering(MirControl window)
        {
            var other = new Rectangle(window.Location, window.Size);
            if (!_expanded || !other.IntersectsWith(new Rectangle(Location, Size))) return;
            if (other.Right + 5 + Size.Width <= Settings.ScreenWidth) Location = new Point(other.Right + 5, Location.Y);
            else if (other.Bottom + 5 + Size.Height <= Settings.ScreenHeight) Location = new Point(Location.X, other.Bottom + 5);
        }

        private void KeepOnScreen()
        {
            var place = new Point(Math.Clamp(Location.X, 0, Math.Max(0, Settings.ScreenWidth - Size.Width)),
                Math.Clamp(Location.Y, 0, Math.Max(0, Settings.ScreenHeight - Size.Height)));
            if (place != Location) Location = place;
        }

        protected override void OnLocationChanged()
        {
            // 别的窗口会直接把背包挪走，大的排列不能被挪出屏幕；玩家拖动时不管
            if (_expanded && !Moving)
            {
                var asked = Location;
                KeepOnScreen();
                if (Location != asked) return;
            }
            base.OnLocationChanged();
        }
        #endregion

        /// <summary>制作窗口贴在背包下面，两页时保持原来的 236。</summary>
        public int BottomEdge => Location.Y + (_expanded ? Size.Height : 236);

        private bool TryMoveSelectedInventoryItem(bool toSecondBag)
        {
            // Allow dragging an item (inventory or belt) onto a bag tab to move it to that bag page.
            var selected = GameScene.SelectedCell;
            if (selected == null || selected.Item == null || selected.Locked || selected.GridType != MirGridType.Inventory)
                return false;

            const int firstBagVisibleSlots = 40; // 40 slots per bag page, belt is handled separately.
            int firstBagStart = GameScene.User.BeltIdx;
            int secondBagStart = firstBagStart + firstBagVisibleSlots;
            int inventoryLength = GameScene.User.Inventory.Length;

            bool targetIsSecond = toSecondBag;
            if (targetIsSecond && inventoryLength <= secondBagStart) return false;          // no expanded bag
            if (targetIsSecond && selected.ItemSlot >= secondBagStart) return false;        // already there
            if (!targetIsSecond && selected.ItemSlot >= firstBagStart && selected.ItemSlot < secondBagStart) return false; // already in first bag

            int start = targetIsSecond ? secondBagStart : firstBagStart;
            int end = targetIsSecond ? inventoryLength : secondBagStart;

            int? targetSlot = FindFirstEmptySlot(start, end, GameScene.User.Inventory);
            if (targetSlot == null) return false; // no space

            Network.Enqueue(new C.MoveItem { Grid = MirGridType.Inventory, From = selected.ItemSlot, To = targetSlot.Value });

            selected.Locked = true;
            MirItemCell targetCell = Grid.FirstOrDefault(c => c.ItemSlot == targetSlot.Value);
            if (targetCell != null)
                targetCell.Locked = true;

            GameScene.SelectedCell = null;
            return true;
        }

        private static int? FindFirstEmptySlot(int start, int end, UserItem[] items)
        {
            for (int i = start; i < end; i++)
            {
                if (items[i] == null)
                    return i;
            }
            return null;
        }

        void Reset()
        {
            foreach (MirItemCell grid in QuestGrid)
            {
                grid.Visible = false;
            }

            foreach (MirItemCell grid in Grid)
            {
                grid.Visible = false;
            }

            for (int i = 0; i < LockBar.Length; i++)
            {
                LockBar[i].Visible = false;
            }

            foreach (var frame in _slotFrames) frame.Visible = false;
            AddButton.Visible = false;
            _sortButton.Visible = true;
        }

        public void RefreshInventory()
        {
            _page = BagPage.Items;
            Reset();
            ArrangePage();

            ItemButton.Index = 197;
            ItemButton2.Index = 738;
            QuestButton.Index = 739;

            if (GameScene.User.Inventory.Length == 46)
            {
                ItemButton2.Index = 169;
            }

            int openSlots = GameScene.User.Inventory.Length;
            for (int i = 0; i < Grid.Length; i++)
            {
                // 不能用 Grid[i].Visible 判断：背包关着的时候它总是 False
                bool locked = Grid[i].ItemSlot >= (_singlePage ? openSlots : 46);
                Grid[i].Visible = !locked;
                var frame = _slotFrames[i];
                // 有底图时格子已经画在图上，只给没开放的格子盖一层
                frame.Visible = _singlePage && (DrawControlTexture || locked);
                if (_singlePage)
                    frame.BackColour = !locked ? Color.FromArgb(255, 34, 28, 21)
                        : DrawControlTexture ? Color.FromArgb(255, 51, 43, 37) : Color.FromArgb(255, 12, 10, 9);
            }

            if (_singlePage) AddButton.Visible = openSlots < 86;
        }

        public void RefreshInventory2()
        {
            if (_singlePage)
            {
                RefreshInventory();
                return;
            }

            _page = BagPage.Items2;
            Reset();
            ArrangePage();

            ItemButton.Index = 737;
            ItemButton2.Index = 168;
            QuestButton.Index = 739;

            foreach (var grid in Grid)
            {
                if (grid.ItemSlot < 46 || grid.ItemSlot >= GameScene.User.Inventory.Length)
                    grid.Visible = false;
                else
                    grid.Visible = true;
            }

            int openLevel = (GameScene.User.Inventory.Length - 46) / 4;
            for (int i = 0; i < LockBar.Length; i++)
            {
                LockBar[i].Visible = (i < openLevel) ? false : true;
            }

            AddButton.Visible = openLevel >= 10 ? false : true;
        }

        public void Process()
        {
            WeightLabel.Text = GameScene.User.Inventory.Count(t => t == null).ToString();
            //WeightLabel.Text = (MapObject.User.MaxBagWeight - MapObject.User.CurrentBagWeight).ToString();
            GoldLabel.Text = DrawControlTexture ? $"金币 {GameScene.Gold:N0}" : GameScene.Gold.ToString("###,###,##0");

            // Delete-mode cursor icon follows the mouse
            if (_deleteMode && _deleteCursorIcon != null && _deleteCursorIcon.Visible)
                UpdateDeleteCursorPos();
        }


        private void WeightBar_BeforeDraw(object sender, EventArgs e)
        {
            if (WeightBar.Library == null) return;

            double percent = MapObject.User.CurrentBagWeight / (double)MapObject.User.Stats[Stat.BagWeight];
            if (percent > 1) percent = 1;
            if (percent <= 0) return;

            // Weight bar art based on fill
            if (percent <= 0.50)
            {
                WeightBar.Library = Libraries.Prguse;
                WeightBar.Index = 24;
            }
            else if (percent <= 0.75)
            {
                WeightBar.Library = Libraries.UI_32bit;
                WeightBar.Index = 471;
            }
            else
            {
                WeightBar.Library = Libraries.UI_32bit;
                WeightBar.Index = 470;
            }

            Rectangle section = new Rectangle
            {
                Size = new Size((int)((WeightBar.Size.Width - 3) * percent), WeightBar.Size.Height)
            };

            InterfaceImages.DrawPart(InterfacePanel.Bag, WeightBar.Library, WeightBar.Index, section, WeightBar.DisplayLocation);
        }


        public MirItemCell GetCell(ulong id)
        {
            for (int i = 0; i < Grid.Length; i++)
            {
                if (Grid[i].Item == null || Grid[i].Item.UniqueID != id) continue;
                return Grid[i];
            }
            return null;
        }

        public MirItemCell GetQuestCell(ulong id)
        {
            return QuestGrid.FirstOrDefault(t => t.Item != null && t.Item.UniqueID == id);
        }

        public void DisplayItemGridEffect(ulong id, int type = 0)
        {
            MirItemCell cell = GetCell(id);

            if (cell.Item == null) return;

            MirAnimatedControl animEffect = null;

            switch (type)
            {
                case 0:
                    animEffect = new MirAnimatedControl
                    {
                        SkinPanel = InterfacePanel.Bag,
                        Animated = true,
                        AnimationCount = 9,
                        AnimationDelay = 150,
                        Index = 410,
                        Library = Libraries.Prguse,
                        Location = cell.Location,
                        Parent = this,
                        Loop = false,
                        NotControl = true,
                        UseOffSet = true,
                        Blending = true,
                        BlendingRate = 1F
                    };
                    animEffect.AfterAnimation += (o, e) => animEffect.Dispose();
                    SoundManager.PlaySound(20000 + (ushort)Spell.MagicShield * 10);
                    break;
            }
        }

        public override void OnMouseMove(MouseEventArgs e)
        {
            if (_deleteMode) UpdateDeleteCursorPos();
            base.OnMouseMove(e);
        }

        private void DelItemButton_Click(object sender, EventArgs e)
        {
            if (GameScene.SelectedCell != null &&
                GameScene.SelectedCell.GridType == MirGridType.Inventory &&
                GameScene.SelectedCell.Item != null)
            {
                PromptDelete(GameScene.SelectedCell);
                return;
            }
            ToggleDeleteMode(!_deleteMode);
        }
        public override void OnMouseClick(MouseEventArgs e)
        {
            // Right-click anywhere on the inventory cancels the bin toggle
            if (_deleteMode && e.Button == MouseButtons.Right)
            {
                ToggleDeleteMode(false);
                return;
            }

            base.OnMouseClick(e);
        }

        public void ToggleDeleteMode(bool on)
        {
            _deleteMode = on;

            DelItemButton.Index = on ? 368 : 366;

            if (_deleteCursorIcon != null)
            {
                _deleteCursorIcon.Visible = on;

                if (on)
                {
                    // Use the same library as you created the icon with (Prguse2)
                    _deleteCursorIcon.Index = 366;

                    _binSize = _deleteCursorIcon.Library != null
                        ? _deleteCursorIcon.Library.GetSize(366)
                        : Size.Empty;

                    UpdateDeleteCursorPos();
                }
            }

            SoundManager.PlaySound(on ? SoundList.ButtonA : SoundList.ButtonB);
        }

        private void UpdateDeleteCursorPos()
        {
            if (!_deleteMode || _deleteCursorIcon == null || !_deleteCursorIcon.Visible) return;

            // Top-center above the pointer: bottom edge of the icon touches the cursor
            int x = CMain.MPoint.X - (_binSize.Width / 2);
            int y = CMain.MPoint.Y - _binSize.Height;

            _deleteCursorIcon.Location = new Point(x, y);
            _deleteCursorIcon.BringToFront();
        }

        public void PromptDelete(MirItemCell cell)
        {
            if (cell == null || cell.Item == null) return;

            var item = cell.Item;
            var name = item.FriendlyName;

            void CancelDelete()
            {
                GameScene.SelectedCell = null;
                cell.Locked = false;
                cell.Opacity = 1F;
                cell.Redraw();

                ToggleDeleteMode(false);
            }

            void DoDelete(ushort amt)
            {
                SendDeleteItem(item.UniqueID, amt, false);

                CancelDelete();
            }

            if (item.Count > 1)
            {
                var amountPrompt = GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.DeleteItemAmountPrompt, name);
                var amountBox = new MirAmountBox(amountPrompt, item.Image, item.Count);

                amountBox.OKButton.Click += (o, a) =>
                {
                    var amt = (ushort)Math.Max(1, Math.Min(amountBox.Amount, item.Count));
                    DoDelete(amt);
                };

                // Cancel closes the amount box AND exits delete mode
                if (amountBox.CancelButton != null)
                    amountBox.CancelButton.Click += (o, a) => CancelDelete();

                amountBox.Show();
            }
            else
            {
                var confirmPrompt = GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.DeleteItemConfirmPrompt, name);
                var mb = new MirMessageBox(confirmPrompt, MirMessageBoxButtons.YesNo);
                mb.YesButton.Click += (o, a) => { DoDelete(1); };
                mb.NoButton.Click += (o, a) => { CancelDelete(); };
                mb.Show();
            }
        }

        private void SendDeleteItem(ulong uniqueId, ushort count, bool heroInventory)
        {
            Network.Enqueue(new C.DeleteItem { UniqueID = uniqueId, Count = count, HeroInventory = heroInventory });
        }
    }
    public sealed class BeltDialog : MirImageControl
    {
        public MirLabel[] Key = new MirLabel[6];
        public MirButton CloseButton, RotateButton;
        public MirItemCell[] Grid;

        public BeltDialog()
        {
            Index = 1932;
            Library = Libraries.Prguse;
            Movable = true;
            Sort = true;
            Visible = true;
            Location = new Point(GameScene.Scene.MainDialog.Location.X + 230, Settings.ScreenHeight - 150);

            BeforeDraw += BeltPanel_BeforeDraw;

            for (int i = 0; i < Key.Length; i++)
            {
                Key[i] = new MirLabel
                {
                    Parent = this,
                    Size = new Size(26, 14),
                    Location = new Point(8 + i * 35, 2),
                    Text = (i + 1).ToString()
                };
            }

            RotateButton = new MirButton
            {
                HoverIndex = 1927,
                Index = 1926,
                Location = new Point(222, 3),
                Library = Libraries.Prguse,
                Parent = this,
                PressedIndex = 1928,
                Sound = SoundList.ButtonA,
                Hint = GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.Rotate)
            };
            RotateButton.Click += (o, e) => Flip();

            CloseButton = new MirButton
            {
                HoverIndex = 1924,
                Index = 1923,
                Location = new Point(222, 19),
                Library = Libraries.Prguse,
                Parent = this,
                PressedIndex = 1925,
                Sound = SoundList.ButtonA,
                Hint = GameLanguage.ClientTextMap.GetLocalization((ClientTextKeys.CloseKey), CMain.InputKeys.GetKey(KeybindOptions.Belt))
            };
            CloseButton.Click += (o, e) => Hide();

            Grid = new MirItemCell[6];

            for (int x = 0; x < 6; x++)
            {
                Grid[x] = new MirItemCell
                {
                    ItemSlot = x,
                    Size = new Size(32, 32),
                    GridType = MirGridType.Inventory,
                    Library = Libraries.Items,
                    Parent = this,
                    Location = new Point(x * 35 + 12, 3),
                };
            }

            ApplyLayout();
        }

        private void BeltPanel_BeforeDraw(object sender, EventArgs e)
        {
            //if Transparent return

            // 半透明的垫底图只配自带的那两张，换了底图就不垫
            if (Libraries.Prguse != null && Library == Libraries.Prguse && Index is 1932 or 1944)
                Libraries.Prguse.Draw(Index + 1, DisplayLocation, Color.White, false, 0.5F);
        }

        public void Flip()
        {
            //0,70 LOCATION
            LayoutStore.Restore(this);
            if (!_tall)
            {
                Index = 1944;
                Location = new Point(0, 200);

                for (int x = 0; x < 6; x++)
                    Grid[x].Location = new Point(3, x * 35 + 12);

                CloseButton.Index = 1935;
                CloseButton.HoverIndex = 1936;
                CloseButton.Location = new Point(3, 222);
                CloseButton.PressedIndex = 1937;

                RotateButton.Index = 1938;
                RotateButton.HoverIndex = 1939;
                RotateButton.Location = new Point(19, 222);
                RotateButton.PressedIndex = 1940;

            }
            else
            {
                Index = 1932;
                Location = new Point(GameScene.Scene.MainDialog.Location.X + 230, Settings.ScreenHeight - 150);

                for (int x = 0; x < 6; x++)
                    Grid[x].Location = new Point(x * 35 + 12, 3);

                CloseButton.Index = 1923;
                CloseButton.HoverIndex = 1924;
                CloseButton.Location = new Point(222, 19);
                CloseButton.PressedIndex = 1925;

                RotateButton.Index = 1926;
                RotateButton.HoverIndex = 1927;
                RotateButton.Location = new Point(222, 3);
                RotateButton.PressedIndex = 1928;
            }

            for (int i = 0; i < Key.Length; i++)
            {
                Key[i].Location = _tall ? new Point(8 + i * 35, 2) : new Point(-1, 11 + i * 35);
            }
            _tall = !_tall;
            LayoutPieces.DockAgain(this);
            ApplyLayout();
        }

        private bool _tall;

        /// <summary>六个药格横着、竖着各有一种排法，布局文件里分开写。</summary>
        internal void ApplyLayout() => LayoutStore.Apply(this, nameof(BeltDialog), _tall ? "竖" : "横", 0);

        public MirItemCell GetCell(ulong id)
        {
            for (int i = 0; i < Grid.Length; i++)
            {
                if (Grid[i].Item == null || Grid[i].Item.UniqueID != id) continue;
                return Grid[i];
            }
            return null;
        }
    }
}
