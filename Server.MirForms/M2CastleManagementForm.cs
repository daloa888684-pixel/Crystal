using Server.MirEnvir;

namespace Server;

internal sealed class M2CastleManagementForm : Form
{
    private readonly ComboBox castles = new()
    {
        Name = "CastleRuntimeSelection", Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
        DisplayMember = nameof(CastleOverview.Name)
    };
    private readonly Label ownership = Value("CastleRuntimeOwner");
    private readonly Label treasury = Value("CastleRuntimeTreasury");
    private readonly Label tax = Value("CastleRuntimeTax");
    private readonly Label war = Value("CastleRuntimeWar");
    private readonly Label time = Value("CastleRuntimeWarEnd");
    private readonly Label status = Value("CastleRuntimeStatus");
    private readonly Label income = Value("CastleRuntimeIncome");
    private readonly Label energy = Value("CastleRuntimeEnergy");
    private readonly CheckBox useLevel = new() { AutoSize = true, Name = "CastleUseLevel", Text = "启用城堡等级" };
    private readonly NumericUpDown level = new() { Name = "CastleLevel", Maximum = ushort.MaxValue };
    private readonly Button saveLevel = new() { Name = "CastleSaveLevel", AutoSize = true, Text = "保存本城等级" };
    private CastleLevel previousLevel;
    private readonly Button refresh = new() { Text = "刷新", Name = "CastleRuntimeRefresh", AutoSize = true };
    private readonly ListView guards = new()
    {
        Name = "CastleDefenseTable", Dock = DockStyle.Fill, View = View.Details,
        FullRowSelect = true, GridLines = true
    };

    public M2CastleManagementForm()
    {
        Text = "城堡管理";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(810, 460);
        MinimumSize = new Size(675, 380);
        MinimizeBox = false;
        var referenceTips = new ToolTip { ShowAlways = true };
        Disposed += (_, _) => referenceTips.Dispose();

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 3
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var selector = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Dock = DockStyle.Fill };
        selector.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        selector.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        selector.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        selector.Controls.Add(new Label { Text = "城堡", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        selector.Controls.Add(castles, 1, 0);
        selector.Controls.Add(refresh, 2, 0);
        layout.Controls.Add(selector, 0, 0);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        var overview = new TabPage("运行概况");
        M2OptionLayout.ArrangePage(overview,
            [M2OptionLayout.Group("城堡运行数据", ("所属行会", ownership), ("金库余额", treasury), ("商人税率", tax),
                ("攻城状态", war), ("预计结束", time)),
             M2OptionLayout.Group("其他城堡数据（默认值待调）", ("当日收入", income), ("维修能源", energy),
                 (null, useLevel), ("城堡等级", level), (null, saveLevel))]);
        tabs.TabPages.Add(overview);

        var defense = new TabPage("城防状态") { Padding = new Padding(8) };
        foreach (var (title, width) in new[] { ("类别", 84), ("名称", 170), ("坐标", 106), ("生命值", 104), ("状态", 100) })
            guards.Columns.Add(title, width);
        defense.Controls.Add(guards);
        tabs.TabPages.Add(defense);

        var configuration = new Button { Text = "攻城配置", Name = "CastleRuntimeSettings", AutoSize = true };
        configuration.Click += (_, _) =>
        {
            using var editor = new ConquestInfoForm();
            editor.ShowDialog(this);
        };

        var settings = new TabPage("设置");
        M2OptionLayout.ArrangePage(settings,
            [M2OptionLayout.Group("城堡名称、地图与攻城规则", (null, configuration)),
             M2OptionLayout.UnavailableGroup(referenceTips, "专用地图与坐标", "城堡回城地图", "城堡回城 X 坐标",
                 "城堡回城 Y 坐标", "独立密道地图")]);
        tabs.TabPages.Add(settings);

        var request = new TabPage("攻城申请");
        M2OptionLayout.ArrangePage(request,
            [M2OptionLayout.Group("申请入口", (null, new Label { Text = "行会通过原有攻城 NPC 提交申请。", AutoSize = true })),
             M2OptionLayout.UnavailableGroup(referenceTips, "后台申请", "指定行会报名", "所有行会报名")]);
        tabs.TabPages.Add(request);
        layout.Controls.Add(tabs, 0, 1);
        layout.Controls.Add(status, 0, 2);
        Controls.Add(layout);

        saveLevel.Click += (_, _) =>
        {
            if (castles.SelectedItem is not CastleOverview item || previousLevel == null) return;
            try
            {
                var next = new CastleLevel(useLevel.Checked, (ushort)level.Value);
                CastleLevel.Save(item.Index, previousLevel, next);
                previousLevel = next;
                status.Text = $"{item.Name} 已保存，脚本等级 {next.ActiveLevel}。";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                status.Text = error.Message;
            }
        };
        castles.SelectedIndexChanged += (_, _) => ShowSelection();
        refresh.Click += async (_, _) => await RefreshOverviewAsync();
        Shown += async (_, _) => await RefreshOverviewAsync();
        ShowSelection();
    }

    private async Task RefreshOverviewAsync()
    {
        refresh.Enabled = false;
        try
        {
            var items = await Envir.Main.ReadCastleOverviewAsync().WaitAsync(TimeSpan.FromSeconds(3));
            if (IsDisposed) return;
            int? selected = (castles.SelectedItem as CastleOverview)?.Index;
            castles.BeginUpdate();
            try
            {
                castles.Items.Clear();
                castles.Items.AddRange(items.Cast<object>().ToArray());
                if (items.Length != 0)
                    castles.SelectedIndex = Math.Max(0, Array.FindIndex(items, item => item.Index == selected));
            }
            finally
            {
                castles.EndUpdate();
            }
            status.Text = Envir.Main.NetworkListening
                ? $"当前运行数据 · {items.Length} 座城堡"
                : "服务端未运行，启动后可查询城堡状态。";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!IsDisposed) status.Text = $"刷新未完成 · {ex.Message}";
        }
        finally
        {
            if (!IsDisposed) refresh.Enabled = true;
        }
    }

    private void ShowSelection()
    {
        guards.Items.Clear();
        if (castles.SelectedItem is not CastleOverview selected)
        {
            ownership.Text = treasury.Text = tax.Text = war.Text = time.Text = income.Text = energy.Text = "—";
            previousLevel = null;
            level.Value = 0;
            useLevel.Checked = false;
            saveLevel.Enabled = level.Enabled = useLevel.Enabled = false;
            return;
        }

        previousLevel = CastleLevel.Read(selected.Index);
        useLevel.Checked = previousLevel.Enabled;
        level.Value = previousLevel.Level;
        income.Text = $"{selected.TodayIncome:N0} 金币";
        energy.Text = selected.DailyEnergy == 0 ? "关闭" : $"{selected.TodayEnergy:N0} / {selected.DailyEnergy:N0}";
        saveLevel.Enabled = level.Enabled = useLevel.Enabled = true;
        ownership.Text = selected.Owner;
        treasury.Text = $"{selected.Gold:N0} 金币";
        tax.Text = $"{selected.TaxRate}%";
        war.Text = selected.AtWar ? "攻城中" : "未开战";
        time.Text = selected.WarEnds?.ToString("yyyy-MM-dd HH:mm") ?? "—";
        guards.BeginUpdate();
        try
        {
            foreach (var guard in selected.Defenses)
                guards.Items.Add(new ListViewItem([guard.Kind, guard.Name, $"{guard.Location.X}, {guard.Location.Y}",
                    guard.Health?.ToString("N0") ?? "—", guard.State]));
        }
        finally
        {
            guards.EndUpdate();
        }
    }

    private static Label Value(string name) => new() { Name = name, AutoSize = true, Anchor = AnchorStyles.Left };
}
