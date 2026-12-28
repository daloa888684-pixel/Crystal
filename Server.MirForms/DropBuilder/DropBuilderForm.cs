using Server.Database;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirForms.DropBuilder
{
    public class MonsterDropInfo
    {
        public string Name { get; set; }
        public string Path { get; set; }

        public override string ToString()
        {
            return Name;
        }
    }

    public partial class DropGenForm : Form
    {
        private EditorFile original;
        string Gold = "0", GoldOdds = string.Empty;

        public DropGenForm()
        {
            InitializeComponent();
            UiLocalizer.Apply(this);
            ArrangeM2Drops();

            DatabaseEditorText.Format<MonsterDropInfo>(listBoxMonsters, info => DatabaseEditorText.Monster(info.Name));

            foreach (TabPage page in tabControlSeperateItems.TabPages)
                DatabaseEditorText.Format<string>(ItemList(page), DatabaseEditorText.Item);

            // Add monsters to list
            for (int i = 0; i < Envir.MonsterInfoList.Count; i++)
            {
                listBoxMonsters.Items.Add(new MonsterDropInfo { Name = Envir.MonsterInfoList[i].Name, Path = Envir.MonsterInfoList[i].DropPath });
            }

            tabControlSeperateItems_SelectedIndexChanged(tabControlSeperateItems, null);
            if (listBoxMonsters.Items.Count > 0) listBoxMonsters.SelectedIndex = 0;
            labelMonsterList.Text = $"怪物总数 {Envir.MonsterInfoList.Count}";
        }

        // Gets server data
        public Envir Envir => SMain.EditEnvir;

        private static ListBox ItemList(TabPage page) => page.Controls.OfType<ListBox>().Single();

        // Item tab change, draw appropriate items
        private void tabControlSeperateItems_SelectedIndexChanged(object sender, EventArgs e)
        {
            TabControl Tab = (TabControl)sender;

            var list = ItemList(Tab.SelectedTab);
            list.Items.Clear();

            int min = 0, max = int.MaxValue;
            if (textBoxMinLevel.Text != string.Empty && textBoxMaxLevel.Text != string.Empty &&
                (!int.TryParse(textBoxMinLevel.Text, out min) || !int.TryParse(textBoxMaxLevel.Text, out max)))
            {
                MessageBox.Show(this, "等级范围无效。", "爆率编辑器");
                return;
            }

            string type = Tab.SelectedTab.Tag.ToString();
            list.Items.AddRange(Envir.ItemInfoList
                .Where(item => item.Type.ToString() == type && item.RequiredAmount >= min && item.RequiredAmount <= max)
                .Select(item => (object)item.Name).ToArray());
        }

        private void FilterValueChange(object sender, EventArgs e)
        {
            tabControlSeperateItems_SelectedIndexChanged(tabControlSeperateItems, null);
        }

        // Add the item to the drop list
        private void buttonAdd_Click(object sender, EventArgs e)
        {
            TabPage page = tabControlSeperateItems.SelectedTab;
            if (ItemList(page).SelectedItem is not string name || listBoxMonsters.SelectedItem == null) return;

            if (!int.TryParse(textBoxItemOdds.Text, out int odds) || odds < 1)
            {
                MessageBox.Show(this, "概率分母要填 1 或更大的整数。填 100 就是一百只掉一次。", "爆率编辑器");
                return;
            }

            string line = $"1/{odds} {name.Replace(" ", string.Empty)}{(QuestOnlyCheckBox.Checked ? " Q" : string.Empty)}";
            SaveDropFile(DropFileText.AddItem(textBoxDropList.Text, page.Tag.ToString(), line));
        }

        // Choose another monster.
        private void listBoxMonsters_SelectedItemChanged(object sender, EventArgs e)
        {
            if (listBoxMonsters.SelectedItem is not MonsterDropInfo selected)
                return;

            string path = GetPathOfSelectedItem();
            original = null;
            try
            {
                var current = new EditorFile(path);
                textBoxDropList.Text = current.Text();
                original = current;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
            {
                textBoxDropList.Clear();
                MessageBox.Show(this, $"读取爆率文件失败，不能保存。{error.Message}");
            }
            RefreshGoldFields();

            textBoxMinLevel.Text = string.Empty;
            textBoxMaxLevel.Text = string.Empty;
            checkBoxCap.Checked = false;

            labelMobLevel.Text =
                string.Format("{0} · {1} 级",
                    DatabaseEditorText.Monster(selected.Name),
                    Envir.MonsterInfoList[listBoxMonsters.SelectedIndices[0]].Level);
        }

        public string GetPathOfSelectedItem()
        {
            var selectedItem = (MonsterDropInfo)listBoxMonsters.SelectedItem;

            if (selectedItem == null) return null;

            var path = "";

            if (string.IsNullOrEmpty(selectedItem.Path))
            {
                path = Path.Combine(Settings.DropPath, $"{selectedItem.Name}.txt");
            }
            else
            {
                path = Path.Combine(Settings.DropPath, selectedItem.Path + ".txt");
            }

            return path;

        }

        // Save the monster.txt drop file
        private bool SaveDropFile(string text, bool manual = false)
        {
            string path = GetPathOfSelectedItem();
            if (path == null || original == null) return false;
            try
            {
                original.Check(path);
                if (manual)
                {
                    var warnings = DropInfo.CheckEditorText(Envir, path, text);
                    foreach (string warning in warnings) MessageQueue.Instance.Enqueue($"爆率文件 {path} {warning}");
                    if (warnings.Count > 0 && MessageBox.Show(this,
                        $"{Path.GetFileName(path)} 有以下内容读不懂：\r\n{string.Join("\r\n", warnings)}\r\n仍要写入吗？",
                        "核对爆率", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                        return false;
                }
                original.Write(path, text);
                textBoxDropList.Text = text;
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                MessageBox.Show(this, error.Message, "爆率未保存");
                return false;
            }
        }

        private void RefreshGoldFields()
        {
            (GoldOdds, Gold) = DropFileText.Gold(textBoxDropList.Text);
            textBoxGoldAmount.Text = Gold;
            textBoxGoldOdds.Text = GoldOdds;
            buttonUpdateGold.Enabled = false;
        }

        //Edit gold amount/odds
        private void GoldDropChange(object sender, EventArgs e)
        {
            if (textBoxGoldOdds.Text != GoldOdds || textBoxGoldAmount.Text != Gold)
                buttonUpdateGold.Enabled = true;
            else
                buttonUpdateGold.Enabled = false;
        }

        //Switch to Edit mode
        private void buttonEdit_Click(object sender, EventArgs e)
        {
            if (!textBoxDropList.ReadOnly)
            {
                if (!SaveDropFile(textBoxDropList.Text, manual: true)) return;
                RefreshGoldFields();

                textBoxDropList.ReadOnly = true;
                textBoxDropList.BackColor = System.Drawing.Color.Cornsilk;
                buttonEdit.Text = "编辑文件";

                buttonAdd.Enabled = true;
                listBoxMonsters.Enabled = true;
                textBoxSearch.Enabled = true;
                tabControlSeperateItems.Enabled = true;
                groupBoxGold.Enabled = true;
                groupBoxItem.Enabled = true;
            }
            else
            {
                textBoxDropList.ReadOnly = false;
                textBoxDropList.BackColor = System.Drawing.Color.Honeydew;
                buttonEdit.Text = "确认写入";
                //buttonEdit.Image = Properties.Resources.accept;

                buttonAdd.Enabled = false;
                listBoxMonsters.Enabled = false;
                textBoxSearch.Enabled = false;
                tabControlSeperateItems.Enabled = false;
                groupBoxGold.Enabled = false;
                groupBoxItem.Enabled = false;
            }
        }

        //Cap item range to monsters level
        private void checkBoxCap_CheckedChanged(object sender, EventArgs e)
        {
            if (checkBoxCap.Checked == true)
            {
                textBoxMinLevel.Text = "0";
                textBoxMaxLevel.Text = Envir.MonsterInfoList[listBoxMonsters.SelectedIndices[0]].Level.ToString();
                tabControlSeperateItems_SelectedIndexChanged(tabControlSeperateItems, null);
            }
            else
            {
                textBoxMinLevel.Text = string.Empty;
                textBoxMaxLevel.Text = string.Empty;
                tabControlSeperateItems_SelectedIndexChanged(tabControlSeperateItems, null);
            }
        }

        private void buttonUpdateGold_Click(object sender, EventArgs e)
        {
            if (listBoxMonsters.SelectedItem == null) return;
            int odds = 1;
            if (!uint.TryParse(textBoxGoldAmount.Text, out uint amount) || amount != 0 && (!int.TryParse(textBoxGoldOdds.Text, out odds) || odds < 1))
            {
                MessageBox.Show(this, "金币数量要填 0 或更大的整数，概率分母要填 1 或更大的整数。数量填 0 就是不掉金币。", "爆率编辑器");
                return;
            }

            if (!SaveDropFile(DropFileText.SetGold(textBoxDropList.Text, odds, amount))) return;
            RefreshGoldFields();
            tabControlSeperateItems.Focus();
        }

        private void textBoxSearch_TextChanged(object sender, EventArgs e)
        {
            string search = textBoxSearch.Text.Trim();
            int index = -1;
            for (int i = 0; i < listBoxMonsters.Items.Count; i++)
            {
                var monster = (MonsterDropInfo)listBoxMonsters.Items[i];
                if (!DatabaseEditorText.Matches(DatabaseEditorText.Monster(monster.Name), search)) continue;
                index = i;
                break;
            }

            if (index != -1)
            {
                textBoxSearch.BackColor = System.Drawing.SystemColors.Info;
                listBoxMonsters.SetSelected(index, true);
            }
            else
            {
                textBoxSearch.BackColor = System.Drawing.Color.FromArgb(0xCC, 0x33, 0x33);
            }
        }
    }
}
