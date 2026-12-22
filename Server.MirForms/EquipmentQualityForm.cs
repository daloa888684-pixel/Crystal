using System.Globalization;
using Server.MirEnvir;

namespace Server;

internal sealed class EquipmentQualityForm : Form
{
    private readonly DataGridView probabilities = new()
    {
        Dock = DockStyle.Fill,
        RowHeadersVisible = false,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        SelectionMode = DataGridViewSelectionMode.CellSelect,
        BackgroundColor = SystemColors.Window
    };
    private readonly Label globalRate = new() { AutoSize = true, Margin = new Padding(0, 8, 16, 4) };

    public EquipmentQualityForm()
    {
        Text = "爆率倍率与极品概率";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(745, 636);
        MinimumSize = new Size(592, 390);
        Padding = new Padding(13);
        MaximizeBox = true;
        MinimizeBox = false;

        var header = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 41, WrapContents = false };
        var editGlobal = new Button { Text = "编辑全局倍率", AutoSize = true };
        editGlobal.Click += (_, _) =>
        {
            using var settings = new ConfigForm(ConfigForm.Section.Game);
            settings.ShowDialog(this);
            ShowGlobalRate();
        };
        header.Controls.Add(globalRate);
        header.Controls.Add(editGlobal);

        probabilities.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "EquipmentType", HeaderText = "装备分类", ReadOnly = true, FillWeight = 55
        });
        probabilities.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Probability", HeaderText = "极品概率（%）", FillWeight = 45, MaxInputLength = 3
        });
        var configured = EquipmentQualityRates.Read();
        foreach (var (type, label) in EquipmentQualityRates.Types)
        {
            string stored = configured.TryGetValue(type, out int chance) ? chance.ToString(CultureInfo.InvariantCulture) : "";
            probabilities.Rows[probabilities.Rows.Add(label, stored)].Tag = type;
        }

        Controls.Add(probabilities);
        Controls.Add(header);
        var save = new Button { Text = "保存并应用", AutoSize = true };
        save.Click += (_, _) => SaveProbabilities();
        M2OptionLayout.AddFooter(this, probabilities, save, "留空沿用模板，0 至 100 指新生成装备获得一条随机附加属性的概率。");
        ShowGlobalRate();
    }

    private void ShowGlobalRate() => globalRate.Text = $"全局爆率  × {Settings.DropRate:0.00}";

    private void SaveProbabilities()
    {
        if (!probabilities.EndEdit()) return;
        var accepted = new Dictionary<ItemType, int>();
        foreach (DataGridViewRow row in probabilities.Rows)
        {
            string input = Convert.ToString(row.Cells[1].Value, CultureInfo.InvariantCulture)?.Trim() ?? "";
            if (input.Length == 0) continue;
            if (int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value is >= 0 and <= 100)
            {
                accepted.Add((ItemType)row.Tag, value);
                continue;
            }
            probabilities.CurrentCell = row.Cells[1];
            MessageBox.Show(this, $"{row.Cells[0].Value}的概率请输入 0 至 100 的整数，或者留空。", Text);
            return;
        }
        try
        {
            EquipmentQualityRates.Save(accepted);
            DialogResult = DialogResult.OK;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
