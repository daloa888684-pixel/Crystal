using Server.MirEnvir;
using System.Globalization;

namespace Server;

public partial class PlayerInfoForm
{
    private readonly CheckBox[] editBalances = new CheckBox[CurrencySystem.Count];
    private readonly TextBox[] balanceFields = new TextBox[CurrencySystem.Count];
    private readonly Label[] balanceTitles = new Label[CurrencySystem.Count];
    private readonly Label balanceStatus = new() { AutoSize = true };
    private readonly Button balanceSave = new() { Name = "SaveBalances", Text = "提交余额", AutoSize = true };
    private readonly Button balanceRead = new() { Name = "ReadBalances", Text = "重读", AutoSize = true };
    private readonly Button permissionSave = new() { Name = "BalancePermissions", Text = "保存全服权限", AutoSize = true };
    private bool[] loadedPermissions = M2BalanceSettings.Read();
    private M2BalanceRow[] balanceRows;
    private bool readingBalances;

    private GroupBox BalanceEditor(TabPage page, ToolTip tips)
    {
        var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, RowCount = CurrencySystem.Count };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int i = 0; i < CurrencySystem.Count; i++)
        {
            var title = balanceTitles[i] = new Label { Text = CurrencySystem.Rules[i].Name, AutoSize = true, Anchor = AnchorStyles.Left };
            var field = balanceFields[i] = new TextBox { Name = $"Balance{i+1}", ReadOnly = true, MaxLength = 19,
                Anchor = AnchorStyles.Left | AnchorStyles.Right };
            var enabled = editBalances[i] = new CheckBox { Name = $"BalanceEdit{i+1}", AutoSize = true, Text = "允许修改" };
            tips.SetToolTip(enabled, "允许本机 M2 修改全服该项人物余额。保存权限后生效。");
            table.Controls.Add(title, 0, i);
            table.Controls.Add(field, 1, i);
            table.Controls.Add(enabled, 2, i);
        }
        SetBalanceFields(null);
        balanceRead.Click += async (_, _) => await RefreshBalances();
        balanceSave.Click += async (_, _) => await RefreshBalances(true);
        permissionSave.Click += (_, _) =>
        {
            try
            {
                if (balanceRows != null && balanceRows.Any(row =>
                    balanceFields[row.Slot].Text != row.Amount.ToString(CultureInfo.InvariantCulture)))
                    throw new InvalidOperationException("余额有未提交的更改，请先提交或重读。");
                M2BalanceSettings.Save(editBalances.Select(box => box.Checked).ToArray(), loadedPermissions);
                SetBalanceFields(balanceRows);
                balanceStatus.Text = "全服权限已保存，未提交余额。";
            }
            catch (Exception ex) { balanceStatus.Text = ex.Message; }
        };
        page.Enter += async (_, _) =>
        {
            if (Character != null) await RefreshBalances();
        };
        return M2OptionLayout.Group("扩展数值（默认值待调）", (null, table),
            (null, ActionRow(permissionSave, balanceRead, balanceSave)), (null, balanceStatus));
    }

    private void SetBalanceFields(M2BalanceRow[] rows)
    {
        balanceRows = rows;
        loadedPermissions = M2BalanceSettings.Read();
        for (int i = 0; i < balanceFields.Length; i++)
        {
            balanceTitles[i].Text = rows?[i].Title ?? CurrencySystem.Rules[i].Name;
            editBalances[i].Checked = loadedPermissions[i];
            balanceFields[i].ReadOnly = !loadedPermissions[i] || rows == null;
            balanceFields[i].Text = rows?[i].Amount.ToString(CultureInfo.InvariantCulture) ?? "";
        }
        balanceSave.Enabled = rows != null && loadedPermissions.Any(allowed => allowed);
        balanceStatus.Text = "只改角色余额，权限对全服有效。";
    }

    private M2BalanceEdit[] CollectBalanceEdits()
    {
        if (balanceRows == null) throw new InvalidOperationException("请先重读在线余额。");
        if (!loadedPermissions.SequenceEqual(editBalances.Select(box => box.Checked)))
            throw new InvalidOperationException("权限有变动，请先保存权限或重读。");
        var changes = new List<M2BalanceEdit>();
        for (int i = 0; i < balanceFields.Length; i++)
        {
            M2BalanceRow row = balanceRows[i];
            if (!long.TryParse(balanceFields[i].Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long amount))
                throw new InvalidOperationException($"{row.Title} 请填非负整数。");
            if (amount == row.Amount) continue;
            if (!loadedPermissions[i] || amount > row.Limit)
                throw new InvalidOperationException($"{row.Title} 未授权或超过上限 {row.Limit}。");
            changes.Add(new(row, amount));
        }
        return changes.ToArray();
    }

    private async Task RefreshBalances(bool save = false)
    {
        if (readingBalances) return;
        readingBalances = true;
        try
        {
            var changes = save ? CollectBalanceEdits() : Array.Empty<M2BalanceEdit>();
            if (save)
            {
                if (changes.Length == 0) { balanceStatus.Text = "余额未改动。"; return; }
                string text = string.Join(Environment.NewLine, changes.Select(c => $"{c.Before.Title} {c.Before.Amount} → {c.Amount}"));
                if (MessageBox.Show(this, text, $"确认修改 {Character.Name} 的余额？", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            }
            permissionSave.Enabled = balanceRead.Enabled = balanceSave.Enabled = false;
            var rows = await SMain.Envir.RequestM2Balances(Character, changes);
            if (IsDisposed) return;
            SetBalanceFields(rows);
            balanceStatus.Text = save ? "已提交，角色余额已同步。" : "已读取，权限对全服有效。";
        }
        catch (Exception ex)
        {
            if (!IsDisposed) balanceStatus.Text = ex.Message;
        }
        finally
        {
            readingBalances = false;
            if (!IsDisposed)
            {
                permissionSave.Enabled = balanceRead.Enabled = true;
                balanceSave.Enabled = balanceRows != null && loadedPermissions.Any(allowed => allowed);
            }
        }
    }
}
