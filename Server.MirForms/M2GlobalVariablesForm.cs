using Server.MirEnvir;

namespace Server;

internal sealed class M2GlobalVariablesForm : Form
{
    private readonly DataGridView _values = new()
    {
        Name = "GlobalVariableGrid", Dock = DockStyle.Fill, AllowUserToAddRows = false,
        AllowUserToDeleteRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        RowHeadersVisible = false, MultiSelect = false
    };
    private readonly CheckBox _editing = new()
    {
        Name = "AllowGlobalVariableEditing", Text = "启用编辑（默认值待调）", AutoSize = true
    };
    private readonly Button _saveValues = new() { Name = "SaveGlobalValues", Text = "保存变量", AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, Margin = new Padding(12, 8, 0, 0) };

    public M2GlobalVariablesForm()
    {
        Text = "全局变量";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(760, 520);
        MinimumSize = new Size(620, 380);
        Padding = new Padding(10);

        _values.Columns.Add(new DataGridViewTextBoxColumn { Name = "Key", HeaderText = "变量名", ReadOnly = true, FillWeight = 28 });
        _values.Columns.Add(new DataGridViewTextBoxColumn { Name = "Kind", HeaderText = "类型", ReadOnly = true, FillWeight = 20 });
        _values.Columns.Add(new DataGridViewTextBoxColumn { Name = "Value", HeaderText = "值", FillWeight = 52 });

        var savePermission = new Button { Name = "SaveGlobalEditPermission", Text = "保存编辑权限", AutoSize = true };
        savePermission.Click += (_, _) => Run(() =>
        {
            ScriptVars.SaveM2GlobalEditing(_editing.Checked);
            UpdatePermission();
            _status.Text = "编辑权限已保存。";
        });

        var reload = new Button { Name = "ReloadGlobalValues", Text = "重新读取", AutoSize = true };
        reload.Click += (_, _) => ReadValues();
        _saveValues.Click += (_, _) => Run(SaveValues);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 8, 0, 0) };
        actions.Controls.AddRange([_editing, savePermission, reload, _saveValues, _status]);
        Controls.Add(_values);
        Controls.Add(actions);
        ReadValues();
    }

    private void ReadValues()
    {
        _values.Rows.Clear();
        foreach (var row in ScriptVars.ReadM2GlobalVariables())
        {
            int index = _values.Rows.Add(row.Key, row.IsString ? "字符串" : "整数", row.Value);
            _values.Rows[index].Tag = row;
        }
        UpdatePermission();
        _status.Text = $"已读取 {_values.Rows.Count} 个变量。";
    }

    private void UpdatePermission()
    {
        _editing.Checked = ScriptVars.M2GlobalEditing;
        _values.ReadOnly = !ScriptVars.Enabled || !ScriptVars.M2GlobalEditing;
        _saveValues.Enabled = !_values.ReadOnly;
    }

    private void SaveValues()
    {
        _values.EndEdit();
        var changes = new List<ScriptVars.M2GlobalEdit>();
        foreach (DataGridViewRow row in _values.Rows)
        {
            var before = (ScriptVars.M2GlobalVariable)row.Tag;
            string value = row.Cells["Value"].Value?.ToString() ?? string.Empty;
            if (value != before.Value) changes.Add(new ScriptVars.M2GlobalEdit(before, value));
        }
        ScriptVars.SaveM2GlobalVariables(changes);
        ReadValues();
        _status.Text = $"已保存 {changes.Count} 个变量。";
    }

    private void Run(Action work)
    {
        try { work(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _status.Text = ex.Message;
        }
    }
}
