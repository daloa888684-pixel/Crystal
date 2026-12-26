using System.Diagnostics;

namespace PatchConverter.App;

internal sealed class MainForm : Form
{
    private readonly TextBox _source = new() { Dock = DockStyle.Fill, PlaceholderText = "把导出的图片文件夹拖到这个窗口里" };
    private readonly TextBox _output = new() { Dock = DockStyle.Fill };
    private readonly TextBox _base = new() { Dock = DockStyle.Fill, PlaceholderText = "选旧的 .Lib 所在的文件夹" };
    private readonly Label _baseLabel = MakeLabel("旧库在哪");
    private readonly Button _pickBase = MakeButton("选择…");
    private readonly RadioButton _new = new() { Text = "新建补丁库", AutoSize = true, Checked = true };
    private readonly RadioButton _merge = new() { Text = "合并进已有的库", AutoSize = true };
    private readonly RadioButton _rebuild = new() { Text = "重做（旧库先备份）", AutoSize = true };
    private readonly ComboBox _black = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
    private readonly CheckBox _tiny = new() { Text = "1×1 空白图当空号", AutoSize = true };
    private readonly CheckBox _keepFolders = new() { Text = "保留子文件夹", AutoSize = true };
    private readonly CheckBox _more = new() { Text = "认不出时：自己填格式", AutoSize = true };
    private readonly TextBox _nameTemplate = new() { Width = 230, PlaceholderText = "例如 {库}_{编号}" };
    private readonly TextBox _coordTemplate = new() { Width = 230, PlaceholderText = "例如 {编号},{X},{Y}" };
    private readonly FlowLayoutPanel _templates = new() { AutoSize = true, Dock = DockStyle.Fill, Visible = false, Margin = Padding.Empty };
    private readonly DataGridView _grid = new();
    private readonly Label _status = new() { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 4, 0, 4) };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Height = 18 };
    private readonly Button _detail = MakeButton("看问题清单");
    private readonly Button _openReport = MakeButton("看报告");
    private readonly Button _openOutput = MakeButton("打开输出文件夹");
    private readonly Button _start = MakeButton("开始转换");
    private readonly TableLayoutPanel _inputs = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };

    private ScanResult? _scan;
    private CancellationTokenSource? _work;
    private bool _converting;
    private string _suggestedOutput = "", _reportPath = "";

    public MainForm(string? start)
    {
        Text = "雄哥引擎 补丁转换工具（PNG → .Lib）";
        Font = new Font("Microsoft YaHei UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(900, 600);
        MinimumSize = new Size(760, 480);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;

        BuildLayout();

        DragEnter += (_, e) => e.Effect = !_converting && e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths) SetSource(paths[0]);
        };
        Shown += (_, _) =>
        {
            if (start != null) SetSource(start);
            else ShowIdle();
        };
        FormClosing += (_, e) =>
        {
            if (!_converting) return;
            e.Cancel = MessageBox.Show(this, "还没转完，要停下来关掉吗？没转完的那个库不会留下半成品。", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes;
            if (!e.Cancel) _work?.Cancel();
        };
    }

    private static Label MakeLabel(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 6, 3) };
    private static Button MakeButton(string text) => new() { Text = text, AutoSize = true, MinimumSize = new Size(96, 30), Margin = new Padding(6, 3, 0, 3) };

    private static FlowLayoutPanel Flow(params Control[] controls)
    {
        var panel = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
        panel.Controls.AddRange(controls);
        return panel;
    }

    private void BuildLayout()
    {
        _black.Items.AddRange(["纯黑：自动（推荐）", "纯黑：全部变透明", "纯黑：保留黑色"]);
        _black.SelectedIndex = 0;

        var pickSource = MakeButton("选择…");
        var pickOutput = MakeButton("选择…");
        pickSource.Click += (_, _) => { if (PickFolder(_source.Text) is { } path) SetSource(path); };
        pickOutput.Click += (_, _) => { if (PickFolder(_output.Text) is { } path) _output.Text = path; };
        _source.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            SetSource(_source.Text);
        };

        _inputs.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _inputs.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _inputs.Controls.Add(MakeLabel("1. 图片文件夹"), 0, 0);
        _inputs.Controls.Add(_source, 1, 0);
        _inputs.Controls.Add(pickSource, 2, 0);
        _inputs.Controls.Add(MakeLabel("2. 输出到"), 0, 1);
        _inputs.Controls.Add(_output, 1, 1);
        _inputs.Controls.Add(pickOutput, 2, 1);
        _inputs.Controls.Add(MakeLabel("3. 方式"), 0, 2);
        _inputs.Controls.Add(Flow(_new, _merge, _rebuild), 1, 2);
        _inputs.Controls.Add(_baseLabel, 0, 3);
        _inputs.Controls.Add(_base, 1, 3);
        _inputs.Controls.Add(_pickBase, 2, 3);
        _baseLabel.Visible = _base.Visible = _pickBase.Visible = false;
        _pickBase.Click += (_, _) => { if (PickFolder(_base.Text) is { } path) _base.Text = path; };
        _inputs.Controls.Add(MakeLabel("选项"), 0, 4);
        _inputs.Controls.Add(Flow(_black, _tiny, _keepFolders, _more), 1, 4);

        var rescan = MakeButton("重新识别");
        rescan.Click += async (_, _) => await ScanAsync();
        _templates.Controls.AddRange([MakeLabel("文件名格式"), _nameTemplate, MakeLabel("坐标每行格式"), _coordTemplate, rescan]);
        _inputs.Controls.Add(_templates, 1, 5);

        _more.CheckedChanged += async (_, _) =>
        {
            _templates.Visible = _more.Checked;
            if (!_more.Checked && (_nameTemplate.Text + _coordTemplate.Text).Trim().Length > 0) await ScanAsync();
        };
        _keepFolders.CheckedChanged += async (_, _) => await ScanAsync();
        _merge.CheckedChanged += (_, _) => ModeChanged();

        _grid.Dock = DockStyle.Fill;
        _grid.AllowUserToAddRows = _grid.AllowUserToDeleteRows = _grid.AllowUserToResizeRows = false;
        _grid.RowHeadersVisible = false;
        _grid.BackgroundColor = SystemColors.Window;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        _grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "转", Width = 40 });
        AddColumn("库名（可以改）", 170, false);
        AddColumn("图片", 65);
        AddColumn("编号", 110);
        AddColumn("空号", 65);
        AddColumn("没坐标", 70);
        AddColumn("1×1 小图", 85);
        AddColumn("说明", 200);
        _grid.Columns[^1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        _grid.Columns[^1].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewCheckBoxCell) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].Tag is not LibraryPlan plan) return;
            var value = _grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value;
            if (e.ColumnIndex == 0) plan.Selected = value is true;
            if (e.ColumnIndex == 1) plan.Name = value as string ?? "";
        };

        _detail.Click += (_, _) => ShowProblems();
        _openReport.Click += (_, _) => Open(_reportPath);
        _openOutput.Click += (_, _) => Open(_output.Text);
        _start.Click += async (_, _) => await ConvertAsync();
        _start.Font = new Font(Font, FontStyle.Bold);

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty };
        buttons.Controls.AddRange([_start, _openOutput, _openReport, _detail]);
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 1 };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        // 文字长了自动换行，不会伸到窗口外面
        bottom.SizeChanged += (_, _) => _status.MaximumSize = new Size(Math.Max(100, bottom.ClientSize.Width - 10), 0);
        bottom.Controls.Add(_status);
        bottom.Controls.Add(_progress);
        bottom.Controls.Add(buttons);

        Padding = new Padding(10);
        Controls.Add(_grid);
        Controls.Add(bottom);
        Controls.Add(_inputs);
    }

    private void AddColumn(string title, int width, bool readOnly = true) =>
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = title, Width = width, ReadOnly = readOnly, SortMode = DataGridViewColumnSortMode.NotSortable });

    private ConvertOptions Options => new()
    {
        Mode = _merge.Checked ? ConvertMode.Merge : _rebuild.Checked ? ConvertMode.Rebuild : ConvertMode.New,
        BaseDir = _merge.Checked ? _base.Text.Trim().Trim('"') : "",
        Black = (BlackMode)_black.SelectedIndex,
        TinyBlankAsEmpty = _tiny.Checked,
        KeepFolders = _keepFolders.Checked,
        NameTemplate = _more.Checked ? _nameTemplate.Text.Trim() : "",
        CoordTemplate = _more.Checked ? _coordTemplate.Text.Trim() : ""
    };

    private void ModeChanged()
    {
        _baseLabel.Visible = _base.Visible = _pickBase.Visible = _merge.Checked;
        if (_merge.Checked) ShowIdle("旧库只读不改，合并好的整个库存到“输出到”。想直接改旧库，就把两个都选成同一个文件夹，改之前会自动备份。");
    }

    private string? PickFolder(string current)
    {
        using var dialog = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = "选择文件夹" };
        if (Directory.Exists(current)) dialog.SelectedPath = current;
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.SelectedPath : null;
    }

    private async void SetSource(string path)
    {
        path = path.Trim().Trim('"');
        if (File.Exists(path)) path = Path.GetDirectoryName(Path.GetFullPath(path))!;
        if (!Directory.Exists(path))
        {
            Warn($"找不到这个文件夹：{path}");
            return;
        }
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        _source.Text = path;

        bool untouched = _output.Text.Trim().Length == 0 || _output.Text == _suggestedOutput;
        string? parent = Path.GetDirectoryName(path);
        _suggestedOutput = parent == null ? Path.Combine(path, "转换结果") : Path.Combine(parent, Path.GetFileName(path) + "_转换结果");
        if (untouched) _output.Text = _suggestedOutput;
        await ScanAsync();
    }

    private async Task ScanAsync()
    {
        string source = _source.Text;
        if (_converting || !Directory.Exists(source)) return;

        _work?.Cancel();
        var work = _work = new CancellationTokenSource();
        _scan = null;
        _reportPath = "";
        _grid.Rows.Clear();
        ShowIdle("正在看文件夹里有什么……");
        _progress.Style = ProgressBarStyle.Marquee;
        var options = Options;

        try
        {
            var scan = await Task.Run(() => Scanner.Scan(source, options, work.Token));
            if (work != _work) return;
            _scan = scan;
            foreach (var plan in scan.Libraries)
            {
                int row = _grid.Rows.Add(plan.Selected, plan.Name, plan.Images.Count, $"{plan.MinIndex}-{plan.MaxIndex}", plan.Gaps, plan.NoCoord, plan.Tiny, string.Join("；", plan.Notes));
                _grid.Rows[row].Tag = plan;
            }

            int problems = scan.UnknownNames.Count + scan.BadImages.Count + scan.CoordProblems.Count;
            string text = scan.Libraries.Count == 0 ? "没有找到能转换的图片。" : $"找到 {scan.Libraries.Count} 个库、{scan.Libraries.Sum(l => l.Images.Count)} 张图。先看一眼库名和编号对不对，再点“开始转换”。";
            if (problems > 0) text += $"\n有 {problems} 处认不出或有问题，点“看问题清单”。";
            ShowIdle(text);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is UserException or IOException or UnauthorizedAccessException)
        {
            if (work == _work)
            {
                string message = ex is UserException ? ex.Message : "看文件夹时出错，可能没有权限打开：" + ex.Message;
                ShowIdle(message);
                Warn(message);
            }
        }
        finally
        {
            if (work == _work) _progress.Style = ProgressBarStyle.Blocks;
        }
    }

    private async Task ConvertAsync()
    {
        _grid.EndEdit();
        if (_scan is not { } scan) return;
        string output = _output.Text.Trim().Trim('"');
        if (output.Length == 0)
        {
            Warn("先选输出文件夹。");
            return;
        }
        if (_merge.Checked && Options.BaseDir.Length == 0)
        {
            Warn("先选旧的 .Lib 所在的文件夹。");
            return;
        }
        if (!scan.Libraries.Any(l => l.Selected))
        {
            Warn("一个库都没有勾选。");
            return;
        }

        _work = new CancellationTokenSource();
        var token = _work.Token;
        var options = Options;
        _converting = true;
        _inputs.Enabled = _grid.Enabled = false;
        _progress.Value = 0;
        ShowIdle("正在转换……");
        var progress = new Progress<ConvertProgress>(p =>
        {
            if (!_converting) return;
            _progress.Maximum = Math.Max(1, p.Total);
            _progress.Value = Math.Clamp(p.Done, 0, _progress.Maximum);
            _status.Text = $"正在转换 {p.Library}：{p.Done} / {p.Total}";
        });

        string text;
        try
        {
            var result = await Task.Run(() => Converter.Convert(scan, output, options, progress, token));
            _reportPath = result.ReportPath;
            var failed = result.Libraries.Where(l => l.Status == LibraryStatus.Failed).ToList();
            bool any = result.Libraries.Any(l => l.OutputPath.Length > 0);
            text = (any ? "转换完成。" : "没有转成。") + Report.Summary(result);
            if (failed.Count > 0) text += $"\n{failed[0].Name}：{failed[0].Error}";
            text += result.HasProblems ? "\n有需要你看一下的地方，点“看报告”。" : "\n全部正常，写完以后已经重新读过一遍核对。";
            _progress.Value = any ? _progress.Maximum : 0;
        }
        catch (OperationCanceledException) { text = "已经停下。"; }
        catch (Exception ex) when (ex is UserException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            text = "没有转成：" + (ex is UserException ? ex.Message : "写文件时出错。系统的说法：" + ex.Message);
        }
        finally
        {
            _converting = false;
            if (!IsDisposed) _inputs.Enabled = _grid.Enabled = true;
        }
        if (IsDisposed) return;
        ShowIdle(text);
        if (text.StartsWith("没有转成")) Warn(text);
    }

    private void ShowIdle(string? text = null)
    {
        _status.Text = text ?? "把导出的图片文件夹拖进来。一个文件夹做成一个库，文件夹名就是库名，例如 Prguse、Hum。";
        _start.Enabled = !_converting && _scan is { Libraries.Count: > 0 };
        _detail.Visible = _scan is { } s && s.UnknownNames.Count + s.BadImages.Count + s.CoordProblems.Count > 0;
        _openReport.Visible = !_converting && _reportPath.Length > 0;
        _openOutput.Visible = !_converting && _reportPath.Length > 0;
    }

    private void ShowProblems()
    {
        if (_scan is not { } scan) return;
        string Show(string path) => Path.GetRelativePath(scan.Source, path);
        var lines = new List<string>();
        void Add(string title, IEnumerable<string> items)
        {
            var all = items.ToList();
            if (all.Count > 0) lines.AddRange([$"==== {title}（{all.Count}） ====", .. all, ""]);
        }
        Add("认不出编号的图片", scan.UnknownNames.Select(n => $"{Show(n.File)}：{n.Reason}"));
        Add("打不开的图片", scan.BadImages.Select(n => $"{Show(n.File)}：{n.Reason}"));
        Add("坐标文件的问题", scan.CoordProblems);

        using var form = new Form { Text = "问题清单", ClientSize = new Size(760, 460), StartPosition = FormStartPosition.CenterParent, Font = Font, MinimizeBox = false, ShowInTaskbar = false };
        var box = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Text = string.Join("\r\n", lines), BackColor = SystemColors.Window };
        box.Select(0, 0);
        form.Controls.Add(box);
        form.ShowDialog(this);
    }

    private void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { Warn($"打不开：{path}\n{ex.Message}"); }
    }

    private void Warn(string text) => MessageBox.Show(this, text, "补丁转换工具", MessageBoxButtons.OK, MessageBoxIcon.Warning);
}
