using System.Globalization;
using Server.MirEnvir;

namespace Server
{
    internal sealed class CurrencyConfigForm : Form
    {
        private readonly InIReader _file = new(CurrencySystem.ConfigPath);
        private readonly DataGridView _rows = new()
        {
            Dock = DockStyle.Fill,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize
        };

        public CurrencyConfigForm()
        {
            Text = "自定义货币";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(960, 322);
            MinimumSize = new Size(840, 312);
            AutoScaleMode = AutoScaleMode.Font;

            _rows.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "编号", ReadOnly = true, FillWeight = 48 });
            _rows.Columns.Add(new DataGridViewTextBoxColumn { Name = "CurrencyName", HeaderText = "名称", FillWeight = 135 });
            _rows.Columns.Add(new DataGridViewTextBoxColumn { Name = "Icon", HeaderText = "图标编号", FillWeight = 85 });
            _rows.Columns.Add(new DataGridViewTextBoxColumn { Name = "Maximum", HeaderText = "余额上限", FillWeight = 170 });
            _rows.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Trade", HeaderText = "允许交易", FillWeight = 85 });
            _rows.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Visible", HeaderText = "背包显示", FillWeight = 85 });
            _rows.Columns.Add(new DataGridViewCheckBoxColumn { Name = "ScriptCredit", HeaderText = "脚本发放（默认值待调）", FillWeight = 115 });
            _rows.Columns.Add(new DataGridViewTextBoxColumn { Name = "PositionX", HeaderText = "X", FillWeight = 50 });
            _rows.Columns.Add(new DataGridViewTextBoxColumn { Name = "PositionY", HeaderText = "Y", FillWeight = 50 });

            foreach (DataGridViewColumn column in _rows.Columns)
                column.SortMode = DataGridViewColumnSortMode.NotSortable;

            IReadOnlyList<CurrencyRule> rules;
            string readError = null;
            try { rules = CurrencySystem.ReadRules(_file); }
            catch (InvalidDataException error)
            {
                readError = error.Message;
                rules = CurrencySystem.Rules;
            }
            for (int i = 0; i < rules.Count; i++)
            {
                CurrencyRule rule = rules[i];
                int row = _rows.Rows.Add(i + 1, rule.Name, rule.Icon,
                    rule.Maximum.ToString(CultureInfo.InvariantCulture), rule.Trade, rule.Visible, rule.ScriptCredit,
                    rule.Position.X, rule.Position.Y);
                _rows.Rows[row].Cells["ScriptCredit"].ReadOnly = !CurrencySystem.SupportsScriptCreditSetting(i);
            }

            var note = new Label
            {
                AutoSize = true,
                Text = "灵符和金刚石各自发放，余额上限可单独设置。X/Y 相对背包底部，图标填 -1 时只显示文字。保存后在线生效。",
                Margin = new Padding(6, 6, 6, 6)
            };

            var save = new Button { Text = "保存并关闭", AutoSize = true };
            save.Click += (_, _) => SaveRules();
            if (readError != null)
            {
                save.Enabled = false;
                Shown += (_, _) => MessageBox.Show(this, readError + " 请修正货币配置后重新打开。");
            }
            AcceptButton = save;
            var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel };
            CancelButton = cancel;

            var buttons = new FlowLayoutPanel
            {
                AutoSize = true,
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(3)
            };
            buttons.Controls.Add(save);
            buttons.Controls.Add(cancel);
            var layout = new TableLayoutPanel { ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill, Padding = new Padding(8) };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(note, 0, 0);
            layout.Controls.Add(_rows, 0, 1);
            layout.Controls.Add(buttons, 0, 2);
            Controls.Add(layout);
        }

        private void SaveRules()
        {
            _rows.EndEdit();
            var rules = new List<CurrencyRule>();
            foreach (DataGridViewRow row in _rows.Rows)
            {
                string Cell(string data) => Convert.ToString(row.Cells[data].Value, CultureInfo.InvariantCulture)?.Trim() ?? "";
                if (!int.TryParse(Cell("Icon"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int icon) ||
                    !long.TryParse(Cell("Maximum"), NumberStyles.None, CultureInfo.InvariantCulture, out long maximum) ||
                    !int.TryParse(Cell("PositionX"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) ||
                    !int.TryParse(Cell("PositionY"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int y))
                {
                    MessageBox.Show(this, $"第 {row.Index + 1} 行的图标、上限或坐标须为整数。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                rules.Add(new CurrencyRule(Cell("CurrencyName"), icon, maximum, row.Cells["Trade"].Value is true,
                    row.Cells["Visible"].Value is true, new Point(x, y),
                    !CurrencySystem.SupportsScriptCreditSetting(row.Index) || row.Cells["ScriptCredit"].Value is true));
            }

            try
            {
                CurrencySystem.Save(rules, _file);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
