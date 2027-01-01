using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirSounds;

namespace Client.MirScenes.Dialogs
{
    public sealed class CharacterDialog : MirImageControl
    {
        public MirButton CloseButton, CharacterButton, StatusButton, StateButton, SkillButton;
        public MirImageControl CharacterPage, StatusPage, StatePage, SkillPage, ClassImage;

        public MirLabel NameLabel, GuildLabel, LoverLabel;
        public MirLabel ACLabel, MACLabel, DCLabel, MCLabel, SCLabel, HealthLabel, ManaLabel;
        public MirLabel CritRLabel, CritDLabel, LuckLabel, AttkSpdLabel, AccLabel, AgilLabel;
        public MirLabel ExpPLabel, BagWLabel, WearWLabel, HandWLabel, MagicRLabel, PoisonRecLabel, HealthRLabel, ManaRLabel, PoisonResLabel, HolyTLabel, FreezeLabel, PoisonAtkLabel;
        public MirLabel HeadingLabel, StatLabel;
        public MirButton NextButton, BackButton;

        public MirItemCell[] Grid;
        private MirLabel _elementSummary;
        private static readonly (Stat Attribute, string Caption)[] PanelElements =
        {
            (Stat.EtCriticalChance, "暴击几率"),
            (Stat.EtDamageBoost, "攻击伤害"),
            (Stat.EtPhysicalAbsorb, "物理减伤"),
            (Stat.EtMagicAbsorb, "魔法减伤"),
            (Stat.EtIgnoreDefenceChance, "忽视防御"),
            (Stat.EtReflectChance, "所有伤害反弹"),
            (Stat.EtPlayerDropChance, "增加目标爆率"),
            (Stat.HPRatePercent, "人物体力"),
            (Stat.MPRatePercent, "人物魔力"),
        };

        private void RefreshPanelElements(Stats stats)
        {
            int mask = GameScene.Scene?.DisplayOptions.Pickup?.ElementMask ?? 0;
            if (GridType != MirGridType.Equipment || mask == 0)
            {
                if (_elementSummary != null) _elementSummary.Visible = false;
                return;
            }
            _elementSummary ??= new MirLabel
            {
                Parent = StatusPage, AutoSize = true, BackColour = Color.FromArgb(230, 24, 24, 18),
                ForeColour = Color.Wheat, OutLine = true, NotControl = true
            };
            var builder = new System.Text.StringBuilder("人物元素");
            for (int i = 0; i < PanelElements.Length; i++)
                if ((mask & (1 << i)) != 0)
                    builder.AppendLine().Append(PanelElements[i].Caption).Append("  ")
                        .Append(stats[PanelElements[i].Attribute]).Append('%');
            _elementSummary.Text = builder.ToString();
            int left = -_elementSummary.Size.Width - 12;
            int right = Size.Width - StatusPage.Location.X + 4;
            var origin = StatusPage.DisplayRectangle.Location;
            int x = origin.X + left >= 0 ? left : right;
            _elementSummary.Location = new Point(
                Math.Clamp(origin.X + x, 0, Math.Max(0, Settings.ScreenWidth - _elementSummary.Size.Width)) - origin.X,
                Math.Clamp(origin.Y, 0, Math.Max(0, Settings.ScreenHeight - _elementSummary.Size.Height)) - origin.Y);
            _elementSummary.Visible = true;
        }

        private MirGridType GridType;

        //装备栏扩展（claude/extra-equip）：扩展装备页和打开它的按钮（只有人物有，英雄没有）
        public ExtraEquipDialog ExtraPanel;
        public MirLabel ExtraButton;
        public BagSlotDialog BagPanel; //背包侧边专属格（claude/bag-side-slots）
        public MagicButton[] Magics;

        public int StartIndex;
        private UserObject Actor;
        private readonly MirLabel[] _scriptEquipmentLabels = new MirLabel[(int)EquipmentSlot.Stone + 1];

        internal void SetScriptEquipmentText(ServerPackets.ScriptEquipmentSlotText packet)
        {
            int slot = (int)packet.Slot;
            if (slot >= _scriptEquipmentLabels.Length || Grid[slot] == null || packet.Text.Length > 40) return;

            var label = _scriptEquipmentLabels[slot];
            if (string.IsNullOrEmpty(packet.Text))
            {
                if (label != null)
                {
                    label.Text = string.Empty;
                    label.Visible = false;
                }
                return;
            }

            label ??= _scriptEquipmentLabels[slot] = new EquipmentTextLabel
            {
                Parent = Grid[slot],
                AutoSize = true,
                NotControl = true,
                DrawFormat = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix
            };
            label.Location = new Point(packet.X, packet.Y);
            label.ForeColour = Color.FromArgb(NpcLayout.Palette[packet.ColorIndex]);
            label.Text = packet.Text;
            label.Visible = true;
        }

        private sealed class EquipmentTextLabel : MirLabel
        {
            public override Point DisplayLocation
            {
                get
                {
                    Point anchor = base.DisplayLocation;
                    int maxX = Math.Max(0, Settings.ScreenWidth - Size.Width);
                    int maxY = Math.Max(0, Settings.ScreenHeight - Size.Height);
                    return new Point(Math.Clamp(anchor.X, 0, maxX), Math.Clamp(anchor.Y, 0, maxY));
                }
            }
        }

        public CharacterDialog(MirGridType gridType, UserObject actor)
        {
            Actor = actor;
            GridType = gridType;

            SkinPanel = gridType == MirGridType.Equipment ? InterfacePanel.Character : InterfacePanel.None;
            Index = 504;
            Library = Libraries.Title;
            Location = new Point(Settings.ScreenWidth - 264, 0);
            Movable = true;
            Sort = true;            

            BeforeDraw += (o, e) => RefreshInterface();

            CharacterPage = new MirImageControl
            {
                SkinPanel = this.SkinPanel,
                Index = 340,
                Parent = this,
                Library = Libraries.Prguse,
                Location = new Point(8, 90),
            };
            CharacterPage.AfterDraw += (o, e) =>
            {
                if (Libraries.StateItems == null) return;
                ItemInfo RealItem = null;
                // 布局文件的「内观区」写位置时，整个小人跟着挪，头盔武器不散开
                var figure = DisplayLocation;
                if (GridType == MirGridType.Equipment)
                    figure.Offset(LayoutStore.Area(nameof(CharacterDialog), "装备", "内观区", Rectangle.Empty).Location);
                if (Grid[(int)EquipmentSlot.Armour].Item != null)
                {
                    if (actor.WingEffect == 1 || actor.WingEffect == 2)
                    {
                        int wingOffset = actor.WingEffect == 1 ? 2 : 4;

                        int genderOffset = actor.Gender == MirGender.Male ? 0 : 1;

                        Libraries.Prguse2.DrawBlend(1200 + wingOffset + genderOffset, figure, Color.White, true, 1F);
                    }

                    RealItem = Functions.GetRealItem(Grid[(int)EquipmentSlot.Armour].Item.Info, actor.Level, actor.Class, GameScene.ItemInfoList);
                    Libraries.StateItems.Draw(RealItem.Image, figure, Color.White, true, 1F);

                }
                if (Grid[(int)EquipmentSlot.Weapon].Item != null)
                {
                    RealItem = Functions.GetRealItem(Grid[(int)EquipmentSlot.Weapon].Item.Info, actor.Level, actor.Class, GameScene.ItemInfoList);
                    Libraries.StateItems.Draw(RealItem.Image, figure, Color.White, true, 1F);

                }

                if (Grid[(int)EquipmentSlot.Helmet].Item != null)
                    Libraries.StateItems.Draw(Grid[(int)EquipmentSlot.Helmet].Item.Info.Image, figure, Color.White, true, 1F);
                else
                {
                    int hair = 441 + actor.Hair + (actor.Class == MirClass.Assassin ? 20 : 0) + (actor.Gender == MirGender.Male ? 0 : 40);

                    int offSetX = actor.Class == MirClass.Assassin ? (actor.Gender == MirGender.Male ? 6 : 4) : 0;
                    int offSetY = actor.Class == MirClass.Assassin ? (actor.Gender == MirGender.Male ? 25 : 18) : 0;

                    Libraries.Prguse.Draw(hair, new Point(figure.X + offSetX, figure.Y + offSetY), Color.White, true, 1F);
                }
            };

            StatusPage = new MirImageControl
            {
                SkinPanel = this.SkinPanel,
                Index = 506,
                Parent = this,
                Library = Libraries.Title,
                Location = new Point(8, 90),
                Visible = false,
            };
            StatusPage.BeforeDraw += (o, e) =>
            {
                RefreshPanelElements(actor.Stats);
                ACLabel.Text = string.Format("{0}-{1}", actor.Stats[Stat.MinAC], actor.Stats[Stat.MaxAC]);
                MACLabel.Text = string.Format("{0}-{1}", actor.Stats[Stat.MinMAC], actor.Stats[Stat.MaxMAC]);
                DCLabel.Text = string.Format("{0}-{1}", actor.Stats[Stat.MinDC], actor.Stats[Stat.MaxDC]);
                MCLabel.Text = string.Format("{0}-{1}", actor.Stats[Stat.MinMC], actor.Stats[Stat.MaxMC]);
                SCLabel.Text = string.Format("{0}-{1}", actor.Stats[Stat.MinSC], actor.Stats[Stat.MaxSC]);
                HealthLabel.Text = string.Format("{0}/{1}", actor.HP, actor.Stats[Stat.HP]);
                ManaLabel.Text = string.Format("{0}/{1}", actor.MP, actor.Stats[Stat.MP]);
                CritRLabel.Text = string.Format("{0}%", actor.Stats[Stat.CriticalRate]);
                CritDLabel.Text = string.Format("{0}", actor.Stats[Stat.CriticalDamage]);
                AttkSpdLabel.Text = string.Format("{0}", actor.Stats[Stat.AttackSpeed]);
                AccLabel.Text = string.Format("+{0}", actor.Stats[Stat.Accuracy]);
                AgilLabel.Text = string.Format("+{0}", actor.Stats[Stat.Agility]);
                LuckLabel.Text = string.Format("{0}", actor.Stats[Stat.Luck]);
            };

            StatePage = new MirImageControl
            {
                SkinPanel = this.SkinPanel,
                Index = 507,
                Parent = this,
                Library = Libraries.Title,
                Location = new Point(8, 90),
                Visible = false
            };
            StatePage.BeforeDraw += (o, e) =>
            {
                ExpPLabel.Text = actor.MaxExperience > 0 ? string.Format("{0:0.##%}", actor.Experience / (double)actor.MaxExperience) : "已满级";
                BagWLabel.Text = string.Format("{0}/{1}", actor.CurrentBagWeight, actor.Stats[Stat.BagWeight]);
                WearWLabel.Text = string.Format("{0}/{1}", actor.CurrentWearWeight, actor.Stats[Stat.WearWeight]);
                HandWLabel.Text = string.Format("{0}/{1}", actor.CurrentHandWeight, actor.Stats[Stat.HandWeight]);
                MagicRLabel.Text = string.Format("+{0}", actor.Stats[Stat.MagicResist]);
                PoisonResLabel.Text = string.Format("+{0}", actor.Stats[Stat.PoisonResist]);
                HealthRLabel.Text = string.Format("+{0}", actor.Stats[Stat.HealthRecovery]);
                ManaRLabel.Text = string.Format("+{0}", actor.Stats[Stat.SpellRecovery]);
                PoisonRecLabel.Text = string.Format("+{0}", actor.Stats[Stat.PoisonRecovery]);
                HolyTLabel.Text = string.Format("+{0}", actor.Stats[Stat.Holy]);
                FreezeLabel.Text = string.Format("+{0}", actor.Stats[Stat.Freezing]);
                PoisonAtkLabel.Text = string.Format("+{0}", actor.Stats[Stat.PoisonAttack]);
            };


            SkillPage = new MirImageControl
            {
                SkinPanel = this.SkinPanel,
                Index = 508,
                Parent = this,
                Library = Libraries.Title,
                Location = new Point(8, 90),
                Visible = false
            };


            CharacterButton = new MirButton
            {
                SkinPanel = this.SkinPanel,
                Index = 500,
                Library = Libraries.Title,
                Location = new Point(8, 70),
                Parent = this,
                PressedIndex = 500,
                Size = new Size(64, 20),
                Sound = SoundList.ButtonA,
            };
            CharacterButton.Click += (o, e) => ShowCharacterPage();
            StatusButton = new MirButton
            {
                SkinPanel = this.SkinPanel,
                Library = Libraries.Title,
                Location = new Point(70, 70),
                Parent = this,
                PressedIndex = 501,
                Size = new Size(64, 20),
                Sound = SoundList.ButtonA
            };
            StatusButton.Click += (o, e) => ShowStatusPage();

            StateButton = new MirButton
            {
                SkinPanel = this.SkinPanel,
                Library = Libraries.Title,
                Location = new Point(132, 70),
                Parent = this,
                PressedIndex = 502,
                Size = new Size(64, 20),
                Sound = SoundList.ButtonA
            };
            StateButton.Click += (o, e) => ShowStatePage();

            SkillButton = new MirButton
            {
                SkinPanel = this.SkinPanel,
                Library = Libraries.Title,
                Location = new Point(194, 70),
                Parent = this,
                PressedIndex = 503,
                Size = new Size(64, 20),
                Sound = SoundList.ButtonA
            };
            SkillButton.Click += (o, e) => ShowSkillPage();

            CloseButton = new MirButton
            {
                SkinPanel = this.SkinPanel,
                HoverIndex = 361,
                Index = 360,
                Location = new Point(241, 3),
                Library = Libraries.Prguse2,
                Parent = this,
                PressedIndex = 362,
                Sound = SoundList.ButtonA,
            };
            CloseButton.Click += (o, e) => Hide();

            NameLabel = new MirLabel
            {
                DrawFormat = TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter,
                Parent = this,
                Location = new Point(0, 12),
                Size = new Size(264, 20),
                NotControl = true,
            };
            GuildLabel = new MirLabel
            {
                DrawFormat = TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter,
                Parent = this,
                Location = new Point(0, 33),
                Size = new Size(264, 30),
                NotControl = true,
            };
            ClassImage = new MirImageControl
            {
                SkinPanel = this.SkinPanel,
                Index = 100,
                Library = Libraries.Prguse,
                Location = new Point(15, 33),
                Parent = this,
                NotControl = true,
            };

            Grid = new MirItemCell[BagSlotTable.TotalSlots]; //原 14 个 + 扩展装备位（claude/extra-equip）+ 背包专属格（claude/bag-side-slots），后两种格子在下面建

            Grid[(int)EquipmentSlot.Weapon] = new MirItemCell
            {
                ItemSlot = (int)EquipmentSlot.Weapon,
                GridType = gridType,
                Parent = CharacterPage,
                Location = new Point(123, 7),
            };


            Grid[(int)EquipmentSlot.Armour] = new MirItemCell
            {
                ItemSlot = (int)EquipmentSlot.Armour,
                GridType = gridType,
                Parent = CharacterPage,
                Location = new Point(163, 7),
            };


            Grid[(int)EquipmentSlot.Helmet] = new MirItemCell
            {
                ItemSlot = (int)EquipmentSlot.Helmet,
                GridType = gridType,
                Parent = CharacterPage,
                Location = new Point(203, 7),
            };



            Grid[(int)EquipmentSlot.Torch] = new MirItemCell
            {
                ItemSlot = (int)EquipmentSlot.Torch,
                GridType = gridType,
                Parent = CharacterPage,
                Location = new Point(203, 134),
            };


            Grid[(int)EquipmentSlot.Necklace] = new MirItemCell
            {
                ItemSlot = (int)EquipmentSlot.Necklace,
                GridType = gridType,
                Parent = CharacterPage,
                Location = new Point(203, 98),
            };


            Grid[(int)EquipmentSlot.BraceletL] = new MirItemCell
            {
                ItemSlot = (int)EquipmentSlot.BraceletL,
                GridType = gridType,
                Parent = CharacterPage,
                Location = new Point(8, 170),
            };

            Grid[(int)EquipmentSlot.BraceletR] = new MirItemCell
            {
                ItemSlot = (int)EquipmentSlot.BraceletR,
                GridType = gridType,
                Parent = CharacterPage,
                Location = new Point(203, 170),
            };

            Grid[(int)EquipmentSlot.RingL] = new MirItemCell
            {
                ItemSlot = (int)EquipmentSlot.RingL,
                GridType = gridType,
                Parent = CharacterPage,
                Location = new Point(8, 206),
            };

            Grid[(int)EquipmentSlot.RingR] = new MirItemCell
            {
                ItemSlot = (int)EquipmentSlot.RingR,
                GridType = gridType,
                Parent = CharacterPage,
                Location = new Point(203, 206),
            };


            Grid[(int)EquipmentSlot.Amulet] = new MirItemCell
            {
                ItemSlot = (int)EquipmentSlot.Amulet,
                GridType = gridType,
                Parent = CharacterPage,
                Location = new Point(8, 242),
            };


            Grid[(int)EquipmentSlot.Boots] = new MirItemCell
            {
                ItemSlot = (int)EquipmentSlot.Boots,
                GridType = gridType,
                Parent = CharacterPage,
                Location = new Point(48, 242),
            };

            Grid[(int)EquipmentSlot.Belt] = new MirItemCell
            {
                ItemSlot = (int)EquipmentSlot.Belt,
                GridType = gridType,
                Parent = CharacterPage,
                Location = new Point(88, 242),
            };


            Grid[(int)EquipmentSlot.Stone] = new MirItemCell
            {
                ItemSlot = (int)EquipmentSlot.Stone,
                GridType = gridType,
                Parent = CharacterPage,
                Location = new Point(128, 242),
            };

            Grid[(int)EquipmentSlot.Mount] = new MirItemCell
            {
                ItemSlot = (int)EquipmentSlot.Mount,
                GridType = gridType,
                Parent = CharacterPage,
                Location = new Point(203, 62),
            };

            //装备栏扩展（claude/extra-equip）：扩展格子放在单独的扩展页里，Grid[14..] 指向它们，原来按 Grid 下标找格子的代码照常能用
            ExtraPanel = new ExtraEquipDialog(this, gridType) { Parent = GameScene.Scene, Visible = false };
            for (int i = ExtraEquipTable.BaseSlots; i < ExtraEquipTable.TotalSlots; i++)
                Grid[i] = ExtraPanel.GetCell(i - ExtraEquipTable.BaseSlots);

            //背包侧边专属格（claude/bag-side-slots）：专属格贴在背包旁边，Grid[24..] 指向它们，穿脱、刷新、找格子的代码照常能用
            BagPanel = new BagSlotDialog(this, gridType) { Parent = GameScene.Scene, Visible = false };
            for (int i = BagSlotTable.BaseIndex; i < BagSlotTable.TotalSlots; i++)
                Grid[i] = BagPanel.GetCell(i - BagSlotTable.BaseIndex);

            ExtraButton = new MirLabel
            {
                Parent = CharacterPage,
                Size = new Size(64, 20),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                BackColour = Color.FromArgb(255, 70, 50, 25),
                Border = true,
                BorderColour = Color.FromArgb(255, 200, 160, 90),
                ForeColour = Color.Gold,
                Text = ExtraEquipTable.Current.ButtonText,
                Sound = SoundList.ButtonA,
                Visible = false,
            };
            ExtraButton.MouseEnter += (o, e) => ExtraButton.BackColour = Color.FromArgb(255, 110, 80, 35);
            ExtraButton.MouseLeave += (o, e) => ExtraButton.BackColour = Color.FromArgb(255, 70, 50, 25);
            ExtraButton.Click += (o, e) => ExtraPanel.Toggle();

            // STATS I
            HealthLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatusPage,
                Location = new Point(126, 20),
                NotControl = true,
                Text = "0-0",
            };

            ManaLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatusPage,
                Location = new Point(126, 38),
                NotControl = true,
                Text = "0-0",
            };

            ACLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatusPage,
                Location = new Point(126, 56),
                NotControl = true,
                Text = "0-0",
            };

            MACLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatusPage,
                Location = new Point(126, 74),
                NotControl = true,
                Text = "0-0",
            };
            DCLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatusPage,
                Location = new Point(126, 92),
                NotControl = true,
                Text = "0-0"
            };
            MCLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatusPage,
                Location = new Point(126, 110),
                NotControl = true,
                Text = "0/0"
            };
            SCLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatusPage,
                Location = new Point(126, 128),
                NotControl = true,
                Text = "0/0"
            };
            //Breezer - New Labels
            CritRLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatusPage,
                Location = new Point(126, 146),
                NotControl = true
            };
            CritDLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatusPage,
                Location = new Point(126, 164),
                NotControl = true
            };
            AttkSpdLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatusPage,
                Location = new Point(126, 182),
                NotControl = true
            };
            AccLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatusPage,
                Location = new Point(126, 200),
                NotControl = true
            };
            AgilLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatusPage,
                Location = new Point(126, 218),
                NotControl = true
            };
            LuckLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatusPage,
                Location = new Point(126, 236),
                NotControl = true
            };
            // STATS II 
            ExpPLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatePage,
                Location = new Point(126, 20),
                NotControl = true,
                Text = "0-0",
            };

            BagWLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatePage,
                Location = new Point(126, 38),
                NotControl = true,
                Text = "0-0",
            };

            WearWLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatePage,
                Location = new Point(126, 56),
                NotControl = true,
                Text = "0-0",
            };

            HandWLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatePage,
                Location = new Point(126, 74),
                NotControl = true,
                Text = "0-0",
            };
            MagicRLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatePage,
                Location = new Point(126, 92),
                NotControl = true,
                Text = "0-0"
            };
            PoisonResLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatePage,
                Location = new Point(126, 110),
                NotControl = true,
                Text = "0/0"
            };
            HealthRLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatePage,
                Location = new Point(126, 128),
                NotControl = true,
                Text = "0/0"
            };
            //Breezer
            ManaRLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatePage,
                Location = new Point(126, 146),
                NotControl = true
            };
            PoisonRecLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatePage,
                Location = new Point(126, 164),
                NotControl = true
            };
            HolyTLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatePage,
                Location = new Point(126, 182),
                NotControl = true
            };
            FreezeLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatePage,
                Location = new Point(126, 200),
                NotControl = true
            };
            PoisonAtkLabel = new MirLabel
            {
                AutoSize = true,
                Parent = StatePage,
                Location = new Point(126, 218),
                NotControl = true
            };

            var skillPanel = gridType == MirGridType.Equipment ? InterfacePanel.Skills : InterfacePanel.None;
            Magics = new MagicButton[7];

            for (int i = 0; i < Magics.Length; i++)
                Magics[i] = new MagicButton(skillPanel)
                { 
                    Parent = SkillPage, 
                    Visible = false, 
                    Location = new Point(8, 8 + i * 33),
                    HeroMagic = gridType == MirGridType.HeroEquipment
                };

            NextButton = new MirButton
            {
                SkinPanel = skillPanel,
                Index = 396,
                Location = new Point(140, 250),
                Library = Libraries.Prguse,
                Parent = SkillPage,
                PressedIndex = 397,
                Sound = SoundList.ButtonA,
            };
            NextButton.Click += (o, e) =>
            {
                if (StartIndex + 7 >= actor.Magics.Count) return;

                StartIndex += 7;
                RefreshInterface();
            };

            BackButton = new MirButton
            {
                SkinPanel = skillPanel,
                Index = 398,
                Location = new Point(90, 250),
                Library = Libraries.Prguse,
                Parent = SkillPage,
                PressedIndex = 399,
                Sound = SoundList.ButtonA,
            };
            BackButton.Click += (o, e) =>
            {
                if (StartIndex - 7 < 0) return;

                StartIndex -= 7;
                RefreshInterface();
            };
            ApplyLayout("装备");
        }

        private void ApplyLayout(string state)
        {
            if (GridType != MirGridType.Equipment) return;
            LayoutStore.Restore(this);
            LayoutStore.Apply(this, nameof(CharacterDialog), state, 0);
        }

        public override void Show()
        {
            if (Visible) return;
            Visible = true;
            ApplyLayout(SkillPage.Visible ? "技能" : StatePage.Visible ? "状态" : StatusPage.Visible ? "属性" : "装备");
        }

        public override void Hide()
        {
            GameScene.Scene.SocketDialog.Hide();
            base.Hide();
        }

        internal bool IsEtPage(EtDialogId id) => id switch
        {
            EtDialogId.Equipment => CharacterPage.Visible,
            EtDialogId.Skills => SkillPage.Visible,
            EtDialogId.Status => StatePage.Visible,
            EtDialogId.Attributes => StatusPage.Visible,
            _ => false
        };

        internal void SelectEtPage(EtDialogId id)
        {
            switch (id)
            {
                case EtDialogId.Equipment: ShowCharacterPage(); break;
                case EtDialogId.Skills: ShowSkillPage(); break;
                case EtDialogId.Status: ShowStatePage(); break;
                case EtDialogId.Attributes: ShowStatusPage(); break;
            }
        }

        public void ShowCharacterPage()
        {
            CharacterPage.Visible = true;
            StatusPage.Visible = false;
            StatePage.Visible = false;
            SkillPage.Visible = false;
            CharacterButton.Index = 500;
            StatusButton.Index = -1;
            StateButton.Index = -1;
            SkillButton.Index = -1;
            ApplyLayout("装备");
        }

        private void ShowStatusPage()
        {
            CharacterPage.Visible = false;
            StatusPage.Visible = true;
            StatePage.Visible = false;
            SkillPage.Visible = false;
            CharacterButton.Index = -1;
            StatusButton.Index = 501;
            StateButton.Index = -1;
            SkillButton.Index = -1;
            ApplyLayout("属性");
        }

        private void ShowStatePage()
        {
            CharacterPage.Visible = false;
            StatusPage.Visible = false;
            StatePage.Visible = true;
            SkillPage.Visible = false;
            CharacterButton.Index = -1;
            StatusButton.Index = -1;
            StateButton.Index = 502;
            SkillButton.Index = -1;
            ApplyLayout("状态");
        }

        public void ShowSkillPage()
        {
            CharacterPage.Visible = false;
            StatusPage.Visible = false;
            StatePage.Visible = false;
            SkillPage.Visible = true;
            CharacterButton.Index = -1;
            StatusButton.Index = -1;
            StateButton.Index = -1;
            SkillButton.Index = 503;
            ApplyLayout("技能");
            //StartIndex = 0;
        }

        private void RefreshInterface()
        {
            //装备栏扩展（claude/extra-equip）：只有人物显示按钮；服务器开着扩展位，或者扩展位里还穿着东西才显示
            if (ExtraButton != null)
            {
                bool showExtra = GridType == MirGridType.Equipment && ExtraPanel != null && ExtraPanel.HasAnythingToShow();
                ExtraButton.Visible = showExtra;
                if (showExtra)
                {
                    var appearance = GameScene.Scene.DisplayOptions;
                    var location = new Point(
                        Math.Clamp(appearance.ExtraButtonX, 0, Math.Max(0, CharacterPage.Size.Width - ExtraButton.Size.Width)),
                        Math.Clamp(appearance.ExtraButtonY, 0, Math.Max(0, CharacterPage.Size.Height - ExtraButton.Size.Height)));
                    if (ExtraButton.Location != location) ExtraButton.Location = location;
                    if (ExtraButton.Text != ExtraEquipTable.Current.ButtonText) ExtraButton.Text = ExtraEquipTable.Current.ButtonText;
                }
                if (!showExtra && ExtraPanel != null && ExtraPanel.Visible) ExtraPanel.Hide();
            }

            int offSet = Actor.Gender == MirGender.Male ? 0 : 1;

            // 外框在构造时设好，刷新人物资料只换性别底图和职业标记。
            CharacterPage.Index = 340 + offSet;

            switch (Actor.Class)
            {
                case MirClass.Warrior:
                    ClassImage.Index = 100;// + offSet * 5;
                    break;
                case MirClass.Wizard:
                    ClassImage.Index = 101;// + offSet * 5;
                    break;
                case MirClass.Taoist:
                    ClassImage.Index = 102;// + offSet * 5;
                    break;
                case MirClass.Assassin:
                    ClassImage.Index = 103;// + offSet * 5;
                    break;
                case MirClass.Archer:
                    ClassImage.Index = 104;// + offSet * 5;
                    break;
            }

            NameLabel.Text = Actor.RealRebirth > 0 ? string.Format("{0}  [{1}转]", Actor.Name, Actor.RealRebirth) : Actor.Name;
            GuildLabel.Text = Actor.GuildName + " " + Actor.GuildRankName;

            for (int i = 0; i < Magics.Length; i++)
            {
                if (i + StartIndex >= Actor.Magics.Count)
                {
                    Magics[i].Visible = false;
                    continue;
                }

                Magics[i].Visible = true;
                Magics[i].Update(Actor.Magics[i + StartIndex]);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && ExtraPanel != null && !ExtraPanel.IsDisposed)
                ExtraPanel.Dispose();
            ExtraPanel = null;
            if (disposing && BagPanel != null && !BagPanel.IsDisposed)
                BagPanel.Dispose();
            BagPanel = null;
            base.Dispose(disposing);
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

    }
}
