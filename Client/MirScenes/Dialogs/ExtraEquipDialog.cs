using Client.MirControls;
using Client.MirGraphics;
using Client.MirSounds;

namespace Client.MirScenes.Dialogs
{
    /// <summary>
    /// 装备栏扩展（claude/extra-equip）：人物面板旁边的扩展装备页。
    /// 人物面板“装备”页左上角的“扩展装备”按钮打开 / 关上，贴在人物面板左边，人物面板关掉时一起关。
    /// 格子就是普通的装备格（MirItemCell，GridType = Equipment，下标 14 以后），拿起背包里的装备点格子穿上，
    /// 双击背包里的扩展装备也会自动穿到第一个能放的格子，点格子里的装备取下。
    /// 界面全部用程序画（不依赖素材图），以后有美术图可以换成 MirImageControl 背景和格子底图。
    /// </summary>
    public sealed class ExtraEquipDialog : MirControl
    {
        private const int Columns = 2, ColumnWidth = 122, RowHeight = 42, TopHeight = 30, Padding = 8;

        private readonly MirControl Owner;
        private readonly MirLabel TitleLabel, EmptyLabel;
        private readonly MirButton CloseButton;
        private readonly MirControl[] Frames = new MirControl[ExtraEquipTable.MaxSlots];
        private readonly MirLabel[] NameLabels = new MirLabel[ExtraEquipTable.MaxSlots];
        private readonly MirItemCell[] Cells = new MirItemCell[ExtraEquipTable.MaxSlots];

        private string _layoutKey = string.Empty;

        public ExtraEquipDialog(MirControl owner, MirGridType gridType)
        {
            Owner = owner;

            BackColour = Color.FromArgb(235, 24, 20, 16);
            Border = true;
            BorderColour = Color.FromArgb(255, 150, 120, 70);
            DrawControlTexture = true;
            Sort = true;
            Size = new Size(Padding * 2 + Columns * ColumnWidth, TopHeight + RowHeight + Padding);

            TitleLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(0, 6),
                Size = new Size(Size.Width, 18),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.Gold,
                Font = new Font(Settings.FontName, 9F, FontStyle.Bold),
                Text = ExtraEquipTable.Current.Title,
                NotControl = true,
            };

            CloseButton = new MirButton
            {
                HoverIndex = 361,
                Index = 360,
                PressedIndex = 362,
                Library = Libraries.Prguse2,
                Location = new Point(Size.Width - 26, 4),
                Parent = this,
                Sound = SoundList.ButtonA,
            };
            CloseButton.Click += (o, e) => Hide();

            EmptyLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(Padding, TopHeight),
                Size = new Size(Size.Width - Padding * 2, RowHeight),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak,
                ForeColour = Color.DarkGray,
                Text = "服务器没有开放扩展装备位。",
                NotControl = true,
                Visible = false,
            };

            for (int i = 0; i < ExtraEquipTable.MaxSlots; i++)
            {
                //格子底框：先建，画在装备格下面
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
                    ItemSlot = ExtraEquipTable.BaseSlots + i,
                    GridType = gridType,
                    Parent = this,
                    Visible = false,
                };

                NameLabels[i] = new MirLabel
                {
                    Parent = this,
                    Size = new Size(ColumnWidth - 46, 34),
                    DrawFormat = TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak,
                    ForeColour = Color.FromArgb(255, 230, 200, 140),
                    NotControl = true,
                    Visible = false,
                };
            }

            BeforeDraw += (o, e) => RefreshLayout();
        }

        /// <summary>扩展格子，下标 0 = 身上装备下标 14。给 CharacterDialog.Grid 用。</summary>
        public MirItemCell GetCell(int index)
        {
            return index >= 0 && index < Cells.Length ? Cells[index] : null;
        }

        /// <summary>人物面板上的按钮要不要显示：开着，或者扩展位里还穿着东西（总开关关了也要能脱下来）。</summary>
        public bool HasAnythingToShow()
        {
            ExtraEquipTable t = ExtraEquipTable.Current;
            for (int i = 0; i < Cells.Length; i++)
                if (SlotVisible(t, i)) return true;
            return false;
        }

        private bool SlotVisible(ExtraEquipTable t, int i)
        {
            return t.IsSlotOpen(ExtraEquipTable.BaseSlots + i) || Cells[i].Item != null;
        }

        public void Toggle()
        {
            if (Visible) Hide();
            else Show();
        }

        /// <summary>按当前配置排格子：只显示开着的格子和还穿着东西的格子。每帧检查一次，有变化才重排。</summary>
        public void RefreshLayout()
        {
            var scene = GameScene.Scene;
            if (Owner == null || Owner.IsDisposed || !Owner.Visible || scene == null ||
                (Owner != scene.CharacterDialog && Owner != scene.InspectDialog))
            {
                Hide();
                return;
            }

            ExtraEquipTable t = ExtraEquipTable.Current;
            System.Text.StringBuilder key = new System.Text.StringBuilder();
            key.Append(t.Title).Append('|');
            for (int i = 0; i < Cells.Length; i++)
            {
                ExtraEquipSlot slot = t.Slots[i];
                key.Append(SlotVisible(t, i) ? '1' : '0').Append(t.IsSlotOpen(ExtraEquipTable.BaseSlots + i) ? 'o' : 'c').Append(slot?.Name).Append('|');
            }
            string layoutKey = key.ToString();
            if (layoutKey == _layoutKey)
            {
                PositionBesideOwner();
                return;
            }
            _layoutKey = layoutKey;

            TitleLabel.Text = t.Title;

            int shown = 0;
            for (int i = 0; i < Cells.Length; i++)
            {
                bool visible = SlotVisible(t, i);
                Frames[i].Visible = visible;
                Cells[i].Visible = visible;
                NameLabels[i].Visible = visible;
                if (!visible) continue;

                int col = shown % Columns, row = shown / Columns;
                Point p = new Point(Padding + col * ColumnWidth, TopHeight + row * RowHeight);
                Frames[i].Location = new Point(p.X - 1, p.Y - 1);
                Cells[i].Location = new Point(p.X, p.Y);
                NameLabels[i].Location = new Point(p.X + 42, p.Y - 1);

                string name = t.Slots[i]?.Name ?? ("扩展" + (i + 1));
                bool open = t.IsSlotOpen(ExtraEquipTable.BaseSlots + i);
                NameLabels[i].Text = open ? name : name + "（已关闭）";
                NameLabels[i].ForeColour = open ? Color.FromArgb(255, 230, 200, 140) : Color.DarkGray;
                shown++;
            }

            EmptyLabel.Visible = shown == 0;
            int rows = Math.Max(1, (shown + Columns - 1) / Columns);
            Size = new Size(Size.Width, TopHeight + rows * RowHeight + Padding);
            PositionBesideOwner();
        }

        private void PositionBesideOwner()
        {
            int x = Owner.Location.X - Size.Width;
            if (x < 0) x = Owner.Location.X + Owner.Size.Width;
            x = Math.Clamp(x, 0, Math.Max(0, Settings.ScreenWidth - Size.Width));
            int y = Math.Clamp(Owner.Location.Y + 90, 0, Math.Max(0, Settings.ScreenHeight - Size.Height));
            var position = new Point(x, y);
            if (Location != position) Location = position;
        }
    }
}
