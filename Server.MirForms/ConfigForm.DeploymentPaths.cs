#nullable enable

using System.Diagnostics;
using System.Reflection;
using log4net;
using log4net.Appender;
using Server.MirEnvir;

namespace Server;

public partial class ConfigForm
{
    private TabPage CreateDeploymentPathsPage(ToolTip unavailable)
    {
        var page = new TabPage("目录设置") { Name = "DeploymentPathsPage" };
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
                ("攻城目录", Settings.ConquestsPath, false))],
            [PathGroup("服务日志",
                ("服务端日志", ActiveServerLogDirectory(), false)),
             M2OptionLayout.Group("其他目录",
                 ("功能插件", Unavailable(unavailable, "功能插件目录")),
                 ("Venture", Unavailable(unavailable, "Venture 数据目录")))]);
        return page;
    }

    private GroupBox PathGroup(string title, params (string Caption, string Path, bool IsFile)[] entries)
    {
        var group = new GroupBox
        {
            Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8)
        };
        var table = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill,
            ColumnCount = 3, RowCount = entries.Length
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 155));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 63));

        for (int i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            string absolute = Path.GetFullPath(entry.Path);
            string folder = entry.IsFile ? Path.GetDirectoryName(absolute)! : absolute;
            var label = new Label { Text = entry.Caption, Anchor = AnchorStyles.Left, AutoSize = true };
            var display = new TextBox
            {
                ReadOnly = true, Text = absolute, Anchor = AnchorStyles.Left | AnchorStyles.Right,
                AccessibleName = entry.Caption
            };
            var open = new Button
            {
                Text = "打开",
                AccessibleName = "打开" + entry.Caption + "所在目录",
                Enabled = Directory.Exists(folder),
                Dock = DockStyle.Fill,
                Margin = new Padding(3, 2, 3, 2)
            };
            open.Click += (_, _) => OpenDeploymentDirectory(folder);
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, Math.Max(30, Font.Height + 12)));
            table.Controls.Add(label, 0, i);
            table.Controls.Add(display, 1, i);
            table.Controls.Add(open, 2, i);
        }
        group.Controls.Add(table);
        return group;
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
