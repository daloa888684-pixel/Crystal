using System.Text;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirNetwork;
using Client.MirSounds;
using C = ClientPackets;
using S = ServerPackets;

namespace Client.MirScenes.Dialogs
{
    /// <summary>
    /// 全部位强化界面（claude/strengthen）。
    /// 打开方式：找强化 NPC（页面 [@STRENGTHEN]），或聊天框输入 @强化（服务端配置允许时）。
    /// 用法：在背包或人物装备栏里点一下装备把它拿起来，再点界面里的格子放进去；右键格子取下。
    /// 界面全部用程序画（不依赖素材图），以后有美术图可以换成 MirImageControl 背景。
    /// </summary>
    public sealed class StrengthenDialog : MirControl
    {
        private const int DialogWidth = 320, DialogHeight = 340;

        private readonly MirLabel TitleLabel, ItemNameLabel, InfoLabel, ResultLabel, HintLabel;
        private readonly MirButton CloseButton;
        private readonly StrengthenSlot Slot;
        private readonly MirCheckBox ProtectBox;
        private readonly MirLabel StrengthenButton;

        private ulong _uniqueID;
        private long _nextSend;

        public StrengthenDialog()
        {
            Size = new Size(DialogWidth, DialogHeight);
            BackColour = Color.FromArgb(235, 24, 20, 16);
            Border = true;
            BorderColour = Color.FromArgb(255, 150, 120, 70);
            DrawControlTexture = true;
            Movable = true;
            Sort = true;
            Location = new Point((Settings.ScreenWidth - DialogWidth) / 2, (Settings.ScreenHeight - DialogHeight) / 2);

            TitleLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(0, 6),
                Size = new Size(DialogWidth, 20),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.Gold,
                Font = new Font(Settings.FontName, 10F, FontStyle.Bold),
                Text = "装备强化",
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

            Slot = new StrengthenSlot
            {
                Parent = this,
                Location = new Point(16, 36),
                Size = new Size(42, 42),
                Owner = this,
            };

            ItemNameLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(66, 36),
                Size = new Size(DialogWidth - 80, 20),
                ForeColour = Color.White,
                Font = new Font(Settings.FontName, 9F, FontStyle.Bold),
                NotControl = true,
            };

            HintLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(66, 56),
                Size = new Size(DialogWidth - 80, 30),
                ForeColour = Color.DarkGray,
                DrawFormat = TextFormatFlags.WordBreak,
                Text = "点背包或身上的装备拿起来，再点左边格子放入，右键格子取下。",
                NotControl = true,
            };

            InfoLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(14, 90),
                Size = new Size(DialogWidth - 28, 166),
                ForeColour = Color.FromArgb(255, 230, 200, 140),
                DrawFormat = TextFormatFlags.WordBreak,
                NotControl = true,
            };

            ProtectBox = new MirCheckBox
            {
                Index = 2086,
                UnTickedIndex = 2086,
                TickedIndex = 2087,
                Library = Libraries.Prguse,
                Parent = this,
                Location = new Point(16, 262),
                Visible = false,
            };
            ProtectBox.Click += (o, e) => RefreshInfo();

            ResultLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(14, 280),
                Size = new Size(DialogWidth - 28, 20),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.White,
                NotControl = true,
            };

            StrengthenButton = new MirLabel
            {
                Parent = this,
                Location = new Point((DialogWidth - 110) / 2, 304),
                Size = new Size(110, 26),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                BackColour = Color.FromArgb(255, 70, 50, 25),
                Border = true,
                BorderColour = Color.FromArgb(255, 200, 160, 90),
                ForeColour = Color.Gold,
                Text = "强  化",
                Sound = SoundList.ButtonA,
            };
            StrengthenButton.MouseEnter += (o, e) => StrengthenButton.BackColour = Color.FromArgb(255, 110, 80, 35);
            StrengthenButton.MouseLeave += (o, e) => StrengthenButton.BackColour = Color.FromArgb(255, 70, 50, 25);
            StrengthenButton.Click += (o, e) => Send();

            RefreshInfo();
        }

        /// <summary>放进格子的装备（按 UniqueID 每次到背包 / 身上找，服务端刷新物品后也能拿到新数据）。</summary>
        public UserItem CurrentItem
        {
            get
            {
                if (_uniqueID == 0 || GameScene.User == null) return null;
                foreach (UserItem item in GameScene.User.Inventory)
                    if (item != null && item.UniqueID == _uniqueID) return item;
                foreach (UserItem item in GameScene.User.Equipment)
                    if (item != null && item.UniqueID == _uniqueID) return item;

                if (GameScene.Hero == null) return null;

                return Array.Find(GameScene.Hero.Inventory, item => item?.UniqueID == _uniqueID)
                    ?? Array.Find(GameScene.Hero.Equipment, item => item?.UniqueID == _uniqueID);
            }
        }

        public void PlaceSelected()
        {
            MirItemCell cell = GameScene.SelectedCell;
            if (cell == null || cell.Item == null) return;

            if (cell.GridType is not (MirGridType.Inventory or MirGridType.Equipment or MirGridType.HeroInventory or MirGridType.HeroEquipment))
            {
                ResultLabel.ForeColour = Color.OrangeRed;
                ResultLabel.Text = "只能放人物或英雄的装备。";
                return;
            }

            UserItem item = cell.Item;
            GameScene.SelectedCell = null;

            if (!StrengthenTable.Current.CanStrengthen(item.Info))
            {
                ResultLabel.ForeColour = Color.OrangeRed;
                ResultLabel.Text = item.FriendlyName + " 不能强化。";
                return;
            }

            _uniqueID = item.UniqueID;
            ResultLabel.Text = string.Empty;
            RefreshInfo();
        }

        public void ClearItem()
        {
            _uniqueID = 0;
            GameScene.Scene.DisposeItemLabel();
            ResultLabel.Text = string.Empty;
            RefreshInfo();
        }

        public void RefreshInfo()
        {
            StrengthenTable t = StrengthenTable.Current;
            UserItem item = CurrentItem;

            ProtectBox.Visible = t.ProtectItemName.Length > 0;
            ProtectBox.LabelText = t.ProtectItemName.Length > 0 ? string.Format("使用保护符（{0} x{1}，失败掉级/碎时抵消）", t.ProtectItemName, t.ProtectCount) : string.Empty;

            if (!t.Enabled)
            {
                ItemNameLabel.Text = string.Empty;
                InfoLabel.Text = GameFeatures.ClosedNotice;
                StrengthenButton.Visible = false;
                return;
            }

            StrengthenButton.Visible = true;

            if (item == null)
            {
                _uniqueID = 0;
                ItemNameLabel.Text = "（还没放装备）";
                ItemNameLabel.ForeColour = Color.DarkGray;
                InfoLabel.Text = string.Format("最高可强化到 +{0}。", t.MaxLevel);
                return;
            }

            ItemNameLabel.Text = t.DisplayName(item);
            ItemNameLabel.ForeColour = Color.White;

            StrengthenTable.TryGetCategory(item.Info.Type, out StrengthenCategory category);
            Stats total = t.GetCumulative(category, item.StrengthenLevel);
            string totalText = StrengthenTable.Describe(total);

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("部位：{0}    当前：+{1}", StrengthenTable.CategoryName(category), item.StrengthenLevel).AppendLine();
            sb.AppendFormat("当前强化加成：{0}", totalText.Length > 0 ? totalText : "无").AppendLine();

            if (item.StrengthenLevel >= t.MaxLevel)
            {
                sb.AppendLine();
                sb.AppendFormat("已经强化到最高 +{0}。", t.MaxLevel);
                InfoLabel.Text = sb.ToString();
                StrengthenButton.Visible = false;
                return;
            }

            int next = item.StrengthenLevel + 1;
            StrengthenLevelRule rule = t.GetRule(next);
            if (rule == null)
            {
                InfoLabel.Text = sb.ToString();
                return;
            }

            string nextText = StrengthenTable.Describe(t.GetLevelStats(category, next));
            sb.AppendLine();
            sb.AppendFormat("强化到 +{0}，成功率 {1}%", next, rule.Rate).AppendLine();
            sb.AppendFormat("成功后增加：{0}", nextText.Length > 0 ? nextText : "无").AppendLine();

            List<string> costs = new List<string>();
            if (rule.Gold > 0) costs.Add(string.Format("金币 {0:#,##0}{1}", rule.Gold, GameScene.Gold < rule.Gold ? "（不够）" : string.Empty));
            if (rule.Credit > 0) costs.Add(string.Format("元宝 {0:#,##0}{1}", rule.Credit, GameScene.Credit < rule.Credit ? "（不够）" : string.Empty));
            if (rule.ItemCount > 0) costs.Add(string.Format("{0} x{1}", rule.ItemName, rule.ItemCount));
            sb.AppendFormat("消耗：{0}", costs.Count > 0 ? string.Join("，", costs) : "免费").AppendLine();

            StrengthenFail fail = rule.Fail;
            if ((fail == StrengthenFail.Drop || fail == StrengthenFail.Reset) && item.StrengthenLevel == 0) fail = StrengthenFail.Keep;
            string failText = StrengthenTable.FailName(fail, rule.FailDrop);
            if (fail != StrengthenFail.Keep && ProtectBox.Visible && ProtectBox.Checked) failText += "（勾了保护符：扣保护符，装备不变）";
            sb.AppendFormat("失败：{0}", failText);

            InfoLabel.Text = sb.ToString();
            InfoLabel.ForeColour = fail == StrengthenFail.Break && !(ProtectBox.Visible && ProtectBox.Checked)
                ? Color.FromArgb(255, 255, 150, 120)
                : Color.FromArgb(255, 230, 200, 140);
        }

        private void Send()
        {
            if (CMain.Time < _nextSend) return;

            UserItem item = CurrentItem;
            if (item == null)
            {
                ResultLabel.ForeColour = Color.OrangeRed;
                ResultLabel.Text = "先放一件装备进格子。";
                return;
            }

            _nextSend = CMain.Time + 500;
            ResultLabel.ForeColour = Color.White;
            ResultLabel.Text = "强化中……";
            Network.Enqueue(new C.StrengthenItem { UniqueID = item.UniqueID, UseProtect = ProtectBox.Visible && ProtectBox.Checked });
        }

        //服务端下发规则表
        public void ReceiveInfo(S.StrengthenInfo p)
        {
            RefreshInfo();
            if (p.Open) Show();
        }

        //服务端返回强化结果
        public void ReceiveResult(S.StrengthenResult p)
        {
            _nextSend = 0;

            switch (p.Result)
            {
                case StrengthenResultType.Success:
                    ResultLabel.ForeColour = Color.Lime;
                    break;
                case StrengthenResultType.FailKeep:
                case StrengthenResultType.Protected:
                    ResultLabel.ForeColour = Color.Yellow;
                    break;
                case StrengthenResultType.FailBreak:
                    ResultLabel.ForeColour = Color.Red;
                    if (p.UniqueID == _uniqueID) _uniqueID = 0;
                    break;
                default:
                    ResultLabel.ForeColour = Color.OrangeRed;
                    break;
            }

            ResultLabel.Text = p.Message;
            RefreshInfo();
        }

        public override void Show()
        {
            if (Visible) return;
            if (!StrengthenTable.Current.Enabled)
            {
                GameScene.Scene?.ChatDialog?.ReceiveChat(GameFeatures.ClosedNotice, ChatType.System);
                return;
            }
            base.Show();
            RefreshInfo();
        }

        public override void Hide()
        {
            if (!Visible) return;
            base.Hide();
            if (GameScene.HoverItem != null && GameScene.HoverItem.UniqueID == _uniqueID) GameScene.Scene.DisposeItemLabel();
        }

        /// <summary>强化界面里放装备的格子。</summary>
        private sealed class StrengthenSlot : MirControl
        {
            public StrengthenDialog Owner;

            public StrengthenSlot()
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
                    Owner.ClearItem();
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
