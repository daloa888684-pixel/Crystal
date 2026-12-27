namespace Server
{
    // 接住窗口里没处理的错误：写日志，弹一个只有「确定」的提示，程序接着跑。
    public static class WindowErrors
    {
        private static bool showing;

        public static void Handle(string title)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, args) =>
            {
                Logger.GetLogger().Error(args.Exception);
                if (showing) return;
                showing = true;
                try
                {
                    MessageBox.Show($"这一步操作出错了：{args.Exception.Message}\n\n详细内容已写进日志。开着的服务端照常运行。",
                        title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                finally { showing = false; }
            };
        }
    }
}
