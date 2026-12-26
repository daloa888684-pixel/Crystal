using System.Globalization;
using Server.MirEnvir;

namespace Server
{
    internal sealed partial class M2GroupedSettingsForm : Form
    {
        private readonly TabControl _tabs = new();
        private readonly Button _save = new() { Text = "保存本页" };
        private readonly Label _status = new() { AutoSize = true };
        private ToolTip _referenceTips;
        private readonly Dictionary<TabPage, (Action Save, string Hint)> _pages = new();
        private readonly Dictionary<string, M2FeatureIni> _documents = new(StringComparer.OrdinalIgnoreCase);

        internal enum Section { Game, Client, Performance, Buttons, Strengthening, Dungeons, Boss }

        public M2GroupedSettingsForm(Section section) : this(section, null) { }

        internal M2GroupedSettingsForm(Section section, string initialPage)
        {
            Controls.Add(_tabs);
            _save.Click += (_, _) => SavePage();
            _tabs.SelectedIndexChanged += (_, _) => RefreshFooter();
            Shown += (_, _) => RefreshFooter();
            switch (section)
            {
                case Section.Game:
                    Text = "游戏参数";
                    AddGamePages();
                    break;
                case Section.Client:
                    Text = "客户端设置";
                    AddClientPages();
                    break;
                case Section.Performance:
                    Text = "性能参数";
                    AddPerformancePage();
                    AddPerformanceMonitorPage();
                    break;
                case Section.Buttons:
                    Text = "主界面常驻按钮";
                    AddButtonsPage();
                    break;
                case Section.Strengthening:
                    Text = "装备强化";
                    AddStrengtheningPages();
                    break;
                case Section.Dungeons:
                    Text = "副本设置";
                    AddDungeonPages();
                    break;
                case Section.Boss:
                    Text = "BOSS 刷新与公告";
                    AddBossSettingsPages();
                    break;
            }

            var footer = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, Padding = new Padding(6) };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _status.Anchor = AnchorStyles.Left;
            _save.AutoSize = true;
            footer.Controls.Add(_status, 0, 0);
            footer.Controls.Add(_save, 1, 0);
            Controls.Add(footer);
            M2OptionLayout.ArrangeWindow(this, _tabs,
                section == Section.Performance ? new Size(925, 685) : new Size(925, 560), new Size(780, 420));
            if (initialPage != null)
                _tabs.SelectedTab = _tabs.TabPages.Cast<TabPage>().FirstOrDefault(page => page.Text == initialPage) ?? _tabs.SelectedTab;
            RefreshFooter();
        }

        private TabPage Page(string name, string hint, Action save = null)
        {
            var tab = new TabPage(name);
            _pages.Add(tab, (save, hint));
            _tabs.TabPages.Add(tab);
            return tab;
        }

        private void RefreshFooter()
        {
            if (_tabs.SelectedTab == null) return;
            var page = _pages[_tabs.SelectedTab];
            _save.Enabled = page.Save != null;
            _status.ForeColor = SystemColors.ControlText;
            _status.Text = page.Hint;
        }

        private void SavePage()
        {
            var page = _pages[_tabs.SelectedTab];
            if (page.Save == null) return;
            try
            {
                page.Save();
                _status.ForeColor = SystemColors.ControlText;
                _status.Text = "已保存。 " + page.Hint;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                _status.ForeColor = Color.Firebrick;
                _status.Text = $"保存失败。{ex.Message}";
            }
        }

        private Button Open(string caption, Func<Form> factory)
        {
            var button = new Button { AutoSize = true, Text = caption };
            button.Click += (_, _) =>
            {
                try
                {
                    using Form form = factory();
                    form.ShowDialog(this);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
                {
                    MessageBox.Show(this, ex.Message, caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            return button;
        }

        private GroupBox UnavailableGroup(string title, params string[] labels)
        {
            if (_referenceTips == null)
            {
                _referenceTips = new ToolTip { ShowAlways = true };
                Disposed += (_, _) => _referenceTips.Dispose();
            }
            return M2OptionLayout.UnavailableGroup(_referenceTips, title, labels);
        }

        private void IniPage(string name, string filename, string takesEffect, params (string Group, Field[] Fields)[] groups) =>
            IniPage(name, filename, takesEffect, Array.Empty<Control>(), groups);

        private void IniPage(string name, string filename, string takesEffect, Control[] referenceGroups,
            params (string Group, Field[] Fields)[] groups)
        {
            var ini = IniDocument(filename);
            var inputs = new List<(Field Field, Func<string> Read, string Original)>();
            Control[] boxes = groups.Select(group =>
            {
                var rows = group.Fields.Select(field =>
                {
                    string value = ini.Read(field.Section, field.Key, field.Default);
                    if (field.Kind == typeof(bool) && (filename is "Strengthen.ini" or "Dungeon.ini" or "MainButtons.ini" or "ExtraEquip.ini"))
                        value = value switch { "是" or "开" => "True", "否" or "关" => "False", _ => value };
                    if (field.Kind == typeof(bool) && filename == "Dungeon.ini")
                        value = value.ToLowerInvariant() switch { "yes" => "True", "no" => "False", _ => value };
                    (Control control, Func<string> read) = field.Input(value);
                    inputs.Add((field, read, read()));
                    return (field.Kind == typeof(bool) ? null : field.Label, control);
                }).ToArray();
                return (Control)M2OptionLayout.Group(group.Group, rows);
            }).Concat(referenceGroups).ToArray();

            var tab = Page(name, $"{filename} · {takesEffect}", () =>
            {
                var changes = inputs.Where(input => input.Read() != input.Original)
                    .Select(input => (input.Field.Section, input.Field.Key, input.Read())).ToArray();
                if (changes.Length == 0) return;
                foreach (var input in inputs.Where(input => input.Read() != input.Original))
                {
                    if (input.Field.IsValid != null && !input.Field.IsValid(input.Read()))
                        throw new InvalidOperationException($"{input.Field.Label}的输入格式不正确。");
                }
                if (filename == "AutoPlay.ini" && changes.Any(x => x.Section == "Panel"))
                    changes = changes.Append(("Panel", "Tuning", "默认值待调")).ToArray();
                if (filename == "ExtraEquip.ini" && changes.Any(x => x.Section == "Tooltip"))
                    changes = changes.Append(("Tooltip", "Tuning", "默认值待调")).ToArray();
                if (filename == "PickupSystem.ini" && changes.Any(x => x.Section is "Panel" or "NoticeItem" or "NoticeExperience" or "NoticeLevel"))
                    changes = changes.Append(("Panel", "Tuning", "默认值待调")).ToArray();
                if (filename == "GoodsSystem.ini" && name == "环境设置")
                    changes = changes.Append(("Console", "Tuning", "默认值待调")).ToArray();
                if (filename == "NewStats.ini" && changes.Any(x => x.Section == "DisplayNames"))
                    changes = changes.Append(("DisplayNames", "Tuning", "默认值待调")).ToArray();
                if (filename == "LevelLimits.ini")
                    changes = changes.Append(("Control", "Tuning", "默认值待调")).ToArray();
                if (filename == "PKRules.ini" && name == "人物死亡与坐标")
                {
                    // 旧区只配过 ExtraGold。修改金额时把此刻的勾选状态一并写入，防止未勾选就掉金币。
                    if (changes.Any(c => c.Key == "ExtraGold") && !changes.Any(c => c.Key == "DropGold"))
                        changes = changes.Append(("DeathProtection", "DropGold", inputs.Single(c => c.Field.Key == "DropGold").Read())).ToArray();
                    changes = changes.Append(("DeathProtection", "Tuning", "默认值待调")).ToArray();
                }
                if (filename == "PKRules.ini" && name == "PK 控制")
                    changes = changes.Append(("LevelProtection", "Tuning", "默认值待调")).ToArray();
                ini.Save(changes);
                if (filename == "GoodsSystem.ini" && name == "环境设置")
                {
                    Settings.ReloadGoodsPrices();
                    M2ConsoleOptions.Load();
                }
                var reload = filename switch
                {
                    "PKRules.ini" => Envir.ConfigurationReload.PkRules,
                    "GomAdminRates.ini" => Envir.ConfigurationReload.Rates,
                    "MainButtons.ini" => Envir.ConfigurationReload.MainButtons,
                    "ExtraEquip.ini" => Envir.ConfigurationReload.ExtraEquipment,
                    "NewStats.ini" => Envir.ConfigurationReload.NewStats,
                    "Strengthen.ini" => Envir.ConfigurationReload.Strengthening,
                    "Dungeon.ini" => Envir.ConfigurationReload.Dungeons,
                    "BossNotice.ini" => Envir.ConfigurationReload.BossNotice,
                    "BossTimer.ini" => Envir.ConfigurationReload.BossTimer,
                    _ => (Envir.ConfigurationReload?)null,
                };
                if (reload.HasValue) Envir.Main.ReloadConfiguration(reload.Value);
                for (int i = 0; i < inputs.Count; i++)
                {
                    var input = inputs[i];
                    inputs[i] = (input.Field, input.Read, input.Read());
                }
            });
            M2OptionLayout.ArrangePage(tab, boxes.Chunk(2).ToArray());
        }

        private M2FeatureIni IniDocument(string filename)
        {
            if (!_documents.TryGetValue(filename, out var ini))
            {
                bool exactKeys = filename is "AutoPlay.ini" or "PickupSystem.ini" or "ScriptLang.ini" or "BossTimer.ini" or "BossNotice.ini";
                _documents[filename] = ini = new M2FeatureIni(Path.Combine(Settings.ConfigPath, filename), exactKeys,
                    semicolonComments: filename == "NewStats.ini", spaceSemicolonComments: filename == "Dungeon.ini");
            }
            return ini;
        }

        private sealed record Field(string Label, string Section, string Key, string Default, Type Kind, int Min = 0, int Max = int.MaxValue,
            Func<string, bool> IsValid = null, (string Caption, string Value)[] Choices = null)
        {
            public (Control Control, Func<string> Read) Input(string value)
            {
                if (Choices != null)
                {
                    var options = Choices.ToList();
                    int selected = options.FindIndex(option => option.Value.Equals(value, StringComparison.OrdinalIgnoreCase));
                    if (selected < 0)
                    {
                        selected = options.Count;
                        options.Add(($"当前值 {value}", value));
                    }
                    var combo = new ComboBox { Name = Key, DropDownStyle = ComboBoxStyle.DropDownList };
                    combo.Items.AddRange(options.Select(option => (object)option.Caption).ToArray());
                    combo.SelectedIndex = selected;
                    return (combo, () => options[combo.SelectedIndex].Value);
                }
                if (Kind == typeof(bool))
                {
                    bool selected = bool.TryParse(value, out bool parsed) ? parsed : value switch
                    {
                        "1" => true,
                        "0" => false,
                        _ => Default == "True"
                    };
                    var check = new CheckBox { Name = Key, Text = Label, AutoSize = true, Checked = selected };
                    return (check, () => check.Checked.ToString());
                }
                if (Kind == typeof(int))
                {
                    int number = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
                        ? parsed : int.Parse(Default, CultureInfo.InvariantCulture);
                    var spinner = new NumericUpDown { Name = Key, Maximum = Max, Minimum = Min, Value = Math.Clamp(number, Min, Max) };
                    return (spinner, () => spinner.Value.ToString(CultureInfo.InvariantCulture));
                }
                var text = new TextBox { Name = Key, Text = value };
                return (text, () => text.Text);
            }
        }

        private static Field Flag(string label, string section, string key, bool value) => new(label, section, key, value.ToString(), typeof(bool));
        private static Field Number(string label, string section, string key, int value, int min, int max) =>
            new(label, section, key, value.ToString(CultureInfo.InvariantCulture), typeof(int), min, max);
        private static Field TextValue(string label, string section, string key, string value = "", Func<string, bool> isValid = null) =>
            new(label, section, key, value, typeof(string), IsValid: isValid);
        private static Field Choose(string label, string section, string key, string value, params (string, string)[] choices) =>
            new(label, section, key, value, typeof(string), Choices: choices);
    }
}
