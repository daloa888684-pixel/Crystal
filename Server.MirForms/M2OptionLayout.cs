namespace Server
{
    internal static class M2OptionLayout
    {
        public static void ArrangeWindow(Form form, TabControl tabs, Size size, Size minimum)
        {
            form.StartPosition = FormStartPosition.CenterParent;
            form.FormBorderStyle = FormBorderStyle.Sizable;
            form.MinimizeBox = false;
            form.MaximizeBox = true;
            form.ClientSize = size;
            form.MinimumSize = minimum;
            form.Padding = new Padding(10);
            tabs.Dock = DockStyle.Fill;
            tabs.Padding = new Point(12, 5);
            form.Controls.SetChildIndex(tabs, 0);
        }

        public static void ArrangePage(TabPage page, params Control[][] groups)
        {
            var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var grid = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                Padding = new Padding(12),
                RowCount = groups.Length,
                ColumnCount = groups.Max(row => row.Length)
            };
            for (int i = 0; i < grid.ColumnCount; i++)
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / grid.ColumnCount));

            for (int row = 0; row < groups.Length; row++)
            {
                grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                for (int column = 0; column < groups[row].Length; column++)
                {
                    var group = groups[row][column];
                    group.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                    group.Margin = new Padding(4, 4, 8, 8);
                    grid.Controls.Add(group, column, row);
                    if (groups[row].Length == 1)
                        grid.SetColumnSpan(group, grid.ColumnCount);
                }
            }

            scroller.Controls.Add(grid);
            ReplacePageContents(page, scroller);
        }

        public static void ReplacePageContents(TabPage page, Control content)
        {
            // The existing inputs are already attached to their new containers.
            foreach (Control previous in page.Controls.Cast<Control>().ToArray())
                previous.Dispose();
            page.Controls.Add(content);
        }

        public static GroupBox UnavailableGroup(ToolTip hints, string title, params string[] labels)
        {
            M2HintTheme.Apply(hints);
            return Group(title, labels.Select(label =>
            {
                const string explanation = "暂未实现";
                var host = new Panel
                {
                    AccessibleName = label, AccessibleDescription = explanation, Height = 24, TabStop = false
                };
                host.Controls.Add(new TextBox
                {
                    Text = explanation, Dock = DockStyle.Fill, Enabled = false, TabStop = false
                });
                hints.SetToolTip(host, explanation);
                return (label, (Control)host);
            }).ToArray());
        }

        public static GroupBox Group(string title, params (string Caption, Control Field)[] fields)
        {
            var group = new GroupBox
            {
                Text = title,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(10, 8, 10, 8)
            };
            var table = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = fields.Length
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));

            for (int row = 0; row < fields.Length; row++)
            {
                (string caption, Control field) = fields[row];
                table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                field.Dock = DockStyle.None;
                field.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                field.Margin = new Padding(3, 4, 3, 4);
                field.TabIndex = row;

                if (caption == null)
                {
                    table.Controls.Add(field, 0, row);
                    table.SetColumnSpan(field, 2);
                }
                else
                {
                    var label = new Label
                    {
                        Text = caption,
                        AutoSize = true,
                        Anchor = AnchorStyles.Left,
                        Margin = new Padding(3)
                    };
                    table.Controls.Add(label, 0, row);
                    table.Controls.Add(field, 1, row);
                }
            }

            group.Controls.Add(table);
            return group;
        }

        public static void AddFooter(Form form, Control main, Control action, string hint = "")
        {
            var footer = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(3, 6, 0, 0),
                ColumnCount = 2,
                RowCount = 1
            };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            if (hint.Length > 0)
                footer.Controls.Add(new Label { Text = hint, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);

            action.AutoSize = true;
            action.MinimumSize = new Size(112, 32);
            action.Anchor = AnchorStyles.Right;
            footer.Controls.Add(action, 1, 0);
            form.Controls.Add(footer);
            form.Controls.SetChildIndex(main, 0);
        }
    }
}
