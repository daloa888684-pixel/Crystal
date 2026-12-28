using Server.MirDatabase;
using Server.MirEnvir;

namespace Server
{
    internal sealed class MapParameterForm : Form
    {
        private readonly EditorFile _original = new(MapParameters.ConfigPath);
        private readonly ComboBox _maps = new();
        private readonly PropertyGrid _fields = new();
        private readonly Dictionary<string, MapParameterRule> _rules;

        public MapParameterForm()
        {
            Text = "地图参数";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(760, 620);
            MinimumSize = new Size(630, 480);
            _rules = MapParameters.ReadConfig();

            var page = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12),
                ColumnCount = 1,
                RowCount = 3
            };
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _maps.DropDownStyle = ComboBoxStyle.DropDownList;
            _maps.Dock = DockStyle.Fill;
            _maps.SelectedIndexChanged += (_, _) => ShowMap();
            var catalog = Envir.Edit.MapInfoList.GroupBy(info => info.FileName, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First()).OrderBy(info => info.GameTitle).ToList();
            foreach (MapInfo info in catalog)
                _maps.Items.Add(new MapEntry(info.FileName, info.GameTitle));
            foreach (string key in _rules.Keys.Where(name => !catalog.Any(info => info.FileName.Equals(name, StringComparison.OrdinalIgnoreCase))))
                _maps.Items.Add(new MapEntry(key, key));

            var mapSelector = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2 };
            mapSelector.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            mapSelector.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            mapSelector.Controls.Add(new Label { AutoSize = true, Text = "地图", Anchor = AnchorStyles.Left, Margin = new Padding(4, 4, 16, 4) }, 0, 0);
            mapSelector.Controls.Add(_maps, 1, 0);
            page.Controls.Add(mapSelector, 0, 0);

            _fields.Dock = DockStyle.Fill;
            _fields.ToolbarVisible = false;
            _fields.PropertySort = PropertySort.Categorized;
            page.Controls.Add(_fields, 0, 1);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false
            };
            var close = new Button { Text = "关闭", AutoSize = true, DialogResult = DialogResult.Cancel };
            var save = new Button { Text = "保存", AutoSize = true };
            save.Click += (_, _) => SaveConfiguration();
            buttons.Controls.Add(close);
            buttons.Controls.Add(save);
            page.Controls.Add(buttons, 0, 2);
            Controls.Add(page);
            CancelButton = close;

            if (_maps.Items.Count != 0) _maps.SelectedIndex = 0;
        }

        private void ShowMap()
        {
            if (_maps.SelectedItem is not MapEntry selected) return;
            if (!_rules.TryGetValue(selected.FileName, out MapParameterRule settings))
            {
                settings = new MapParameterRule();
                _fields.PropertyValueChanged -= AddSelectedRule;
                _fields.PropertyValueChanged += AddSelectedRule;
            }
            _fields.SelectedObject = settings;
        }

        private void AddSelectedRule(object sender, PropertyValueChangedEventArgs e)
        {
            if (_maps.SelectedItem is MapEntry entry && _fields.SelectedObject is MapParameterRule rule)
                _rules[entry.FileName] = rule;
        }

        private void SaveConfiguration()
        {
            try
            {
                MapParameters.SaveConfig(_rules, _original);
                MessageBox.Show(this, "地图参数已保存并重新加载。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private sealed record MapEntry(string FileName, string Title)
        {
            public override string ToString() => $"{Title}（{FileName}）";
        }
    }
}
