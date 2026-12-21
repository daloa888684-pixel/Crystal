using System.Data;

namespace Server.Database
{
    // WinForms accessibility walks all bound rows and columns. Bound the view while keeping
    // the full data set available for search, sorting, saving and CSV.
    internal sealed class DatabaseEditorPages
    {
        internal const string ShowingColumn = "EditorPageVisible";
        internal const int PageSize = 32;

        private readonly DataGridView _grid;
        private readonly DataView _window;
        private readonly Button _previous;
        private readonly Button _next;
        private readonly Label _position;
        private int _page;

        internal DataView Results { get; }

        internal DatabaseEditorPages(DataGridView grid, DataTable table)
        {
            _grid = grid;
            table.Columns.Add(ShowingColumn, typeof(bool)).DefaultValue = true;
            Results = new DataView(table);
            _window = table.DefaultView;
            _window.RowFilter = $"[{ShowingColumn}] = true";
            _grid.DataSource = table;

            var bar = new FlowLayoutPanel
            {
                Name = "DatabaseEditorPager",
                Location = new Point(grid.Left, grid.Bottom - 31),
                Size = new Size(grid.Width, 31),
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom,
                WrapContents = false
            };
            _grid.Height -= bar.Height;
            _previous = new Button { Text = UiLocalizer.T("Previous page"), AutoSize = true };
            _next = new Button { Text = UiLocalizer.T("Next page"), AutoSize = true };
            _position = new Label { AutoSize = true, Margin = new Padding(8, 8, 0, 0) };
            bar.Controls.AddRange(new Control[] { _previous, _next, _position });
            grid.Parent.Controls.Add(bar);
            bar.BringToFront();

            _previous.Click += (_, _) => ShowPage(_page - 1);
            _next.Click += (_, _) => ShowPage(_page + 1);
            foreach (DataGridViewColumn column in grid.Columns)
                if (column.SortMode == DataGridViewColumnSortMode.Automatic)
                    column.SortMode = DataGridViewColumnSortMode.Programmatic;
            grid.ColumnHeaderMouseClick += Sort;
            grid.Disposed += (_, _) => Results.Dispose();
            ShowPage(0);
        }

        internal void Filter(string expression)
        {
            Results.RowFilter = expression;
            ShowPage(0);
        }

        internal void Refresh() => ShowPage(_page);

        private void ShowPage(int page)
        {
            if (!_grid.EndEdit()) return;
            (_grid.BindingContext[_grid.DataSource] as CurrencyManager)?.EndCurrentEdit();
            int pages = Math.Max(1, (Results.Count + PageSize - 1) / PageSize);
            _page = Math.Clamp(page, 0, pages - 1);

            var desired = Results.Cast<DataRowView>().Skip(_page * PageSize).Take(PageSize)
                .Select(entry => entry.Row).ToHashSet();
            var current = _window.Cast<DataRowView>().Select(entry => entry.Row).ToArray();

            _grid.SuspendLayout();
            try
            {
                foreach (DataRow row in current)
                    if (!desired.Contains(row)) row[ShowingColumn] = false;
                foreach (DataRow row in desired)
                    if (row.IsNull(ShowingColumn) || !(bool)row[ShowingColumn])
                        row[ShowingColumn] = true;
            }
            finally
            {
                _grid.ResumeLayout();
            }

            _previous.Enabled = _page > 0;
            _next.Enabled = _page + 1 < pages;
            _position.Text = UiLocalizer.F("Page {0}/{1} ({2} records)", _page + 1, pages, Results.Count);
        }

        private void Sort(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || e.ColumnIndex < 0 || !_grid.EndEdit()) return;
            var column = _grid.Columns[e.ColumnIndex];
            if (column.SortMode != DataGridViewColumnSortMode.Programmatic) return;

            var direction = column.HeaderCell.SortGlyphDirection == SortOrder.Ascending
                ? SortOrder.Descending : SortOrder.Ascending;
            string sort = $"[{column.DataPropertyName}] {(direction == SortOrder.Ascending ? "ASC" : "DESC")}";
            Results.Sort = sort;
            _window.Sort = sort;
            foreach (DataGridViewColumn other in _grid.Columns)
                if (other.SortMode != DataGridViewColumnSortMode.NotSortable)
                    other.HeaderCell.SortGlyphDirection = other == column ? direction : SortOrder.None;
            ShowPage(0);
        }
    }
}
