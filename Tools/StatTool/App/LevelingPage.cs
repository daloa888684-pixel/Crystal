// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;

namespace StatTool.App;

/// <summary>每行从该等级升一级。行内三个位置始终按每小时经验从高到低排列。</summary>
internal sealed class LevelingPage : UserControl
{
    private readonly NumericUpDown _damage = Ui.Number(Leveling.DefaultDamage, 1, 1_000_000_000, 98);
    private readonly NumericUpDown _walk = Ui.Number(Leveling.DefaultWalk, 0, 3600, 74, 1);
    private readonly Label _summary = Ui.Label("");
    private readonly Label _detail = Ui.Note();
    private readonly DataGridView _grid = new()
    {
        Name = "LevelGrid", ReadOnly = true, MultiSelect = false, RowHeadersVisible = false,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
        BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.None, EnableHeadersVisualStyles = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, GridColor = Color.FromArgb(222, 229, 234),
        SelectionMode = DataGridViewSelectionMode.CellSelect, CellBorderStyle = DataGridViewCellBorderStyle.Single,
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing
    };
    private LevelData? _data;
    private static readonly Color Yellow = Color.FromArgb(255, 239, 178), Red = Color.FromArgb(255, 218, 215);

    public LevelingPage(Func<bool, Task> load)
    {
        Name = "LevelingPage";
        _damage.Name = "LevelDamage";
        _walk.Name = "LevelWalk";
        _summary.Name = "LevelSummary";
        _detail.Name = "LevelDetail";
        var open = Ui.Button("选数据库…", async (_, _) => await load(true), true);
        open.Name = "LevelOpen";
        var reload = Ui.Button("读上方服务端", async (_, _) => await load(false));
        reload.Name = "LevelReload";
        var options = Ui.Row(open, reload, Ui.Label("每秒伤害"), _damage, Ui.Label("每只找怪（秒）"), _walk);
        var key = Ui.Row(Ui.Note("这是估的。单人打普通怪，每 5 级看一次，时间按升 1 级算。"),
            Ui.Label("黄底 > 3 小时"), Ui.Label("红底 > 10 小时"));
        key.Controls[1].BackColor = Yellow;
        key.Controls[2].BackColor = Red;
        _summary.ForeColor = Color.FromArgb(18, 80, 85);
        _detail.ForeColor = SystemColors.ControlText;
        _summary.UseMnemonic = _detail.UseMnemonic = false;
        _grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.FromArgb(29, 65, 80), ForeColor = Color.White,
            SelectionBackColor = Color.FromArgb(29, 65, 80), SelectionForeColor = Color.White,
            Alignment = DataGridViewContentAlignment.MiddleCenter
        };
        _grid.DefaultCellStyle = new DataGridViewCellStyle
        {
            Alignment = DataGridViewContentAlignment.MiddleCenter, WrapMode = DataGridViewTriState.True,
            BackColor = Color.White, ForeColor = Color.FromArgb(33, 53, 68),
            SelectionBackColor = Color.FromArgb(216, 235, 243), SelectionForeColor = Color.Black
        };
        foreach (string label in new[] { "等级 / 所需经验", "推荐一", "推荐二", "推荐三" })
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = label, SortMode = DataGridViewColumnSortMode.NotSortable,
                FillWeight = _grid.Columns.Count == 0 ? 65 : 100
            });
        var layout = Ui.Stack(_grid, options, key, _summary, _grid, _detail);
        _detail.WrapIn(layout);
        _summary.WrapIn(layout);
        Controls.Add(layout);
        _damage.ValueChanged += (_, _) => RefreshTable();
        _walk.ValueChanged += (_, _) => RefreshTable();
        _grid.CurrentCellChanged += (_, _) => Detail();
        ClearView();
    }

    public void ClearView()
    {
        _data = null;
        _grid.Rows.Clear();
        _summary.Text = "选 Server.MirDB，或读上方已经选好的服务端。只读，不改数据库。";
        _detail.Text = "可调每秒实际打掉多少血，以及每只怪之间走路、找怪和捡物用时。";
    }

    public void ShowData(LevelData data)
    {
        _data = data;
        _summary.Text = $"常规练级图 {data.Maps.Count} 张　经验 {data.Multiplier:0.###} 倍　" +
            (data.ReduceByLevel ? "按等级差扣经验" : "单人拿全额经验") +
            (data.Note.Length > 0 ? "　" + data.Note : "");
        RefreshTable();
    }

    private static string Duration(double hours) => hours < 1.0 / 60 ? "不到 1 分钟" :
        hours < 1 ? $"{hours * 60:0.#} 分钟" : $"{hours:N2} 小时";

    private static string Amount(double value) => value < 1 ? "不足 1" : value.ToString("N0", CultureInfo.CurrentCulture);

    private void RefreshTable()
    {
        if (_data == null) return;
        var results = Leveling.Estimate(_data, (double)_damage.Value, (double)_walk.Value);
        int row = _grid.CurrentCell?.RowIndex ?? 0, column = _grid.CurrentCell?.ColumnIndex ?? 1;
        int first = _grid.FirstDisplayedScrollingRowIndex;
        _grid.SuspendLayout();
        try
        {
            _grid.Rows.Clear();
            _grid.RowTemplate.Height = Math.Max(60, Font.Height * 3 + 8);
            _grid.ColumnHeadersHeight = Math.Max(32, Font.Height + 16);
            foreach (var result in results)
            {
                var step = result.Step;
                var line = _grid.Rows[_grid.Rows.Add()];
                var label = line.Cells[0];
                label.Value = $"{step.Level} → {step.Level + 1}\n{step.Required:N0}";
                label.Style.BackColor = Color.FromArgb(238, 244, 247);
                bool empty = result.Maps.Count == 0;
                label.ToolTipText = empty ? (step.Required <= 0 ? "升级经验未设置或不大于零" : "没有符合条件的地图") :
                    $"从 {step.Level} 级升一级需要 {step.Required:N0} 经验，可选 {result.Maps.Count} 张图。";
                for (int i = 0; i < 3; i++)
                {
                    var cell = line.Cells[i + 1];
                    if (i >= result.Maps.Count)
                    {
                        cell.Value = empty && i == 0 ? label.ToolTipText : "—";
                        cell.ToolTipText = empty ? label.ToolTipText : "没有更多符合条件的地图";
                        cell.Style.ForeColor = SystemColors.GrayText;
                        continue;
                    }
                    var map = result.Maps[i];
                    cell.Value = $"{map.Title}\n{Amount(map.PerHour)} 经验/时 · {Duration(map.Hours)}";
                    cell.ToolTipText = $"{step.Level} 级　{map.Title} ({map.File})　每小时约 {Amount(map.PerHour)} 经验，" +
                        $"{Duration(map.Hours)} 升一级。主要经验来自{map.MainTarget}，每小时约打 {map.Kills:N1} 只。" +
                        (map.Limited ? "受刷新数量限制。" : "受打怪和找怪速度限制。");
                    if (map.Pace != LevelPace.Normal)
                    {
                        cell.Style.BackColor = cell.Style.SelectionBackColor = map.Pace == LevelPace.VerySlow ? Red : Yellow;
                        cell.Style.ForeColor = map.Pace == LevelPace.VerySlow ? Color.Maroon : Color.FromArgb(99, 64, 4);
                    }
                }
            }
            if (results.Length > 0)
            {
                _grid.CurrentCell = _grid[column, Math.Min(row, results.Length - 1)];
                if (first >= 0 && first < results.Length) _grid.FirstDisplayedScrollingRowIndex = first;
            }
        }
        finally { _grid.ResumeLayout(); }
        Detail();
    }

    private void Detail() => _detail.Text = _grid.CurrentCell?.ToolTipText is { Length: > 0 } text ? text :
        "没有可升级的级段，请核对等级上限和经验表。";
}