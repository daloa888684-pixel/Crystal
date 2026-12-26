namespace GomImportCheck.App;

internal static class Program
{
    public const string Title = "GOM 版本导入检查";

    /// <summary>
    /// 双击打开窗口；把版本文件夹拖到程序图标上，会自动开始检查。
    /// 命令行：GOM版本导入检查.exe --检查 --源 版本文件夹 [--输出 结果文件夹]
    /// 返回 0 全部支持，1 检查完了但有要处理的，2 没有检查成。
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--检查")) return RunCommand(args);

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
            MessageBox.Show("程序出错了，把下面的内容发给 Claude：\n\n" + e.Exception, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        Application.Run(new MainForm(args.FirstOrDefault(a => Directory.Exists(a) || File.Exists(a))));
        return 0;
    }

    private static int RunCommand(string[] args)
    {
        string output = "";
        try
        {
            string source = "";
            for (int i = 0; i < args.Length; i++)
            {
                string Next() => i + 1 < args.Length ? args[++i] : throw new UserException($"{args[i]} 后面少了内容");
                switch (args[i])
                {
                    case "--检查": break;
                    case "--源": source = Next(); break;
                    case "--输出": output = Path.GetFullPath(Next()); break;
                    default: throw new UserException("不认识的参数：" + args[i]);
                }
            }
            if (source.Length == 0) throw new UserException("要写 --源");
            if (output.Length == 0) output = Report.DefaultOutput(source);
            var result = Scanner.Scan(source);
            Report.Write(result, output);
            return result.Count(Outcome.No) + result.Missing.Count + result.Encrypted.Count + result.LoadProblems.Count > 0 ? 1 : 0;
        }
        catch (Exception error)
        {
            // 命令行没有窗口，把原因写成文件，不能无声失败
            string message = error is UserException ? error.Message : error.ToString();
            string folder = Directory.Exists(output) ? output : AppContext.BaseDirectory;
            File.WriteAllText(Path.Combine(folder, "检查出错.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\r\n{message}\r\n", new System.Text.UTF8Encoding(true));
            return 2;
        }
    }
}
