using System.Text;

namespace Client;

internal static class RealmSelection
{
    internal static RealmEntry[] Read(string root, Action<string> report)
    {
        string label = Path.Combine(root, RealmEntry.FileName);
        if (!File.Exists(label)) return [];
        int line = 0;
        try
        {
            string file = ResourcePaths.Resolve(root, RealmEntry.FileName);
            if (file == null || new FileInfo(file).Length > 64 * 1024)
                throw new InvalidDataException("请选择普通的 UTF-8 区列表（最大 64 KB）");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var realms = new List<RealmEntry>();
            foreach (string text in File.ReadLines(file, new UTF8Encoding(false, true)))
            {
                line++;
                string value = text.Trim();
                if (value.Length == 0 || value[0] is '#' or ';') continue;
                if (RealmEntry.TryParse(value, out var realm) && names.Add(realm.Name))
                    realms.Add(realm with { Line = line });
                else
                    report($"配置报错｜{file}｜第 {line} 行｜区名重复或格式错误，请填写区名|地址|端口|版本补丁|界面套");
            }
            return realms.ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            report($"配置报错｜{label}｜第 {Math.Max(1, line)} 行｜{error.Message}，沿用默认登录设置");
            return [];
        }
    }

    internal static ComboBox Picker(RealmEntry[] realms)
    {
        var picker = new ComboBox
        {
            AccessibleName = "选择游戏区",
            DropDownStyle = ComboBoxStyle.DropDownList,
            DisplayMember = nameof(RealmEntry.Name)
        };
        picker.Items.AddRange(realms);
        if (realms.Length != 0) picker.SelectedIndex = 0;
        return picker;
    }

    internal static RealmEntry Choose(RealmEntry[] realms)
    {
        using var dialog = new Form
        {
            Text = "选择游戏区", StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, ClientSize = new Size(325, 105)
        };
        var picker = Picker(realms);
        picker.Location = new Point(12, 12);
        picker.Width = 301;
        var enter = new Button { Text = "进入游戏", DialogResult = DialogResult.OK, Location = new Point(216, 55), Size = new Size(97, 30) };
        dialog.Controls.AddRange([picker, enter]);
        dialog.AcceptButton = enter;
        return dialog.ShowDialog() == DialogResult.OK ? picker.SelectedItem as RealmEntry : null;
    }
}