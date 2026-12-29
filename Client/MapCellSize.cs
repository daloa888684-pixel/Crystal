namespace Client
{
    // 启动参数在进程内固定，换地图和改分辨率都沿用同一套格子。
    internal static class MapCellSize
    {
        internal static readonly Size Current = ReadSize();
        internal static int HalfWidth => Current.Width / 2;

        // 原来名字按 50 像素、说话按 48 像素居中。先做减法，保留奇数宽度的取整方式。
        internal static int NameOffset(int width) => (Current.Width + 2 - width) / 2;
        internal static int TextOffset(int width) => (Current.Width - width) / 2;

        private static Size ReadSize()
        {
            const string option = "-mapcell=";
            var standard = new Size(48, 32);
            foreach (string argument in Environment.GetCommandLineArgs().Skip(1))
            {
                if (!argument.StartsWith(option, StringComparison.OrdinalIgnoreCase)) continue;

                string size = argument[option.Length..];
                if (size == "60x40") return new Size(60, 40);
                if (size != "48x32")
                    CMain.SaveError("启动参数 -mapcell 只支持 48x32 和 60x40，已使用 48x32。");
                return standard;
            }
            return Settings.ResourceProfile?.CellSize ?? standard;
        }
    }
}
