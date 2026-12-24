using Server.Database;

namespace Server
{
    public partial class BalanceConfigForm
    {
        private void ArrangeM2Balance()
        {
            SuspendLayout();
            Text = "物品装备与属性";
            tabPage3.Text = "职业属性";
            tabHero.Text = "英雄属性";
            tabPage2.Text = "装备权重";
            tabPage4.Text = "随机属性";

            ArrangeStatPage(tabPage3, ClassComboBox, classGridView, classCapGridView, lblClassStatExample);
            ArrangeStatPage(tabHero, HeroClassComboBox, heroGridView, heroCapGridView, lblHeroStatExample);

            CanFreezecheckBox.Text = "允许冰冻";
            CanResistPoisoncheckBox.Text = "启用中毒抵抗";
            CanResistMagiccheckBox.Text = "启用魔法抵抗";
            M2OptionLayout.ArrangePage(tabPage2,
                new Control[]
                {
                    M2OptionLayout.Group("攻击与暴击", ("中毒攻击权重", PoisonAttackWeighttextbox),
                        ("冰冻攻击权重", FreezingWeighttextbox), ("暴击率权重", CritialRateWeighttextbox),
                        ("暴击伤害权重", CriticalDamagetextbox)),
                    M2OptionLayout.Group("抵抗与恢复", ("魔法抵抗权重", MagicResistWeigttextbox),
                        ("中毒抵抗权重", PoisonResistWeighttextbox), ("生命恢复权重", HealthRegenWeighttextBox),
                        ("魔法恢复权重", ManaRegenWeighttextBox))
                },
                new Control[]
                {
                    M2OptionLayout.Group("玩家对战规则", (null, CanFreezecheckBox), (null, CanResistPoisoncheckBox),
                        (null, CanResistMagiccheckBox))
                });

            ArrangeRandomStats();
            var strengthening = new TabPage("装备强化");
            var openStrengthening = new Button { Text = "强化参数与逐级条件", Name = "OpenStrengtheningSettings", AutoSize = true };
            openStrengthening.Click += (_, _) =>
            {
                using var form = new M2GroupedSettingsForm(M2GroupedSettingsForm.Section.Strengthening);
                form.ShowDialog(this);
            };
            M2OptionLayout.ArrangePage(strengthening,
                [M2OptionLayout.Group("强化设置", (null, openStrengthening))]);
            tabControl1.TabPages.Add(strengthening);
            AddEquipmentReferencePages();
            tabControl1.Multiline = true;
            var close = new Button { Text = "关闭并保存" };
            close.Click += (_, _) => Close();
            M2OptionLayout.AddFooter(this, tabControl1, close);
            M2OptionLayout.ArrangeWindow(this, tabControl1, new Size(980, 680), new Size(870, 520));
            ResumeLayout(true);
        }

        private static void ArrangeStatPage(TabPage page, ComboBox role, DataGridView basis, DataGridView caps, Label preview)
        {
            role.Format += (_, e) =>
            {
                if (e.ListItem is MirClass value)
                    e.Value = DatabaseEditorText.EnumName(value);
            };

            // Keep header measurement out of the fill-column resize loop, including during handle creation.
            foreach (DataGridView grid in new[] { basis, caps })
            {
                grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
                grid.ColumnHeadersHeight = Math.Max(grid.Font.Height + 12, 26);
                grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
                grid.RowHeadersWidth = 32;
            }

            basis.Columns[0].MinimumWidth = 110;
            basis.Columns[0].FillWeight = 142;
            basis.Columns[1].MinimumWidth = 91;
            basis.Columns[1].FillWeight = 116;
            for (int i = 2; i < basis.Columns.Count; i++)
                basis.Columns[i].MinimumWidth = 66;

            caps.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            caps.Columns[0].MinimumWidth = 102;
            caps.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            caps.Columns[1].MinimumWidth = 67;

            string[] headers = { "属性", "成长公式", "初始值", "成长值", "成长间隔", "成长上限" };
            for (int index = 0; index < basis.Columns.Count; index++)
                basis.Columns[index].HeaderText = headers[index];
            caps.Columns[0].HeaderText = "属性";
            caps.Columns[1].HeaderText = "上限值";

            preview.Text = "选择属性后查看 1–50 级的计算结果。";
            preview.Location = new Point(6, 4);
            var previewBox = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            previewBox.Controls.Add(preview);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(10),
                ColumnCount = 2,
                RowCount = 3
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 128));

            var picker = M2OptionLayout.Group("编辑对象", ("职业", role));
            picker.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            layout.Controls.Add(picker, 0, 0);
            layout.SetColumnSpan(picker, 2);
            layout.Controls.Add(StatPanel("基础属性", basis), 0, 1);
            layout.Controls.Add(StatPanel("属性上限", caps), 1, 1);
            var example = StatPanel("等级预览", previewBox);
            layout.Controls.Add(example, 0, 2);
            layout.SetColumnSpan(example, 2);

            M2OptionLayout.ReplacePageContents(page, layout);
        }

        private static GroupBox StatPanel(string title, Control content)
        {
            var box = new GroupBox { Text = title, Dock = DockStyle.Fill, Padding = new Padding(8) };
            content.Dock = DockStyle.Fill;
            box.Controls.Add(content);
            return box;
        }

        private void ArrangeRandomStats()
        {
            RISAddIndexbutton.Text = "新增预设";
            RISDeleteIndexbutton.Text = "删除末组";
            var actions = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            RISAddIndexbutton.AutoSize = true;
            RISDeleteIndexbutton.AutoSize = true;
            actions.Controls.Add(RISAddIndexbutton);
            actions.Controls.Add(RISDeleteIndexbutton);

            var rows = new (string Caption, TextBox Chance, TextBox GainChance, TextBox Maximum)[]
            {
                ("最大耐久", RISMaxDuraChancetextBox, RISMaxDuraStatChancetextBox, RISMaxDuraMaxStattextBox),
                ("最大防御", RISMaxAcChancetextBox, RISMaxAcStatChancetextBox, RISMaxAcMaxStattextBox),
                ("最大魔御", RISMaxMacChancetextBox, RISMaxMacStatChancetextBox, RISMaxMacMaxStattextBox),
                ("最大攻击", RISMaxDcChancetextBox, RISMaxDcStatChancetextBox, RISMaxDcMaxStattextBox),
                ("最大魔法", RISMaxMcChancetextBox, RISMaxMcStatChancetextBox, RISMaxMcMaxStattextBox),
                ("最大道术", RISMaxScChancetextBox, RISMaxScStatChancetextBox, RISMaxScMaxStattextBox),
                ("准确", RISMaxAccChancetextBox, RISMaxAccStatChancetextBox, RISMaxAccMaxStattextBox),
                ("敏捷", RISMaxAgilChancetextBox, RISMaxAgilStatChancetextBox, RISMaxAgilMaxStattextBox),
                ("生命上限", RISMaxHpChancetextBox, RISMaxHpStatChancetextBox, RISMaxHpMaxStattextBox),
                ("魔法上限", RISMaxMpChancetextBox, RISMaxMpStatChancetextBox, RISMaxMpMaxStattextBox),
                ("强度", RISStrongChancetextBox, RISStrongStatChancetextBox, RISStrongMaxStattextBox),
                ("魔法抵抗", RISMagicResistChancetextBox, RISMagicResistStatChancetextBox, RISMagicResistMaxStattextBox),
                ("中毒抵抗", RISPoisonResistChancetextBox, RISPoisonResistStatChancetextBox, RISPoisonResistMaxStattextBox),
                ("生命恢复", RISHpRecovChancetextBox, RISHpRecovStatChancetextBox, RISHpRecovMaxStattextBox),
                ("魔法恢复", RISMpRecovChancetextBox, RISMpRecovStatChancetextBox, RISMpRecovMaxStattextBox),
                ("中毒恢复", RISPoisonRecovChancetextBox, RISPoisonRecovStatChancetextBox, RISPoisonRecovMaxStattextBox),
                ("暴击率", RISCriticalRateChancetextBox, RISCriticalRateStatChancetextBox, RISCriticalRateMaxStattextBox),
                ("暴击伤害", RISCriticalDamageChancetextBox, RISCriticalDamageStatChancetextBox, RISCriticalDamageMaxStattextBox),
                ("冰冻", RISFreezingChancetextBox, RISFreezingStatChancetextBox, RISFreezingMaxStattextBox),
                ("中毒攻击", RISPoisonAttackChancetextBox, RISPoisonAttackStatChancetextBox, RISPoisonAttackMaxStattextBox),
                ("攻击速度", RISAttackSpeedChancetextBox, RISAttackSpeedStatChancetextBox, RISAttackSpeedMaxStattextBox),
                ("幸运", RISLuckChancetextBox, RISLuckStatChancetextBox, RISLuckMaxStattextBox),
                ("镶嵌孔", RISSlotChancetextBox, RISSlotStatChancetextBox, RISSlotMaxStattextBox)
            };

            var table = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 4,
                RowCount = rows.Length + 1
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int column = 1; column < 4; column++)
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));

            string[] headers = { "属性", "出现概率分母", "单次附加概率分母", "数值上限" };
            for (int column = 0; column < headers.Length; column++)
                table.Controls.Add(RandomStatLabel(headers[column]), column, 0);

            for (int index = 0; index < rows.Length; index++)
            {
                int row = index + 1;
                (string caption, TextBox chance, TextBox gainChance, TextBox maximum) = rows[index];
                table.Controls.Add(RandomStatLabel(caption), 0, row);
                table.Controls.Add(chance, 1, row);
                table.Controls.Add(gainChance, 2, row);
                table.Controls.Add(maximum, 3, row);

                foreach (TextBox field in new[] { chance, gainChance, maximum })
                {
                    field.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                    field.TabIndex = index;
                }
            }

            M2OptionLayout.ArrangePage(tabPage4,
                new Control[]
                {
                    M2OptionLayout.Group("随机属性预设", ("编号", RISIndexcomboBox), (null, actions)),
                    M2OptionLayout.Group("诅咒", ("诅咒概率参数", RISCurseChancetextBox))
                },
                new Control[] { M2OptionLayout.Group("属性参数", (null, table)) });
        }

        private static Label RandomStatLabel(string caption) =>
            new() { Text = caption, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(4, 3, 10, 3) };

        private sealed record StatChoice<T>(T Value, string Caption) where T : struct, Enum;

        private static void BindStatChoices<T>(DataGridViewComboBoxColumn column, Func<T, string> caption)
            where T : struct, Enum
        {
            column.ValueType = typeof(T);
            column.DisplayMember = nameof(StatChoice<T>.Caption);
            column.ValueMember = nameof(StatChoice<T>.Value);
            column.DataSource = Enum.GetValues<T>().Select(value => new StatChoice<T>(value, caption(value))).ToArray();
        }

        private static string FormulaCaption(StatFormula formula) => formula switch
        {
            StatFormula.Health => "生命公式",
            StatFormula.Mana => "魔法公式",
            StatFormula.Weight => "负重公式",
            StatFormula.Stat => "属性公式",
            _ => DatabaseEditorText.EnumName(formula)
        };
    }
}
