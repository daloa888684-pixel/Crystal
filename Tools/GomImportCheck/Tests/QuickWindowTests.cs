#if WINDOWS
using GomImportCheck.App;
using GomImportCheck.Import;

namespace GomImportCheck.Tests;

/// <summary>Windows 下加 -p:WindowChecks=true 编译，再运行 --一键窗口自检。实际创建窗体并点击，不打开浏览器。</summary>
internal static class QuickWindowTests
{
    public static int Run(string work)
    {
        int count = 0;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using var window = new MainForm(null) { Opacity = 0, ShowInTaskbar = false };
                window.Shown += async (_, _) =>
                {
                    try { await CheckPage(window); }
                    catch (Exception e) { error = e; }
                    finally { Application.ExitThread(); }
                };
                Application.Run(window);
            }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) Console.Error.WriteLine(error);
        Console.WriteLine($"窗口通过 {count} 项，失败 {(error == null ? 0 : 1)} 项");
        return error == null && count > 0 ? 0 : 1;

        void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException(what);
            Console.WriteLine("通过 " + what);
            count++;
        }

        async Task CheckPage(MainForm window)
        {
            var tabs = window.Controls.OfType<TabControl>().Single();
            Check(tabs.TabCount >= 2 && tabs.SelectedIndex == 0 && tabs.TabPages[0].Text == "1 检查" &&
                tabs.TabPages[1].Text == "2 搬进引擎", "原有两页保留，打开时不自动试转");
            Check(tabs.TabCount == 3 && tabs.TabPages[2].Text.Contains("一键转"), "一键转有独立入口");
            tabs.SelectedIndex = 2;
            await Task.Yield();
            T Find<T>(string name) where T : Control => (T)tabs.TabPages[2].Controls.Find(name, true).Single();
            var page = tabs.TabPages[2].Controls.OfType<QuickPage>().Single();
            var source = Find<TextBox>("QuickSource");
            var output = Find<TextBox>("QuickOutput");
            var start = Find<Button>("QuickStart");
            var resume = Find<Button>("QuickResume");
            var load = Find<Button>("QuickLoad");
            var report = Find<Button>("QuickReport");
            var status = Find<Label>("QuickStatus");
            var details = Find<RichTextBox>("QuickDetails");
            async Task Finish()
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(3));
                while (!source.Enabled) await Task.Delay(50, limit.Token);
                Console.WriteLine(status.Text);
            }

            Check(!start.Enabled && !report.Enabled && !resume.Enabled, "未选版本时不能误点");
            Check(start.BackColor == SystemColors.Control, "按钮停用时使用系统浅底色");
            work = Directory.CreateDirectory(Path.Combine(work, "带 空格的项目")).FullName;
            string sample = Directory.CreateDirectory(Path.Combine(work, "一键用例")).FullName;
            source.Text = sample;
            Check(start.Enabled && output.Text.Length > 0 && !Path.Exists(output.Text) &&
                Path.GetDirectoryName(output.Text) == work, "只选版本就能得到独立的新路径");
            string fresh = output.Text;
            // 测试入口本身有控制台，实际窗口程序没有。用随项目一起生成的程序核对两条管道。
            var command = new System.Diagnostics.ProcessStartInfo(Path.ChangeExtension(typeof(QuickPage).Assembly.Location, ".exe"))
            {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8
            };
            string appOutput = Path.Combine(work, "窗口程序结果");
            foreach (string arg in new[] { QuickTrial.Argument, "--源", sample, "--输出", appOutput })
                command.ArgumentList.Add(arg);
            using (var child = System.Diagnostics.Process.Start(command)!)
            {
                var steps = child.StandardOutput.ReadToEndAsync();
                var reason = child.StandardError.ReadToEndAsync();
                await child.WaitForExitAsync();
                Check(child.ExitCode == 1 && (await steps).Contains(Path.Combine(appOutput, QuickTrial.ResultFile)) &&
                    (await reason).Contains("只读检查未完成") && !QuickTrial.Review(appOutput).Finished,
                    "无控制台的窗口程序能输出中文进度、报告位置和停止原因");
            }
            string occupied = Directory.CreateDirectory(Path.Combine(work, "其他目录")).FullName;
            File.WriteAllText(Path.Combine(occupied, "保留.txt"), "保留");
            output.Text = occupied;
            start.PerformClick();
            await Finish();
            Check(!report.Enabled && status.Text.Contains("已存在") && Directory.GetFileSystemEntries(occupied).Length == 1,
                "拒绝已有目标，没有写入错误文件");
            page.LoadJob(occupied);
            Check(!resume.Enabled && !report.Enabled && Directory.GetFileSystemEntries(occupied).Length == 1, "普通文件夹不能冒充历史任务");
            output.Text = fresh;
            start.PerformClick();
            tabs.SelectedIndex = 1;
            Check(tabs.SelectedIndex == 2 && !source.Enabled && !output.Enabled && !start.Enabled && !resume.Enabled,
                "运行时防止重复启动、改路径和切到手动搬入");
            window.Close();
            Check(!window.IsDisposed && page.Busy && !load.Enabled && status.Text.Contains("结束后"),
                "试转中点关闭不脱离试开进程");
            await Finish();
            Check(resume.Enabled && report.Enabled && status.Text.Contains("只读检查") &&
                File.Exists(Path.Combine(fresh, QuickTrial.ResultFile)), "中止后给出原因、报告和继续入口");
            string record = Path.Combine(fresh, "一键转进度.json");
            string before = File.ReadAllText(record);
            using (var again = new QuickPage())
            {
                again.LoadJob(fresh);
                Check(again.Controls.Find("QuickResume", true).Single().Enabled &&
                    again.Controls.Find("QuickSource", true).Single().Text == sample &&
                    again.Controls.Find("QuickOutput", true).Single().Text == fresh &&
                    again.Controls.Find("QuickDetails", true).Single().Text.Contains(QuickTrial.Review(fresh).Priorities[0]),
                    "重新打开一键转页可找回路径、原因和继续入口");
            }
            source.Text = occupied;
            Check(!report.Enabled && !resume.Enabled, "换到其他版本不复用未完成任务");
            page.LoadJob(fresh);
            Check(resume.Enabled && source.Text == sample && output.Text == fresh && before == File.ReadAllText(record),
                "找回任务不触发搬入或改写进度");
            QuickTrialTests.Version(work);
            resume.PerformClick();
            await Finish();
            Check(status.Text.Contains("基础玩法已走通") && report.Enabled && !resume.Enabled, "补好后沿用同一个任务走通");
            Check(details.Text.Contains("买入") && details.Text.Contains("打死") && details.Text.Contains("已正常停服") &&
                details.Text.Contains("先补"), "页内能读到买卖、击杀、停服和优先事项");
            string completed = File.ReadAllText(record);
            page.LoadJob(fresh);
            Check(report.Enabled && !resume.Enabled && completed == File.ReadAllText(record) &&
                QuickTrial.Review(fresh).Priorities.Take(3).All(details.Text.Contains),
                "已完成任务可回看，页内前三项和报告同源");
            window.Size = window.MinimumSize;
            await Task.Yield();
            foreach (var control in new Control[] { source, output, start, resume, load, report, status, details })
                Check(control.Visible && window.ClientRectangle.Contains(window.RectangleToClient(control.RectangleToScreen(control.ClientRectangle))),
                    $"最小窗口能看到 {control.Name}");
            Check(start.Text == "另转一份" && start.Enabled && start.BackColor != SystemColors.Control, "已完成后主按钮明确另建新任务");
            start.PerformClick();
            await Finish();
            Check(output.Text != fresh && Path.GetDirectoryName(output.Text) == work &&
                QuickTrial.Review(output.Text).Finished && completed == File.ReadAllText(record),
                "另转一份能在同一上级目录走通，不改写原结果");
            string prior = output.Text;
            source.Text = occupied;
            Check(output.Text != prior && !report.Enabled && !resume.Enabled, "换版本不再指向上次结果");
            tabs.SelectedIndex = 1;
            Check(tabs.SelectedIndex == 1, "结束后可切回手动搬入");
        }
    }
}
#endif