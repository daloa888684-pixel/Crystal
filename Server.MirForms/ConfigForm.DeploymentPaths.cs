using System.Diagnostics;
using System.Reflection;
using log4net;
using log4net.Appender;
using Server.MirEnvir;

namespace Server;

public partial class ConfigForm
{
    private TabPage CreateDeploymentPathsPage()
    {
        var page = new TabPage("部署目录") { Name = "DeploymentPathsPage" };
        M2OptionLayout.ArrangePage(page,
            [PathGroup("配置与脚本",
                ("部署根目录", ".", false),
                ("配置目录", Settings.ConfigPath, false),
                ("环境与脚本", Settings.EnvirPath, false),
                ("怪物掉落", Settings.DropPath, false),
                ("公告文件", Settings.NoticePath, true))],
            [PathGroup("地图与存档",
                ("地图目录（需重启）", Settings.MapPath, false),
                ("世界数据库（需重启）", Envir.DatabasePath, true),
                ("账号库（需重启）", Envir.AccountPath, true),
                ("行会目录", Settings.GuildPath, false),
                ("攻城目录", Settings.ConquestsPath, false)),
             PathGroup("服务日志",
                ("服务端日志", ActiveServerLogDirectory(), false))]);
        return page;
    }

    private GroupBox PathGroup(string title, params (string Caption, string Path, bool IsFile)[] entries)
    {
        return M2OptionLayout.Group(title, entries.Select(entry =>
        {
            string absolute = Path.GetFullPath(entry.Path);
            string folder = entry.IsFile ? Path.GetDirectoryName(absolute)! : absolute;
            var display = new TextBox { ReadOnly = true, Text = absolute, Dock = DockStyle.Fill, AccessibleName = entry.Caption };
            var open = new Button
            {
                Text = "打开",
                AccessibleName = "打开" + entry.Caption + "所在目录",
                AutoSize = true,
                Enabled = Directory.Exists(folder),
                Dock = DockStyle.Fill
            };
            open.Click += (_, _) => OpenDeploymentDirectory(folder);

            var row = new TableLayoutPanel { ColumnCount = 2, AutoSize = true };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.Controls.Add(display, 0, 0);
            row.Controls.Add(open, 1, 0);
            return (entry.Caption, (Control)row);
        }).ToArray());
    }

    private static string ActiveServerLogDirectory()
    {
        string? appenderPath = LogManager.GetRepository(Assembly.GetEntryAssembly())
            .GetAppenders().OfType<FileAppender>().FirstOrDefault(appender => appender.Name == "ServerAppender")?.File;
        if (string.IsNullOrWhiteSpace(appenderPath)) return Path.Combine("Logs", "Server");
        return Path.GetDirectoryName(Path.GetFullPath(appenderPath))!;
    }

    private void OpenDeploymentDirectory(string path)
    {
        try
        {
            if (!Directory.Exists(path)) throw new DirectoryNotFoundException(path);
            using Process? process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, $"无法打开目录：{error.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
