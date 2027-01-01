using System.Text;
using GomImportCheck;

namespace ArrivalCheck.App;

internal static class Program
{
    public const string Title = "到货清点";

    /// <summary>
    /// 双击打开窗口；把版本文件夹拖到程序图标上，直接开始清点。
    /// 命令行：到货清点.exe --清点 版本文件夹 [--只要界面] [--输出 结果文件夹]
    /// 　　　　到货清点.exe --对照 卖家清单.txt或.zip [--输出 网页.html]，--对照 后面写“空白”就出一张白的
    /// 返回 0 齐了，1 有缺的，2 没做成。
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--清点") || args.Contains("--对照")) return Run(args);
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => MessageBox.Show("程序出错了，把下面的内容发给 Claude：\n\n" + e.Exception, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        Application.Run(new MainForm(args.FirstOrDefault(a => Directory.Exists(a) || File.Exists(a))));
        return 0;
    }

    private static int Run(string[] args)
    {
        string source = "", output = "";
        bool prepay = args.Contains("--对照");
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                string Next() => i + 1 < args.Length ? args[++i] : throw new UserException($"{args[i]} 后面少了内容");
                switch (args[i])
                {
                    case "--清点" or "--对照": source = Next(); break;
                    case "--输出": output = Path.GetFullPath(Next()); break;
                    case "--只要界面": break;
                    default: throw new UserException("不认识的参数：" + args[i]);
                }
            }
            bool only = args.Contains("--只要界面");
            if (prepay)
            {
                var sheet = source == "空白" ? null : Listing(source, only);
                PrepaySheet.Write(sheet, output.Length > 0 ? output : Path.GetFullPath("付钱前对照单.html"));
                return 0;
            }
            var arrival = Arrival.FromFolder(source, only);
            Report.Write(arrival, output.Length > 0 ? output : Report.DefaultOutput(source));
            return arrival.Conclusion().Good ? 0 : 1;
        }
        catch (Exception error)
        {
            // 命令行没有窗口，把原因写成文件，不能无声失败
            string folder = Directory.Exists(output) ? output : Path.GetDirectoryName(output) is { Length: > 0 } up && Directory.Exists(up) ? up : AppContext.BaseDirectory;
            // 版本文件夹里一个字都不写
            if (source.Length > 0 && Path.GetFullPath(folder).StartsWith(Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase)) folder = AppContext.BaseDirectory;
            File.WriteAllText(Path.Combine(folder, "清点出错.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\r\n{(error is UserException ? error.Message : error.ToString())}\r\n", new UTF8Encoding(true));
            return 2;
        }
    }

    /// <summary>卖家给的清单：文字文件，或者还没解开的 zip。</summary>
    public static Arrival Listing(string path, bool only)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is ".zip") return Arrival.FromZip(path, only);
        if (Path.GetExtension(path).ToLowerInvariant() is ".rar" or ".7z") throw new UserException("rar 和 7z 不解开看不到里面的名字。用解压软件打开，把文件列表复制出来贴在这里，或者先解压。");
        if (Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".webp" or ".gif") throw new UserException("截图里的字我读不了。看着截图，把里面的文件名打在下面的框里，一行一个；或者直接出一张空白的对照单，自己打勾。");
        var text = TextFile.Read(path, Path.GetFileName(path));
        if (text.State != FileState.Normal) throw new UserException("这个文件读不了：" + text.Reason);
        return Arrival.FromListing(string.Join('\n', text.Lines), only);
    }
}
