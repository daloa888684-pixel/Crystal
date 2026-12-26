// SPDX-License-Identifier: GPL-3.0-only
using System.Text;

namespace DropTool.App;

internal static class Program
{
    public const string Title = "雄哥引擎 爆率工具";

    /// <summary>
    /// 双击打开窗口；把服务端文件夹拖到程序图标上直接打开它。
    /// 命令行（给 Codex 用，只读不改）：爆率工具.exe --检查 服务端文件夹 [报告.txt]　返回 0 没问题，1 只有提醒，2 有必须改的，3 读不了
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        // 引擎读数据时会换当前文件夹，先把路径写全
        args = args.Where(a => a.Trim().Length > 0).Select(a => a.StartsWith("--") ? a : Path.GetFullPath(a.Trim('"'))).ToArray();
        if (args is ["--检查", ..]) return RunCheck(args);

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowError(null, e.Exception);
        Application.Run(new MainForm(args.FirstOrDefault(Directory.Exists)));
        return 0;
    }

    public static void ShowError(IWin32Window? owner, Exception error)
    {
        if (error is UserException) MessageBox.Show(owner, error.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        else MessageBox.Show(owner, "程序出错了，把下面的内容发给 Claude（Ctrl+C 可以复制）：\n\n" + error, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private static int RunCheck(string[] args)
    {
        string report = args.Length > 2 ? args[2] : Path.GetFullPath("爆率检查报告.txt"), text;
        int code;
        try
        {
            if (args.Length < 2) throw new UserException("要写上服务端文件夹。");
            var world = World.Load(args[1]);
            var issues = Checker.Run(world, new HighOdds(), new Rates { Global = world.DropRate });
            text = Checker.Report(world, issues);
            code = issues.Any(i => i.Level == Level.必须改) ? 2 : issues.Count > 0 ? 1 : 0;
        }
        catch (Exception error)
        {
            text = error is UserException ? error.Message : error.ToString();
            code = 3;
        }
        File.WriteAllText(report, text, new UTF8Encoding(true));
        return code;
    }
}
