using GomImportCheck.Import;

namespace GomImportCheck.App;

internal static class Program
{
    public const string Title = "GOM 版本导入";

    /// <summary>
    /// 双击打开窗口；把版本文件夹拖到程序图标上，会自动开始检查。
    /// 命令行：GOM版本导入检查.exe --检查 --源 版本文件夹 [--图片 导出的图片文件夹] [--输出 结果文件夹]
    /// 　　　　GOM版本导入检查.exe --搬入 --源 版本文件夹 --服务端 雄哥服务端文件夹 [--输出 结果文件夹] [--正式] [--加进现有] [--用盛大编号]，不写 --正式 就是试搬
    /// 检查和搬入 ET 版本可以加 --用ET附加属性编号。
    /// 返回 0 全部支持，1 检查完了但有要处理的，2 没有检查成。
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        if (QuickTrial.Handles(args)) return QuickTrial.Command(args);
        // 搬完试开服时，自己再开一个自己，在里面跑引擎
        if (args is [TrialStart.Argument, var server, var report]) return TrialStart.Host(server, report);
        if (args.Contains("--检查") || args.Contains("--搬入")) return RunCommand(args);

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
            string source = "", server = "", pictures = "";
            for (int i = 0; i < args.Length; i++)
            {
                string Next() => i + 1 < args.Length ? args[++i] : throw new UserException($"{args[i]} 后面少了内容");
                switch (args[i])
                {
                    case "--检查" or "--搬入" or "--正式" or "--加进现有" or "--用ET附加属性编号": break;
                    case "--用盛大编号" when args.Contains("--搬入"): break;
                    case "--服务端": server = Next(); break;
                    case "--源": source = Next(); break;
                    case "--图片": pictures = Next(); break;
                    case "--输出": output = Path.GetFullPath(Next()); break;
                    default: throw new UserException("不认识的参数：" + args[i]);
                }
            }
            if (source.Length == 0) throw new UserException("要写 --源");
            if (args.Contains("--搬入"))
            {
                if (output.Length == 0) output = ImportReport.DefaultOutput(source);
                var moved = Importer.Run(new() { Version = source, Server = server, Output = output, Trial = !args.Contains("--正式"), KeepWorld = args.Contains("--加进现有"), UseShandaNumbers = args.Contains("--用盛大编号"), EtItemAttributes = args.Contains("--用ET附加属性编号"), Pictures = pictures });
                if (moved.TestServer.Length > 0) moved.Start = TrialStart.Run(moved.TestServer, (Environment.ProcessPath!, []), _ => { });
                ImportReport.Write(moved);
                return !ImportReport.Conclusion(moved).Good || moved.Tallies.Any(t => t.Failed > 0) || moved.Looks.Entries.Any(e => e.Basis == LookBasis.Unsure) ? 1 : 0;
            }
            if (output.Length == 0) output = Report.DefaultOutput(source);
            var result = Scanner.Scan(source, null, pictures, etItemAttributes: args.Contains("--用ET附加属性编号"));
            Report.Write(result, output);
            return !result.Checks.CanStart || result.Count(Outcome.No) + result.Missing.Count + result.Encrypted.Count + result.LoadProblems.Count > 0 ? 1 : 0;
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
