namespace PatchConverter.App;

internal static class Program
{
    /// <summary>
    /// 双击打开窗口；把文件夹拖到程序图标上，窗口里会自动填好。
    /// 命令行：补丁转换工具.exe --转换 --源 图片文件夹 --输出 文件夹 [--方式 新建|合并|重做] [--旧库 文件夹] [--纯黑 自动|透明|保留]
    ///         [--空白当空号] [--保留子文件夹] [--文件名模板 ..] [--坐标模板 ..]
    /// 返回 0 全部正常，1 转好了但报告里有要看的，2 没有转成。
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--转换")) return RunCommand(args);

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
            MessageBox.Show("程序出错了，把下面的内容发给 Claude：\n\n" + e.Exception, "补丁转换工具", MessageBoxButtons.OK, MessageBoxIcon.Error);
        Application.Run(new MainForm(args.FirstOrDefault(a => Directory.Exists(a) || File.Exists(a))));
        return 0;
    }

    private static int RunCommand(string[] args)
    {
        string output = "";
        try
        {
            string source = "";
            var options = new ConvertOptions();
            for (int i = 0; i < args.Length; i++)
            {
                string Next() => i + 1 < args.Length ? args[++i] : throw new UserException($"{args[i]} 后面少了内容");
                switch (args[i])
                {
                    case "--转换": break;
                    case "--源": source = Next(); break;
                    case "--输出": output = Next(); break;
                    case "--旧库": options.BaseDir = Next(); break;
                    case "--方式":
                        options.Mode = Next() switch
                        {
                            "新建" => ConvertMode.New, "合并" => ConvertMode.Merge, "重做" => ConvertMode.Rebuild,
                            var other => throw new UserException("--方式 只能是 新建、合并、重做，不认识：" + other)
                        };
                        break;
                    case "--纯黑":
                        options.Black = Next() switch
                        {
                            "自动" => BlackMode.Auto, "透明" => BlackMode.Always, "保留" => BlackMode.Never,
                            var other => throw new UserException("--纯黑 只能是 自动、透明、保留，不认识：" + other)
                        };
                        break;
                    case "--空白当空号": options.TinyBlankAsEmpty = true; break;
                    case "--保留子文件夹": options.KeepFolders = true; break;
                    case "--文件名模板": options.NameTemplate = Next(); break;
                    case "--坐标模板": options.CoordTemplate = Next(); break;
                    default: throw new UserException("不认识的参数：" + args[i]);
                }
            }
            if (source.Length == 0 || output.Length == 0) throw new UserException("要写 --源 和 --输出");
            if (options.BaseDir.Length > 0 && options.Mode != ConvertMode.Merge) throw new UserException("--旧库 只在 --方式 合并 时用");

            var result = Converter.Convert(Scanner.Scan(source, options), output, options);
            if (!result.Libraries.Any(l => l.OutputPath.Length > 0)) return 2;
            return result.HasProblems ? 1 : 0;
        }
        catch (Exception ex)
        {
            // 命令行没有窗口，把原因写成文件，不能无声失败
            string message = ex is UserException ? ex.Message : ex.ToString();
            string folder = Directory.Exists(output) ? output : AppContext.BaseDirectory;
            File.WriteAllText(Path.Combine(folder, "转换出错.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\r\n{message}\r\n", new System.Text.UTF8Encoding(true));
            return 2;
        }
    }
}
