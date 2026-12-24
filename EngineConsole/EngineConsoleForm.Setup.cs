using Server;

namespace EngineConsole;

internal sealed partial class EngineConsoleForm
{
    private void BuildConfiguration()
    {
        var steps = new TabControl { Name = "ConfigurationSteps", Dock = DockStyle.Fill, Multiline = true };
        Page("配置向导").Controls.Add(steps);

        AddStep("基本设置",
            SetupSection("部署与游戏连接", 1,
                new TextBox { ReadOnly = true, Text = root, AccessibleName = "服务端目录" },
                SetupButton("网络连接", ConfigForm.SetupPage.Network),
                SetupButton("登录与权限", ConfigForm.SetupPage.Permissions)),
            BuildAutomaticStartSection(),
            MissingSection("其他部署选项", "Access 数据库路径", "使用 Access 数据库", "游戏服务器名称",
                "双 IP 一区模式", "动态 IP 模式"));

        AddGatewayStep("登录网关", "登录网关端口", "启动登录网关", "启动成功后最小化");
        AddGatewayStep("角色网关", "角色网关一端口", "角色网关二端口", "启动角色网关一", "启动角色网关二", "启动成功后最小化");
        AddStep("游戏网关",
            SetupSection("游戏连接", 1, SetupButton("游戏端口与连接限制", ConfigForm.SetupPage.Network)),
            MissingSection("独立游戏网关", "窗口坐标 X", "窗口坐标 Y", "网关数量", "启动成功后最小化", "使用多线程网关"),
            MissingSection("其他网关端口", Enumerable.Range(2, 15).Select(i => $"第 {i} 网关端口").ToArray()));
        AddGatewayStep("登录服务器", "连接端口", "通讯端口", "启动登录服务器", "启动成功后最小化");
        AddGatewayStep("数据库服务器", "连接端口", "通讯端口", "启动数据库服务器", "启动成功后最小化");
        AddGatewayStep("日志服务器", "网络端口", "启动日志服务器", "启动成功后最小化", "传输协议");
        AddStep("主服务器",
            SetupSection("服务端设置", 2, SetupButton("版本校验", ConfigForm.SetupPage.Version),
                SetupButton("服务维护", ConfigForm.SetupPage.Maintenance),
                SetupButton("测试服新人设置", ConfigForm.SetupPage.Permissions)),
            MissingSection("独立进程设置", "窗口坐标 X", "窗口坐标 Y", "连接端口",
                "通讯端口", "启动成功后最小化"));
        AddStep("保存配置",
            SetupSection("现有设置窗口", 1, new Label
            {
                Text = "保存后，标有「需重启」的项目在下次启动服务端时应用。",
                TextAlign = ContentAlignment.MiddleLeft
            }),
            MissingSection("配置生成", "生成独立服务配置"));

        void AddGatewayStep(string name, params string[] settings) =>
            AddStep(name, MissingSection("窗口位置", "窗口坐标 X", "窗口坐标 Y"), MissingSection(name + "设置", settings));

        void AddStep(string name, params GroupBox[] groups)
        {
            var step = new TabPage(name) { BackColor = Surface, Padding = new Padding(8) };
            var viewport = new Panel { Name = "WizardViewport", Dock = DockStyle.Fill, AutoScroll = true };
            var stack = new TableLayoutPanel
            {
                Name = "WizardSections", Dock = DockStyle.Top, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, RowCount = groups.Length
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int row = 0; row < groups.Length; row++)
            {
                stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                stack.Controls.Add(groups[row], 0, row);
            }

            viewport.Controls.Add(stack);
            step.Controls.Add(viewport);
            steps.TabPages.Add(step);
        }
    }

    private Button SetupButton(string caption, ConfigForm.SetupPage target)
    {
        var open = Button(caption, async () => await OfflineOperation(() =>
        {
            using var form = new ConfigForm(target);
            form.ShowDialog(this);
            return Task.CompletedTask;
        }, allowRunning: true));
        open.Name = "Setup" + target;
        open.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        setupButtons.Add(open);
        return open;
    }

    private GroupBox MissingSection(string title, params string[] fields) =>
        SetupSection(title, 3, fields.Select(UnavailableData).ToArray());

    private static GroupBox SetupSection(string title, int columns, params Control[] fields)
    {
        int rows = (fields.Length + columns - 1) / columns;
        var section = new GroupBox
        {
            Text = title, Padding = new Padding(10, 4, 10, 6), Margin = new Padding(2, 2, 4, 8),
            ForeColor = Accent, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        var grid = new TableLayoutPanel
        {
            Name = "WizardFields", Dock = DockStyle.Fill, ColumnCount = columns, RowCount = rows,
            ForeColor = SystemColors.ControlText, GrowStyle = TableLayoutPanelGrowStyle.FixedSize
        };
        for (int column = 0; column < columns; column++)
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
        for (int row = 0; row < rows; row++)
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute));
        for (int i = 0; i < fields.Length; i++)
        {
            var field = fields[i];
            if (field is Button)
                field.Anchor = AnchorStyles.Left;
            else
                field.Dock = DockStyle.Fill;
            grid.Controls.Add(field, i % columns, i / columns);
        }
        section.Controls.Add(grid);

        // An explicit row budget avoids nested AutoSize panels negotiating a clipped height.
        void MeasureRows()
        {
            int spacing = section.LogicalToDeviceUnits(12);
            int rowHeight = section.Font.Height + spacing;
            foreach (Button button in fields.OfType<Button>())
                rowHeight = Math.Max(rowHeight, button.GetPreferredSize(Size.Empty).Height + button.Margin.Vertical);
            foreach (RowStyle style in grid.RowStyles)
                style.Height = rowHeight;
            section.Height = rows * rowHeight + section.Font.Height + section.Padding.Vertical + spacing;
        }

        section.FontChanged += (_, _) => MeasureRows();
        section.DpiChangedAfterParent += (_, _) => MeasureRows();
        section.HandleCreated += (_, _) => MeasureRows();
        MeasureRows();
        return section;
    }
}

