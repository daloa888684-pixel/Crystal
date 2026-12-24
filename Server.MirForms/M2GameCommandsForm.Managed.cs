using Server.MirEnvir;

namespace Server;

internal sealed partial class M2GameCommandsForm
{
    private void AddManagedPage()
    {
        var search = new TextBox { Name = "ManagedCommandSearch", PlaceholderText = "搜索内部名或当前命令", Width = 255 };
        var refresh = new Button { Text = "刷新", AutoSize = true };
        var filter = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        filter.Controls.AddRange([search, refresh]);

        var grid = new DataGridView
        {
            Name = "ManagedCommandList", Dock = DockStyle.Fill, ReadOnly = true, RowHeadersVisible = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        grid.Columns.Add("Key", "内部名");
        grid.Columns.Add("Command", "当前命令");
        grid.Columns.Add("Level", "最低管理员等级");
        grid.Columns.Add("Legacy", "普通玩家兼容");
        grid.Columns[0].FillWeight = 30;
        grid.Columns[1].FillWeight = 38;
        grid.Columns[2].FillWeight = 18;
        grid.Columns[3].FillWeight = 14;

        var alias = new TextBox { Name = "ManagedCommandAlias", MaxLength = 32, Width = 145 };
        var level = new NumericUpDown { Name = "ManagedCommandLevel", Maximum = 10, Width = 55 };
        var save = new Button { Name = "ManagedCommandSave", Text = "保存并生效", AutoSize = true };
        var status = new Label { Name = "ManagedCommandStatus", AutoSize = true, MaximumSize = new Size(610, 0) };
        var editors = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        editors.Controls.AddRange([
            new Label { Text = "命令名", AutoSize = true, Margin = new Padding(3, 8, 3, 3) }, alias,
            new Label { Text = "最低管理员等级", AutoSize = true, Margin = new Padding(10, 8, 3, 3) }, level, save
        ]);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(filter, 0, 0);
        layout.Controls.Add(grid, 0, 1);
        layout.Controls.Add(editors, 0, 2);
        layout.Controls.Add(status, 0, 3);
        var page = new TabPage("管理命令设置") { Name = "ManagedCommandPage" };
        page.Controls.Add(layout);
        _tabs.TabPages.Add(page);

        IReadOnlyList<ManagedGameCommand> commands = Array.Empty<ManagedGameCommand>();
        bool filling = false;
        ManagedGameCommand Selected() => grid.CurrentRow?.Tag as ManagedGameCommand;
        void ShowSelection()
        {
            var command = Selected();
            alias.Enabled = level.Enabled = save.Enabled = command != null;
            level.Minimum = command?.Key == "LOGIN" || command == null ? 0 : 1;
            alias.Text = command?.Name ?? "";
            level.Value = command?.MinimumLevel ?? 0;
        }

        void Fill(string selected = null)
        {
            string text = search.Text.Trim().TrimStart('@');
            filling = true;
            try
            {
                grid.Rows.Clear();
                DataGridViewCell savedSelection = null;
                foreach (var row in commands)
                {
                    if (text.Length != 0 && !row.Key.Contains(text, StringComparison.OrdinalIgnoreCase) &&
                        !row.EffectiveNames.Any(name => name.Contains(text, StringComparison.OrdinalIgnoreCase)))
                        continue;

                    int index = grid.Rows.Add(row.Key, string.Join("、", row.EffectiveNames.Select(name => "@" + name)),
                        row.MinimumLevel, row.PreservesLegacyAccess ? "沿用原规则" : "按等级判断");
                    grid.Rows[index].Tag = row;
                    if (row.Key == selected) savedSelection = grid.Rows[index].Cells[0];
                }
                if (savedSelection != null) grid.CurrentCell = savedSelection;
            }
            finally { filling = false; }
            ShowSelection();
        }

        void LoadRows(string selected = null)
        {
            commands = Envir.Main.GetConfiguredGameCommands();
            Fill(selected);
        }

        void RefreshRows()
        {
            try
            {
                LoadRows(Selected()?.Key);
                status.ForeColor = SystemColors.ControlText;
                status.Text = $"已读取 {commands.Count} 条可配置命令。";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
            {
                commands = Array.Empty<ManagedGameCommand>();
                Fill();
                status.ForeColor = Color.Firebrick;
                status.Text = $"命令配置读取失败。{error.Message}";
            }
        }

        search.TextChanged += (_, _) => Fill();
        grid.CurrentCellChanged += (_, _) => { if (!filling) ShowSelection(); };
        refresh.Click += (_, _) => RefreshRows();
        page.Enter += (_, _) => RefreshRows();
        save.Click += (_, _) =>
        {
            var target = Selected();
            if (target == null) return;
            try
            {
                Envir.Main.UpdateGameCommand(target.Key, alias.Text.Trim().TrimStart('@'), (int)level.Value);
                LoadRows(target.Key);
                status.ForeColor = SystemColors.ControlText;
                status.Text = $"已保存 {target.Key}，当前运行服务即时生效。";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
            {
                status.ForeColor = Color.Firebrick;
                status.Text = $"命令设置未保存。{error.Message}";
            }
        };
        ShowSelection();
    }
}
