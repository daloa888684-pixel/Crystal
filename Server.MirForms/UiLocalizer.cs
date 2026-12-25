using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Server
{
    /// <summary>
    /// Translates the WinForms server GUI at runtime.
    /// Strings are looked up by their English text in Localization\{Settings.Language}.UI.json
    /// (for example Localization\Chinese.UI.json). When the file is missing or the language is
    /// English, nothing changes, so the designer files stay in English and remain easy to merge
    /// with upstream.
    /// </summary>
    public static class UiLocalizer
    {
        private static Dictionary<string, string> _map;
        private static readonly ConditionalWeakTable<Control, object> _hooked = new();

        private static Dictionary<string, string> Map
        {
            get
            {
                if (_map != null) return _map;
                _map = new Dictionary<string, string>(StringComparer.Ordinal);

                try
                {
                    string language = Settings.Language;
                    if (string.IsNullOrWhiteSpace(language) || language.Equals("English", StringComparison.OrdinalIgnoreCase))
                        return _map;

                    string path = Path.Combine(".", "Localization", language + ".UI.json");
                    if (!File.Exists(path)) return _map;

                    var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        foreach (var pair in loaded)
                        {
                            if (!string.IsNullOrEmpty(pair.Key) && !string.IsNullOrEmpty(pair.Value))
                                _map[pair.Key] = pair.Value;
                        }
                    }
                }
                catch
                {
                    // A broken translation file must never stop the server from starting.
                }

                return _map;
            }
        }

        public static bool Enabled => Map.Count > 0;

        /// <summary>Translate a single UI string. Returns the input when there is no translation.</summary>
        public static string T(string text)
        {
            if (string.IsNullOrEmpty(text) || !Enabled) return text;

            if (Map.TryGetValue(text, out var value)) return value;

            // Try again without surrounding whitespace, keeping the original padding.
            string trimmed = text.Trim();
            if (trimmed.Length != text.Length && trimmed.Length > 0 && Map.TryGetValue(trimmed, out value))
            {
                int start = text.IndexOf(trimmed, StringComparison.Ordinal);
                return text.Substring(0, start) + value + text.Substring(start + trimmed.Length);
            }

            return text;
        }

        /// <summary>Translate a format template (for example "Players: {0}") and fill it in.</summary>
        public static string F(string format, params object[] args) => string.Format(T(format), args);

        /// <summary>Translate a form or control and everything inside it.</summary>
        public static void Apply(Control root)
        {
            if (root == null) return;

            bool localize = Enabled;
            if (!localize && Settings.M2HintBackground.Length == 0) return;

            try
            {
                if (localize) ApplyControl(root);
                ApplyComponents(root, localize);
            }
            catch
            {
                // Translation is cosmetic; never let it break a form.
            }
        }

        private static void ApplyControl(Control control)
        {
            if (!(control is TextBoxBase || control is ComboBox || control is UpDownBase || control is DateTimePicker || control is ListBox))
                control.Text = T(control.Text);

            switch (control)
            {
                case ToolStrip strip:
                    ApplyItems(strip.Items);
                    break;
                case DataGridView grid:
                    foreach (DataGridViewColumn column in grid.Columns)
                    {
                        column.HeaderText = T(column.HeaderText);
                        column.ToolTipText = T(column.ToolTipText);
                    }
                    break;
                case ListView list:
                    foreach (ColumnHeader column in list.Columns)
                        column.Text = T(column.Text);
                    foreach (ListViewGroup group in list.Groups)
                        group.Header = T(group.Header);
                    break;
                case TextBoxBase textBox:
                    if (textBox is TextBox tb) tb.PlaceholderText = T(tb.PlaceholderText);
                    break;
            }

            if (control.ContextMenuStrip != null)
                ApplyItems(control.ContextMenuStrip.Items);

            foreach (Control child in control.Controls)
                ApplyControl(child);

            // Controls that are added later (for example rows built in code) get translated too.
            if (!_hooked.TryGetValue(control, out _))
            {
                _hooked.Add(control, null);
                control.ControlAdded += (s, e) => { try { ApplyControl(e.Control); } catch { } };
            }
        }

        private static void ApplyItems(ToolStripItemCollection items)
        {
            foreach (ToolStripItem item in items)
            {
                if (!(item is ToolStripTextBox || item is ToolStripComboBox))
                    item.Text = T(item.Text);
                item.ToolTipText = T(item.ToolTipText);

                if (item is ToolStripDropDownItem dropDown && dropDown.HasDropDownItems)
                    ApplyItems(dropDown.DropDownItems);
            }
        }

        // ToolTips and context menus that live in the form's fields rather than in Controls.
        private static void ApplyComponents(Control root, bool localize)
        {
            var fields = root.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

            var allControls = new List<Control>();
            Collect(root, allControls);

            foreach (var field in fields)
            {
                object value = field.GetValue(root);

                if (value is ToolTip toolTip)
                {
                    M2HintTheme.Apply(toolTip);
                    if (!localize) continue;

                    foreach (var control in allControls)
                    {
                        string tip = toolTip.GetToolTip(control);
                        if (!string.IsNullOrEmpty(tip))
                        {
                            string translated = T(tip);
                            if (!ReferenceEquals(tip, translated) && tip != translated)
                                toolTip.SetToolTip(control, translated);
                        }
                    }
                }
                else if (localize && value is ContextMenuStrip menu)
                {
                    ApplyItems(menu.Items);
                }
            }
        }

        private static void Collect(Control control, List<Control> list)
        {
            list.Add(control);
            foreach (Control child in control.Controls)
                Collect(child, list);
        }
    }
}
