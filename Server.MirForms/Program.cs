using log4net;
using System.Reflection;

namespace Server.MirForms
{
    static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            Packet.IsServer = true;

            var logRepository = LogManager.GetRepository(Assembly.GetEntryAssembly());
            log4net.Config.XmlConfigurator.Configure(logRepository, new FileInfo("log4net.config"));

            try
            {
                using var lease = ServerInstallLease.Acquire(Directory.GetCurrentDirectory());
                Settings.Load();

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                WindowErrors.Handle("雄哥引擎服务端");
                Application.Run(new SMain());

                SaveOnExit();
            }
            catch (InvalidOperationException ex)
            {
                Logger.GetLogger().Error(ex);
                MessageBox.Show(ex.Message, "雄哥引擎服务端", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch(Exception ex)
            {
                Logger.GetLogger().Error(ex);
                MessageBox.Show($"程序出错，已经停下：{ex.Message}\n\n详细内容写在日志里。", "雄哥引擎服务端",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void SaveOnExit()
        {
            try { Settings.Save(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Logger.GetLogger().Error(ex);
                if (!SMain.ClosedByPerson) return; // 没有人在看，写日志就行，不能停在提示框上
                MessageBox.Show($"关闭时没有写配置：{ex.Message}", "雄哥引擎服务端",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
