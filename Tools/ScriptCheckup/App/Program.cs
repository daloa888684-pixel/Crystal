// SPDX-License-Identifier: GPL-3.0-only
namespace ScriptCheckup.App;

internal static class Program
{
    public const string Title = "脚本体检";

    /// <summary>
    /// 双击打开窗口；把服务端文件夹拖到程序图标上，会自动开始检查。
    /// 命令行：脚本体检.exe --检查 --源 服务端文件夹 [--输出 报告.html]
    /// 返回 0 没查出严重和重要的，1 查出来了，2 没有检查成。
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--刷怪体检")) return RunSpawns(args);
        if (args.Contains("--检查")) return RunCommand(args);

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
            MessageBox.Show("程序出错了，把下面的内容发给 Claude：\n\n" + e.Exception, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        Application.Run(new MainForm(args.FirstOrDefault(a => Directory.Exists(a) || File.Exists(a))));
        return 0;
    }

    private static int RunSpawns(string[] args)
    {
        try
        {
            string source = "", output = "";
            string? maps = null;
            for (int i = 0; i < args.Length; i++)
            {
                string Next() => i + 1 < args.Length && !args[i + 1].StartsWith("--") && !string.IsNullOrWhiteSpace(args[i + 1])
                    ? args[++i] : throw new UserException($"{args[i]} 后面少了内容。");
                switch (args[i])
                {
                    case "--刷怪体检": break;
                    case "--源": source = Next(); break;
                    case "--地图": maps = Next(); break;
                    case "--输出": output = Path.GetFullPath(Next()); break;
                    default: throw new UserException($"不认识的参数 {args[i]}。");
                }
            }
            if (source.Length == 0 || output.Length == 0)
                throw new UserException("用法　--刷怪体检 --源 服务端 [--地图 地图目录] --输出 新报告.md");
            var result = SpawnCheck.Scan(source, mapsFolder: maps);
            SpawnReport.Write(result, output);
            Console.WriteLine(result.Caption);
            return result.Total > 0 || result.Notes.Count > 0 ? 1 : 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("刷怪体检没有完成。" + error.Message);
            return 2;
        }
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
            return result.Count(Severity.严重) + result.Count(Severity.重要) > 0 ? 1 : 0;
        }
        catch (Exception error)
        {
            // 命令行没有窗口，把原因写成文件，不能无声失败
            string message = error is UserException ? error.Message : error.ToString();
            string folder = Path.GetDirectoryName(output) is { Length: > 0 } near && Directory.Exists(near) ? near : AppContext.BaseDirectory;
            File.WriteAllText(Path.Combine(folder, "检查出错.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\r\n{message}\r\n", new System.Text.UTF8Encoding(true));
            return 2;
        }
    }
}