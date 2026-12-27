namespace Server
{
    // 关窗口时存设置。存不进去要说出来，不能像存好了一样。
    internal static class SettingsSaver
    {
        public static void Run(IWin32Window owner, string title, params (bool Changed, Action Save)[] files)
        {
            var failures = new List<string>();
            foreach (var (changed, save) in files)
            {
                if (!changed) continue;
                try { save(); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { failures.Add(error.Message); }
            }
            if (failures.Count == 0) return;
            MessageBox.Show(owner, $"设置没有写进文件：{string.Join("\n", failures)}\n\n这次的改动重开程序后会丢，请处理好文件再改一次。",
                title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
