using Server.Database;
using Server.MirEnvir;

namespace Server
{
    public partial class GameShop : Form
    {

        private List<GameShopItem> SelectedItems = new();
        private short exchangeRate = Settings.CredxGold;
        private bool refreshingSelection;
        private bool refreshingFilters;

        public Envir Envir => SMain.EditEnvir;

        public GameShop()
        {
            InitializeComponent();
            FormClosing += (_, e) =>
            {
                if (exchangeRate == Settings.CredxGold) return;
                try { Settings.SaveShopRate(exchangeRate); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    MessageBox.Show(this, $"商城兑换比率未保存。{error.Message}");
                    e.Cancel = true;
                }
            };
            ArrangeShopPages(CreateShopFilters());
            ShopItemsView.SizeChanged += (_, _) => SizeShopColumns();
            SizeShopColumns();
            UiLocalizer.Apply(this);

            DatabaseEditorText.Format<string>(ItemComboBox, DatabaseEditorText.Item);
            foreach (var combo in new[] { ClassFilter_lb, SectionFilter_lb, Class_combo })
                DatabaseEditorText.Format<string>(combo, UiLocalizer.T);
            DatabaseEditorText.Format<string>(CategoryFilter_lb, CategoryLabel);
            LoadGameShopItems();
        }

        private TableLayoutPanel CreateShopFilters()
        {
            var filters = new TableLayoutPanel
            {
                AutoSize = true,
                Dock = DockStyle.Fill,
                ColumnCount = 5,
                RowCount = 1,
            };
            filters.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int width in new[] { 115, 115, 115, 75 })
                filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));

            Control[] fields = [GameShopSearchBox, ClassFilter_lb, SectionFilter_lb, CategoryFilter_lb, ResetFilter_button];
            for (int i = 0; i < fields.Length; i++)
            {
                fields[i].Dock = DockStyle.Fill;
                fields[i].Margin = new Padding(0, 0, i == fields.Length - 1 ? 0 : 6, 0);
                filters.Controls.Add(fields[i], i, 0);
            }
            return filters;
        }

        private void SizeShopColumns()
        {
            int reserved = ShopItemsView.Columns.Cast<ColumnHeader>().Skip(1).Sum(column => column.Width);
            ShopItemsView.Columns[0].Width = Math.Max(145,
                ShopItemsView.ClientSize.Width - reserved - SystemInformation.VerticalScrollBarWidth);
        }

        private void GameShop_Load(object sender, EventArgs e)
        {
            UpdateInterface();
            LoadItemsIntoComboBox();
            ItemComboBox.SelectedIndex = -1;
        }

        private void GameShop_FormClosed(object sender, FormClosedEventArgs e)
        {
            Envir.SaveDB();
        }

        public class ListBoxItem
        {
            public string DisplayMember { get; set; }
            public object ValueMember { get; set; }

            public override string ToString()
            {
                return DisplayMember;
            }
        }

        private static string CategoryLabel(string category)
        {
            string key = "ShopCategory." + category;
            string translated = UiLocalizer.T(key);
            return translated == key ? UiLocalizer.T(category) : translated;
        }

        private void LoadGameShopItems(GameShopItem focus = null)
        {
            refreshingFilters = true;
            try
            {
                ClassFilter_lb.Items.Clear();
                CategoryFilter_lb.Items.Clear();
                ClassFilter_lb.Items.Add("All Classes");
                CategoryFilter_lb.Items.Add("All Categories");
                foreach (var item in Envir.GameShopList)
                {
                    if (!string.IsNullOrEmpty(item.Class) && !ClassFilter_lb.Items.Contains(item.Class))
                        ClassFilter_lb.Items.Add(item.Class);
                    if (!string.IsNullOrEmpty(item.Category) && !CategoryFilter_lb.Items.Contains(item.Category))
                        CategoryFilter_lb.Items.Add(item.Category);
                }

                ClassFilter_lb.SelectedItem = "All Classes";
                CategoryFilter_lb.SelectedItem = "All Categories";
                SectionFilter_lb.SelectedItem = "All Items";
                if (focus != null) GameShopSearchBox.Clear();
            }
            finally
            {
                refreshingFilters = false;
            }
            UpdateGameShopList(focus);
        }

        private void UpdateGameShopList(GameShopItem focus = null)
        {
            if (refreshingFilters) return;
            string classFilter = ClassFilter_lb.SelectedItem as string ?? "All Classes";
            string categoryFilter = CategoryFilter_lb.SelectedItem as string ?? "All Categories";
            string section = SectionFilter_lb.SelectedItem as string ?? "All Items";
            string search = GameShopSearchBox.Text.Trim();
            var selected = focus == null ? SelectedItems.ToHashSet() : new HashSet<GameShopItem> { focus };

            refreshingSelection = true;
            ShopItemsView.BeginUpdate();
            try
            {
                ShopItemsView.Items.Clear();
                foreach (var item in Envir.GameShopList)
                {
                    if (classFilter != "All Classes" && item.Class != classFilter) continue;
                    if (categoryFilter != "All Categories" && item.Category != categoryFilter) continue;
                    if (section == "Top Items" && !item.TopItem ||
                        section == "Sale Items" && !item.Deal ||
                        section == "New Items" && item.Date <= Envir.Now.AddDays(-7)) continue;

                    string name = ItemLabel(item);
                    if (!DatabaseEditorText.Matches(name, search)) continue;

                    var row = new ListViewItem(name) { Tag = item, ToolTipText = name };
                    row.SubItems.AddRange(new[] { "", "", "", "" });
                    FillShopRow(row, item, name);
                    ShopItemsView.Items.Add(row);
                    row.Selected = selected.Contains(item);
                }
            }
            finally
            {
                ShopItemsView.EndUpdate();
                refreshingSelection = false;
            }
            UpdateInterface();
            if (focus != null && ShopItemsView.SelectedItems.Count == 1)
                ShopItemsView.SelectedItems[0].EnsureVisible();
        }

        private static string ItemLabel(GameShopItem item)
        {
            string name = DatabaseEditorText.Item(item.Info);
            return name.Length == 0 ? $"物品编号 {item.ItemIndex}" : name;
        }

        private static void FillShopRow(ListViewItem row, GameShopItem item, string name)
        {
            row.Text = row.ToolTipText = name;
            row.SubItems[1].Text = string.IsNullOrWhiteSpace(item.Category) ? "未分类" : CategoryLabel(item.Category);
            row.SubItems[2].Text = item.GoldPrice.ToString("N0");
            row.SubItems[3].Text = item.CreditPrice.ToString("N0");
            row.SubItems[4].Text = item.Stock == 0 ? "不限" : item.Stock.ToString("N0");
        }

        private void RefreshSelectedRows()
        {
            foreach (ListViewItem row in ShopItemsView.SelectedItems)
            {
                var item = (GameShopItem)row.Tag;
                FillShopRow(row, item, ItemLabel(item));
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != (Keys.Control | Keys.F)) return base.ProcessCmdKey(ref msg, keyData);
            GameShopSearchBox.Focus();
            GameShopSearchBox.SelectAll();
            return true;
        }

        private void ShopItemsView_SelectedIndexChanged(object sender, EventArgs e) => UpdateInterface();

        public void UpdateInterface()
        {
            if (refreshingSelection) return;
            SelectedItems = ShopItemsView.SelectedItems.Cast<ListViewItem>().Select(row => (GameShopItem)row.Tag).ToList();
            refreshingSelection = true;
            try { LoadSelection(); }
            finally { refreshingSelection = false; }
        }

        private void LoadSelection()
        {
            if (SelectedItems.Count == 0)
            {
                GoldPrice_textbox.Text = String.Empty;
                GPPrice_textbox.Text = String.Empty;
                Stock_textbox.Text = String.Empty;
                Individual_checkbox.Checked = false;
                Class_combo.SelectedItem = "All";
                Category_textbox.Text = "";
                TopItem_checkbox.Checked = false;
                DealofDay_checkbox.Checked = false;
                CredxGold_textbox.Text = exchangeRate.ToString();
                ItemDetails_gb.Visible = false;
                TotalSold_label.Text = "0";
                LeftinStock_label.Text = "";
                Count_textbox.Text = String.Empty;
                CreditOnlyBox.Checked = false;
                GoldOnlyBox.Checked = false;

                // Reset ComboBox
                ItemComboBox.SelectedIndex = -1;

                return;
            }

            ItemDetails_gb.Visible = true;

            GoldPrice_textbox.Text = SelectedItems[0].GoldPrice.ToString();
            GPPrice_textbox.Text = SelectedItems[0].CreditPrice.ToString();
            Stock_textbox.Text = SelectedItems[0].Stock.ToString();
            Individual_checkbox.Checked = SelectedItems[0].iStock;
            Class_combo.SelectedItem = SelectedItems[0].Class;
            Category_textbox.Text = SelectedItems[0].Category;
            TopItem_checkbox.Checked = SelectedItems[0].TopItem;
            DealofDay_checkbox.Checked = SelectedItems[0].Deal;
            Count_textbox.Text = SelectedItems[0].Count.ToString();
            CreditOnlyBox.Checked = SelectedItems[0].CanBuyCredit;
            GoldOnlyBox.Checked = SelectedItems[0].CanBuyGold;

            // Set the ItemComboBox selection to match the ItemIndex
            if (SelectedItems[0].Info != null && !string.IsNullOrEmpty(SelectedItems[0].Info.Name))
            {
                var itemName = SelectedItems[0].Info.Name;

                // Select the corresponding item in the ComboBox
                if (ItemComboBox.Items.Contains(itemName))
                {
                    ItemComboBox.SelectedItem = itemName;
                }
                else
                {
                    ItemComboBox.SelectedIndex = -1; // Reset if no match found
                }
            }
            else
            {
                ItemComboBox.SelectedIndex = -1; // Reset if no valid Info or Name
            }

            GetStats();
        }

        private void GetStats()
        {
            int purchased;

            SMain.Envir.GameshopLog.TryGetValue(SelectedItems[0].GIndex, out purchased);
            TotalSold_label.Text = purchased.ToString();

            if (!Individual_checkbox.Checked && SelectedItems[0].Stock != 0)
            {
                if (SelectedItems[0].Stock - purchased >= 0)
                    LeftinStock_label.Text = (SelectedItems[0].Stock - purchased).ToString();
                else
                    LeftinStock_label.Text = "";
            }
            else if (SelectedItems[0].Stock == 0)
            {
                LeftinStock_label.Text = UiLocalizer.T("Infinite");
            }
            else if (Individual_checkbox.Checked)
            {
                LeftinStock_label.Text = UiLocalizer.T("Can't calc individual levels");
            }
        }

        private void GoldPrice_textbox_TextChanged(object sender, EventArgs e)
        {
            if (refreshingSelection || SelectedItems.Count == 0) return;
            uint temp;

            if (!uint.TryParse(GoldPrice_textbox.Text, out temp))
            {
                GoldPrice_textbox.BackColor = Color.Red;
                return;
            }

            GoldPrice_textbox.BackColor = SystemColors.Window;

            for (int i = 0; i < SelectedItems.Count; i++)
                SelectedItems[i].GoldPrice = temp;
            RefreshSelectedRows();
        }

        private void GPPrice_textbox_TextChanged(object sender, EventArgs e)
        {
            if (refreshingSelection || !GPPrice_textbox.Focused || SelectedItems.Count == 0) return;

            uint temp;

            if (!uint.TryParse(ActiveControl.Text, out temp))
            {
                ActiveControl.BackColor = Color.Red;
                return;
            }

            ActiveControl.BackColor = SystemColors.Window;

            for (int i = 0; i < SelectedItems.Count; i++)
                SelectedItems[i].CreditPrice = temp;

            GoldPrice_textbox.Text = (temp * exchangeRate).ToString();
            RefreshSelectedRows();
        }

        private void Class_combo_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (refreshingSelection || !Class_combo.Focused || Class_combo.SelectedItem is not string value) return;
            foreach (var item in SelectedItems) item.Class = value;
        }

        private void TopItem_checkbox_CheckedChanged(object sender, EventArgs e)
        {
            if (refreshingSelection || SelectedItems.Count == 0) return;
            if (ActiveControl != sender) return;

            for (int i = 0; i < SelectedItems.Count; i++)
                SelectedItems[i].TopItem = TopItem_checkbox.Checked;
        }

        private void Remove_button_Click(object sender, EventArgs e)
        {
            if (SelectedItems.Count == 0) return;

            if (MessageBox.Show(UiLocalizer.T("Are you sure you want to remove the selected Items?"), UiLocalizer.T("Remove Items?"), MessageBoxButtons.YesNo) != DialogResult.Yes) return;

            for (int i = 0; i < SelectedItems.Count; i++) Envir.Remove(SelectedItems[i]);

            LoadGameShopItems();
            UpdateInterface();
        }

        private void DealofDay_checkbox_CheckedChanged(object sender, EventArgs e)
        {
            if (refreshingSelection || SelectedItems.Count == 0) return;
            if (ActiveControl != sender) return;

            for (int i = 0; i < SelectedItems.Count; i++)
                SelectedItems[i].Deal = DealofDay_checkbox.Checked;
        }

        private void Category_textbox_TextChanged(object sender, EventArgs e)
        {
            if (refreshingSelection || !Category_textbox.Focused) return;
            foreach (var item in SelectedItems) item.Category = Category_textbox.Text;
            RefreshSelectedRows();
        }

        private void Stock_textbox_TextChanged(object sender, EventArgs e)
        {
            if (refreshingSelection || SelectedItems.Count == 0) return;
            if (ActiveControl != sender) return;

            int temp;

            if (!int.TryParse(ActiveControl.Text, out temp) || temp < 0)
            {
                ActiveControl.BackColor = Color.Red;
                return;
            }

            ActiveControl.BackColor = SystemColors.Window;

            for (int i = 0; i < SelectedItems.Count; i++)
                SelectedItems[i].Stock = temp;

            RefreshSelectedRows();
            if (SelectedItems.Count > 0) GetStats();
        }

        private void Individual_checkbox_CheckedChanged(object sender, EventArgs e)
        {
            if (refreshingSelection || SelectedItems.Count == 0) return;
            if (ActiveControl != sender) return;

            for (int i = 0; i < SelectedItems.Count; i++)
                SelectedItems[i].iStock = Individual_checkbox.Checked;

        }

        private void CredxGold_textbox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            short temp;

            if (!short.TryParse(ActiveControl.Text, out temp) || temp < 1)
            {
                ActiveControl.BackColor = Color.Red;
                return;
            }

            ActiveControl.BackColor = SystemColors.Window;
            exchangeRate = temp;
        }

        private void Count_textbox_TextChanged(object sender, EventArgs e)
        {
            if (refreshingSelection || SelectedItems.Count == 0) return;
            if (ActiveControl != sender) return;

            ushort temp;

            if (!ushort.TryParse(ActiveControl.Text, out temp) || temp > 999)
            {
                ActiveControl.BackColor = Color.Red;
                return;
            }

            if (temp < 1)
            {
                temp = 1;
                ActiveControl.Text = "1";
            }
            else if (temp > SelectedItems[0].Info.StackSize)
            {
                temp = SelectedItems[0].Info.StackSize;
                ActiveControl.Text = SelectedItems[0].Info.StackSize.ToString();
            }

            ActiveControl.BackColor = SystemColors.Window;
            SelectedItems[0].Count = temp;
        }

        private void ClassFilter_lb_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateGameShopList();
        }

        private void SectionFilter_lb_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateGameShopList();
        }

        private void CategoryFilter_lb_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateGameShopList();
        }

        private void ResetFilter_button_Click(object sender, EventArgs e)
        {
            ClassFilter_lb.SelectedItem = "All Classes";
            CategoryFilter_lb.SelectedItem = "All Categories";
            SectionFilter_lb.SelectedItem = "All Items";
            UpdateGameShopList();

        }

        private void ServerLog_button_Click(object sender, EventArgs e)
        {
            if (SMain.Envir.Running)
            {
                if (MessageBox.Show(UiLocalizer.T("Reseting purchase logs cannot be reverted and will set stock levels back to defaults, This will take effect instantly."), UiLocalizer.T("Remove Logs?"), MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                MainLoop.Run(this, Text, SMain.Envir.ClearGameshopLog, () => { if (SelectedItems.Count > 0) GetStats(); });
            }
            else
            {
                if (MessageBox.Show(UiLocalizer.T("Reseting purchase logs cannot be reverted and will set stock levels back to defaults, This will take effect when you start the server"), UiLocalizer.T("Remove Logs?"), MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                SMain.Envir.ResetGS = true;
            }
        }
        private void GoldOnlyBox_CheckedChanged(object sender, EventArgs e)
        {
            if (refreshingSelection || SelectedItems.Count == 0) return;
            if (ActiveControl != sender)
                return;

            for (int i = 0; i < SelectedItems.Count; i++)
                SelectedItems[i].CanBuyGold = GoldOnlyBox.Checked;
        }

        private void CreditOnly_CheckedChanged(object sender, EventArgs e)
        {
            if (refreshingSelection || SelectedItems.Count == 0) return;
            if (ActiveControl != sender)
                return;

            for (int i = 0; i < SelectedItems.Count; i++)
                SelectedItems[i].CanBuyCredit = CreditOnlyBox.Checked;
        }

        #region Load Items
        private void LoadItemsIntoComboBox()
        {
            ItemComboBox.Items.Clear();

            // Add "None" as a default option
            ItemComboBox.Items.Add("None");

            // Add all items from ItemInfoList
            foreach (var item in SMain.EditEnvir.ItemInfoList)
            {
                if (!string.IsNullOrEmpty(item.Name))
                {
                    ItemComboBox.Items.Add($"{item.Name}");
                }
            }

            ItemComboBox.SelectedIndex = 0; // Default to "None"
        }
        #endregion

        private void Add_Button_Click(object sender, EventArgs e)
        {
            if (SMain.EditEnvir.ItemInfoList == null || SMain.EditEnvir.ItemInfoList.Count == 0)
            {
                MessageBox.Show(UiLocalizer.T("No items available to add."), UiLocalizer.T("Error"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Get the first item's index as default
            var defaultItem = SMain.EditEnvir.ItemInfoList.First();
            int firstItemIndex = defaultItem.Index;

            // Find the next available GIndex
            int nextGIndex = SMain.EditEnvir.GameShopList.Count > 0
                ? SMain.EditEnvir.GameShopList.Max(item => item.GIndex) + 1
                : 1;

            // Create the new GameShopItem
            var newItem = new GameShopItem
            {
                GIndex = nextGIndex,
                GoldPrice = 0,
                CreditPrice = 0,
                ItemIndex = firstItemIndex,
                Info = defaultItem,
                Date = DateTime.Now,
                Class = "None",
                Category = "None"
            };

            // Add to GameShopList (main data source)
            SMain.EditEnvir.GameShopList.Add(newItem);

            LoadGameShopItems(newItem);

            // Save the database
            Envir.SaveDB();
        }

        private void ItemComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            // Ensure we have a selected GameShopItem
            if (refreshingSelection || SelectedItems.Count == 0)
                return;

            // Get the selected item name
            var selectedName = ItemComboBox.SelectedItem as string;
            if (string.IsNullOrEmpty(selectedName) || selectedName == "None")
                return;

            // Find the corresponding ItemInfo object by name
            var newItemInfo = SMain.EditEnvir.ItemInfoList
                .FirstOrDefault(x => x.Name == selectedName);

            if (newItemInfo == null)
                return;

            // Update the selected GameShopItem
            var selectedGameShopItem = SelectedItems[0];
            selectedGameShopItem.ItemIndex = newItemInfo.Index;
            selectedGameShopItem.Info = newItemInfo;

            RefreshSelectedRows();
        }

        #region Search Box
        private void GameShopSearchBox_TextChanged(object sender, EventArgs e)
        {
            UpdateGameShopList();
        }

        #endregion

        private void ExportButton_Click(object sender, EventArgs e)
        {
            if (ShopItemsView.Items.Count == 0)
            {
                MessageBox.Show(UiLocalizer.T("No items to export."), UiLocalizer.T("Export Failed"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string exportDir = Path.Combine(Application.StartupPath, "Exports");
            if (!Directory.Exists(exportDir))
                Directory.CreateDirectory(exportDir);

            SaveFileDialog saveDialog = new SaveFileDialog
            {
                Title = "导出商城商品",
                Filter = "文本文件 (*.txt)|*.txt",
                FileName = "GameShop_Export.txt",
                InitialDirectory = exportDir
            };

            if (saveDialog.ShowDialog() != DialogResult.OK)
                return;

            List<string> lines = new List<string>
            {
                "GameShop Info",
                ""
            };

            foreach (ListViewItem row in ShopItemsView.Items)
            {
                if (row.Tag is GameShopItem item && item.Info != null)
                {
                    string name = item.Info.Name;
                    uint gp = item.CreditPrice;
                    uint gold = item.GoldPrice;

                    lines.Add($"{name}: GameGold: {gp:n0} Gold: {gold:n0}");
                }
            }

            File.WriteAllLines(saveDialog.FileName, lines);

            MessageBox.Show(UiLocalizer.T("Export complete."), UiLocalizer.T("Success"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
