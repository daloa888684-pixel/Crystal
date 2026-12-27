using System.Net;
using System.Reflection;
using System.Xml;
using log4net;
using log4net.Config;
using Server;

namespace EngineConsole;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        WindowErrors.Handle("雄哥引擎控制台");
        try
        {
            string root = args switch
            {
                [] => AppContext.BaseDirectory,
                ["--server-root", var path] => Path.GetFullPath(path),
                _ => throw new ArgumentException("用法：雄哥引擎控制台 [--server-root 服务端目录]")
            };

            foreach (string relative in new[] { @"Configs\Setup.ini", "Server.MirDB", "log4net.config" })
            {
                if (!File.Exists(Path.Combine(root, relative)))
                    throw new IOException($"服务端目录缺少 {relative}。");
            }

            Directory.SetCurrentDirectory(root);
            using var lease = ServerInstallLease.Acquire(root);

            Packet.IsServer = true;
            ConfigureLogging(root);
            Settings.Load();
            using var form = new EngineConsoleForm(root);
            Application.Run(form);
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "雄哥引擎控制台", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static void ConfigureLogging(string root)
    {
        var document = new XmlDocument();
        using var reader = XmlReader.Create(Path.Combine(root, "log4net.config"));
        document.Load(reader);
        var config = document.DocumentElement ?? throw new IOException("无法读取 log4net.config。");
        foreach (XmlElement file in config.GetElementsByTagName("file").OfType<XmlElement>())
        {
            string path = file.GetAttribute("value");
            if (path.Length > 0 && !Path.IsPathRooted(path))
                file.SetAttribute("value", Path.GetFullPath(path, root));
        }
        XmlConfigurator.Configure(LogManager.GetRepository(Assembly.GetExecutingAssembly()), config);
    }

    internal static void CheckLocalConfiguration()
    {
        if (!IPAddress.TryParse(Settings.IPAddress, out var address) || !IPAddress.IsLoopback(address) || Settings.Port == 0)
            throw new InvalidOperationException("请在配置向导中填写本机回环地址和有效端口。");

        if (Settings.StartHTTPService &&
            (!Uri.TryCreate(Settings.HTTPIPAddress, UriKind.Absolute, out var endpoint) || !endpoint.IsLoopback))
            throw new InvalidOperationException("启用的 HTTP 服务必须使用本机回环地址。");
    }
}
