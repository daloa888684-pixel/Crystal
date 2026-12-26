using Rules = Server.MirEnvir.EquipmentQualityTables;

namespace Server;

public partial class BalanceConfigForm
{
    private void AddQualityPage(Button random)
    {
        var page = new TabPage("极品机率对照");
        tabControl1.TabPages.Add(page);
        M2FeatureIni ini;
        Rules rules;
        try
        {
            ini = new M2FeatureIni(Rules.PathName, exactKeys: false);
            rules = Rules.Read(ini.Read);
        }
        catch (Exception ex)
        {
            M2OptionLayout.ArrangePage(page, [new Label { AutoSize = true, Text = "读取极品机率表失败，未覆盖原文件。" + ex.Message }, random]);
            return;
        }

        var tabs = new TabControl { Dock = DockStyle.Fill, Multiline = true, Alignment = TabAlignment.Bottom };
        var status = new Label { Name = "QualityStatus", Text = "默认值待调。未单设的部位沿用原配置。", AutoSize = true, Margin = new Padding(8) };
        var save = new Button { Name = "SaveQuality", AutoSize = true, Text = "保存整页" };
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(5) };
        footer.Controls.AddRange([save, status]);
        page.Controls.Add(tabs);
        page.Controls.Add(footer);

        var values = new Dictionary<(string Section, string Key), Func<string>>();
        CheckBox Choice(string section, string label, bool initial)
        {
            var c = new CheckBox { AutoSize = true, Text = label, Name = section + ".Enabled", Checked = initial };
            values[(section, "Enabled")] = () => c.Checked ? "1" : "0";
            return c;
        }
        NumericUpDown Number(string s, string key, int value, int min = 0)
        {
            var n = new NumericUpDown { Minimum = min, Maximum = 100, Name = s + "." + key, Value = value };
            values[(s, key)] = () => ((int)n.Value).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return n;
        }
        var general = new TabPage("机率控制");
        tabs.TabPages.Add(general);
        var controls = M2OptionLayout.Group("极品出现机率（%，默认值待调）",
            (null, Choice("General", "启用独立机率表", rules.Enabled)),
            ("怪物掉落", Number("General", "MonsterChance", rules.MonsterChance)),
            ("命令制造", Number("General", "CommandChance", rules.CommandChance)),
            ("脚本制造", Number("General", "ScriptChance", rules.ScriptChance)));
        var help = M2OptionLayout.Group("原有极品与随机属性", (null, random),
            (null, new Label { AutoSize = true, Text = "来源填 0 保留原规则。\n启用部位后，指定编号优先。\n持久每点增加 1000。\n保存后重启 M2 生效。" }));
        M2OptionLayout.ArrangePage(general, [controls, help]);
        foreach (var part in Rules.Parts)
        {
            var child = new TabPage(part.Label) { Name = "Table" + part.Key };
            tabs.TabPages.Add(child);
            var table = rules.Tables[part.Key];
            var on = Choice(part.Key, "启用" + part.Label + "机率表", table.Enabled);
            var settings = new List<(string, Control)> { (null, on) };
            if (part.ByIndex)
            {
                var list = new TextBox { Name = part.Key + ".Items", Text = string.Join(",", table.Items.Order()) };
                values[(part.Key, "Items")] = () => list.Text.Trim();
                settings.Add(("物品编号（逗号分隔）", list));
            }
            var head = M2OptionLayout.Group(part.Label + "（默认值待调）", settings.ToArray());
            var rows = new List<Control[]> { new Control[] { head } };
            var fields = new List<Control>();
            foreach (var column in Rules.Columns(part))
            {
                string key = column.Key;
                var chance = table.Rows[key];
                fields.Add(M2OptionLayout.Group(column.Label,
                    ("最高点数", Number(part.Key, key + "Max", chance.MaxPoints, 1)),
                    ("点数机率 %", Number(part.Key, key + "PointChance", chance.PointChance)),
                    ("属性机率 %", Number(part.Key, key + "Chance", chance.AttributeChance))));
            }
            rows.AddRange(fields.Chunk(3));
            M2OptionLayout.ArrangePage(child, rows.ToArray());
        }

        save.Click += (_, _) =>
        {
            try
            {
                var draft = values.ToDictionary(pair => pair.Key, pair => pair.Value());
                Rules.Read((s, k, fallback) => draft.GetValueOrDefault((s, k), fallback));
                draft[("General", "Tuning")] = "默认值待调";
                ini.Save(draft.Select(pair => (pair.Key.Section, pair.Key.Key, pair.Value)));
                status.Text = "本页已保存，重启 M2 生效";
                status.ForeColor = Color.DarkGreen;
            }
            catch (Exception ex)
            {
                status.Text = "未保存。" + ex.Message;
                status.ForeColor = Color.Firebrick;
            }
        };
    }
}
