// SPDX-License-Identifier: GPL-3.0-only
using System.Text;

namespace StatTool.App;

internal static class Program
{
    public const string Title = "雄哥引擎 数值表工具";

    /// <summary>双击打开窗口；把服务端文件夹拖到程序图标上直接打开它。带 --导出 这些参数时不开窗口，见 Jobs。</summary>
    [STAThread]
    private static int Main(string[] args)
    {
        if (Jobs.Is(args))
        {
            using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
            return Jobs.Run(args, output);
        }
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowError(null, e.Exception.ToString(), true);
        Application.Run(new MainForm(args.FirstOrDefault(Directory.Exists)));
        return 0;
    }

    public static void ShowError(IWin32Window? owner, string text, bool crashed)
    {
        if (crashed) MessageBox.Show(owner, "程序出错了，把下面的内容发给 Claude（Ctrl+C 可以复制）：\n\n" + text, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        else MessageBox.Show(owner, text, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}
