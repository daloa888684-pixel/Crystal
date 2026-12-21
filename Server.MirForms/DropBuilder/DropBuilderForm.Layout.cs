using WinControl = System.Windows.Forms.Control;

namespace Server.MirForms.DropBuilder
{
    public partial class DropGenForm
    {
        private void ArrangeM2Drops()
        {
            SuspendLayout();
            Text = "爆率编辑器";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            SizeGripStyle = SizeGripStyle.Show;
            ClientSize = new Size(1160, 700);
            MinimumSize = new Size(1010, 620);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(10),
                ColumnCount = 3,
                RowCount = 1
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(BuildMonsterColumn(), 0, 0);
            layout.Controls.Add(BuildItemColumn(), 1, 0);
            layout.Controls.Add(BuildDropFileColumn(), 2, 0);

            foreach (WinControl previous in Controls.Cast<WinControl>().ToArray())
                previous.Dispose();

            Controls.Add(layout);
            ResumeLayout(true);
        }

        private GroupBox BuildMonsterColumn()
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3
            };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            labelMonsterList.Text = "怪物总数";
            textBoxSearch.PlaceholderText = "搜索中文或英文名";
            textBoxSearch.Dock = DockStyle.Top;
            listBoxMonsters.Dock = DockStyle.Fill;
            layout.Controls.Add(labelMonsterList, 0, 0);
            layout.Controls.Add(textBoxSearch, 0, 1);
            layout.Controls.Add(listBoxMonsters, 0, 2);

            return DropColumn("怪物列表", layout);
        }

        private GroupBox BuildItemColumn()
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 2
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            tabControlSeperateItems.Dock = DockStyle.Fill;
            tabControlSeperateItems.Padding = new Point(6, 4);
            tabControlSeperateItems.SizeMode = TabSizeMode.Normal;
            layout.Controls.Add(tabControlSeperateItems, 0, 0);
            layout.SetColumnSpan(tabControlSeperateItems, 2);

            QuestOnlyCheckBox.Text = "仅任务掉落";
            checkBoxCap.Text = "最高等级随怪物";
            buttonAdd.Text = "添加选中物品";
            buttonAdd.AutoSize = true;
            buttonUpdateGold.Text = "更新金币";
            buttonUpdateGold.AutoSize = true;
            groupBoxItem = M2OptionLayout.Group("物品掉落", ("概率分母", textBoxItemOdds),
                ("最低等级", textBoxMinLevel), ("最高等级", textBoxMaxLevel), (null, checkBoxCap),
                (null, QuestOnlyCheckBox), (null, buttonAdd));
            groupBoxGold = M2OptionLayout.Group("金币掉落", ("数量", textBoxGoldAmount),
                ("概率分母", textBoxGoldOdds), (null, buttonUpdateGold));
            groupBoxItem.Dock = DockStyle.Top;
            groupBoxGold.Dock = DockStyle.Top;
            layout.Controls.Add(groupBoxItem, 0, 1);
            layout.Controls.Add(groupBoxGold, 1, 1);

            return DropColumn("物品分类与规则", layout);
        }

        private GroupBox BuildDropFileColumn()
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 2
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            labelMobLevel.Text = "请选择怪物";
            labelMobLevel.AutoSize = false;
            labelMobLevel.AutoEllipsis = true;
            labelMobLevel.Dock = DockStyle.Fill;
            labelMobLevel.TextAlign = ContentAlignment.MiddleLeft;
            buttonEdit.Text = "编辑文件";
            buttonEdit.AutoSize = true;
            buttonEdit.Anchor = AnchorStyles.Right;
            textBoxDropList.Dock = DockStyle.Fill;
            textBoxDropList.ScrollBars = ScrollBars.Both;
            layout.Controls.Add(labelMobLevel, 0, 0);
            layout.Controls.Add(buttonEdit, 1, 0);
            layout.Controls.Add(textBoxDropList, 0, 1);
            layout.SetColumnSpan(textBoxDropList, 2);

            return DropColumn("当前爆率文件", layout);
        }

        private static GroupBox DropColumn(string caption, WinControl content)
        {
            var box = new GroupBox { Text = caption, Dock = DockStyle.Fill, Padding = new Padding(8) };
            box.Controls.Add(content);
            return box;
        }
    }
}
