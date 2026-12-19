using Client;

namespace Launcher
{
    /// <summary>
    /// Translates the launcher and config windows (plain WinForms, not drawn by the game engine).
    /// Only applied when Settings.Language is Chinese; other languages keep the designer text.
    /// </summary>
    internal static class LauncherLocalizer
    {
        private static readonly Dictionary<string, string> Chinese = new(StringComparer.Ordinal)
        {
            { "Account details", "账号信息" },
            { "Always on top", "窗口置顶" },
            { "Auto start", "自动启动" },
            { "Checking Files.", "正在检查文件。" },
            { "Config", "设置" },
            { "FPS cap", "帧数上限" },
            { "Fullscreen", "全屏" },
            { "Game", "游戏" },
            { "Graphics", "画面" },
            { "Launcher", "雄哥引擎 登录器" },
            { "Legend of Mir", "传奇2" },
            { "Password", "密码" },
            { "Resolution", "分辨率" },
            { "Speed", "速度" },
            { "Username", "账号" },
        };

        public static void Apply(Control root)
        {
            if (root == null || !string.Equals(Settings.Language, "Chinese", StringComparison.OrdinalIgnoreCase)) return;

            try
            {
                ApplyControl(root);
            }
            catch
            {
                // Cosmetic only.
            }
        }

        private static void ApplyControl(Control control)
        {
            if (!(control is TextBoxBase || control is ComboBox || control is UpDownBase) &&
                control.Text != null && Chinese.TryGetValue(control.Text, out var value))
                control.Text = value;

            foreach (Control child in control.Controls)
                ApplyControl(child);
        }
    }
}
