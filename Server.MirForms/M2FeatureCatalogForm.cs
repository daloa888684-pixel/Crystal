namespace Server
{
    internal sealed class M2FeatureCatalogForm : Form
    {
        private sealed record Entry(string Area, string Page, string Caption, string Status, string Location);

        private static readonly Lazy<Entry[]> Entries = new(ReadEntries);
        private readonly IReadOnlyDictionary<string, Action> _openSettings;
        private readonly ListBox _areas = new() { Name = "FeatureAreas", Dock = DockStyle.Fill };
        private readonly DataGridView _options = new()
        {
            Name = "FeatureOptions",
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            MultiSelect = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = SystemColors.Window,
            AccessibleName = "功能设置与雄哥入口",
        };
        private readonly Button _open = new() { Name = "OpenExistingFeature", Text = "打开相关设置", AutoSize = true };

        internal M2FeatureCatalogForm(IReadOnlyDictionary<string, Action> openSettings)
        {
            _openSettings = openSettings;
            Text = "功能设置对照";
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1060, 605);
            MinimumSize = new Size(740, 420);
            _areas.AccessibleName = "功能分组";
            _areas.IntegralHeight = false;
            _options.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "分组内位置", FillWeight = 28, SortMode = DataGridViewColumnSortMode.NotSortable });
            _options.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "选项", FillWeight = 32, SortMode = DataGridViewColumnSortMode.NotSortable });
            _options.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "对应情况", FillWeight = 19, SortMode = DataGridViewColumnSortMode.NotSortable });
            _options.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "雄哥入口或配置项", FillWeight = 36, SortMode = DataGridViewColumnSortMode.NotSortable });
            _options.Columns[3].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            _options.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;

            var close = new Button { Text = "关闭", AutoSize = true, DialogResult = DialogResult.Cancel };
            var actions = new FlowLayoutPanel
            {
                AutoSize = true,
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
            };
            actions.Controls.AddRange(new Control[] { close, _open });

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 2, Padding = new Padding(12) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 19));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 81));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(_areas, 0, 0);
            layout.Controls.Add(_options, 1, 0);
            layout.Controls.Add(actions, 1, 1);
            Controls.Add(layout);
            CancelButton = close;

            _open.Click += (_, _) =>
            {
                if (_areas.SelectedItem is string area && _openSettings.TryGetValue(area, out Action open))
                    open();
            };
            _areas.SelectedIndexChanged += (_, _) => DisplayArea();
            _areas.Items.AddRange(Entries.Value.Select(entry => entry.Area).Distinct().ToArray());
            _areas.SelectedIndex = 0;
        }

        private void DisplayArea()
        {
            if (_areas.SelectedItem is not string area) return;

            _open.Enabled = _openSettings.ContainsKey(area);
            _options.Rows.Clear();
            foreach (Entry entry in Entries.Value.Where(entry => entry.Area == area))
            {
                int index = _options.Rows.Add(entry.Page, entry.Caption, entry.Status, entry.Location);
                DataGridViewRow row = _options.Rows[index];
                bool unavailable = entry.Status == "暂未实现";
                if (unavailable) row.DefaultCellStyle.ForeColor = SystemColors.GrayText;

                foreach (DataGridViewCell cell in row.Cells)
                    cell.ToolTipText = unavailable ? "暂未实现" : cell.Value?.ToString();
            }
            _options.ClearSelection();
        }

        private static Entry[] ReadEntries()
        {
            using Stream stream = typeof(M2FeatureCatalogForm).Assembly.GetManifestResourceStream("Server.M2FeatureCatalog.tsv")
                ?? throw new InvalidDataException("缺少功能设置对照表。");
            using var reader = new StreamReader(stream);
            var entries = new List<Entry>();
            while (reader.ReadLine() is string line)
            {
                string[] fields = line.Split('\t');
                if (fields.Length is not (4 or 5))
                    throw new InvalidDataException($"功能设置对照表第 {entries.Count + 1} 行格式有误。");
                entries.Add(new Entry(fields[0], fields[1], fields[2], fields[3], fields.Length == 5 ? fields[4] : string.Empty));
            }
            return entries.ToArray();
        }
    }
}
