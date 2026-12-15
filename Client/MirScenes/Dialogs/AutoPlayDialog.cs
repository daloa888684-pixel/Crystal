using Client.MirControls;
using Client.MirGraphics;
using Client.MirSounds;

namespace Client.MirScenes.Dialogs
{
    /// <summary>
    /// 内挂设置窗口（默认 Home 键打开，End 键开始/停止挂机）。改动立即保存到 Data\UserData\AutoPlay.ini。
    /// </summary>
    public sealed class AutoPlayDialog : MirControl
    {
        private const int DialogWidth = 330, DialogHeight = 400;
        private static readonly Color PanelColour = Color.FromArgb(255, 24, 20, 16);
        private static readonly Color ButtonColour = Color.FromArgb(255, 60, 48, 32);
        private static readonly Color ActiveTabColour = Color.FromArgb(255, 120, 90, 40);
        private static readonly Color BorderGold = Color.FromArgb(255, 150, 120, 70);

        private readonly MirButton[] _tabButtons = new MirButton[3];
        private readonly MirControl[] _pages = new MirControl[3];
        private readonly List<Action> _refreshers = new List<Action>();

        private readonly MirLabel _ruleLabel, _stateLabel;
        private readonly MirButton _startButton;
        private int _row;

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

            new MirLabel
            {
                Parent = this,
                Text = "内挂设置",
                Location = new Point(10, 6),
                AutoSize = true,
                ForeColour = Color.Gold,
                NotControl = true
            };

            MirButton close = new MirButton
            {
                HoverIndex = 361,
                Index = 360,
                PressedIndex = 362,
                Library = Libraries.Prguse2,
                Location = new Point(DialogWidth - 26, 3),
                Parent = this,
                Sound = SoundList.ButtonA,
            };
            close.Click += (o, e) => Hide();

            string[] tabs = { "保护", "挂机", "技能" };
            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                _tabButtons[i] = MakeButton(this, tabs[i], new Point(10 + i * 72, 30), new Size(68, 22));
                _tabButtons[i].Click += (o, e) => SwitchTab(index);

                _pages[i] = new MirControl
                {
                    Parent = this,
                    Location = new Point(8, 58),
                    Size = new Size(DialogWidth - 16, DialogHeight - 130),
                    Visible = i == 0,
                    NotControl = false
                };
            }

            BuildProtectPage(_pages[0]);
            BuildHuntPage(_pages[1]);
            BuildSkillPage(_pages[2]);

            _ruleLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(10, DialogHeight - 68),
                Size = new Size(DialogWidth - 20, 18),
                ForeColour = Color.LightGray,
                NotControl = true
            };

            _stateLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(10, DialogHeight - 48),
                Size = new Size(180, 18),
                NotControl = true
            };

            _startButton = MakeButton(this, "开始挂机", new Point(DialogWidth - 120, DialogHeight - 50), new Size(108, 26));
            _startButton.Click += (o, e) => AutoPlay.Toggle();

            new MirLabel
            {
                Parent = this,
                Text = "Home 打开本窗口，End 开始/停止",
                Location = new Point(10, DialogHeight - 22),
                AutoSize = true,
                ForeColour = Color.DarkGray,
                NotControl = true
            };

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
            AddChoice(page, "  保护动作", new[] { "不处理", "随机传送", "回城" }, () => Cfg.LowHPAction, v => Cfg.LowHPAction = v);
            AddCheck(page, "药用完提示", () => Cfg.NoPotionWarn, v => Cfg.NoPotionWarn = v);
            AddCheck(page, "挂机时药用完回城", () => Cfg.NoPotionGoHome, v => Cfg.NoPotionGoHome = v);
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
            AddNote(page, "不打的怪、指定药名：在 AutoPlay.ini 里填");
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

        private void SwitchTab(int index)
        {
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i].Visible = i == index;
                _tabButtons[i].BackColour = i == index ? ActiveTabColour : ButtonColour;
            }
        }

        public void RefreshState()
        {
            if (IsDisposed) return;

            if (!AutoPlay.ServerAllowAttack)
            {
                _ruleLabel.Text = string.IsNullOrEmpty(AutoPlay.ServerMessage) ? "本地图禁止挂机" : AutoPlay.ServerMessage;
                _ruleLabel.ForeColour = Color.OrangeRed;
            }
            else
            {
                int radius = AutoPlay.EffectiveRadius;
                string text = $"本地图可以挂机，最大半径 {AutoPlay.ServerMaxRadius} 格";
                if (Cfg.Radius > AutoPlay.ServerMaxRadius) text += $"（你设了 {Cfg.Radius}，按 {radius} 算）";
                if (!AutoPlay.ServerAllowPotion) text += "，不能自动喝药";
                _ruleLabel.Text = text;
                _ruleLabel.ForeColour = AutoPlay.ServerAllowPotion ? Color.LightGray : Color.Orange;
            }

            _stateLabel.Text = AutoPlay.Hunting ? "状态：挂机中" : "状态：未挂机";
            _stateLabel.ForeColour = AutoPlay.Hunting ? Color.LimeGreen : Color.LightGray;
            _startButton.Text = AutoPlay.Hunting ? "停止挂机" : "开始挂机";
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
