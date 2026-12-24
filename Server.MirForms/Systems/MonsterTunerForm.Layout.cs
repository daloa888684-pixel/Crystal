using Server.Database;
using Server.MirDatabase;
using WinControl = System.Windows.Forms.Control;

namespace Server.MirForms.Systems
{
    public partial class MonsterTunerForm
    {
        private void ArrangeM2MonsterSettings()
        {
            SuspendLayout();
            Text = "怪物调整";

            DatabaseEditorText.Format<MonsterInfo>(SelectMonsterComboBox, DatabaseEditorText.Monster);
            MonsterNameTextBox.ReadOnly = true;
            var target = M2OptionLayout.Group("调整目标", ("选择怪物", SelectMonsterComboBox),
                ("内部名称", MonsterNameTextBox));
            target.Dock = DockStyle.Top;

            var basics = new TabPage("基础与行动");
            var battle = new TabPage("攻防属性");
            var tabs = new TabControl { Multiline = true };
            tabs.TabPages.AddRange(new[] { basics, battle });
            components ??= new System.ComponentModel.Container();
            var hints = new ToolTip(components) { ShowAlways = true };
            M2OptionLayout.ArrangePage(basics,
                new WinControl[]
                {
                    M2OptionLayout.Group("基础属性", ("等级", LevelTextBox), ("生命", HPTextBox),
                        ("效果编号", EffectTextBox)),
                    M2OptionLayout.Group("感知与速度", ("视野范围", ViewRangeTextBox), ("识破隐身", CoolEyeTextBox),
                        ("攻击间隔（毫秒）", ASpeedTextBox), ("移动间隔（毫秒）", MSpeedTextBox))
                },
                new WinControl[]
                {
                    M2OptionLayout.UnavailableGroup(hints, "怪物等级显示", "显示怪物等级", "等级显示格式")
                });
            M2OptionLayout.ArrangePage(battle,
                new WinControl[]
                {
                    M2OptionLayout.Group("攻击", ("物理攻击下限", MinDCTextBox), ("物理攻击上限", MaxDCTextBox),
                        ("魔法攻击下限", MinMCTextBox), ("魔法攻击上限", MaxMCTextBox),
                        ("道术攻击下限", MinSCTextBox), ("道术攻击上限", MaxSCTextBox)),
                    M2OptionLayout.Group("防御与命中", ("物理防御下限", MinACTextBox), ("物理防御上限", MaxACTextBox),
                        ("魔法防御下限", MinMACTextBox), ("魔法防御上限", MaxMACTextBox),
                        ("准确", AccuracyTextBox), ("敏捷", AgilityTextBox))
                });
            AddMonsterReferencePages(tabs, hints);

            var actions = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false
            };
            updateButton.Text = "应用到运行中";
            updateButton.AutoSize = true;
            SaveButton.Text = "写入数据库";
            SaveButton.AutoSize = true;
            actions.Controls.Add(updateButton);
            actions.Controls.Add(SaveButton);

            foreach (WinControl previous in Controls.Cast<WinControl>().ToArray())
                previous.Dispose();

            Controls.Add(tabs);
            Controls.Add(target);
            M2OptionLayout.AddFooter(this, tabs, actions, "修改数值后先应用，再写入数据库。");
            M2OptionLayout.ArrangeWindow(this, tabs, new Size(925, 645), new Size(735, 440));
            ResumeLayout(true);
        }
    }
}
