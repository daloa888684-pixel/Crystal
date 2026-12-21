using System.Data;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.Database
{
    internal static class DatabaseEditorText
    {
        internal static string Item(ItemInfo info)
        {
            if (info == null) return string.Empty;
            string baseName = info.BaseName;
            return WithOriginal(info.Name, DisplayNames.Item(info.Name, baseName), baseName);
        }

        internal static string Item(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            return name == "None" ? UiLocalizer.T("None") : Item(new ItemInfo { Name = name });
        }

        internal static string Monster(MonsterInfo info)
        {
            string baseName = info.BaseGameName;
            return WithOriginal(info.Name, DisplayNames.Monster(info.Name, baseName), baseName);
        }

        internal static string Monster(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            return Monster(new MonsterInfo { Name = name });
        }

        internal static string Map(MapInfo info) =>
            WithOriginal(string.IsNullOrEmpty(info.Title) ? info.FileName : info.Title,
                DisplayNames.Map(info.FileName, info.Title));

        internal static string Magic(string name) => WithOriginal(name, DisplayNames.Magic(name));
        internal static string Npc(string name) => WithOriginal(name, DisplayNames.NPC(name));
        internal static string Quest(string name) => WithOriginal(name, DisplayNames.Quest(name));

        internal static string QuestText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? string.Empty;
            string fullText = QuestLine(text);
            if (fullText != text) return fullText;

            // Keep the original line endings in mixed translated / untranslated messages.
            string[] pieces = Regex.Split(text, "(\r\n|\r|\n)");
            for (int i = 0; i < pieces.Length; i += 2)
                pieces[i] = QuestLine(pieces[i]);
            return string.Concat(pieces);
        }

        private static string QuestLine(string text)
        {
            string existing = DisplayNames.Text(text);
            if (existing != text || string.IsNullOrWhiteSpace(text)) return existing;

            string key = "QuestEditorText." + text.Trim();
            string translated = UiLocalizer.T(key);
            return translated == key ? text : translated;
        }

        internal static string EnumName(Enum value)
        {
            string name = value.ToString();
            if (value is global::Monster)
                return Monster(name);

            string key = value.GetType().Name + "." + name;
            string translated = UiLocalizer.T(key);
            return translated == key ? UiLocalizer.T(name) : translated;
        }

        internal static string MonsterAi(byte value)
        {
            string key = "MonsterAI." + value;
            string description = UiLocalizer.T(key);
            return description == key ? value.ToString() : $"{value} · {description}";
        }

        internal static string Mine(string name)
        {
            string key = "MineSet." + name;
            string translated = UiLocalizer.T(key);
            return translated == key ? name : translated;
        }

        internal static bool Matches(string value, string search) =>
            string.IsNullOrEmpty(search) || (!string.IsNullOrEmpty(value) &&
                value.Contains(search, StringComparison.OrdinalIgnoreCase));

        internal static void Format<T>(ListControl control, Func<T, string> format)
        {
            if (control is ComboBox combo) combo.DropDownWidth = Math.Max(combo.Width, 300);
            if (control is ListBox list) list.HorizontalScrollbar = true;
            control.FormattingEnabled = true;
            control.Format += (_, e) =>
            {
                if (e.ListItem is T value) e.Value = format(value);
            };
        }

        internal static TextBox AddSearchBox(ListBox list)
        {
            var box = new TextBox
            {
                Name = list.Name + "SearchBox",
                PlaceholderText = UiLocalizer.T("Search Chinese or English"),
                Location = list.Location,
                Width = list.Width,
                Anchor = list.Anchor & ~AnchorStyles.Bottom,
                TabIndex = list.TabIndex
            };
            int height = box.PreferredHeight + 4;
            list.SetBounds(list.Left, list.Top + height, list.Width, list.Height - height);
            list.Parent.Controls.Add(box);
            return box;
        }

        internal static void AddNameSearch(DataTable table, string nameColumn, Func<string, string> display)
        {
            var rawColumn = table.Columns[nameColumn];
            var searchColumn = table.Columns.Add("EditorSearchName", typeof(string));
            table.ColumnChanged += (_, e) =>
            {
                if (e.Column == rawColumn)
                    e.Row[searchColumn] = display(e.ProposedValue as string ?? string.Empty);
            };
        }

        internal static string NameFilter(string search)
        {
            string literal = string.Concat(search.Select(c => c switch
            {
                '\'' => "''",
                '[' => "[[]",
                ']' => "[]]",
                '%' => "[%]",
                '*' => "[*]",
                _ => c.ToString()
            }));

            return $"[EditorSearchName] LIKE '%{literal}%'";
        }

        private static string WithOriginal(string original, string translated, string fallback = null)
        {
            if (string.IsNullOrEmpty(translated) || translated == original || translated == fallback)
                return original ?? string.Empty;

            return $"{translated}（{original}）";
        }
    }

    // Paint the display text only. Editing, sorting and CSV continue to use the bound value.
    internal sealed class DatabaseEditorDisplayCell : DataGridViewTextBoxCell
    {
        private Func<object, string> _display;

        public DatabaseEditorDisplayCell()
        {
        }

        internal static void Use(DataGridViewTextBoxColumn column, Func<object, string> display)
        {
            var previous = (DataGridViewTextBoxCell)column.CellTemplate;
            column.CellTemplate = new DatabaseEditorDisplayCell
            {
                _display = display,
                MaxInputLength = previous.MaxInputLength,
                Style = previous.Style
            };
        }

        public override object Clone()
        {
            var clone = (DatabaseEditorDisplayCell)base.Clone();
            clone._display = _display;
            return clone;
        }

        protected override object GetFormattedValue(object value, int rowIndex, ref DataGridViewCellStyle cellStyle,
            System.ComponentModel.TypeConverter valueTypeConverter, System.ComponentModel.TypeConverter formattedValueTypeConverter,
            DataGridViewDataErrorContexts context)
        {
            if ((context & DataGridViewDataErrorContexts.Display) != 0 && value != null && value != DBNull.Value)
                return _display(value);

            return base.GetFormattedValue(value, rowIndex, ref cellStyle, valueTypeConverter, formattedValueTypeConverter, context);
        }

        public override void InitializeEditingControl(int rowIndex, object initialFormattedValue, DataGridViewCellStyle style)
        {
            object raw = GetValue(rowIndex);
            base.InitializeEditingControl(rowIndex, raw == DBNull.Value ? string.Empty : raw?.ToString(), style);
        }
    }
}
