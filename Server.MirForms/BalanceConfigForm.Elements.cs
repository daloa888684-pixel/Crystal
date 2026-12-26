using Rules = Server.MirEnvir.EquipmentElementRules;

namespace Server;

public partial class BalanceConfigForm
{
    private void AddElementPage(Button stats)
    {
        var page = new TabPage("新增属性");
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
            M2OptionLayout.ArrangePage(page, [new Label { Text = "读取 EquipmentElements.ini 失败，未改动原文件。" + ex.Message, AutoSize = true }, stats]);
            return;
        }

        static CheckBox Choice(string key, string text, bool value = false) =>
            new() { Name = key, AutoSize = true, Text = text, Checked = value };
        static NumericUpDown Number(string key, int value, int min = 0, int max = 100) =>
            new() { Name = key, Maximum = max, Minimum = min, Value = value };

        var enabled = Choice("Enabled", "启用新增属性", rules.Enabled);
        var legacy = Choice("LegacyCombat", "允许旧式战斗元素 0 至 6", rules.LegacyCombat);
        var monster = Number("MonsterChance", rules.MonsterChance);
        var command = Number("CommandChance", rules.CommandChance);
        var script = Number("ScriptChance", rules.ScriptChance);
        var critical = Number("CriticalPower", rules.CriticalPower, 100, 1000);
        var fatal = Number("FatalPower", rules.FatalPower, 0, 1000);
        var reflect = Number("ReflectPower", rules.ReflectPower, 0, 1000);
        var type = new ComboBox { Name = "ItemType", DropDownStyle = ComboBoxStyle.DropDownList };
        type.Items.Add("全部装备");
        var types = Rules.Types.Keys.ToArray();
        foreach (var entry in types) type.Items.Add(Rules.Types[entry]);
        var separate = Choice("Override", "单独设置此类装备");
        string[] names = ["暴击几率增加", "增加攻击伤害", "物理伤害减少", "魔法伤害减少",
            "忽视目标防御", "所有伤害反弹", "增加目标爆率", "人物体力增加", "人物魔力增加"];
        var elements = names.Select((text, id) => Choice("Element" + id, text)).ToArray();
        var one = Choice("PickOne", "随机获取以上一种");
        var points = Number("MaxPoints", 10, 1);
        var step = Number("PointChance", 100);
        var chance = Number("AttributeChance", 100);
        var status = new Label { Text = "保存后重启 M2 生效", AutoSize = true, ForeColor = Color.MidnightBlue };
        var save = new Button { Name = "SaveElements", Text = "保存本页", AutoSize = true };

        var main = M2OptionLayout.Group("出现机率（%，默认值待调）", (null, enabled),
            ("怪物掉落", monster), ("命令制造", command), ("脚本制造", script));
        var attributes = M2OptionLayout.Group("属性（默认值待调）",
            elements.Append(one).Select(box => ((string)null, (Control)box)).ToArray());
        var control = M2OptionLayout.Group("控制（默认值待调）", ("物品类别", type), (null, separate),
            ("最高点数", points), ("点数机率 %", step), ("属性机率 %", chance));
        var powers = M2OptionLayout.Group("威力倍数（除以 100，默认值待调）", ("暴击", critical), ("反弹", reflect), ("致命基础", fatal), (null, legacy));
        var help = M2OptionLayout.Group("雄哥扩展属性", (null, stats),
            (null, new Label { AutoSize = true, Text = "未单设的类别沿用全部装备。" }));
        var apply = M2OptionLayout.Group("EquipmentElements.ini", (null, status), (null, save));
        M2OptionLayout.ArrangePage(page, [main, attributes, control], [powers, help, apply]);

        int selected = -1;
        bool reading = false;
        void Capture()
        {
            if (selected < 0) return;
            int mask = 0;
            for (int i = 0; i < elements.Length; i++)
                if (elements[i].Checked) mask |= 1 << i;
            var rule = new Rules.Selection(mask, one.Checked, (int)points.Value, (int)step.Value, (int)chance.Value);
            if (selected == 0) rules.All = rule;
            else if (separate.Checked) rules.Overrides[types[selected - 1]] = rule;
            else rules.Overrides.Remove(types[selected - 1]);
        }
        void Display()
        {
            reading = true;
            var choice = rules.All;
            separate.Visible = selected > 0;
            separate.Checked = selected > 0 && rules.Overrides.ContainsKey(types[selected - 1]);
            if (separate.Checked) choice = rules.Overrides[types[selected - 1]];
            for (int i = 0; i < elements.Length; i++) elements[i].Checked = (choice.Mask & (1 << i)) != 0;
            one.Checked = choice.PickOne;
            points.Value = choice.MaxPoints;
            step.Value = choice.PointChance;
            chance.Value = choice.AttributeChance;
            attributes.Enabled = points.Enabled = step.Enabled = chance.Enabled = selected == 0 || separate.Checked;
            reading = false;
        }
        type.SelectedIndexChanged += (_, _) =>
        {
            Capture();
            selected = type.SelectedIndex;
            Display();
        };
        separate.CheckedChanged += (_, _) =>
        {
            if (reading || selected <= 0) return;
            Capture();
            Display();
        };
        type.SelectedIndex = 0;
        save.Click += (_, _) =>
        {
            try
            {
                Capture();
                var edits = new List<(string Section, string Key, string Value)> { ("General", "Tuning", "默认值待调") };
                edits.Add(("General", "Enabled", enabled.Checked.ToString()));
                edits.Add(("General", "LegacyCombat", legacy.Checked.ToString()));
                foreach (var field in new[] { monster, command, script, critical, reflect, fatal })
                    edits.Add(("General", field.Name, ((int)field.Value).ToString()));
                void WriteSelection(string section, Rules.Selection rule)
                {
                    for (int i = 0; i < elements.Length; i++)
                        edits.Add((section, elements[i].Name, ((rule.Mask & (1 << i)) != 0).ToString()));
                    edits.Add((section, "PickOne", rule.PickOne.ToString()));
                    edits.Add((section, "MaxPoints", rule.MaxPoints.ToString()));
                    edits.Add((section, "PointChance", rule.PointChance.ToString()));
                    edits.Add((section, "AttributeChance", rule.AttributeChance.ToString()));
                }
                WriteSelection("All", rules.All);
                foreach (var itemType in types)
                {
                    string section = itemType.ToString();
                    bool use = rules.Overrides.TryGetValue(itemType, out var rule);
                    if (!use && !ini.HasSection(section)) continue;
                    edits.Add((section, "Override", use.ToString()));
                    if (use) WriteSelection(section, rule);
                }
                ini.Save(edits);
                status.Text = "本页已保存，重启 M2 生效";
                status.ForeColor = Color.DarkGreen;
            }
            catch (Exception ex)
            {
                status.ForeColor = Color.Firebrick;
                status.Text = "未保存。" + ex.Message;
            }
        };
    }
}
