namespace GomImportCheck.Import;

/// <summary>从空库跑一遍。窗口和命令行使用同一入口，每个任务在独立进程里运行。</summary>
public static class QuickTrial
{
    public const string Argument = "--一键转";
    public const string Resume = "--继续";
    public const string ResultFile = QuickFolders.Page;

    public sealed record Overview(string Source, string Root, bool Finished, string Heading, string[] Priorities, string[] Done, string Pictures = "");

    public static Overview Review(string destination) => QuickResult.Describe(QuickFolders.Inspect(destination));

    public static bool Handles(string[] args) => args.Any(a => a is Argument or Resume or QuickHost.Argument);

    public static int Command(string[] args)
    {
        if (args is [QuickHost.Argument]) return QuickHost.Serve();
        // 窗口程序没有控制台，设置控制台代码页会报句柄无效。只给重定向的管道指定编码。
        static StreamWriter Utf8(Stream stream) => new(stream, new System.Text.UTF8Encoding(false)) { AutoFlush = true };
        if (Console.IsOutputRedirected) Console.SetOut(Utf8(Console.OpenStandardOutput()));
        if (Console.IsErrorRedirected) Console.SetError(Utf8(Console.OpenStandardError()));
        try
        {
            const string help = "用法：--一键转 --源 版本文件夹 --输出 新目录 [--图片 导图文件夹] [--继续]。";
            if (args is not [Argument, "--源", var source, "--输出", var output, ..])
                throw new UserException(help);
            var (resume, pictures) = args[5..] switch
            {
                [] => (false, (string?)null),
                [Resume] => (true, null),
                ["--图片", var path] => (false, path),
                ["--图片", var path, Resume] => (true, path),
                _ => throw new UserException(help)
            };
            if (pictures != null)
            {
                pictures = Path.GetFullPath(pictures);
                if (!Directory.Exists(pictures)) throw new UserException("找不到导图文件夹。");
            }
            using var job = QuickFolders.Open(source, output, resume);
            if (pictures != null && !string.Equals(job.State.Pictures, pictures, StringComparison.OrdinalIgnoreCase))
            {
                job.State.Pictures = pictures;
                job.State.Original = "";
            }
            return Run(job).GetAwaiter().GetResult();
        }
        catch (Exception e)
        {
            // 目标还没验过时不向它写错误文件，也不在程序旁边落文件。
            Console.Error.WriteLine(e.Message);
            return 2;
        }
    }

    private static async Task<int> Run(QuickFolders job)
    {
        var state = job.State;
        state.Attempt++;
        state.Problem = "";
        string? tmp = Environment.GetEnvironmentVariable("TMP"), temp = Environment.GetEnvironmentVariable("TEMP"),
            unix = Environment.GetEnvironmentVariable("TMPDIR");
        void ReportStep(string text) { state.Done.Add(text); Console.WriteLine(text); }
        string failure = "";
        try
        {
            foreach (string key in new[] { "TEMP", "TMP", "TMPDIR" }) Environment.SetEnvironmentVariable(key, job.Root);
            string stamp = QuickFolders.Stamp(state.Source, false);
            if (state.Original != stamp)
            {
                state.Done.Clear();
                state.Missing.Clear();
                state.Step = QuickStep.Check;
                state.CheckNumber = state.Batch = 0;
                state.Original = stamp;
                state.Seal = "";
            }
            else if (state.Step is QuickStep.Start or QuickStep.Play)
            {
                state.Done = state.Done.Take(2).ToList();
                ReportStep($"从{QuickResult.Stage(state.Step)}继续，沿用第 {state.Batch} 批搬入结果。");
            }
            job.Save();
            if (state.Step is QuickStep.Check or QuickStep.Convert)
            {
                // 续跑搬入时仍在内存里解析版本，不重写前一次的检查明细。
                var scan = Scanner.Scan(state.Source, Console.WriteLine, state.Pictures);
                if (state.Step == QuickStep.Check)
                {
                    state.CheckNumber = state.Attempt;
                    state.Missing = QuickResult.Issues(scan.Checks, scan).ToList();
                    Report.Write(scan, Path.Combine(job.Root, $"检查-{state.CheckNumber}"), quick: true);
                    string absent = string.Join("、", new[] { (scan.Database.ItemTables.Count, "物品表 StdItems"),
                        (scan.Database.MonsterTables.Count, "怪物表 Monster") }.Where(p => p.Count == 0).Select(p => p.Item2));
                    if (absent.Length > 0) throw new UserException($"没读到{absent}。{GomDatabase.HowToExport}");
                    if (!scan.Checks.CanStart) throw new UserException(scan.Checks.Title + "。" + scan.Checks.Advice);
                    ReportStep("只读检查完成，物品、怪物和出生点已核对。");
                    state.Step = QuickStep.Convert;
                    job.Save();
                }
                state.Batch = state.Attempt;
                if (Path.Exists(job.CopyRoot)) throw new UserException("搬入目录已有内容，请另用新目录。");
                var moved = Importer.RunFresh(scan, job.CopyRoot, Console.WriteLine);
                ImportReport.Write(moved, quick: true);
                state.Missing = QuickResult.Issues(moved.Checks, scan).Concat(ImportReport.First(moved)).Distinct().ToList();
                var verdict = ImportReport.Conclusion(moved);
                if (!verdict.Good || moved.TestServer != job.Server)
                    throw new UserException(verdict.Title + "。" + verdict.Text);
                if (QuickFolders.Stamp(state.Source, false) != stamp) throw new UserException("版本在搬入期间变了，请重新检查。");
                Isolate(job.Server);
                state.Seal = QuickFolders.Stamp(job.Server, true);
                ReportStep($"已用空库搬入第 {state.Batch} 批，沿用默认外观编号。");
                state.Step = QuickStep.Start;
                job.Save();
            }
            await QuickHost.Visit(job, ReportStep);
            state.Step = QuickStep.Finished;
        }
        catch (Exception e)
        {
            failure = e is OperationCanceledException ? "本机试开超时，请检查地图、刷怪和开服日志。" : e.Message;
            Console.Error.WriteLine($"{QuickResult.Stage(state.Step)}未完成。{failure}");
        }
        finally
        {
            Environment.SetEnvironmentVariable("TMP", tmp);
            Environment.SetEnvironmentVariable("TEMP", temp);
            Environment.SetEnvironmentVariable("TMPDIR", unix);
        }
        state.Problem = failure;
        job.Save();
        QuickResult.Write(job);
        Console.WriteLine(Path.Combine(job.Root, ResultFile));
        return state.Step == QuickStep.Finished ? 0 : 1;
    }

    private static void Isolate(string folder)
    {
        string config = Directory.CreateDirectory(Path.Combine(folder, "Configs")).FullName;
        var main = new InIReader(Path.Combine(config, "Setup.ini"));
        main.Write("Network", "IPAddress", "127.0.0.47");
        main.Write("Network", "Port", 0);
        main.Write("Network", "StartHTTPService", false);
        main.Write("General", "TestServer", true);
        File.WriteAllText(Path.Combine(config, "Recharge.ini"), "[General]\r\nEnabled=False\r\n");
        File.WriteAllText(Path.Combine(config, "CrossSiege.ini"), "[CrossSiege]\r\nEnabled=False\r\n");
    }
}