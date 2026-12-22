using Client.MirControls;
using Client.MirGraphics;
using Client.MirNetwork;
using Client.MirSounds;
using C = ClientPackets;
using S = ServerPackets;

namespace Client.MirScenes.Dialogs
{
    /// <summary>
    /// 物品框（OK 框）（claude/item-attr）。NPC 脚本用 OPENITEMBOX 打开，显示在 NPC 对话框右边。
    /// 用法：点背包里的物品把它拿起来，再点格子放进去；右键格子或点“取回”拿回来。
    /// 物品一直留在背包里，框里只是“指着”它；服务端核对后再跑脚本页面（鉴定、洗练、升星这些玩法写在脚本里）。
    /// 关掉 NPC 对话框时框也一起关。界面全部用程序画，不依赖素材图。
    /// </summary>
    public sealed class ItemBoxDialog : MirControl
    {
        private const int DialogWidth = 240, DialogHeight = 150;

        private readonly MirLabel TitleLabel, ItemNameLabel, HintLabel, MessageLabel, ReturnButton;
        private readonly MirButton CloseButton;
        private readonly ItemBoxSlot[] Slots = new ItemBoxSlot[ItemBoxSlotLimits.MaxSlots];
        private readonly MirLabel[] SlotNumbers = new MirLabel[ItemBoxSlotLimits.MaxSlots];

        private ulong[] _items = new ulong[1];
        private bool IsMultiple => _items.Length > 1;
        private bool _closingFromServer;
        private long _nextSend;

        public ItemBoxDialog()
        {
            Size = new Size(DialogWidth, DialogHeight);
            BackColour = Color.FromArgb(235, 24, 20, 16);
            Border = true;
            BorderColour = Color.FromArgb(255, 150, 120, 70);
            DrawControlTexture = true;
            Movable = true;
            Sort = true;

            TitleLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(0, 6),
                Size = new Size(DialogWidth, 20),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.Gold,
                Font = new Font(Settings.FontName, 10F, FontStyle.Bold),
                Text = "物品框",
                NotControl = true,
            };

            CloseButton = new MirButton
            {
                HoverIndex = 361,
                Index = 360,
                PressedIndex = 362,
                Library = Libraries.Prguse2,
                Location = new Point(DialogWidth - 26, 4),
                Parent = this,
                Sound = SoundList.ButtonA,
            };
            CloseButton.Click += (o, e) => Hide();

            for (int slot = 0; slot < Slots.Length; slot++)
            {
                Slots[slot] = new ItemBoxSlot
                {
                    Parent = this,
                    Location = new Point(14, 34),
                    Size = new Size(42, 42),
                    Owner = this,
                    SlotIndex = slot,
                    Visible = slot == 0,
                };
                SlotNumbers[slot] = new MirLabel
                {
                    Parent = this,
                    Text = (slot + 1).ToString(),
                    Size = new Size(42, 14),
                    DrawFormat = TextFormatFlags.HorizontalCenter,
                    ForeColour = Color.Gold,
                    NotControl = true,
                    Visible = false,
                };
            }

            ItemNameLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(64, 34),
                Size = new Size(DialogWidth - 74, 20),
                ForeColour = Color.DarkGray,
                Font = new Font(Settings.FontName, 9F, FontStyle.Bold),
                Text = "（空）",
                NotControl = true,
            };

            ReturnButton = new MirLabel
            {
                Parent = this,
                Location = new Point(64, 56),
                Size = new Size(60, 20),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                BackColour = Color.FromArgb(255, 70, 50, 25),
                Border = true,
                BorderColour = Color.FromArgb(255, 200, 160, 90),
                ForeColour = Color.Gold,
                Text = "取回",
                Sound = SoundList.ButtonA,
                Visible = false,
            };
            ReturnButton.MouseEnter += (o, e) => ReturnButton.BackColour = Color.FromArgb(255, 110, 80, 35);
            ReturnButton.MouseLeave += (o, e) => ReturnButton.BackColour = Color.FromArgb(255, 70, 50, 25);
            ReturnButton.Click += (o, e) => TakeBack();

            HintLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(12, 82),
                Size = new Size(DialogWidth - 24, 40),
                ForeColour = Color.FromArgb(255, 230, 200, 140),
                DrawFormat = TextFormatFlags.WordBreak,
                NotControl = true,
            };

            MessageLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(12, 124),
                Size = new Size(DialogWidth - 24, 20),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.OrangeRed,
                NotControl = true,
            };

            BeforeDraw += (o, e) => CheckStillOpen();
        }

        public UserItem CurrentItem => ItemAt(0);

        private UserItem ItemAt(int slot)
        {
            if ((uint)slot >= (uint)_items.Length || _items[slot] == 0 || GameScene.User == null)
                return null;

            ulong id = _items[slot];
            return Array.Find(GameScene.User.Inventory, item => item?.UniqueID == id);
        }

        private void CheckStillOpen()
        {
            if (!Visible) return;
            if (GameScene.Scene.NPCDialog == null || !GameScene.Scene.NPCDialog.Visible)
            {
                Hide();
                return;
            }

            for (int slot = 0; slot < _items.Length; slot++)
            {
                if (_items[slot] == 0 || ItemAt(slot) != null) continue;
                _items[slot] = 0;
                if (slot == 0) RefreshItem();
            }
        }

        public void PlaceSelected(int slot = 0)
        {
            if ((uint)slot >= (uint)_items.Length) return;
            MirItemCell cell = GameScene.SelectedCell;
            if (cell == null || cell.Item == null) return;
            if (cell.GridType != MirGridType.Inventory)
            {
                MessageLabel.Text = "只能放背包里的物品。";
                return;
            }

            if (CMain.Time < _nextSend) return;
            _nextSend = CMain.Time + 300;
            var itemId = cell.Item.UniqueID;
            GameScene.SelectedCell = null;
            MessageLabel.Text = string.Empty;
            SendSlot(slot, itemId);
        }

        public void TakeBack(int slot = 0)
        {
            if ((uint)slot >= (uint)_items.Length || _items[slot] == 0) return;
            GameScene.Scene.DisposeItemLabel();
            MessageLabel.Text = string.Empty;
            SendSlot(slot, 0);
        }

        private void SendSlot(int slot, ulong item, bool close = false)
        {
            if (IsMultiple)
                Network.Enqueue(new C.ItemBoxSlotPut { Slot = (byte)slot, UniqueID = item, Close = close });
            else
                Network.Enqueue(new C.ItemBoxPut { UniqueID = item, Close = close });
        }

        private void RefreshItem()
        {
            UserItem item = CurrentItem;
            if (item == null)
            {
                ItemNameLabel.Text = "（空）";
                ItemNameLabel.ForeColour = Color.DarkGray;
                ReturnButton.Visible = false;
                return;
            }

            ItemNameLabel.Text = item.FriendlyName;
            ItemNameLabel.ForeColour = Color.White;
            ReturnButton.Visible = !IsMultiple;
        }

        public void Receive(S.ItemBox p) =>
            ReceiveState(p.Mode, new[] { p.UniqueID }, p.Title, p.Hint, p.Message);

        public void ReceiveSlots(S.ItemBoxSlots p)
        {
            if (p.Mode == 0 || (p.Items.Length >= 2 && p.Items.Length <= Slots.Length))
                ReceiveState(p.Mode, p.Items, p.Title, p.Hint, p.Message);
        }

        private void ReceiveState(byte mode, ulong[] items, string title, string hint, string message)
        {
            switch (mode)
            {
                case 0:
                    _closingFromServer = true;
                    Hide();
                    _closingFromServer = false;
                    break;

                case 1:
                    _items = items;
                    TitleLabel.Text = string.IsNullOrEmpty(title) ? "物品框" : title;
                    HintLabel.Text = hint ?? string.Empty;
                    MessageLabel.Text = string.Empty;
                    ArrangeSlots();
                    RefreshItem();
                    PlaceNextToNPC();
                    if (!Visible) base.Show();
                    break;

                case 2:
                    if (!Visible || items.Length != _items.Length) return;
                    _items = items;
                    MessageLabel.Text = message ?? string.Empty;
                    RefreshItem();
                    break;
            }
        }

        private void ArrangeSlots()
        {
            const int columns = 4;
            for (int slot = 0; slot < Slots.Length; slot++)
            {
                bool active = slot < _items.Length;
                Slots[slot].Visible = active;
                SlotNumbers[slot].Visible = active && IsMultiple;
                if (!active) continue;
                int x = 14 + slot % columns * 52;
                int y = 34 + slot / columns * 59;
                Slots[slot].Location = new Point(x, y);
                SlotNumbers[slot].Location = new Point(x, y + 42);
            }

            int hintY = IsMultiple ? 34 + ((_items.Length + columns - 1) / columns) * 59 : 82;
            ItemNameLabel.Visible = !IsMultiple;
            HintLabel.Location = new Point(12, hintY);
            MessageLabel.Location = new Point(12, hintY + 42);
            Size = new Size(DialogWidth, hintY + 68);
        }

        private void PlaceNextToNPC()
        {
            MirControl npc = GameScene.Scene.NPCDialog;
            int x, y;
            if (npc != null)
            {
                x = npc.Location.X + npc.Size.Width + 4;
                y = npc.Location.Y;
            }
            else
            {
                x = (Settings.ScreenWidth - DialogWidth) / 2;
                y = (Settings.ScreenHeight - Size.Height) / 2;
            }

            x = Math.Max(0, Math.Min(x, Settings.ScreenWidth - DialogWidth));
            y = Math.Max(0, Math.Min(y, Settings.ScreenHeight - Size.Height));
            Location = new Point(x, y);
        }

        public override void Show()
        {
            //只能由服务端（NPC 脚本 OPENITEMBOX）打开
        }

        public override void Hide()
        {
            if (!Visible) return;
            base.Hide();

            if (GameScene.HoverItem != null && Array.IndexOf(_items, GameScene.HoverItem.UniqueID) >= 0)
                GameScene.Scene.DisposeItemLabel();

            if (!_closingFromServer) SendSlot(0, 0, close: true);
            _items = new ulong[1];
        }

        /// <summary>物品框里放物品的格子。</summary>
        private sealed class ItemBoxSlot : MirControl
        {
            public ItemBoxDialog Owner;
            public int SlotIndex;

            public ItemBoxSlot()
            {
                BackColour = Color.FromArgb(255, 40, 32, 22);
                Border = true;
                BorderColour = Color.FromArgb(255, 200, 160, 90);
                DrawControlTexture = true;
                Sound = SoundList.ButtonA;
            }

            public override void OnMouseClick(MouseEventArgs e)
            {
                base.OnMouseClick(e);
                if (Owner == null) return;

                if (e.Button == MouseButtons.Right)
                {
                    Owner.TakeBack(SlotIndex);
                    return;
                }

                if (GameScene.SelectedCell != null) Owner.PlaceSelected(SlotIndex);
            }

            protected override void OnMouseEnter()
            {
                base.OnMouseEnter();
                UserItem item = Owner?.ItemAt(SlotIndex);
                if (item == null) return;
                GameScene.Scene.DisposeItemLabel();
                GameScene.Scene.CreateItemLabel(item);
            }

            protected override void OnMouseLeave()
            {
                base.OnMouseLeave();
                GameScene.Scene.DisposeItemLabel();
                GameScene.HoverItem = null;
            }

            protected internal override void DrawControl()
            {
                base.DrawControl();

                UserItem item = Owner?.ItemAt(SlotIndex);
                if (item == null) return;

                Size imgSize = Libraries.Items.GetTrueSize(item.Image);
                Point offSet = new Point((Size.Width - imgSize.Width) / 2, (Size.Height - imgSize.Height) / 2);
                Libraries.Items.Draw(item.Image, DisplayLocation.Add(offSet), Color.White, true, 1F);
            }
        }
    }
}
