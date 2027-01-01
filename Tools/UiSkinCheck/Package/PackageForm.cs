namespace UiSkinPackage;

internal sealed class PackageForm : Form
{
    private readonly Label _title = new() { Text = "选择一套界面或打开界面包", AutoSize = true, Font = new Font("Microsoft YaHei UI", 15, FontStyle.Bold) };
    private readonly Label _detail = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ListBox _rows = new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, BorderStyle = BorderStyle.FixedSingle };
    private readonly Button _confirm = new() { AutoSize = true, Visible = false, Name = "Confirm", Padding = new Padding(14, 4, 14, 4) };
    private readonly Label _note = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Button _change = new() { Text = "更换客户端", AutoSize = true, Visible = false };
    private readonly FlowLayoutPanel _actions = new() { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
    private string? _client, _undo;
    private SkinPackage? _pack;
    private bool _install, _busy;

    public PackageForm(string? path)
    {
        Text = "界面包工具";
        Font = new Font("Microsoft YaHei UI", 10);
        BackColor = Color.White;
        ForeColor = Color.FromArgb(29, 47, 61);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(820, 555);
        MinimumSize = new Size(700, 505);
        var page = new TableLayoutPanel { Padding = new Padding(20), ColumnCount = 1, RowCount = 6, Dock = DockStyle.Fill };
        page.ColumnStyles.Add(new(SizeType.Percent, 100));
        page.RowStyles.Add(new(SizeType.AutoSize));
        page.RowStyles.Add(new(SizeType.Absolute, 48));
        page.RowStyles.Add(new(SizeType.Absolute, 36));
        page.RowStyles.Add(new(SizeType.Percent, 100));
        page.RowStyles.Add(new(SizeType.Absolute, 58));
        page.RowStyles.Add(new(SizeType.AutoSize));
        void ActionButton(string text, EventHandler click)
        {
            var button = new Button { Text = text, Padding = new Padding(8, 3, 8, 3), AutoSize = true, Margin = new Padding(2, 2, 12, 12) };
            button.Click += click;
            _actions.Controls.Add(button);
        }
        ActionButton("选择界面文件夹", (_, _) =>
        {
            if (Choose("请选择「界面」下的一套界面文件夹", AppContext.BaseDirectory) is { } folder)
                LoadSource(folder);
        });
        ActionButton("打开界面包", (_, _) =>
        {
            using var open = new OpenFileDialog { Title = "打开界面包", Filter = "界面包|*.界面包", RestoreDirectory = true };
            if (open.ShowDialog(this) == DialogResult.OK) LoadSource(open.FileName);
        });
        ActionButton("退回上次安装", (_, _) => SelectUndo());
        _confirm.Click += (_, _) => Confirm();
        _change.Click += (_, _) => ChangeClient();
        var footer = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        footer.Controls.AddRange([_confirm, _change]);
        page.Controls.Add(_actions, 0, 0);
        page.Controls.Add(_title, 0, 1);
        page.Controls.Add(_detail, 0, 2);
        page.Controls.Add(_rows, 0, 3);
        page.Controls.Add(_note, 0, 4);
        page.Controls.Add(footer, 0, 5);
        Controls.Add(page);
        FormClosing += (_, e) => { if (_busy) e.Cancel = true; };
        Shown += (_, _) =>
        {
            try { Start(path); }
            catch (Exception ex) { Failed(ex); }
        };
    }

    private void Start(string? path)
    {
        string root = AppContext.BaseDirectory;
        if (File.Exists(Path.Combine(root, "雄哥引擎客户端.exe"))) _client = root;
        else if (File.Exists(Path.Combine(root, "客户端", "雄哥引擎客户端.exe"))) _client = Path.Combine(root, "客户端");
        if (path != null) { LoadSource(path); return; }
        var available = Directory.EnumerateFiles(root, "*" + SkinPackage.Extension).Take(2).ToList();
        if (available.Count == 1) { LoadSource(available[0]); return; }
        string ui = SkinPaths.Plain(Path.Combine(_client ?? root, "界面"));
        if (available.Count == 0 && Directory.Exists(ui))
        {
            var skins = Directory.EnumerateDirectories(ui).Take(2).ToList();
            if (skins.Count == 1) { LoadSource(skins[0]); return; }
        }
        _rows.Items.Add("制作　选择「界面」下面的一套，体检后可以带着缺图打包。");
        _rows.Items.Add("安装　打开收到的界面包，核对套名和客户端目录后再安装。");
        _rows.Items.Add("退回　选择上次装过的套名，恢复改动前的文件。");
        _note.Text = "可以把套名文件夹或界面包拖到工具的程序图标上。";
    }

    private string? Choose(string text, string root)
    {
        using var choice = new FolderBrowserDialog { Description = text, UseDescriptionForTitle = true, InitialDirectory = root };
        return choice.ShowDialog(this) == DialogResult.OK ? choice.SelectedPath : null;
    }

    private void SetBusy(bool busy)
    {
        UseWaitCursor = _busy = busy;
        _actions.Enabled = _confirm.Enabled = _change.Enabled = !busy;
    }

    private void ResetView()
    {
        _confirm.Visible = _change.Visible = false;
        _pack = null;
        _undo = null;
        _rows.Items.Clear();
        _detail.Text = _note.Text = "";
    }

    private void Failed(Exception error)
    {
        ResetView();
        _title.Text = "这次操作未完成";
        _rows.Items.Add(error.Message);
        _note.Text = "请核对路径、文件和可用空间。关闭游戏后再试。";
    }

    private async void LoadSource(string path)
    {
        ResetView();
        SetBusy(true);
        try
        {
            _install = !Directory.Exists(path);
            _title.Text = _install ? "正在检查整套文件…" : "正在做界面体检…";
            _detail.Text = path;
            _pack = await Task.Run(() => _install ? SkinPackage.Open(path) : SkinPackage.Inspect(path));
            _title.Text = (_install ? "准备安装　" : "界面体检　") + _pack.Summary;
            _rows.BeginUpdate();
            try
            {
                foreach (string issue in _pack.Issues) _rows.Items.Add(issue);
                foreach (string key in _pack.Files.Keys) _rows.Items.Add("可用　" + key);
            }
            finally { _rows.EndUpdate(); }
            _change.Visible = _install;
            _confirm.Visible = _pack.Files.Count > 0;
            if (_install) ShowTarget();
            else
            {
                _confirm.Text = _pack.Issues.Count == 0 ? "保存界面包" : "已查看，仍然打包";
                _note.Text = _pack.Files.Count == 0 ? "没有可打包的文件，请先放好素材。" :
                    $"缺少 {_pack.Missing} 张可用图片，将沿用自带图。只打入上面标明「可用」的文件。";
            }
        }
        catch (Exception ex) { Failed(ex); }
        finally { SetBusy(false); }
    }

    private void ShowTarget()
    {
        _confirm.Text = _client == null ? "选择客户端" : "备份并安装";
        _note.Text = _client == null ? "请先选客户端程序所在的目录。" :
            $"将整套替换 {_client.TrimEnd(Path.DirectorySeparatorChar)}\\界面\\{_pack!.Name}\r\n请先关闭游戏。旧套独有的界面文件会退下，改动前自动备份。";
    }

    private void ChangeClient()
    {
        if (Choose("请选择客户端程序所在的目录", _client ?? AppContext.BaseDirectory) is not { } path) return;
        _client = path;
        ShowTarget();
    }

    private void SelectUndo()
    {
        if (Choose("请选择客户端「界面」下要退回的一套", _client ?? AppContext.BaseDirectory) is not { } path) return;
        try
        {
            ResetView();
            var folder = new DirectoryInfo(SkinPaths.Folder(path));
            if (folder.Parent?.Name != "界面" || folder.Parent.Parent == null)
                throw new InvalidDataException("请选择客户端「界面」下的套名文件夹。");
            _client = folder.Parent.Parent.FullName;
            _undo = SkinPaths.Name(folder.Name);
            _title.Text = "退回上次安装　" + _undo;
            _detail.Text = path;
            _rows.Items.Add("恢复上次替换的文件，移除上次新增的文件。");
            _rows.Items.Add("原文件或备份对不上时停止，不覆盖安装后手改的内容。");
            _note.Text = "请关闭游戏，核对上方位置后确认。";
            _confirm.Text = "确认退回";
            _confirm.Visible = true;
        }
        catch (Exception ex) { Failed(ex); }
    }

    private async void Confirm()
    {
        if (_undo == null && _install && _client == null) { ChangeClient(); return; }
        SetBusy(true);
        try
        {
            string result;
            if (_undo != null) result = await Task.Run(() => SkinInstall.Undo(_client!, _undo));
            else if (_install) result = await Task.Run(() => SkinInstall.Apply(_pack!, _client!));
            else
            {
                using var save = new SaveFileDialog
                {
                    Title = "保存界面包", Filter = "界面包|*.界面包", FileName = _pack!.Name + SkinPackage.Extension,
                    RestoreDirectory = true, OverwritePrompt = false
                };
                if (save.ShowDialog(this) != DialogResult.OK) return;
                await Task.Run(() => _pack.Save(save.FileName));
                result = "已保存到 " + save.FileName;
            }
            ResetView();
            _title.Text = "操作完成";
            _rows.Items.Add(result);
            _note.Text = "工具只安装文件，套名仍按客户端或服务端的界面设置选择。";
        }
        catch (Exception ex) { Failed(ex); }
        finally { SetBusy(false); }
    }
}
