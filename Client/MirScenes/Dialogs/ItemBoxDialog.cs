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
        private readonly ItemBoxSlot Slot;

        private ulong _uniqueID;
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

            Slot = new ItemBoxSlot
            {
                Parent = this,
                Location = new Point(14, 34),
                Size = new Size(42, 42),
                Owner = this,
            };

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

        /// <summary>框里那件（到背包里按 UniqueID 找，服务端刷新物品后拿到的是新数据）。</summary>
        public UserItem CurrentItem
        {
            get
            {
                if (_uniqueID == 0 || GameScene.User == null) return null;
                foreach (UserItem item in GameScene.User.Inventory)
                    if (item != null && item.UniqueID == _uniqueID) return item;
                return null;
            }
        }

        /// <summary>NPC 对话框关了，或者框里的物品不在背包了，就跟着处理。</summary>
        private void CheckStillOpen()
        {
            if (!Visible) return;

            if (GameScene.Scene.NPCDialog == null || !GameScene.Scene.NPCDialog.Visible)
            {
                Hide();
                return;
            }

            if (_uniqueID != 0 && CurrentItem == null)
            {
                _uniqueID = 0;
                RefreshItem();
            }
        }

        public void PlaceSelected()
        {
            MirItemCell cell = GameScene.SelectedCell;
            if (cell == null || cell.Item == null) return;

            if (cell.GridType != MirGridType.Inventory)
            {
                MessageLabel.Text = "只能放背包里的物品。";
                return;
            }

            UserItem item = cell.Item;
            GameScene.SelectedCell = null;

            if (CMain.Time < _nextSend) return;
            _nextSend = CMain.Time + 300;

            MessageLabel.Text = string.Empty;
            Network.Enqueue(new C.ItemBoxPut { UniqueID = item.UniqueID });
        }

        public void TakeBack()
        {
            if (_uniqueID == 0) return;
            GameScene.Scene.DisposeItemLabel();
            MessageLabel.Text = string.Empty;
            Network.Enqueue(new C.ItemBoxPut { UniqueID = 0 });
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
            ReturnButton.Visible = true;
        }

        //服务端：打开 / 关闭 / 框里物品变了
        public void Receive(S.ItemBox p)
        {
            switch (p.Mode)
            {
                case 0:
                    _closingFromServer = true;
                    Hide();
                    _closingFromServer = false;
                    return;

                case 1:
                    _uniqueID = p.UniqueID;
                    TitleLabel.Text = string.IsNullOrEmpty(p.Title) ? "物品框" : p.Title;
                    HintLabel.Text = p.Hint ?? string.Empty;
                    MessageLabel.Text = string.Empty;
                    RefreshItem();
                    PlaceNextToNPC();
                    if (!Visible) base.Show();
                    return;

                case 2:
                    _uniqueID = p.UniqueID;
                    MessageLabel.Text = p.Message ?? string.Empty;
                    RefreshItem();
                    return;
            }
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
                y = (Settings.ScreenHeight - DialogHeight) / 2;
            }

            x = Math.Max(0, Math.Min(x, Settings.ScreenWidth - DialogWidth));
            y = Math.Max(0, Math.Min(y, Settings.ScreenHeight - DialogHeight));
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

            if (GameScene.HoverItem != null && GameScene.HoverItem.UniqueID == _uniqueID) GameScene.Scene.DisposeItemLabel();
            _uniqueID = 0;

            if (!_closingFromServer) Network.Enqueue(new C.ItemBoxPut { UniqueID = 0, Close = true });
        }

        /// <summary>物品框里放物品的格子。</summary>
        private sealed class ItemBoxSlot : MirControl
        {
            public ItemBoxDialog Owner;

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
                    Owner.TakeBack();
                    return;
                }

                if (GameScene.SelectedCell != null) Owner.PlaceSelected();
            }

            protected override void OnMouseEnter()
            {
                base.OnMouseEnter();
                UserItem item = Owner?.CurrentItem;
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

                UserItem item = Owner?.CurrentItem;
                if (item == null) return;

                Size imgSize = Libraries.Items.GetTrueSize(item.Image);
                Point offSet = new Point((Size.Width - imgSize.Width) / 2, (Size.Height - imgSize.Height) / 2);
                Libraries.Items.Draw(item.Image, DisplayLocation.Add(offSet), Color.White, true, 1F);
            }
        }
    }
}
