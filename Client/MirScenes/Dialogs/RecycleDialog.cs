using Client.MirControls;
using Client.MirGraphics;
using Client.MirNetwork;
using Client.MirSounds;
using C = ClientPackets;
using S = ServerPackets;

namespace Client.MirScenes.Dialogs
{
    /// <summary>
    /// 一键回收界面：勾选品质、类型、等级范围，保存设置或立即回收背包里的装备。
    /// 打开方式：聊天框输入 @回收，或在键位设置里给“打开回收界面”绑一个键。
    /// 界面全部用程序画（不依赖素材图），以后有美术图可以换成 MirImageControl 背景。
    /// </summary>
    public sealed class RecycleDialog : MirControl
    {
        private const int DialogWidth = 300, DialogHeight = 300;

        private readonly MirLabel TitleLabel, HintLabel;
        private readonly MirLabel GradeLabel, TypeLabel, LevelLabel, LevelTo, LevelHint;
        private readonly MirButton CloseButton;
        private readonly MirCheckBox[] GradeBoxes = new MirCheckBox[RecycleOptions.GradeCount];
        private readonly MirCheckBox[] TypeBoxes = new MirCheckBox[RecycleOptions.CategoryCount];
        private readonly MirCheckBox AddedBox, AutoBox;
        private readonly MirTextBox MinLevelBox, MaxLevelBox;
        private readonly MirLabel SaveButton, RecycleButton;

        private RecycleOptions Options = new RecycleOptions();
        private bool ServerEnabled = true, AutoAllowed = true;
        private long _nextSend;

        private static readonly ClientTextKeys[] GradeKeys =
        {
            ClientTextKeys.RecycleGradeNone, ClientTextKeys.RecycleGradeCommon, ClientTextKeys.RecycleGradeRare,
            ClientTextKeys.RecycleGradeLegendary, ClientTextKeys.RecycleGradeMythical, ClientTextKeys.RecycleGradeHeroic
        };

        private static readonly ClientTextKeys[] TypeKeys =
        {
            ClientTextKeys.RecycleCatWeapon, ClientTextKeys.RecycleCatArmour, ClientTextKeys.RecycleCatHelmet,
            ClientTextKeys.RecycleCatNecklace, ClientTextKeys.RecycleCatBracelet, ClientTextKeys.RecycleCatRing,
            ClientTextKeys.RecycleCatBelt, ClientTextKeys.RecycleCatBoots, ClientTextKeys.RecycleCatOther
        };

        public RecycleDialog()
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
                Text = Text(ClientTextKeys.RecycleTitle),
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

            //品质：两行三列
            GradeLabel = CreateRowLabel(ClientTextKeys.RecycleGradeLabel, 34);
            for (int i = 0; i < GradeBoxes.Length; i++)
            {
                GradeBoxes[i] = CreateCheckBox(Text(GradeKeys[i]), new Point(62 + (i % 3) * 76, 34 + (i / 3) * 20));
                int grade = i;
                GradeBoxes[i].Click += (o, e) => Options.SetGrade((ItemGrade)grade, GradeBoxes[grade].Checked);
            }

            //类型：三行三列
            TypeLabel = CreateRowLabel(ClientTextKeys.RecycleTypeLabel, 82);
            for (int i = 0; i < TypeBoxes.Length; i++)
            {
                TypeBoxes[i] = CreateCheckBox(Text(TypeKeys[i]), new Point(62 + (i % 3) * 76, 82 + (i / 3) * 20));
                int category = i;
                TypeBoxes[i].Click += (o, e) => Options.SetCategory((RecycleCategory)category, TypeBoxes[category].Checked);
            }

            //等级范围
            LevelLabel = CreateRowLabel(ClientTextKeys.RecycleLevelLabel, 152);
            MinLevelBox = CreateNumberBox(new Point(80, 150));
            LevelTo = new MirLabel
            {
                Parent = this,
                Location = new Point(124, 152),
                AutoSize = true,
                ForeColour = Color.White,
                Text = Text(ClientTextKeys.RecycleLevelTo),
                NotControl = true,
            };
            MaxLevelBox = CreateNumberBox(new Point(146, 150));
            LevelHint = new MirLabel
            {
                Parent = this,
                Location = new Point(190, 152),
                AutoSize = true,
                ForeColour = Color.DarkGray,
                Text = Text(ClientTextKeys.RecycleLevelHint),
                NotControl = true,
            };

            AddedBox = CreateCheckBox(Text(ClientTextKeys.RecycleIncludeAdded), new Point(16, 180));
            AddedBox.Click += (o, e) => Options.IncludeAdded = AddedBox.Checked;

            AutoBox = CreateCheckBox(Text(ClientTextKeys.RecycleAuto), new Point(16, 202));
            AutoBox.Click += (o, e) => Options.Auto = AutoBox.Checked;

            HintLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(14, 226),
                Size = new Size(DialogWidth - 28, 30),
                ForeColour = Color.DarkGray,
                DrawFormat = TextFormatFlags.WordBreak,
                Text = Text(ClientTextKeys.RecycleHint),
                NotControl = true,
            };

            SaveButton = CreateTextButton(Text(ClientTextKeys.RecycleSave), new Point(36, 262));
            SaveButton.Click += (o, e) => Send(false);

            RecycleButton = CreateTextButton(Text(ClientTextKeys.RecycleNow), new Point(164, 262));
            RecycleButton.ForeColour = Color.Gold;
            RecycleButton.Click += (o, e) => Send(true);
            CommunityLayout.Bind(this, InterfacePanel.Recycle);
        }

        protected internal override void DrawControl()
        {
            if (InterfaceImages.Current?.TryDrawPanel(InterfacePanel.Recycle, this) != true) base.DrawControl();
        }

        private static string Text(ClientTextKeys key)
        {
            return GameLanguage.ClientTextMap.GetLocalization(key);
        }

        private MirLabel CreateRowLabel(ClientTextKeys key, int y)
        {
            return new MirLabel
            {
                Parent = this,
                Location = new Point(14, y),
                AutoSize = true,
                ForeColour = Color.FromArgb(255, 230, 200, 140),
                Text = Text(key),
                NotControl = true,
            };
        }

        private MirCheckBox CreateCheckBox(string label, Point location)
        {
            MirCheckBox box = new MirCheckBox
            {
                Index = 2086,
                UnTickedIndex = 2086,
                TickedIndex = 2087,
                Library = Libraries.Prguse,
                Parent = this,
                Location = location,
            };
            box.LabelText = label;
            return box;
        }

        private MirTextBox CreateNumberBox(Point location)
        {
            MirTextBox box = new MirTextBox
            {
                Parent = this,
                Border = true,
                BorderColour = Color.FromArgb(255, 150, 120, 70),
                Location = location,
                Size = new Size(38, 18),
                MaxLength = 4,
                CanLoseFocus = true,
            };
            box.TextBox.KeyPress += (o, e) =>
            {
                if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar)) e.Handled = true;
            };
            return box;
        }

        private MirLabel CreateTextButton(string text, Point location)
        {
            MirLabel button = new MirLabel
            {
                Parent = this,
                Location = location,
                Size = new Size(100, 24),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                BackColour = Color.FromArgb(255, 70, 50, 25),
                Border = true,
                BorderColour = Color.FromArgb(255, 200, 160, 90),
                ForeColour = Color.White,
                Text = text,
                Sound = SoundList.ButtonA,
            };
            button.MouseEnter += (o, e) => button.BackColour = Color.FromArgb(255, 110, 80, 35);
            button.MouseLeave += (o, e) => button.BackColour = Color.FromArgb(255, 70, 50, 25);
            return button;
        }

        private static ushort ReadLevel(MirTextBox box)
        {
            return ushort.TryParse(box.Text?.Trim(), out ushort value) ? value : (ushort)0;
        }

        private void Send(bool execute)
        {
            if (CMain.Time < _nextSend) return;
            _nextSend = CMain.Time + 500;

            Options.MinLevel = ReadLevel(MinLevelBox);
            Options.MaxLevel = ReadLevel(MaxLevelBox);

            Network.Enqueue(new C.Recycle { Options = Options.Clone(), Execute = execute });
        }

        //服务端下发选项：刷新界面，Open = true 时打开
        public void ReceiveInfo(S.RecycleInfo p)
        {
            ServerEnabled = p.Enabled;
            AutoAllowed = p.AutoAllowed;
            Options = p.Options ?? new RecycleOptions();

            for (int i = 0; i < GradeBoxes.Length; i++)
            {
                GradeBoxes[i].Visible = (p.AllowedGradeMask & (1 << i)) != 0;
                GradeBoxes[i].Checked = Options.HasGrade((ItemGrade)i);
            }

            for (int i = 0; i < TypeBoxes.Length; i++)
            {
                TypeBoxes[i].Visible = (p.AllowedTypeMask & (1 << i)) != 0;
                TypeBoxes[i].Checked = Options.HasCategory((RecycleCategory)i);
            }

            AddedBox.Checked = Options.IncludeAdded;
            AutoBox.Checked = Options.Auto;
            AutoBox.Visible = AutoAllowed;

            MinLevelBox.Text = Options.MinLevel.ToString();
            MaxLevelBox.Text = Options.MaxLevel.ToString();

            HintLabel.Text = Text(ServerEnabled ? ClientTextKeys.RecycleHint : ClientTextKeys.RecycleDisabledHint);
            RecycleButton.Visible = ServerEnabled;
            SaveButton.Visible = ServerEnabled;

            if (p.Open) Show();
        }

        public void Toggle()
        {
            if (Visible)
            {
                Hide();
                return;
            }

            //先问服务端要最新设置，收到后打开
            Network.Enqueue(new C.Chat { Message = "@回收" });
        }
    }
}
