using Server.MirDatabase;
using Server.MirEnvir;

namespace Server;

internal sealed class M2CharacterVariablePage : TabPage
{
    private const int PageSize = 50;
    private readonly Func<CharacterInfo> _character;
    private readonly bool _text;
    private readonly NumericUpDown _limit = new()
    {
        Name = "MaxTextLength", Minimum = 1, Maximum = ScriptVars.MaxM2TextLength, Width = 80
    };
    private readonly DataGridView _grid = new()
    {
        Name = "CharacterVariables", Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, RowHeadersVisible = false, MultiSelect = false
    };
    private readonly NumericUpDown _first = new() { Name = "FirstVariable", Width = 100 };
    private readonly CheckBox _enabled = new() { Name = "AllowEditing", Text = "允许后台编辑（默认值待调）", AutoSize = true };
    private readonly Button _save = new() { Name = "SaveValues", Text = "保存变量", AutoSize = true };
    private readonly Label _status = new() { Name = "Result", AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(4) };
    private int _start;

    public M2CharacterVariablePage(Func<CharacterInfo> character, bool text = false)
    {
        _character = character;
        _text = text;
        Text = text ? $"文字变量 {ScriptVars.PlayerStrLetter}" : $"数字变量 {ScriptVars.PlayerIntLetter}";
        Name = text ? "PlayerStrVariables" : "PlayerIntVariables";
        Padding = new Padding(8);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Key", HeaderText = "变量", ReadOnly = true,
            FillWeight = 18, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Before", HeaderText = "读取值", ReadOnly = true,
            FillWeight = 41, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Value", HeaderText = text ? "新值（单行，清空即删除）" : "新值（有符号整数）",
            MaxInputLength = int.MaxValue,
            FillWeight = 41, SortMode = DataGridViewColumnSortMode.NotSortable });

        var search = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        search.Controls.AddRange([
            new Label { Text = "起始编号", AutoSize = true, Margin = new Padding(3, 9, 3, 0) }, _first,
            ActionButton("Locate", "定位", () => Navigate((int)_first.Value)),
            ActionButton("Previous", "上一页", () => Navigate(Math.Max(0, _start - PageSize))),
            ActionButton("Next", "下一页", () => Navigate(_start + PageSize)),
            ActionButton("RefreshVariables", "重新读取", () => ReadPage(_start))
        ]);
        _save.Click += (_, _) => Run(SaveChanges);
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        actions.Controls.Add(_enabled);
        if (text)
            actions.Controls.AddRange([new Label { Text = "长度上限（默认值待调）", AutoSize = true,
                Margin = new Padding(3, 9, 3, 0) }, _limit]);
        actions.Controls.AddRange([ActionButton("SavePermission", text ? "保存编辑设置" : "保存编辑权限", () =>
        {
            if (text) ScriptVars.SaveM2PlayerStrSettings(_enabled.Checked, (int)_limit.Value);
            else ScriptVars.SaveM2PlayerIntEditing(_enabled.Checked);
            Permissions();
            _status.Text = text ? "已保存全服文字变量后台编辑权限和长度上限，旧文字原样保留。" :
                "已保存本服所有角色的数字变量后台编辑权限。";
        }), _save]);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(search, 0, 0);
        layout.Controls.Add(_grid, 0, 1);
        layout.Controls.Add(actions, 0, 2);
        layout.Controls.Add(_status, 0, 3);
        Controls.Add(layout);
        VisibleChanged += (_, _) =>
        {
            if (!Visible) return;
            Permissions();
            if (_grid.Rows.Count == 0) Run(() => ReadPage(0));
        };
    }

    private Button ActionButton(string name, string title, Action action)
    {
        var button = new Button { Name = name, Text = title, AutoSize = true };
        button.Click += (_, _) => Run(action);
        return button;
    }

    private void Permissions()
    {
        _first.Maximum = ScriptVars.M2LastCharacterVariable;
        _enabled.Checked = _text ? ScriptVars.M2PlayerStrEditing : ScriptVars.M2PlayerIntEditing;
        if (_text) _limit.Value = ScriptVars.M2PlayerStrMaxLength;
        _grid.Columns["Value"].ReadOnly = !ScriptVars.Enabled || !_enabled.Checked;
        _save.Enabled = _enabled.Checked && ScriptVars.Enabled && _grid.Rows.Count > 0;
    }

    private void Navigate(int first)
    {
        if (Changes().Count != 0)
            throw new InvalidOperationException("还有未保存的新值。请先保存，或点「重新读取」放弃修改。");
        ReadPage(first);
    }

    private void ReadPage(int first)
    {
        var character = _character();
        var entries = _text ? ScriptVars.ReadM2PlayerStrings(character, first, PageSize)
            : ScriptVars.ReadM2PlayerNumbers(character, first, PageSize);
        _start = first;
        _grid.Rows.Clear();
        foreach (var row in entries)
        {
            int index = _grid.Rows.Add(row.Key, row.Value, row.Value);
            _grid.Rows[index].Tag = row;
        }
        Permissions();
        _first.Value = first;
        _status.Text = $"{character.Name}　{entries[0].Key} 至 {entries[^1].Key}。编辑权限对全服生效，保存只改本角色当前页。";
    }

    private List<ScriptVars.M2CharacterEdit> Changes()
    {
        if (!_grid.EndEdit()) throw new InvalidOperationException("请先完成单元格编辑。");
        var edits = new List<ScriptVars.M2CharacterEdit>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            var initial = (ScriptVars.M2CharacterVariable)row.Tag;
            string value = row.Cells["Value"].Value?.ToString() ?? string.Empty;
            if (value != initial.Value) edits.Add(new(initial, value));
        }
        return edits;
    }

    private void SaveChanges()
    {
        var edits = Changes();
        if (_text) ScriptVars.SaveM2PlayerStrings(_character(), edits);
        else ScriptVars.SaveM2PlayerNumbers(_character(), edits);
        ReadPage(_start);
        _status.Text = $"已保存本角色 {edits.Count} 个{(_text ? "文字" : "数字")}变量。";
    }

    private void Run(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Permissions();
            _status.Text = ex.Message;
        }
    }
}
