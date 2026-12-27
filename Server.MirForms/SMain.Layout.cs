using System.Text;
using GameEnvironment = Server.MirEnvir.Envir;

namespace Server
{
    public partial class SMain
    {
        private static readonly Color LogBackground = Color.FromArgb(24, 34, 46);
        private static readonly Color TimestampColor = Color.FromArgb(160, 183, 208);

        private readonly ToolStripStatusLabel serviceStatus = new("已停止");
        private readonly ToolStripStatusLabel memoryStatus = new("内存 0 MiB");
        private readonly ToolStripStatusLabel uptimeStatus = new("运行 00:00:00");
        private readonly ToolStripStatusLabel gameClock = new("游戏时间");

        private void ApplyM2Layout()
        {
            SuspendLayout();

            Text = Globals.ProductDisplayName + " M2 服务端";
            ClientSize = new Size(984, 620);
            MinimumSize = new Size(880, 470);
            StartPosition = FormStartPosition.CenterScreen;

            tabPage1.Text = "运行日志";
            tabPage2.Text = "调试日志";
            tabPage3.Text = "聊天日志";
            tabPage4.Text = "在线角色";
            tabPage5.Text = "行会状态";
            MainTabs.TabPages.Add(CreateConnectionPage());
            AddClassifiedPage();
            MainTabs.Padding = new Point(15, 6);
            foreach (TabPage page in MainTabs.TabPages)
                page.Padding = new Padding(8);

            var workspace = new Panel
            {
                BackColor = Color.FromArgb(233, 239, 246),
                Dock = DockStyle.Fill,
                Padding = new Padding(12, 10, 12, 8)
            };
            workspace.Controls.Add(MainTabs);
            Controls.Add(workspace);
            Controls.SetChildIndex(workspace, 0);

            StyleLog(LogTextBox, Color.FromArgb(224, 234, 245));
            StyleLog(DebugLogTextBox, Color.FromArgb(246, 206, 128));
            StyleLog(ChatLogTextBox, Color.FromArgb(151, 224, 214));
            ArrangeAnnouncement();

            indexHeader.Text = "编号";
            nameHeader.Text = "姓名";
            levelHeader.Text = "等级";
            classHeader.Text = "职业";
            genderHeader.Text = "性别";
            mapHeader.Text = "所在地图";
            columnHeader1.Text = "编号";
            columnHeader2.Text = "行会名称";
            columnHeader3.Text = "会长";
            columnHeader4.Text = "成员";
            columnHeader5.Text = "等级";
            columnHeader6.Text = "金币";
            columnHeader7.Text = "行会领地租期";
            PlayersOnlineListView.Resize += (_, _) => AutoResize();

            ConfigureM2Menu();
            workspace.Controls.Add(CreateQuickEditBar());
            ConfigureM2StatusBar();
            ResumeLayout(true);
        }

        private void ArrangeAnnouncement()
        {
            groupBox1.Text = "全服公告";
            groupBox1.AutoSize = true;
            groupBox1.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            GlobalMessageButton.Text = "发送";
            GlobalMessageButton.AutoSize = true;
            GlobalMessageButton.MinimumSize = new Size(82, 0);
            GlobalMessageButton.Anchor = AnchorStyles.Right;
            GlobalMessageTextBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            GlobalMessageTextBox.TabIndex = 0;
            GlobalMessageButton.TabIndex = 1;

            var layout = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(4, 0, 4, 4)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var composer = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            composer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            composer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            composer.Controls.Add(GlobalMessageTextBox, 0, 0);
            composer.Controls.Add(GlobalMessageButton, 1, 0);
            layout.Controls.Add(CreateAnnouncementPresetRow(), 0, 0);
            layout.Controls.Add(composer, 0, 1);
            groupBox1.Controls.Add(layout);
            tabPage3.Controls.SetChildIndex(ChatLogTextBox, 0);
        }

        private readonly TabPage _classifiedPage = new("分类日志");
        private readonly TabControl _classified = new() { Dock = DockStyle.Fill };
        private readonly Dictionary<M2ConsoleOptions.Category, RichTextBox> _viewers = new();

        private void AddClassifiedPage()
        {
            void Tab(M2ConsoleOptions.Category category, string title, Color color)
            {
                var page = new TabPage(title);
                var viewer = new RichTextBox { ReadOnly = true, WordWrap = true, Name = "Log" + category };
                StyleLog(viewer, color);
                page.Controls.Add(viewer);
                _classified.TabPages.Add(page);
                _viewers.Add(category, viewer);
            }
            Tab(M2ConsoleOptions.Category.Gm, "GM 操作信息", Color.PaleGreen);
            Tab(M2ConsoleOptions.Category.Speed, "速度异常信息", Color.Khaki);
            Tab(M2ConsoleOptions.Category.Login, "非法登录信息", Color.LightSkyBlue);
            Tab(M2ConsoleOptions.Category.Error, "异常错误信息", Color.LightSalmon);
            _classifiedPage.Controls.Add(_classified);
            MainTabs.TabPages.Add(_classifiedPage);
        }

        private void UpdateClassifiedLog()
        {
            for (int i = 0; i < 100 && M2ConsoleOptions.Take(out var item); ++i)
            {
                var viewer = _viewers[item.Group];
                LogViewer.Trim(viewer, 50000, 15000);
                AppendLogLine(viewer, item.Message);
            }
        }

        private static void StyleLog(RichTextBox viewer, Color text)
        {
            viewer.Dock = DockStyle.Fill;
            viewer.BackColor = LogBackground;
            viewer.ForeColor = text;
            viewer.BorderStyle = BorderStyle.None;
            viewer.DetectUrls = false;
        }

        private static void AppendLogLine(RichTextBox viewer, string message)
        {
            if (string.IsNullOrEmpty(message))
                return;

            LogViewer.Trim(viewer, 300000, 100000);
            int end = message.StartsWith('[') ? message.IndexOf("]: ", StringComparison.Ordinal) : -1;
            if (end >= 0)
            {
                viewer.SelectionStart = viewer.TextLength;
                viewer.SelectionLength = 0;
                viewer.SelectionColor = TimestampColor;
                viewer.AppendText(message[..(end + 3)]);
                message = message[(end + 3)..];
            }

            viewer.SelectionStart = viewer.TextLength;
            viewer.SelectionLength = 0;
            viewer.SelectionColor = message.Contains("【存档报警】") || message.Contains("【名称报警】") ||
                message.StartsWith("【管理配置】", StringComparison.Ordinal)
                ? Color.Red : viewer.ForeColor;
            viewer.AppendText(message);
        }

        private void ConfigureM2Menu()
        {
            MainMenu.Items.Clear();
            controlToolStripMenuItem.DropDownItems.Clear();

            controlToolStripMenuItem.Text = "控制";
            startServerToolStripMenuItem.Text = "启动服务端";
            stopServerToolStripMenuItem.Text = "停止服务端";
            rebootServerToolStripMenuItem.Text = "重启服务端";
            closeServerToolStripMenuItem.Text = "退出服务端";
            var reload = new ToolStripMenuItem("重新加载");
            var reloadFunction = new ToolStripMenuItem("QFunction 功能脚本");
            reloadFunction.Click += (_, _) => Envir.ReloadConfiguration(GameEnvironment.ConfigurationReload.QFunction);
            reload.DropDownOpening += (_, _) => reloadFunction.Enabled = Envir.NetworkListening;
            var reloadLogin = new ToolStripMenuItem("QManage 登录脚本");
            reloadLogin.Click += (_, _) => Envir.ReloadConfiguration(GameEnvironment.ConfigurationReload.QManage);
            reload.DropDownOpening += (_, _) => reloadLogin.Enabled = Envir.NetworkListening;
            reload.DropDownItems.AddRange(new ToolStripItem[]
            {
                CreateDatabaseReloadMenu(), OptionsMenu("怪物说话设置", () => new M2MonsterSpeechForm()), MissingMenu("数据列表"),
                OptionsMenu("地图安全区", () => new M2ExtraSafeZonesForm()), MissingMenu("参数设置"), reloadLogin,
                reloadFunction, OptionsMenu("QMission 任务脚本", () => new M2QuestMissionForm()), OptionsMenu("Robot 机器人脚本", () => new M2RobotSchedulesForm()),
                MenuShortcut("所有 NPC", nPCsToolStripMenuItem), MissingMenu("地图事件触发"),
                MenuShortcut("怪物爆率", dropsToolStripMenuItem), MissingMenu("假人列表"),
                MissingMenu("沙巴克参数设置")
            });
            reload.DropDown.ShowItemToolTips = true;
            var clearLog = new ToolStripMenuItem("清空当前日志");
            clearLog.Click += (_, _) => CurrentLogView()?.Clear();
            MainTabs.SelectedIndexChanged += (_, _) => clearLog.Enabled = CurrentLogView() != null;
            clearLog.Enabled = CurrentLogView() != null;
            controlToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[]
            {
                clearLog, reload, MissingMenu("游戏网关"), MissingMenu("加载脱机人物"),
                new ToolStripSeparator(),
                startServerToolStripMenuItem, stopServerToolStripMenuItem, rebootServerToolStripMenuItem,
                toolStripSeparator1, closeServerToolStripMenuItem,
            });

            var view = new ToolStripMenuItem("查看");
            view.DropDownItems.AddRange(new ToolStripItem[]
            {
                ViewPage("在线人物", tabPage4), ViewPage("全局会话", connectionPage),
                MenuShortcut("等级属性", balanceToolStripMenuItem),
                MissingMenu("列表信息一"), MissingMenu("列表信息二"), MissingMenu("内核数据"),
                new ToolStripSeparator()
            });
            foreach (TabPage page in MainTabs.TabPages)
            {
                if (page != tabPage4 && page != connectionPage)
                    view.DropDownItems.Add(ViewPage(page.Text, page));
            }

            view.DropDownItems.Add(OptionsMenu("数据库与存档", () => new M2DatabaseStatusForm()));
            view.DropDownItems.Add(OptionsMenu("登录服务", () => new M2LoginStatusForm(() => accountsToolStripMenuItem1.PerformClick())));
            view.DropDownItems.Add(OptionsMenu("连接诊断", () => new M2GatewayDiagnosticsForm()));

            configToolStripMenuItem1.Text = "选项";
            serverToolStripMenuItem.Text = "基本设置";
            balanceToolStripMenuItem.Text = "物品装备与属性";
            systemToolStripMenuItem.Text = "功能设置";
            monsterTunerToolStripMenuItem.Text = "怪物调整";
            var optionMenus = configToolStripMenuItem1.DropDownItems;
            optionMenus.Clear();
            optionMenus.AddRange(new ToolStripItem[]
            {
                serverToolStripMenuItem,
                OptionsMenu("参数设置", () => new M2GroupedSettingsForm(M2GroupedSettingsForm.Section.Game)),
                balanceToolStripMenuItem, systemToolStripMenuItem,
                OptionsMenu("游戏命令", () => new M2GameCommandsForm()),
                monsterTunerToolStripMenuItem,
                OptionsMenu("性能参数", () => new M2GroupedSettingsForm(M2GroupedSettingsForm.Section.Performance)),
                OptionsMenu("客户端设置", () => new M2GroupedSettingsForm(M2GroupedSettingsForm.Section.Client)),
                new ToolStripSeparator(),
                OptionsMenu("BOSS 刷新与公告", () => new M2GroupedSettingsForm(M2GroupedSettingsForm.Section.Boss)),
                CreateDatabaseReloadMenu()
            });
            optionMenus.Add(new ToolStripMenuItem("爆率倍率与极品概率", null, (_, _) =>
            {
                using var form = new EquipmentQualityForm();
                form.ShowDialog(this);
            }));
            optionMenus.Add(new ToolStripMenuItem("地图参数", null, (_, _) =>
            {
                try
                {
                    using var form = new MapParameterForm();
                    form.ShowDialog(this);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
                {
                    MessageBox.Show(this, ex.Message, "地图参数", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }));

            dragonSystemToolStripMenuItem.Text = "神龙";
            miningToolStripMenuItem.Text = "采矿";
            fishingToolStripMenuItem.Text = "钓鱼";
            mailToolStripMenuItem.Text = "邮件";
            goodsToolStripMenuItem.Text = "商店转卖";
            refiningToolStripMenuItem.Text = "升级武器（精炼）";
            relationshipToolStripMenuItem.Text = "婚姻";
            mentorToolStripMenuItem.Text = "师徒";
            gemToolStripMenuItem.Text = "宝石";
            conquestToolStripMenuItem.Text = "攻城";
            respawnsToolStripMenuItem.Text = "刷怪计时";
            heroesToolStripMenuItem.Text = "英雄";
            systemToolStripMenuItem.DropDownItems.Remove(guildsToolStripMenuItem);
            systemToolStripMenuItem.DropDownItems.Insert(0, OptionsMenu("功能设置对照", () =>
                new M2FeatureCatalogForm(new Dictionary<string, Action>
                {
                    ["基本功能"] = () =>
                    {
                        using var form = new ConfigForm(ConfigForm.Section.Features);
                        form.ShowDialog(this);
                    },
                    ["师徒系统"] = mentorToolStripMenuItem.PerformClick,
                    ["技能魔法"] = magicInfoToolStripMenuItem.PerformClick,
                    ["升级武器"] = refiningToolStripMenuItem.PerformClick,
                    ["挖矿控制"] = miningToolStripMenuItem.PerformClick,
                })));
            systemToolStripMenuItem.DropDownItems.Add(OptionsMenu("副本设置",
                () => new M2GroupedSettingsForm(M2GroupedSettingsForm.Section.Dungeons)));
            systemToolStripMenuItem.DropDownItems.Add(new ToolStripMenuItem("自定义货币", null, (_, _) =>
            {
                using var form = new CurrencyConfigForm();
                form.ShowDialog(this);
            }));
            systemToolStripMenuItem.DropDownItems.Add(new ToolStripMenuItem("一键回收", null, (_, _) =>
            {
                using var form = new SystemInfoForm(SystemInfoForm.RecycleSettingsTab);
                form.ShowDialog(this);
            }));

            var manage = new ToolStripMenuItem("管理");
            accountToolStripMenuItem.Text = "账号与交易";
            accountsToolStripMenuItem1.Text = "账号管理";
            marketToolStripMenuItem.Text = "市场管理";
            namelistsToolStripMenuItem.Text = "名单管理";
            CharacterToolStripMenuItem.Text = "角色管理";
            guildsToolStripMenuItem.Text = "行会设置";
            databaseFormsToolStripMenuItem.Text = "数据库";
            mapInfoToolStripMenuItem.Text = "地图信息";
            itemInfoToolStripMenuItem.Text = "物品信息";
            monsterInfoToolStripMenuItem.Text = "怪物信息";
            itemNEWToolStripMenuItem.Text = "物品信息（新）";
            monsterExperimentalToolStripMenuItem.Text = "怪物信息（新）";
            nPCInfoToolStripMenuItem.Text = "NPC 信息";
            questInfoToolStripMenuItem.Text = "任务信息";
            magicInfoToolStripMenuItem.Text = "技能设置";
            gameshopToolStripMenuItem.Text = "游戏商城";
            recipeToolStripMenuItem.Text = "配方信息";
            var files = new ToolStripMenuItem("文件管理");
            files.DropDownItems.AddRange(new ToolStripItem[]
            {
                OptionsMenu("清除禁言列表", () => new M2ChatBanListForm()), MissingMenu("清除全局 G 变量"), MissingMenu("清除全局 A 变量")
            });
            files.DropDown.ShowItemToolTips = true;
            manage.DropDownItems.AddRange(new ToolStripItem[]
            {
                new ToolStripMenuItem("在线消息", null, (_, _) =>
                {
                    MainTabs.SelectedTab = tabPage3;
                    GlobalMessageTextBox.Focus();
                }),
                MissingMenu("功能插件"), MissingMenu("客户端插件"), MissingMenu("客户端模块白名单"),
                OptionsMenu("城堡管理", () => new M2CastleManagementForm()), files,
                OptionsMenu("全局变量", () => new M2GlobalVariablesForm()),
                new ToolStripSeparator(),
                accountToolStripMenuItem, CharacterToolStripMenuItem, guildsToolStripMenuItem,
                toolStripMenuItem1, databaseFormsToolStripMenuItem
            });

            var tools = new ToolStripMenuItem("工具");
            reloadToolStripMenuItem.Text = "重载";
            nPCsToolStripMenuItem.Text = "NPC";
            dropsToolStripMenuItem.Text = "爆率";
            lineMessageToolStripMenuItem.Text = "滚动公告";
            clearBlockedIPsToolStripMenuItem.Text = "清空封禁 IP";
            dropBuilderToolStripMenuItem.Text = "爆率编辑器";
            tools.DropDownItems.AddRange(new ToolStripItem[]
            {
                MissingMenu("交易 NPC 配置"), MenuShortcut("管理 NPC 配置", nPCInfoToolStripMenuItem),
                MissingMenu("任务 NPC 配置"), MenuShortcut("刷怪配置（地图）", mapInfoToolStripMenuItem),
                MissingMenu("地区查询"), new ToolStripSeparator(),
                reloadToolStripMenuItem, clearBlockedIPsToolStripMenuItem, dropBuilderToolStripMenuItem
            });

            var help = new ToolStripMenuItem("帮助");
            help.DropDownItems.Add(new ToolStripMenuItem("关于雄哥引擎", null, ShowAbout));

            ToolStripMenuItem[] menus =
            {
                controlToolStripMenuItem, view, configToolStripMenuItem1, manage, tools, MissingMenu("SDM2 功能插件"), help
            };
            foreach (ToolStripMenuItem menu in menus)
            {
                if (menu.HasDropDownItems)
                    menu.DropDown.ShowItemToolTips = true;
            }
            MainMenu.ShowItemToolTips = true;
            MainMenu.Items.AddRange(menus);
            MainMenuStrip = MainMenu;
        }

        private RichTextBox CurrentLogView() => MainTabs.SelectedTab switch
        {
            var page when page == tabPage1 => LogTextBox,
            var page when page == tabPage2 => DebugLogTextBox,
            var page when page == tabPage3 => ChatLogTextBox,
            var page when page == _classifiedPage => _classified.SelectedTab?.Controls.OfType<RichTextBox>().FirstOrDefault(),
            _ => null
        };

        private ToolStripMenuItem ViewPage(string caption, TabPage page) =>
            new(caption, null, (_, _) => MainTabs.SelectedTab = page);

        private static ToolStripMenuItem MenuShortcut(string caption, ToolStripMenuItem source) =>
            new(caption, null, (_, _) => source.PerformClick());

        private static ToolStripMenuItem MissingMenu(string caption) => new(caption)
        {
            Enabled = false,
            ToolTipText = "暂未实现",
            AccessibleDescription = "暂未实现"
        };

        private ToolStripMenuItem OptionsMenu(string caption, Func<Form> factory)
        {
            return new ToolStripMenuItem(caption, null, (_, _) =>
            {
                try
                {
                    using var form = factory();
                    form.ShowDialog(this);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
                {
                    MessageBox.Show(this, ex.Message, caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            });
        }

        private void ShowAbout(object sender, EventArgs e)
        {
            MessageBox.Show(this, Globals.ProductDisplayName + " 服务端\r\n" +
                "版本：" + Application.ProductVersion + "\r\n\r\n" +
                Globals.ProductBasedOn + "\r\n" +
                "服务端按 GPL v3 授权，客户端按 MIT 授权，详见程序目录里的 LICENSE 文件。\r\n" +
                "原作者和贡献者保留各自的版权。",
                "关于 " + Globals.ProductDisplayName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ConfigureM2StatusBar()
        {
            StatusBar.Padding = new Padding(8, 0, 13, 0);
            StatusBar.ShowItemToolTips = true;
            StatusBar.SizingGrip = true;
            StatusBar.Items.Insert(0, serviceStatus);
            StatusBar.Items.Add(memoryStatus);
            StatusBar.Items.Add(uptimeStatus);
            StatusBar.Items.Add(gameClock);

            PlayersLabel.Text = "在线 0";
            MonsterLabel.Text = "怪物 0";
            ConnectionsLabel.Text = "连接 0";
            BlockedIPsLabel.Text = "封禁 IP 0";
            CycleDelayLabel.Text = "主循环 0 毫秒";
            foreach (ToolStripStatusLabel label in StatusBar.Items)
            {
                label.BorderSides = ToolStripStatusLabelBorderSides.Right;
                label.Padding = new Padding(4, 0, 4, 0);
            }

            gameClock.BorderSides = ToolStripStatusLabelBorderSides.None;
        }

        // 只显示，不改任何换算。游戏时间在打开程序时对一次表，之后电脑时间再改它不跟。
        private void UpdateGameClock()
        {
            DateTime game = Envir.Now;
            var gap = DateTime.UtcNow - game;
            bool drifted = gap.Duration() > TimeSpan.FromMinutes(1);
            string script = MirEnvir.ScriptLang.UtcOffset is double hours ? $"UTC{hours:+0.##;-0.##;+0}" : "本机时区";
            gameClock.Text = $"游戏时间 {game:MM-dd HH:mm} UTC" + (drifted ? $" · 和电脑差 {Math.Round(gap.TotalMinutes)} 分钟" : "");
            gameClock.ForeColor = drifted ? Color.Red : SystemColors.ControlText;
            gameClock.ToolTipText = $"每日任务、攻城、寄售、租赁、限时物品：按游戏时间，UTC 0 点换天（北京 8 点）\r\n" +
                $"脚本里的 <$TIME()>：{script}\r\n每日限爆、城堡税：按本机时间 {DateTime.Now:MM-dd HH:mm}" +
                (drifted ? "\r\n和电脑时间对不上，重开 M2 会重新对表" : "");
        }

        private void UpdateM2Status()
        {
            bool running = Envir.Running;
            string alarm = MirEnvir.Envir.ConsoleSaveAlert;
            serviceStatus.Text = (running ? "运行中" : "已停止") + (alarm.Length > 0 ? " · 存档报警" : "");
            serviceStatus.ToolTipText = alarm;
            serviceStatus.ForeColor = alarm.Length > 0 ? Color.Red :
                running ? Color.FromArgb(33, 109, 88) : SystemColors.ControlText;

            PlayersLabel.Text = $"在线 {Envir.Players.Count}";
            MonsterLabel.Text = $"怪物 {Envir.MonsterCount}";
            ConnectionsLabel.Text = $"连接 {Envir.Connections.Count}";
            BlockedIPsLabel.Text = $"封禁 IP {GameEnvironment.IPBlocks.Count(x => x.Value > Envir.Now)}";
            memoryStatus.Text = $"内存 {Environment.WorkingSet / 1048576d:0} MiB";
            memoryStatus.ToolTipText = "当前服务端进程的工作集内存";
            TimeSpan elapsed = Envir.Stopwatch.Elapsed;
            uptimeStatus.Text = elapsed.Days > 0
                ? $"运行 {elapsed.Days} 天 {elapsed:hh\\:mm\\:ss}"
                : $"运行 {elapsed:hh\\:mm\\:ss}";

            UpdateGameClock();

            CycleDelayLabel.Text = $"主循环 {GameEnvironment.LastRunTime} 毫秒";
            var details = new StringBuilder($"主循环最近一轮处理对象 {GameEnvironment.LastCount}，实际执行 {GameEnvironment.LastRealCount}");
            if (Settings.Multithreaded && Envir.MobThreads != null)
            {
                for (int index = 0; index < Envir.MobThreads.Length; index++)
                {
                    var thread = Envir.MobThreads[index];
                    if (thread == null)
                        break;

                    details.Append($"\r\n怪物线程 {index + 1}：{thread.LastRunTime} 毫秒");
                }
            }

            CycleDelayLabel.ToolTipText = details.ToString();
        }
    }
}
