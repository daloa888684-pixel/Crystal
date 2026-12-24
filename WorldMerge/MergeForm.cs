using System.Text;
using System.Text.Json;
using Server.WorldMerge;

namespace Crystal.ZoneMerge;

internal sealed class MergeForm : Form
{
    private readonly TextBox main = new() { Dock = DockStyle.Fill };
    private readonly TextBox secondary = new() { Dock = DockStyle.Fill };
    private readonly TextBox output = new() { Dock = DockStyle.Fill };
    private readonly TextBox suffix = new() { Width = 92, MaxLength = 6, Text = "B" };
    private readonly TextBox report = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Both,
        BackColor = Color.White, WordWrap = false
    };
    private readonly Button preflight = new() { Text = "开始预检", AutoSize = true };
    private readonly Button saveReport = new() { Text = "导出预检", AutoSize = true, Enabled = false };
    private readonly Button merge = new() { Text = "开始合并", AutoSize = true, Enabled = false };
    private readonly Label status = new() { Dock = DockStyle.Fill, AutoSize = true, Text = "请选两份停服备份和一个新输出目录。" };
    private readonly TableLayoutPanel fields = new() { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3 };
    private MergePreview preview;

    internal MergeForm()
    {
        Text = "雄哥合区工具";
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Microsoft YaHei UI", 10);
        MinimumSize = new Size(680, 450);
        ClientSize = new Size(900, 565);
        BackColor = Color.FromArgb(239, 244, 248);
        StartPosition = FormStartPosition.CenterScreen;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);
        var heading = new Label
        {
            Text = "区服数据合并", Font = new Font(Font, FontStyle.Bold), ForeColor = Color.FromArgb(22, 52, 79),
            AutoSize = true, Margin = new Padding(3, 0, 0, 14)
        };
        layout.Controls.Add(heading, 0, 0);
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        AddFolder("主区备份", main, 0);
        AddFolder("副区备份", secondary, 1);
        AddFolder("结果目录", output, 2);
        fields.Controls.Add(new Label { Text = "重名后缀", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 3);
        fields.Controls.Add(suffix, 1, 3);
        suffix.TextChanged += (_, _) => InvalidatePreview();
        layout.Controls.Add(fields, 0, 1);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 7, 0, 7) };
        buttons.Controls.AddRange(new Control[] { preflight, saveReport, merge });
        layout.Controls.Add(buttons, 0, 2);
        layout.Controls.Add(report, 0, 3);
        layout.Controls.Add(status, 0, 4);
        preflight.Click += async (_, _) => await PreviewAsync();
        merge.Click += async (_, _) => await MergeAsync();
        saveReport.Click += (_, _) => Export();
    }

    private void AddFolder(string name, TextBox field, int row)
    {
        var browse = new Button { Text = "选择…", AutoSize = true };
        browse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { Description = name, UseDescriptionForTitle = true };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            field.Text = field == output
                ? Path.Combine(dialog.SelectedPath, "合区结果-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"))
                : dialog.SelectedPath;
        };
        field.TextChanged += (_, _) => InvalidatePreview();
        fields.Controls.Add(new Label { Text = name, Anchor = AnchorStyles.Left, AutoSize = true }, 0, row);
        fields.Controls.Add(field, 1, row);
        fields.Controls.Add(browse, 2, row);
    }

    private void InvalidatePreview()
    {
        preview = null;
        merge.Enabled = false;
        saveReport.Enabled = false;
        report.Clear();
    }

    private void Busy(bool value)
    {
        fields.Enabled = preflight.Enabled = !value;
        merge.Enabled = saveReport.Enabled = !value && preview != null;
        UseWaitCursor = value;
    }

    private async Task PreviewAsync()
    {
        InvalidatePreview();
        var request = new MergeRequest(main.Text.Trim(), secondary.Text.Trim(), output.Text.Trim(), suffix.Text.Trim());
        Busy(true);
        status.Text = "正在清点备份和检查引用。";
        try
        {
            preview = await Task.Run(() => ZoneMergeTool.Preflight(request));
            ShowReport(preview.Report, "预检通过，可确认合并。");
        }
        catch (Exception error) { ShowFailure(error); }
        finally { Busy(false); }
    }

    private async Task MergeAsync()
    {
        if (preview == null || MessageBox.Show(this, "确认按预检报告合并并创建新的结果目录？",
                "确认合区", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        MergePreview approved = preview;
        Busy(true);
        status.Text = "正在自动备份、写入和回读。";
        try
        {
            MergeReport result = await Task.Run(() => ZoneMergeTool.Merge(approved));
            preview = null;
            ShowReport(result, "合并完成，结果和报告已写入新目录。");
        }
        catch (Exception error) { ShowFailure(error); }
        finally { Busy(false); }
    }

    private void ShowReport(MergeReport data, string message)
    {
        var text = new StringBuilder();
        text.AppendLine("数据项目 — 主区 / 副区 / 结果");
        foreach (MergeCount count in data.Counts) text.AppendLine($"{count.Kind}　{count.Main} / {count.Secondary} / {count.Output}");
        text.AppendLine().AppendLine("编号冲突及重名");
        foreach (var (kind, count) in data.IdConflicts) text.AppendLine($"{kind}编号冲突　{count}");
        foreach (MergeName name in data.Names) text.AppendLine($"{name.Zone}{name.Kind}　{name.Before} → {name.After}");
        text.AppendLine().AppendLine($"丢失数　{data.LostRecords}");
        foreach (string decision in data.Decisions) text.AppendLine(decision);
        report.Text = text.ToString();
        status.Text = message;
    }

    private void Export()
    {
        if (preview == null) return;
        using var picker = new SaveFileDialog { Filter = "JSON 报告|*.json", FileName = "合区预检.json", OverwritePrompt = true };
        if (picker.ShowDialog(this) == DialogResult.OK)
        {
            try
            {
                string path = ZoneMergeTool.ValidateReportPath(preview.Request, picker.FileName);
                File.WriteAllText(path, JsonSerializer.Serialize(preview.Report, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception error) { status.Text = error.Message; }
        }
    }

    private void ShowFailure(Exception error)
    {
        report.Text = error.Message;
        status.Text = "操作未完成，请查看报告。";
    }

    protected override void OnFormClosing(FormClosingEventArgs args)
    {
        if (!fields.Enabled) args.Cancel = true;
        base.OnFormClosing(args);
    }
}
