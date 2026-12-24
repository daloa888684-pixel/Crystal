using System.Text.Json;
using Server.WorldMerge;

namespace Crystal.ZoneMerge;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0) return RunCommand(args);
        ApplicationConfiguration.Initialize();
        Application.Run(new MergeForm());
        return 0;
    }

    private static int RunCommand(string[] args)
    {
        string report = null;
        try
        {
            if (args is not [("preflight" or "merge"), _, _, _, _, _])
                throw new ArgumentException("用法：雄哥合区工具 preflight|merge 主区 副区 输出目录 后缀 报告文件");
            var request = new MergeRequest(args[1], args[2], args[3], args[4]);
            report = ZoneMergeTool.ValidateReportPath(request, args[5]);
            if (File.Exists(report)) throw new IOException("请为报告使用新文件名。");
            MergePreview preview = ZoneMergeTool.Preflight(request);
            MergeReport result = args[0] == "preflight" ? preview.Report : ZoneMergeTool.Merge(preview);
            using var file = new FileStream(report, FileMode.CreateNew);
            JsonSerializer.Serialize(file, result, new JsonSerializerOptions { WriteIndented = true });
            return 0;
        }
        catch (Exception exception)
        {
            if (report != null && !File.Exists(report))
            {
                try
                {
                    using var file = new FileStream(report, FileMode.CreateNew);
                    JsonSerializer.Serialize(file, new { Error = exception.Message });
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return 1;
        }
    }
}
