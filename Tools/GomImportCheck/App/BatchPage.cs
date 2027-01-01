
namespace GomImportCheck.App;

internal sealed class BatchPage : UserControl
{
    private readonly TextBox _folder = new() { Dock = DockStyle.Fill, PlaceholderText = "每个一级子文件夹作为一个版本" };
    private readonly Button _pick = new() { Text = "选择文件夹…", AutoSize = true };
    private readonly Button _scan = new() { Text = "扫描对比", AutoSize = true };
    private readonly Button _save = new() { Text = "另存 CSV…", AutoSize = true, Enabled = false };
    private readonly Label _status = new() { AutoSize = true, Padding = new Padding(3, 5, 3, 5) };
    private readonly DataGridView _table = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false
    };

    public bool Busy { get; private set; }
    public string ParentFolder { get => _folder.Text; set => _folder.Text = value; }

    public BatchPage()
    {
        int[] widths = [180, 65, 110, 80, 90, 65, 65, 90, 85, 90, 90, 375, 100, 250];
        for (int i = 0; i < BatchScanner.Columns.Count; i++)
            _table.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = BatchScanner.Columns[i].Header, Width = widths[i],
                SortMode = DataGridViewColumnSortMode.Automatic
            });
        _table.DefaultCellStyle.NullValue = "—";

        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4 };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 1; i < 4; i++) header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(_folder, 0, 0);
        header.Controls.Add(_pick, 1, 0);
        header.Controls.Add(_scan, 2, 0);
        header.Controls.Add(_save, 3, 0);
        header.Controls.Add(_status, 0, 1);
        header.SetColumnSpan(_status, 4);
        Controls.Add(_table);
        Controls.Add(header);

        _pick.Click += (_, _) =>
        {
            using var chooser = new FolderBrowserDialog
            {
                Description = "选择放了多个版本的上级文件夹", UseDescriptionForTitle = true,
                SelectedPath = Directory.Exists(ParentFolder) ? ParentFolder : ""
            };
            if (chooser.ShowDialog(this) == DialogResult.OK) ParentFolder = chooser.SelectedPath;
        };
        _folder.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            await ScanAsync();
        };
        _scan.Click += async (_, _) => await ScanAsync();
        _save.Click += (_, _) => Save();
    }

    private async Task ScanAsync()
    {
        if (Busy) return;
        string folder = ParentFolder.Trim().Trim('"');
        Busy = true;
        _scan.Enabled = _pick.Enabled = _folder.Enabled = _save.Enabled = false;
        _table.Rows.Clear();
        _status.Text = "正在读取版本文件夹…";
        IProgress<string> progress = new Progress<string>(text =>
        {
            if (!IsDisposed) _status.Text = text;
        });
        try
        {
            var rows = await Task.Run(() => BatchScanner.Scan(BatchScanner.ChildFolders(folder), progress.Report));
            if (IsDisposed) return;
            foreach (var row in rows)
            {
                int i = _table.Rows.Add(BatchScanner.Columns.Select(c => c.Value(row)).ToArray());
                _table.Rows[i].Tag = row;
            }
            _status.Text = rows.Count == 0
                ? "这个文件夹里没有可扫描的一级子文件夹。"
                : $"已列出 {rows.Count} 个版本。可自动搬含原样可用及可自动改写的条目。";
        }
        catch (Exception e) when (e is UserException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (!IsDisposed) _status.Text = e.Message;
        }
        finally
        {
            Busy = false;
            if (!IsDisposed)
            {
                _scan.Enabled = _pick.Enabled = _folder.Enabled = true;
                _save.Enabled = _table.Rows.Count != 0;
            }
        }
    }

    private void Save()
    {
        using var dialog = new SaveFileDialog { Filter = "CSV 表格 (*.csv)|*.csv", FileName = "版本对比.csv", AddExtension = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var rows = _table.Rows.Cast<DataGridViewRow>().Select(r => (VersionComparison)r.Tag!).ToArray();
            BatchScanner.SaveCsv(dialog.FileName, rows);
            _status.Text = $"已保存 {rows.Length} 个版本到 {Path.GetFileName(dialog.FileName)}。";
        }
        catch (Exception e) when (e is UserException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            _status.Text = e.Message;
        }
    }
}
