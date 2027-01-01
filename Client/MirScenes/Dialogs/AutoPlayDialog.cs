using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirSounds;

namespace Client.MirScenes.Dialogs
{
    /// <summary>
    /// 内挂设置窗口。按键提示取自玩家当前键位。改动立即保存到 Data\UserData\AutoPlay.ini。
    /// </summary>
    public sealed class AutoPlayDialog : MirControl
    {
        private const int DialogWidth = 340, DialogHeight = 440;
        private static readonly Color PanelColour = Color.FromArgb(255, 24, 20, 16);
        private static readonly Color ButtonColour = Color.FromArgb(255, 60, 48, 32);
        private static readonly Color ActiveTabColour = Color.FromArgb(255, 120, 90, 40);
        private static readonly Color BorderGold = Color.FromArgb(255, 150, 120, 70);

        private readonly MirButton[] TabButtons = new MirButton[4];
        private readonly MirControl[] Pages = new MirControl[4];
        private readonly List<Action> _refreshers = new List<Action>();

        private readonly MirLabel RuleLabel, StateLabel, TitleLabel;
        private readonly MirButton CloseButton;
        private readonly MirButton StartButton;
        private int _row, _activeTab;
        private readonly MirLabel ShortcutHint;
        private readonly MirControl[] Protect, Hunt, Skills;

        private static AutoPlayConfig Cfg => AutoPlay.Config;

        public AutoPlayDialog()
        {
            Size = new Size(DialogWidth, DialogHeight);
            BackColour = PanelColour;
            Border = true;
            BorderColour = BorderGold;
            DrawControlTexture = true;
            Opacity = 0.92F;
            Movable = true;
            Sort = true;
            Location = new Point(Settings.ScreenWidth - DialogWidth - 30, 120);

            TitleLabel = new MirLabel
            {
                Parent = this,
                Text = "内挂设置",
                Location = new Point(10, 6),
                AutoSize = true,
                ForeColour = Color.Gold,
                NotControl = true
            };

            CloseButton = new MirButton
            {
                HoverIndex = 361,
                Index = 360,
                PressedIndex = 362,
                Library = Libraries.Prguse2,
                Location = new Point(DialogWidth - 26, 3),
                Parent = this,
                Sound = SoundList.ButtonA,
            };
            CloseButton.Click += (o, e) => Hide();

            string[] tabs = { "保护", "挂机", "战法道", "弓刺" };
            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                TabButtons[i] = MakeButton(this, tabs[i], new Point(10 + i * 72, 30), new Size(68, 22));
                TabButtons[i].Click += (o, e) => SwitchTab(index);

                Pages[i] = new MirControl
                {
                    Parent = this,
                    Location = new Point(8, 58),
                    Size = new Size(DialogWidth - 16, DialogHeight - 130),
                    Visible = i == 0,
                    NotControl = false
                };
            }

            BuildProtectPage(Pages[0]);
            BuildHuntPage(Pages[1]);
            BuildSkillPage(Pages[2]);
            BuildSkillPage2(Pages[3]);

            RuleLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(10, DialogHeight - 68),
                Size = new Size(DialogWidth - 20, 18),
                ForeColour = Color.LightGray,
                NotControl = true
            };

            StateLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(10, DialogHeight - 48),
                Size = new Size(180, 18),
                NotControl = true
            };

            StartButton = MakeButton(this, "开始挂机", new Point(DialogWidth - 120, DialogHeight - 50), new Size(108, 26));
            StartButton.Click += (o, e) => AutoPlay.Toggle();

            ShortcutHint = new MirLabel
            {
                Parent = this,
                Location = new Point(10, DialogHeight - 22),
                AutoSize = true,
                ForeColour = Color.DarkGray,
                NotControl = true
            };
            VisibleChanged += (_, _) =>
            {
                if (!Visible) return;
                string windowKey = CMain.InputKeys.GetKey(KeybindOptions.AutoPlayWindow);
                string toggleKey = CMain.InputKeys.GetKey(KeybindOptions.AutoPlayToggle);
                ShortcutHint.Text = (windowKey.Length == 0 ? "打开未绑定" : windowKey + " 打开") +
                    "，" + (toggleKey.Length == 0 ? "启停未绑定" : toggleKey + " 启停");
            };

            Protect = Pages[0].Controls.ToArray();
            Hunt = Pages[1].Controls.ToArray();
            Skills = Pages[2].Controls.ToArray();
            CloseButton.SkinPanel = InterfacePanel.AutoPlay;
            for (int tab = 0; tab < 3; tab++) CommunityLayout.Mark(Pages[tab], InterfacePanel.AutoPlay);
            AutoPlay.StateChanged += RefreshState;
            SwitchTab(0);
        }

        #region 页面

        private void BuildProtectPage(MirControl page)
        {
            _row = 0;
            AddCheck(page, "不挂机时也保护（挂机时总是保护）", () => Cfg.Protect, v => Cfg.Protect = v);
            AddCheck(page, "自动喝红", () => Cfg.HPPot, v => Cfg.HPPot = v);
            AddNumber(page, "  血量低于 %", () => Cfg.HPPercent, v => Cfg.HPPercent = v, 5, 95, 5);
            AddCheck(page, "自动喝蓝", () => Cfg.MPPot, v => Cfg.MPPot = v);
            AddNumber(page, "  魔法低于 %", () => Cfg.MPPercent, v => Cfg.MPPercent = v, 5, 95, 5);
            AddNumber(page, "  喝药间隔（毫秒）", () => Cfg.PotInterval, v => Cfg.PotInterval = v, 300, 5000, 100);
            AddCheck(page, "特效药（太阳水类）", () => Cfg.SunPot, v => Cfg.SunPot = v);
            AddNumber(page, "  血量低于 %", () => Cfg.SunHPPercent, v => Cfg.SunHPPercent = v, 0, 95, 5);
            AddCheck(page, "低血保护", () => Cfg.LowHPProtect, v => Cfg.LowHPProtect = v);
            AddNumber(page, "  血量低于 %", () => Cfg.LowHPPercent, v => Cfg.LowHPPercent = v, 5, 90, 5);
            AddChoice(page, "  保护动作", new[] { "不处理", "随机传送", "回城", "小退" }, () => Cfg.LowHPAction, v => Cfg.LowHPAction = v);
            AddCheck(page, "药用完提示", () => Cfg.NoPotionWarn, v => Cfg.NoPotionWarn = v);
            AddCheck(page, "挂机时药用完回城", () => Cfg.NoPotionGoHome, v => Cfg.NoPotionGoHome = v);
            AddPotionName(page, "指定红药", Stat.HP, () => Cfg.HPPotName, v => Cfg.HPPotName = v);
            AddPotionName(page, "指定蓝药", Stat.MP, () => Cfg.MPPotName, v => Cfg.MPPotName = v);
        }

        private void BuildHuntPage(MirControl page)
        {
            _row = 0;
            AddNumber(page, "挂机半径（0 = 原地）", () => Cfg.Radius, v => Cfg.Radius = v, 0, 30, 1);
            AddNumber(page, "找怪距离", () => Cfg.SearchRange, v => Cfg.SearchRange = v, 2, 20, 1);
            AddCheck(page, "不抢别人的怪", () => Cfg.NoSteal, v => Cfg.NoSteal = v);
            AddCheck(page, "没怪时在范围内走动", () => Cfg.Roam, v => Cfg.Roam = v);
            AddNumber(page, "打死后等拾取（毫秒）", () => Cfg.PickupWait, v => Cfg.PickupWait = v, 0, 10000, 500);
            AddCheck(page, "走过去捡东西", () => Cfg.WalkToItems, v => Cfg.WalkToItems = v);
            AddIgnoreList(page);
            AddNote(page, "中途用鼠标操作会暂停 3 秒，然后以新位置继续");
        }

        private void BuildSkillPage(MirControl page)
        {
            _row = 0;
            AddCheck(page, "使用技能", () => Cfg.UseSkills, v => Cfg.UseSkills = v);
            AddNote(page, "战士");
            AddCheck(page, "  刺杀剑术", () => Cfg.WarThrusting, v => Cfg.WarThrusting = v);
            AddCheck(page, "  半月弯刀（身边 2 只以上）", () => Cfg.WarHalfMoon, v => Cfg.WarHalfMoon = v);
            AddCheck(page, "  烈火剑法 / 双龙斩", () => Cfg.WarFlaming, v => Cfg.WarFlaming = v);
            AddNote(page, "法师");
            AddCheck(page, "  主攻（雷电 > 灭天火 > 大火球 > 火球）", () => Cfg.WizMainSpell, v => Cfg.WizMainSpell = v);
            AddCheck(page, "  群怪放冰咆哮 / 爆裂火焰", () => Cfg.WizAoe, v => Cfg.WizAoe = v);
            AddNumber(page, "    几只以上放群攻", () => Cfg.AoeCount, v => Cfg.AoeCount = v, 2, 10, 1);
            AddCheck(page, "  魔法盾", () => Cfg.WizShield, v => Cfg.WizShield = v);
            AddNote(page, "道士");
            AddCheck(page, "  灵魂火符", () => Cfg.TaoSoulFire, v => Cfg.TaoSoulFire = v);
            AddCheck(page, "  施毒术", () => Cfg.TaoPoison, v => Cfg.TaoPoison = v);
            AddCheck(page, "  召唤（神兽 > 骷髅）", () => Cfg.TaoSummon, v => Cfg.TaoSummon = v);
            AddCheck(page, "  治愈术", () => Cfg.TaoHeal, v => Cfg.TaoHeal = v);
            AddCheck(page, "  幽灵盾 / 神圣战甲术", () => Cfg.TaoBuffs, v => Cfg.TaoBuffs = v);
        }

        private void BuildSkillPage2(MirControl page)
        {
            _row = 0;
            AddNote(page, "弓箭手（要装备弓）");
            AddCheck(page, "  主攻（直射箭 > 连珠箭）", () => Cfg.ArcMainShot, v => Cfg.ArcMainShot = v);
            AddCheck(page, "  凝神 + 元素箭 / 元素护盾", () => Cfg.ArcElemental, v => Cfg.ArcElemental = v);
            AddCheck(page, "  毒箭 / 残废箭（每只怪上一次）", () => Cfg.ArcSpecialShot, v => Cfg.ArcSpecialShot = v);
            AddCheck(page, "  群怪放烈焰箭 / 延迟爆炸", () => Cfg.ArcNapalm, v => Cfg.ArcNapalm = v);
            AddCheck(page, "  血低用吸血箭", () => Cfg.ArcVampire, v => Cfg.ArcVampire = v);
            AddNumber(page, "    血量低于 %", () => Cfg.ArcVampirePercent, v => Cfg.ArcVampirePercent = v, 10, 90, 5);
            AddCheck(page, "  召唤（蛇群 > 蟾蜍 > 吸血蜘蛛）", () => Cfg.ArcSummon, v => Cfg.ArcSummon = v);
            AddCheck(page, "  怪贴身时后跃步拉开", () => Cfg.ArcBackStep, v => Cfg.ArcBackStep = v);
            AddNote(page, "刺客");
            AddCheck(page, "  双刀术", () => Cfg.AssDoubleSlash, v => Cfg.AssDoubleSlash = v);
            AddCheck(page, "  迁移剑（主攻）", () => Cfg.AssHeavenly, v => Cfg.AssHeavenly = v);
            AddCheck(page, "  猛毒剑气（每只怪上毒）", () => Cfg.AssPoisonSword, v => Cfg.AssPoisonSword = v);
            AddCheck(page, "  群怪放猫舌兰（月华乱舞）", () => Cfg.AssAoe, v => Cfg.AssAoe = v);
            AddCheck(page, "  烈风击（怪多时推开）", () => Cfg.AssFireBurst, v => Cfg.AssFireBurst = v);
            AddCheck(page, "  体迅风 / 风身术", () => Cfg.AssBuffs, v => Cfg.AssBuffs = v);
            AddCheck(page, "  月影术（隐身靠近再出手）", () => Cfg.AssMoonLight, v => Cfg.AssMoonLight = v);
            AddNote(page, "群攻怪数和法师共用「几只以上放群攻」");
        }

        #endregion

        #region 控件

        private Point RowLocation()
        {
            Point p = new Point(4, 2 + _row * 18);
            _row++;
            return p;
        }

        private void AddNote(MirControl page, string text)
        {
            new MirLabel
            {
                Parent = page,
                Text = text,
                Location = RowLocation(),
                AutoSize = true,
                ForeColour = Color.Gold,
                NotControl = true
            };
        }

        private void AddCheck(MirControl page, string text, Func<bool> get, Action<bool> set)
        {
            MirCheckBox box = new MirCheckBox
            {
                Index = 2086,
                UnTickedIndex = 2086,
                TickedIndex = 2087,
                Library = Libraries.Prguse,
                Parent = page,
                Location = RowLocation().Add(new Point(0, 3)),
            };
            box.LabelText = text;
            box.Click += (o, e) =>
            {
                set(box.Checked);
                AutoPlay.SaveConfig();
            };
            _refreshers.Add(() => box.Checked = get());
        }

        private void AddNumber(MirControl page, string text, Func<int> get, Action<int> set, int min, int max, int step)
        {
            Point p = RowLocation();
            new MirLabel { Parent = page, Text = text, Location = p, AutoSize = true, NotControl = true };

            MirButton minus = MakeButton(page, "-", new Point(DialogWidth - 120, p.Y), new Size(18, 16));
            MirLabel value = new MirLabel
            {
                Parent = page,
                Location = new Point(DialogWidth - 100, p.Y),
                Size = new Size(48, 16),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.White,
                NotControl = true
            };
            MirButton plus = MakeButton(page, "+", new Point(DialogWidth - 50, p.Y), new Size(18, 16));

            void Change(int delta)
            {
                set(Math.Max(min, Math.Min(max, get() + delta)));
                value.Text = get().ToString();
                AutoPlay.SaveConfig();
                RefreshState();
            }

            minus.Click += (o, e) => Change(-step);
            plus.Click += (o, e) => Change(step);
            _refreshers.Add(() => value.Text = get().ToString());
        }

        private void AddChoice(MirControl page, string text, string[] options, Func<int> get, Action<int> set)
        {
            Point p = RowLocation();
            new MirLabel { Parent = page, Text = text, Location = p, AutoSize = true, NotControl = true };

            MirButton choice = MakeButton(page, string.Empty, new Point(DialogWidth - 120, p.Y), new Size(88, 16));
            choice.Click += (o, e) =>
            {
                set((get() + 1) % options.Length);
                choice.Text = options[get()];
                AutoPlay.SaveConfig();
            };
            _refreshers.Add(() => choice.Text = options[Math.Max(0, Math.Min(options.Length - 1, get()))]);
        }

        /// <summary>指定药名：显示当前值，「换」在背包里有的药之间切换（含自动），「输入」手动填。</summary>
        private void AddPotionName(MirControl page, string text, Stat stat, Func<string> get, Action<string> set)
        {
            Point p = RowLocation();
            new MirLabel { Parent = page, Text = text, Location = p, AutoSize = true, NotControl = true };

            MirLabel value = new MirLabel
            {
                Parent = page,
                Location = new Point(70, p.Y),
                Size = new Size(DialogWidth - 170, 16),
                ForeColour = Color.White,
                NotControl = true
            };

            MirButton cycle = MakeButton(page, "换", new Point(DialogWidth - 98, p.Y), new Size(36, 16));
            MirButton input = MakeButton(page, "输入", new Point(DialogWidth - 58, p.Y), new Size(36, 16));

            void Show() => value.Text = string.IsNullOrWhiteSpace(get()) ? "自动（先用小药）" : get();

            cycle.Click += (o, e) =>
            {
                List<string> names = new List<string> { string.Empty };
                names.AddRange(InventoryPotionNames(stat));
                int index = names.FindIndex(x => x == (get() ?? string.Empty));
                set(names[(index + 1) % names.Count]);
                AutoPlay.SaveConfig();
                Show();
            };

            input.Click += (o, e) => AskText($"{text}名字（和背包里显示的一样，留空 = 自动）", get(), 50, v =>
            {
                set(v.Trim());
                AutoPlay.SaveConfig();
                Show();
            });

            _refreshers.Add(Show);
        }

        /// <summary>不打的怪：显示数量和前几个，「加目标」把当前选中的怪加进去，「清空」，「输入」手动改。</summary>
        private void AddIgnoreList(MirControl page)
        {
            Point p = RowLocation();
            new MirLabel { Parent = page, Text = "不打的怪", Location = p, AutoSize = true, NotControl = true };
            MirLabel value = new MirLabel
            {
                Parent = page,
                Location = new Point(70, p.Y),
                Size = new Size(DialogWidth - 90, 16),
                ForeColour = Color.White,
                NotControl = true
            };

            Point b = RowLocation();
            MirButton add = MakeButton(page, "加目标", new Point(70, b.Y), new Size(60, 16));
            MirButton clear = MakeButton(page, "清空", new Point(136, b.Y), new Size(44, 16));
            MirButton input = MakeButton(page, "输入", new Point(186, b.Y), new Size(44, 16));

            void Show()
            {
                List<string> names = SplitNames(Cfg.IgnoreMonsters);
                if (names.Count == 0) { value.Text = "无"; return; }
                string text = string.Join("，", names.Take(3));
                if (names.Count > 3) text += $" 等 {names.Count} 种";
                value.Text = text;
            }

            add.Click += (o, e) =>
            {
                MapObject ob = MapObject.TargetObject ?? MapObject.MagicObject ?? MapObject.MouseObject;
                if (ob == null || ob.Race != ObjectType.Monster || string.IsNullOrWhiteSpace(ob.Name))
                {
                    GameScene.Scene.OutputMessage("先用鼠标点一下要跳过的怪，再按「加目标」");
                    return;
                }
                string name = ob.Name;
                int bracket = name.IndexOf('(');
                if (bracket > 0) name = name.Substring(0, bracket);
                List<string> names = SplitNames(Cfg.IgnoreMonsters);
                if (!names.Contains(name, StringComparer.OrdinalIgnoreCase)) names.Add(name);
                Cfg.IgnoreMonsters = string.Join(",", names);
                AutoPlay.SaveConfig();
                GameScene.Scene.OutputMessage($"挂机不打：{name}");
                Show();
            };

            clear.Click += (o, e) =>
            {
                Cfg.IgnoreMonsters = string.Empty;
                AutoPlay.SaveConfig();
                Show();
            };

            input.Click += (o, e) => AskText("不打的怪，多个用逗号隔开（例：鸡,鹿,稻草人）", Cfg.IgnoreMonsters, 300, v =>
            {
                Cfg.IgnoreMonsters = string.Join(",", SplitNames(v));
                AutoPlay.SaveConfig();
                Show();
            });

            _refreshers.Add(Show);
        }

        private static List<string> SplitNames(string text)
        {
            return (text ?? string.Empty).Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static IEnumerable<string> InventoryPotionNames(Stat stat)
        {
            UserObject user = GameScene.User;
            if (user == null) yield break;
            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; i < user.Inventory.Length; i++)
            {
                UserItem item = user.Inventory[i];
                if (item?.Info == null || item.Info.Type != ItemType.Potion || item.Info.Shape != 0) continue;
                if (item.Info.Stats[stat] <= 0) continue;
                string name = item.Info.FriendlyName;
                if (seen.Add(name)) yield return name;
            }
        }

        private static void AskText(string caption, string current, int maxLength, Action<string> done)
        {
            MirInputBox box = new MirInputBox(caption);
            box.InputTextBox.MaxLength = maxLength;
            box.InputTextBox.Text = current ?? string.Empty;
            box.OKButton.Click += (o, e) =>
            {
                if (!AutoPlay.Panel.LockSettings) done(box.InputTextBox.Text ?? string.Empty);
                box.Dispose();
            };
            box.Show();
        }

        private static MirButton MakeButton(MirControl parent, string text, Point location, Size size)
        {
            return new MirButton
            {
                Parent = parent,
                Location = location,
                Size = size,
                BackColour = ButtonColour,
                Border = true,
                BorderColour = BorderGold,
                DrawControlTexture = true,
                Text = text,
                CenterText = true,
                Sound = SoundList.ButtonA,
            };
        }

        #endregion

        protected internal override void DrawControl()
        {
            int style = AutoPlay.Panel.ClassicStyle ? 1 : 0;
            if (_activeTab >= 3 || InterfaceImages.Current?.TryDrawPanel(InterfacePanel.AutoPlay, this, style) != true)
                base.DrawControl();
        }

        private void ApplyLayout(bool keepOnScreen = false)
        {
            if (_activeTab < 3)
            {
                int state = _activeTab + (AutoPlay.Panel.ClassicStyle ? 3 : 0);
                keepOnScreen |= LayoutStore.Apply(this, nameof(AutoPlayDialog), CommunityLayouts.States(nameof(AutoPlayDialog))[state], 0) > 0;
            }
            if (keepOnScreen)
                Location = new Point(Math.Clamp(Location.X, 0, Math.Max(0, Settings.ScreenWidth - Size.Width)),
                    Math.Clamp(Location.Y, 0, Math.Max(0, Settings.ScreenHeight - Size.Height)));
        }

        private void SwitchTab(int index)
        {
            LayoutStore.Restore(this);
            _activeTab = index;
            for (int i = 0; i < Pages.Length; i++)
            {
                Pages[i].Visible = i == index;
                TabButtons[i].BackColour = i == index ? ActiveTabColour : ButtonColour;
            }
            ApplyLayout();
        }

        internal void RequestWindow(ServerPackets.AutoPlayWindowRequest request)
        {
            if (request == ServerPackets.AutoPlayWindowRequest.Start) // 脚本 STARTAUTOPLAYGAME（claude/gom-cmd5-life）
            {
                if (!AutoPlay.Hunting) AutoPlay.Start();
                return;
            }
            if (IsDisposed || !AutoPlay.Panel.AllowWindow) return;
            switch (request)
            {
                case ServerPackets.AutoPlayWindowRequest.Show:
                    Show();
                    break;
                case ServerPackets.AutoPlayWindowRequest.Hide:
                    Hide();
                    break;
                case ServerPackets.AutoPlayWindowRequest.Hunt:
                    SwitchTab(1);
                    Show();
                    break;
            }
        }

        private void ApplyPanel()
        {
            LayoutStore.Restore(this);
            var rules = AutoPlay.Panel;
            bool classic = rules.ClassicStyle;
            TitleLabel.Text = (classic ? "内挂设置 · 侧栏" : "内挂设置") + (rules.LockSettings ? "（只读）" : "");
            for (int i = 0; i < Pages.Length; ++i)
            {
                Pages[i].Enabled = !rules.LockSettings;
                TabButtons[i].Location = classic ? new Point(8, 44 + i * 32) : new Point(10 + i * 72, 30);
                Pages[i].Location = classic ? new Point(86, 42) : new Point(8, 58);
            }
            int width = classic ? DialogWidth + 78 : DialogWidth;
            Size = new Size(width, DialogHeight);
            BackColour = classic ? Color.FromArgb(255, 20, 36, 44) : PanelColour;
            CloseButton.Location = new Point(width - 26, 3);
            StartButton.Location = new Point(width - 120, DialogHeight - 50);
            RuleLabel.Size = new Size(width - 20, 18);
            ApplyLayout(keepOnScreen: true);
        }

        public void RefreshState()
        {
            if (IsDisposed) return;
            ApplyPanel();

            if (!AutoPlay.ServerAllowAttack)
            {
                RuleLabel.Text = string.IsNullOrEmpty(AutoPlay.ServerMessage) ? "本地图禁止挂机" : AutoPlay.ServerMessage;
                RuleLabel.ForeColour = Color.OrangeRed;
            }
            else
            {
                int radius = AutoPlay.EffectiveRadius;
                string text = $"本地图可以挂机，最大半径 {AutoPlay.ServerMaxRadius} 格";
                if (Cfg.Radius > AutoPlay.ServerMaxRadius) text += $"（你设了 {Cfg.Radius}，按 {radius} 算）";
                if (!AutoPlay.ServerAllowPotion) text += "，不能自动喝药";
                RuleLabel.Text = text;
                RuleLabel.ForeColour = AutoPlay.ServerAllowPotion ? Color.LightGray : Color.Orange;
            }

            StateLabel.Text = AutoPlay.Hunting ? "状态：挂机中" : "状态：未挂机";
            StateLabel.ForeColour = AutoPlay.Hunting ? Color.LimeGreen : Color.LightGray;
            StartButton.Text = AutoPlay.Hunting ? "停止挂机" : "开始挂机";
        }

        public override void Show()
        {
            if (Visible) return;
            AutoPlay.EnsureLoaded();
            foreach (Action refresh in _refreshers) refresh();
            RefreshState();
            Visible = true;
        }

        public override void Hide()
        {
            if (!Visible) return;
            Visible = false;
        }

        protected override void Dispose(bool disposing)
        {
            AutoPlay.StateChanged -= RefreshState;
            base.Dispose(disposing);
        }
    }
}
