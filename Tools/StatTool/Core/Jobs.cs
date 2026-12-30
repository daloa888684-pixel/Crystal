// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace StatTool;

/// <summary>一件事做完的回话。Error 不空就是没做成。</summary>
public sealed record Reply
{
    public string Error { get; init; } = "";
    /// <summary>不是用户的问题，是程序出错了，内容要发给 Claude。</summary>
    public bool Crashed { get; init; }
    public string Message { get; init; } = "";
    public Difference? Difference { get; init; }
    public LevelData? Levels { get; init; }
    public List<string> Lines { get; init; } = [];
}

/// <summary>
/// 要用到引擎的几件事。引擎一个进程只能读一个服务端，所以窗口程序每做一件就另开一个自己，用命令行带参数。
/// 命令行也能直接用：
///   --导出 服务端 表格.xlsx
///   --看差别 服务端 表格.xlsx
///   --写入 服务端 表格.xlsx        （服务端开着、表里有填错的、核对不对，都不写）
///   --退回 服务端 备份文件夹
///   --体检 服务端 报告文件夹
/// 最后可以加 --结果 文件.json，把回话写进文件；写入时这个文件里要是有看差别的结果，对不上就不写。
/// 返回 0 做成了，1 表里有填错的，2 没做成，3 程序出错。
/// </summary>
public static class Jobs
{
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = true };
    public static bool Is(string[] args) => args.Length > 0 && args[0] is "--导出" or "--看差别" or "--写入" or "--退回" or "--体检" or Leveling.Command;

    public static int Run(string[] args, TextWriter output)
    {
        // 升级页只经管道返回数据，不接受结果文件或写入选项。
        if (args is [Leveling.Command, ..])
        {
            Reply result;
            try
            {
                if (args is not [_, var source]) throw new UserException("升级估算只接受一个服务端文件夹。");
                var data = Leveling.Read(ServerFolder.Find(source));
                result = new Reply { Levels = data, Message = $"已读取 {data.Maps.Count} 张常规练级地图。" };
            }
            catch (UserException e) { result = new Reply { Error = e.Message }; }
            catch (Exception e) { result = new Reply { Error = e.ToString(), Crashed = true }; }
            output.WriteLine(JsonSerializer.Serialize(result, Json));
            output.Flush();
            return result.Crashed ? 3 : result.Error.Length > 0 ? 2 : 0;
        }
        Reply reply;
        int code = 0;
        string? file = null;
        try
        {
            int at = Array.IndexOf(args, "--结果");
            if (at > 0 && at + 1 < args.Length) { file = Path.GetFullPath(args[at + 1]); args = [.. args[..at], .. args[(at + 2)..]]; }
            if (args.Length != 3) throw new UserException($"{args[0]} 后面要写两样：服务端文件夹，和{(args[0] == "--退回" ? "备份文件夹" : args[0] == "--体检" ? "放报告的文件夹" : "表格")}。");
            // 引擎会换当前文件夹，先把路径写全
            string server = ServerFolder.Find(args[1]), other = Path.GetFullPath(args[2].Trim('"'));
            void Say(string text) { output.WriteLine(text); output.Flush(); }
            switch (args[0])
            {
                case "--导出":
                    Say("读数据库，写表格…");
                    if (Path.GetExtension(other).ToLowerInvariant() != ".xlsx") throw new UserException("表格的文件名要以 .xlsx 结尾。");
                    if (Path.GetDirectoryName(other) is { } folder) Directory.CreateDirectory(folder);
                    reply = new Reply { Message = "导出好了：" + Exchange.Export(server, other) };
                    break;
                case "--看差别":
                    Say("读数据库，对表格…");
                    var difference = Exchange.Preview(server, other);
                    code = difference.Errors.Count > 0 ? 1 : 0;
                    reply = new Reply { Difference = difference, Message = $"有 {difference.Changes.Count} 处要改，{difference.Errors.Count} 处填错" };
                    break;
                case "--写入":
                    Say("核对、备份、写入…");
                    using (ServerFolder.Hold(server))
                    {
                    if (Store.Unfinished(server) is { } half) throw new UserException($"上次没写完就断了：{half.Title}。先到「退回」里退掉那一次，再来写。");
                    var expected = file != null && File.Exists(file) ? Read(file).Difference?.Changes : null;
                    var (backup, written) = Exchange.Apply(server, other, expected);
                    reply = new Reply { Difference = written, Message = backup == null ? "表格和数据库一样，没有要写的。" : $"写好了，{backup.Title}。引擎重新读过，每一格都对，别的没动。" };
                    }
                    break;
                case "--退回":
                    Say("核对备份，退回…");
                    var chosen = Store.List(server).Find(b => Path.GetFullPath(b.Folder) == other) ?? throw new UserException("找不到这次备份：" + other);
                    using (ServerFolder.Hold(server)) reply = new Reply { Message = Store.Undo(server, chosen).Title + "，好了。" };
                    break;
                case "--体检":
                    var result = Checkup.Run(server, Say);
                    reply = new Reply { Lines = Report.Write(result, other), Message = "体检做完了" };
                    break;
                default: throw new UserException("不认识 " + args[0]);
            }
        }
        catch (UserException error) { reply = new Reply { Error = error.Message }; code = 2; }
        catch (Exception error) { reply = new Reply { Error = error.ToString(), Crashed = true }; code = 3; }
        output.WriteLine(reply.Error.Length > 0 ? reply.Error : reply.Message);
        foreach (string line in reply.Lines) output.WriteLine("　" + line);
        if (file == null && reply.Difference is { } shown)
        {
            foreach (string error in shown.Errors) output.WriteLine("填错：" + error);
            foreach (string note in shown.Notes) output.WriteLine("提醒：" + note);
            foreach (var c in shown.Changes) output.WriteLine($"{c.Table} {c.Key} {c.Who}　{c.Field}：{(c.Old.Length > 0 ? c.Old : "空")} → {(c.New.Length > 0 ? c.New : "空")}{(c.Note.Length > 0 ? "　" + c.Note : "")}");
        }
        output.Flush();
        if (file != null)
            try { File.WriteAllText(file, JsonSerializer.Serialize(reply, Json), new UTF8Encoding(false)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { output.WriteLine("结果写不进文件：" + error.Message); }
        return code;
    }

    public static Reply Read(string file)
    {
        try { return JsonSerializer.Deserialize<Reply>(File.ReadAllText(file)) ?? new Reply { Error = "没有回话", Crashed = true }; }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { return new Reply { Error = "做事的那个进程没有留下结果：" + error.Message, Crashed = true }; }
    }
}
