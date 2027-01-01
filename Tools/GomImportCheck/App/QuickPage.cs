using System.Diagnostics;
using System.Reflection;
using System.Text;
using GomImportCheck.Import;

namespace GomImportCheck.App;

internal sealed class QuickPage : UserControl
{
    private readonly TextBox _source = new() { Name = "QuickSource", Dock = DockStyle.Fill, PlaceholderText = "把版本文件夹拖到这里，或点右边选择" };
    private readonly TextBox _output = new() { Name = "QuickOutput", Dock = DockStyle.Fill, PlaceholderText = "最后一级由工具新建" };
    private readonly Button _pick = ButtonOf("QuickPick", "选版本…"), _parent = ButtonOf("QuickParent", "换位置…");
    private readonly Button _start = ButtonOf("QuickStart", "一键转"), _resume = ButtonOf("QuickResume", "继续上次");
    private readonly Button _load = ButtonOf("QuickLoad", "找回任务…"), _report = ButtonOf("QuickReport", "看完整报告");
    private readonly Button _again = ButtonOf("QuickAgain", "再搬一次"), _undo = ButtonOf("QuickUndo", "撤回再搬");
    private readonly Label _status = new() { Name = "QuickStatus", Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly RichTextBox _details = new()
    {
        Name = "QuickDetails", Dock = DockStyle.Fill, ReadOnly = true, DetectUrls = false,
        BackColor = SystemColors.Window, BorderStyle = BorderStyle.None, ScrollBars = RichTextBoxScrollBars.Vertical
    };
    private readonly ProgressBar _bar = new() { Dock = DockStyle.Fill, Style = ProgressBarStyle.Marquee, Visible = false };
    private QuickTrial.Overview? _job;
    private bool _setting;
    public bool Busy { get; private set; }
    public string Version { set { if (!Busy) _source.Text = Clean(value); } }
    private static string Clean(string path) => path.Trim().Trim('"');
    private static Button ButtonOf(string name, string text) => new()
    {
        Name = name, Text = text, AutoSize = true, MinimumSize = new Size(98, 32), Margin = new Padding(0, 3, 8, 3)
    };

    public QuickPage()
    {
        AllowDrop = true;
        var page = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 6 };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 3; i++) page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 11));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.Controls.Add(new Label
        {
            Text = "只读检查  →  搬到新目录  →  本机试开  →  进游戏试走  →  停服并出报告",
            AutoSize = true, Padding = new Padding(0, 2, 0, 10)
        }, 0, 0);
        var paths = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, RowCount = 2, Margin = Padding.Empty };
        paths.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        paths.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        paths.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        void Row(int i, string label, TextBox path, Button choose)
        {
            paths.Controls.Add(new Label { Text = label, Anchor = AnchorStyles.Left, AutoSize = true }, 0, i);
            path.Margin = new Padding(6, 7, 9, 3);
            paths.Controls.Add(path, 1, i);
            paths.Controls.Add(choose, 2, i);
        }
        Row(0, "版本文件夹", _source, _pick);
        Row(1, "新结果目录", _output, _parent);
        page.Controls.Add(paths, 0, 1);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(3, 8, 0, 0) };
        _start.FlatStyle = FlatStyle.Flat;
        buttons.Controls.AddRange([_start, _resume, _load, _report, _again, _undo]);
        page.Controls.Add(buttons, 0, 2);
        page.Controls.Add(_status, 0, 3);
        page.Controls.Add(_bar, 0, 4);
        page.Controls.Add(_details, 0, 5);
        Controls.Add(page);

        _pick.Click += (_, _) => { if (Choose("选择原版本的文件夹") is { } path) Version = path; };
        _parent.Click += (_, _) => { if (Choose("选上级目录，工具会在里面另建一个新目录") is { } path) Suggest(path); };
        _load.Click += (_, _) => { if (Choose("选择上次的一键转结果目录") is { } path) LoadJob(path); };
        _start.Click += async (_, _) => await Run(false);
        _resume.Click += async (_, _) => await Run(true);
        _again.Click += async (_, _) => await Run(false, QuickTrial.Again);
        _undo.Click += async (_, _) => await Run(false, QuickTrial.Undo);
        _report.Click += (_, _) => OpenReport();
        _source.TextChanged += (_, _) => { if (!_setting) Suggest(); };
        _output.TextChanged += (_, _) => { if (!_setting) ResetResult(); };
        ResetResult();
    }

    private string? Choose(string title)
    {
        using var dialog = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = title, ShowNewFolderButton = false };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.SelectedPath : null;
    }

    private void Suggest(string? parent = null)
    {
        string source = Clean(_source.Text);
        try
        {
            string whole = source.Length > 0 ? GameVersion.Whole(source) : "";
            parent ??= Path.GetDirectoryName(whole);
            _output.Text = parent == null || whole.Length == 0 ? "" :
                Path.Combine(parent, $"{Path.GetFileName(whole)}_一键转_{DateTime.Now:yyyyMMdd_HHmmss_fff}");
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { _output.Clear(); }
        ResetResult();
    }

    private void ResetResult()
    {
        _job = null;
        Status("选好原版本，点“一键转”就能开始。", SystemColors.ControlText);
        _details.Text = "结果会放进新目录，原版保持不变。只在本机试开，不开外网和充值。\n\n" +
            "机器人会走动、点开 NPC、买卖并打怪。试完后，这里会列出能不能进游戏、缺什么和先补哪三样。\n\n" +
            "想接着上次做，点“找回任务”选上次的结果目录。";
        EnableActions();
    }

    private void Status(string text, Color colour)
    {
        _status.Text = text;
        _status.ForeColor = colour;
    }

    private void EnableActions()
    {
        _source.Enabled = _output.Enabled = _pick.Enabled = _load.Enabled = !Busy;
        _parent.Enabled = !Busy && Clean(_source.Text).Length > 0;
        _start.Enabled = _parent.Enabled && Clean(_output.Text).Length > 0;
        _start.Text = _job == null ? "一键转" : "另转一份";
        _start.BackColor = _start.Enabled ? Color.FromArgb(15, 99, 92) : SystemColors.Control;
        _start.ForeColor = _start.Enabled ? Color.White : SystemColors.ControlText;
        _resume.Enabled = !Busy && _job is { Finished: false };
        _report.Enabled = !Busy && _job != null && File.Exists(Path.Combine(_job.Root, QuickTrial.ResultFile));
        _again.Enabled = _undo.Enabled = !Busy && _job is { Finished: true };
        _bar.Visible = Busy;
    }

    internal void LoadJob(string path)
    {
        if (Busy) return;
        try { Display(QuickTrial.Review(path)); }
        catch (Exception error) { Explain(error.Message); }
        EnableActions();
    }

    private void Display(QuickTrial.Overview job)
    {
        _setting = true;
        try { _source.Text = job.Source; _output.Text = job.Root; }
        finally { _setting = false; }
        _job = job;
        Status(job.Heading, job.Finished ? Color.SeaGreen : Color.Firebrick);
        var text = new StringBuilder("缺什么，先补哪三样\n");
        if (job.Priorities.Length == 0) text.AppendLine("本次没有需要优先补的项目。");
        int number = 0;
        foreach (string line in job.Priorities.Take(3)) text.AppendLine($"{++number}. {line}");
        if (job.Priorities.Length > 3) text.AppendLine("其余提示请看完整报告。");
        if (!job.Finished) text.AppendLine("补好后点“继续上次”。原版有变化会先重新检查。");
        text.AppendLine().AppendLine("已完成的步骤");
        foreach (string line in job.Done) text.AppendLine("· " + line);
        text.AppendLine().Append("这是精简空库的本机试跑。正式使用前还要核对完整底板和客户端画面。");
        _details.Text = text.ToString();
        _details.Select(0, 0);
        _details.ScrollToCaret();
    }

    private void Explain(string why)
    {
        _job = null;
        Status(why, Color.Firebrick);
        _details.Text = why + "\n\n新任务请选择还不存在的目录。要继续未做完的任务，请点“找回任务”。";
    }

    private void OpenReport()
    {
        if (_job == null || Busy) return;
        try
        {
            var current = QuickTrial.Review(_job.Root);
            if (current.Source != _job.Source) throw new UserException("任务记录已变化，请重新找回任务。");
            Process.Start(new ProcessStartInfo(Path.Combine(current.Root, QuickTrial.ResultFile)) { UseShellExecute = true });
        }
        catch (Exception error) { Status("无法打开报告。" + error.Message, Color.Firebrick); }
    }

    internal void WaitToClose() => Status("正在试转，等本次试开正常结束后就能关闭。", Color.DarkGoldenrod);

    private async Task Run(bool resume, string? operation = null)
    {
        if (Busy || resume && _job is not { Finished: false }) return;
        if (operation == null && !resume && _job != null) Suggest(Path.GetDirectoryName(_job.Root));
        string source = Clean(_source.Text), destination = Clean(_output.Text);
        Busy = true;
        EnableActions();
        Status(operation == null ? resume ? "正在核对并继续上次任务…" : "正在本机试转…" : "正在核对停服和搬入清单…", SystemColors.ControlText);
        _details.Text = "正在准备，请稍候。";
        try
        {
            var info = new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            if (Path.GetFileNameWithoutExtension(info.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                info.ArgumentList.Add(Assembly.GetEntryAssembly()!.Location);
            string[] arguments = operation == null
                ? [QuickTrial.Argument, "--源", source, "--输出", destination]
                : [operation, "--输出", destination];
            foreach (var arg in arguments) info.ArgumentList.Add(arg);
            if (resume) info.ArgumentList.Add(QuickTrial.Resume);
            using var child = Process.Start(info) ?? throw new UserException("没能启动一键转。");
            var errors = child.StandardError.ReadToEndAsync();
            var recent = new Queue<string>();
            while (await child.StandardOutput.ReadLineAsync() is { } step)
            {
                if (step.Length == 0) continue;
                recent.Enqueue(step);
                if (recent.Count > 8) recent.Dequeue();
                _details.Text = string.Join(Environment.NewLine, recent);
            }
            await child.WaitForExitAsync();
            string reason = (await errors).Trim();
            if (operation != null)
            {
                if (child.ExitCode != 0) throw new UserException(reason.Length > 0 ? reason : "再搬未完成。");
                Status(operation == QuickTrial.Undo ? "已撤回" : "再搬完成", Color.SeaGreen);
                if (operation == QuickTrial.Again && recent.TryPeek(out _))
                {
                    string path = recent.Last();
                    if (File.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                }
            }
            else if (child.ExitCode is 0 or 1)
                Display(QuickTrial.Review(destination));
            else
                Explain(reason.Length > 0 ? reason : "这次试转没有完成，请核对目录。");
        }
        catch (Exception error)
        {
            if (operation == null) Explain(error.Message);
            else Status(error.Message, Color.Firebrick);
        }
        finally { Busy = false; EnableActions(); }
    }
}