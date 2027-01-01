namespace Server
{
    public partial class ConfigForm
    {
        internal enum Section { Basic, Game, Client, Features }

        private readonly TextBox _m2HintBackground = new()
        {
            Name = "M2HintBackground", MaxLength = 7, PlaceholderText = "留空使用原色"
        };
        private readonly CheckBox _createWarrior = new() { AutoSize = true, Name = "AllowWarriorCheckBox", Text = "允许创建战士" };
        private readonly CheckBox _createWizard = new() { AutoSize = true, Name = "AllowWizardCheckBox", Text = "允许创建法师" };
        private readonly CheckBox _createTaoist = new() { AutoSize = true, Name = "AllowTaoistCheckBox", Text = "允许创建道士" };
        private readonly CheckBox _showCombatPower = new() { AutoSize = true, Name = "ShowCombatPower", Text = "显示战斗力" };
        private readonly NumericUpDown _extraEquipButtonX = new() { Name = "ExtraEquipButtonX", Maximum = ServerPackets.ClientDisplayOptions.MaximumCoordinate };
        private readonly NumericUpDown _extraEquipButtonY = new() { Name = "ExtraEquipButtonY", Maximum = ServerPackets.ClientDisplayOptions.MaximumCoordinate };
        private readonly NumericUpDown _testStartLevel = new() { Name = "TestStartLevel", Minimum = 1, Maximum = ushort.MaxValue };
        private readonly NumericUpDown _testStartGold = new() { Name = "TestStartGold", Maximum = uint.MaxValue };
        private readonly NumericUpDown _testMaxConnections = new() { Name = "TestMaxConnections", Maximum = ushort.MaxValue };

        private readonly CheckBox _globalFastRun = new()
        {
            AutoSize = true,
            Name = "GlobalFastRunCheckBox",
            Text = "全局免助跑",
        };

        private readonly BagLayoutPicker _inventoryLayout = new() { Name = "InventoryLayout" };
        private readonly InterfaceSetPicker _interfaceSet = new();
        private readonly CheckBox _playerInventoryLayout = new()
        {
            AutoSize = true, Name = "PlayerInventoryLayout", Text = BagLayoutPicker.PlayerChoiceCaption
        };

        private void ArrangeM2Settings(Section section)
        {
            SuspendLayout();
            Text = "基本设置";

            tabPage2.Text = "网络设置";
            tabPage1.Text = "版本校验";
            tabPage3.Text = "游戏设置";
            tabPage6.Text = "游戏倍率";
            tabPage5.Text = "游戏功能";
            _testStartLevel.Value = Settings.TestStartLevel;
            _testStartGold.Value = Settings.TestStartGold;
            _testMaxConnections.Value = Settings.TestMaxConnections;
            var clientPage = new TabPage("客户端设置") { Name = "ClientSettingsPage" };
            var maintenancePage = new TabPage("服务维护") { Name = "MaintenanceSettingsPage" };
            var consolePage = new TabPage("操作界面") { Name = "ConsoleAppearancePage" };
            components ??= new System.ComponentModel.Container();
            var unavailable = new ToolTip(components) { ShowAlways = true };
            M2HintTheme.Apply(unavailable);

            configTabs.TabPages.Clear();
            configTabs.TabPages.AddRange(new[]
            {
                tabPage2, tabPage3, CreateDeploymentPathsPage(unavailable), consolePage,
                tabPage1, maintenancePage, tabPage6, tabPage5, clientPage,
            });

            StartHTTPCheckBox.Text = "启用 HTTP 服务（需重启）";
            VersionCheckBox.Text = "启用客户端版本校验";
            VPathBrowseButton.Text = "浏览客户端文件";
            AccountCheckBox.Text = "允许注册新账号";
            PasswordCheckBox.Text = "允许修改密码";
            LoginCheckBox.Text = "允许账号登录";
            StartGameCheckBox.Text = "允许进入游戏";
            NCharacterCheckBox.Text = "允许创建角色";
            DCharacterCheckBox.Text = "允许删除角色";
            AllowAssassinCheckBox.Text = "允许创建刺客";
            AllowArcherCheckBox.Text = "允许创建弓手";
            WarehousePasswordCheckBox.Text = "仓库需要密码";
            ObserveCheckBox.Text = "允许观察模式";
            SafeZoneBorderCheckBox.Text = "显示安全区边界（已有地图需重启）";
            SafeZoneHealingCheckBox.Text = "安全区自动恢复";
            gameMasterEffect_CheckBox.Text = "显示管理员效果";
            RemoveSinDrops.Text = "移除刺客职业爆率";
            RemoveArcDrops.Text = "移除弓手职业爆率";
            ReaddSinDrops.Text = "恢复刺客职业爆率";
            ReaddArcDrops.Text = "恢复弓手职业爆率";

            RelogDelayTextBox.Enabled = false;

            // The online limit belongs to the game page. Detach it before rebuilding the network page.
            MaxUserTextBox.Parent.Controls.Remove(MaxUserTextBox);

            M2OptionLayout.ArrangePage(maintenancePage,
                new Control[]
                {
                    M2OptionLayout.Group("数据保存", ("存档周期（分钟）", SaveDelayTextBox)),
                    M2OptionLayout.Group("公告轮播", ("滚动间隔（分钟，0 是关掉）", lineMessageTimeTextBox), (null, CreateLineNoticeButton())),
                    M2OptionLayout.Group("启动时读取",
                        ("数据库文件（需重启）", new TextBox { Name = "DatabaseRuntimePath", Text = MirEnvir.Envir.DatabasePath, ReadOnly = true }),
                        ("地图文件目录（需重启）", new TextBox { Name = "MapRuntimePath", Text = Settings.MapPath, ReadOnly = true }))
                });

            M2OptionLayout.ArrangePage(tabPage2,
                new Control[]
                {
                    M2OptionLayout.Group("网络接口", ("绑定地址（需重启）", IPAddressTextBox), ("游戏端口（需重启）", PortTextBox)),
                    M2OptionLayout.Group("连接限制",
                        ("超时（毫秒）", TimeOutTextBox), ("每 IP 连接上限", maxConnectionsPerIP),
                        ("重登预留（暂未实现）", RelogDelayTextBox))
                },
                new Control[]
                {
                    ServiceReferenceGroup(unavailable, "数据库服务器"),
                    ServiceReferenceGroup(unavailable, "登录服务器")
                },
                new Control[]
                {
                    ServiceReferenceGroup(unavailable, "日志服务器"),
                    ServiceReferenceGroup(unavailable, "游戏主服务器")
                },
                new Control[]
                {
                    M2OptionLayout.Group("HTTP 服务", (null, StartHTTPCheckBox),
                        ("监听地址（需重启）", HTTPIPAddressTextBox), ("可信 IP 地址", HTTPTrustedIPAddressTextBox))
                });

            M2OptionLayout.ArrangePage(tabPage1,
                new Control[]
                {
                    M2OptionLayout.Group("版本校验", (null, VersionCheckBox),
                        ("校验文件路径", VPathTextBox), (null, VPathBrowseButton))
                },
                new Control[]
                {
                    M2OptionLayout.Group("版本信息", ("服务端版本", ServerVersionLabel), ("数据库版本", DBVersionLabel))
                });

            M2OptionLayout.ArrangePage(tabPage3,
                new Control[]
                {
                    M2OptionLayout.Group("基本参数",
                        ("游戏名称（语言文件）", ReadOnlyValue(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GameName))),
                        ("服务器号", Unavailable(unavailable, "服务器号")),
                        ("服务器数", Unavailable(unavailable, "服务器数")),
                        (null, Unavailable(unavailable, "免费模式", checkBox: true))),
                    M2OptionLayout.Group("人数与测试",
                        ("最大在线人数", MaxUserTextBox),
                        ("测试模式（配置文件）", ReadOnlyValue(Settings.TestServer ? "开启" : "关闭")),
                        ("测试服新角色等级", _testStartLevel),
                        ("测试服新角色金币", _testStartGold),
                        ("测试服连接上限（0 沿用普通上限）", _testMaxConnections))
                },
                new Control[]
                {
                    M2OptionLayout.Group("游戏数据源", ("数据库名", Unavailable(unavailable, "数据库名"))),
                    M2OptionLayout.Group("MDB 数据库设置",
                        (null, Unavailable(unavailable, "启用 MDB 数据库", checkBox: true)),
                        ("MDB 数据库路径", Unavailable(unavailable, "MDB 数据库路径")))
                },
                new Control[]
                {
                    M2OptionLayout.Group("账号与进服", (null, AccountCheckBox), (null, PasswordCheckBox),
                        (null, LoginCheckBox), (null, StartGameCheckBox)),
                    M2OptionLayout.Group("角色创建与删除", (null, NCharacterCheckBox), (null, DCharacterCheckBox),
                        (null, _createWarrior), (null, _createWizard), (null, _createTaoist),
                        (null, AllowAssassinCheckBox), (null, AllowArcherCheckBox))
                },
                new Control[]
                {
                    M2OptionLayout.Group("账号保护与观战", (null, WarehousePasswordCheckBox), (null, ObserveCheckBox)),
                    M2OptionLayout.Group("安全区", (null, SafeZoneBorderCheckBox), (null, SafeZoneHealingCheckBox))
                });

            _m2HintBackground.Text = Settings.M2HintBackground;
            unavailable.SetToolTip(_m2HintBackground, "填写 #RRGGBB，例如 #285477。保存后重开窗口查看，留空使用原色。");
            M2OptionLayout.ArrangePage(consolePage,
                [M2OptionLayout.Group("弹出说明颜色（默认值待调）",
                    ("弹出说明文本框颜色", _m2HintBackground))]);

            M2OptionLayout.ArrangePage(tabPage6,
                new Control[]
                {
                    M2OptionLayout.Group("全局倍率", ("经验倍率", expRateInput), ("爆率倍率", dropRateInput)),
                    M2OptionLayout.Group("休息经验", ("恢复周期（分钟）", tbRestedPeriod),
                        ("加成时长（分钟）", tbRestedBuffLength), ("经验加成（%）", tbRestedExpBonus),
                        ("累计时长上限倍数", tbMaxRestedBonus))
                });

            // Move client controls before disposing the old game-features containers.
            M2OptionLayout.ArrangePage(clientPage,
                new Control[]
                {
                    M2OptionLayout.Group("界面显示", ("最大分辨率（重新进游戏）", Resolution_textbox),
                        (null, gameMasterEffect_CheckBox)),
                    M2OptionLayout.Group("人物面板", (null, _showCombatPower), ("扩展装备按钮 X", _extraEquipButtonX),
                        ("扩展装备按钮 Y", _extraEquipButtonY),
                        (null, new Label { Text = "保存后在线更新。", AutoSize = true }))
                },
                new Control[]
                {
                    M2OptionLayout.Group("背包 · 显示方式（保存后在线更新）", (null, _inventoryLayout), (null, _playerInventoryLayout)),
                    _interfaceSet.Group()
                });

            M2OptionLayout.ArrangePage(tabPage5,
                new Control[]
                {
                    M2OptionLayout.Group("职业爆率维护", (null, RemoveSinDrops), (null, ReaddSinDrops),
                        (null, RemoveArcDrops), (null, ReaddArcDrops))
                },
                new Control[]
                {
                    M2OptionLayout.Group("移动", (null, _globalFastRun),
                        (null, new Label { AutoSize = true, Text = "保存后重新进入游戏生效。" }))
                });

            SaveButton.Text = "保存并关闭";
            M2OptionLayout.AddFooter(this, configTabs, SaveButton, "运行参数保存后生效。标有「需重启」的项目在下次启动时应用。");
            var heading = new Label
            {
                Text = "雄哥引擎  /  基本设置",
                Dock = DockStyle.Top,
                Height = 36,
                Padding = new Padding(12, 0, 0, 0),
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.White,
                BackColor = Color.FromArgb(36, 62, 82)
            };
            Controls.Add(heading);
            M2OptionLayout.ArrangeWindow(this, configTabs, new Size(890, 710), new Size(750, 500));

            configTabs.SelectedTab = section switch
            {
                Section.Game => tabPage6,
                Section.Client => clientPage,
                Section.Features => tabPage5,
                _ => tabPage2
            };
            ResumeLayout(true);
        }

        private static TextBox ReadOnlyValue(string value) => new() { Text = value, ReadOnly = true };

        private static GroupBox ServiceReferenceGroup(ToolTip toolTip, string service) =>
            M2OptionLayout.Group(service,
                ("服务器端口", Unavailable(toolTip, service + "端口")),
                ("服务器地址", Unavailable(toolTip, service + "地址")));

        private static Control Unavailable(ToolTip toolTip, string caption, bool checkBox = false)
        {
            const string hint = "暂未实现";
            Control display = checkBox
                ? new CheckBox { Text = caption }
                : new TextBox { Text = hint };
            display.Dock = DockStyle.Fill;
            display.Enabled = false;
            display.TabStop = false;

            var host = new Panel
            {
                AccessibleName = caption,
                AccessibleDescription = hint,
                Height = 26,
                Padding = new Padding(1),
                TabStop = false
            };
            host.Controls.Add(display);
            toolTip.SetToolTip(host, hint);
            return host;
        }
    }
}
