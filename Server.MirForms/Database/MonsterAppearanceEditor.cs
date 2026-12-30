using System.Globalization;

namespace Server.Database;

internal sealed class MonsterAppearanceEditor : ContextMenuStrip
{
    private const string Requirement = "未设置盛大图库的玩家看不到这种怪物。";
    internal const string Help = "右键输入外观号。盛大外观填写原编号加 20000。" + Requirement;

    internal MonsterAppearanceEditor(Control owner, Func<Monster?> read, Action<Monster> write)
    {
        var hint = new ToolStripLabel("盛大外观填原编号 + 20000");
        var input = new ToolStripTextBox { Name = "AppearanceNumber" };
        var apply = new ToolStripMenuItem("应用外观号");
        Items.AddRange(new ToolStripItem[] { hint, input, apply, new ToolStripLabel(Requirement) });
        owner.Disposed += (_, _) => Dispose();

        Opening += (_, _) =>
        {
            input.Text = ((ushort?)read())?.ToString(CultureInfo.InvariantCulture) ?? "";
            ValidateNumber();
        };
        Opened += (_, _) => { input.Focus(); input.SelectAll(); };
        input.TextChanged += (_, _) => ValidateNumber();
        input.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            if (apply.Enabled) apply.PerformClick();
        };
        apply.Click += (_, _) =>
        {
            if (!TryRead(out Monster image)) return;
            write(image);
            Close();
        };

        bool TryRead(out Monster image)
        {
            bool parsed = ushort.TryParse(input.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ushort value);
            image = (Monster)value;
            return parsed && (ShandaLooks.IsOriginal(value) || Enum.IsDefined(image));
        }

        void ValidateNumber()
        {
            apply.Enabled = TryRead(out _);
            hint.Text = apply.Enabled ? "盛大外观填原编号 + 20000" : "请输入已有外观号或 20000 至 65535";
        }
    }
}