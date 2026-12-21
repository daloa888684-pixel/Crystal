using System.Data;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.VisualBasic;
using Server.MirEnvir;

namespace Server.Database
{
    public partial class ItemInfoFormNew : Form
    {
        public Envir Envir => SMain.EditEnvir;

        private readonly Array StatEnums = Enum.GetValues(typeof(Stat));
        private readonly Array BindEnums = Enum.GetValues(typeof(BindMode));
        private readonly Array SpecialEnums = Enum.GetValues(typeof(SpecialItemMode));

        private bool _isInGemContext = false;
        private Dictionary<int, string> _defaultItemHeaderMappings = new();
        private Dictionary<int, string> _gemItemHeaderMappings = new();

        private DataTable Table;
        private DatabaseEditorPages _pages;

        public ItemInfoFormNew()
        {
            InitializeComponent();
            UiLocalizer.Apply(this);

            SetDoubleBuffered(itemInfoGridView);

            InitializeItemInfoFilters();
            InitializeItemInfoGridView();

            CreateDynamicColumns();
            MapHeaderText();
            PopulateTable();

            // register after initializing data to prevent erroneous throws
            itemInfoGridView.CellValueChanged += CellValueChanged;
            itemInfoGridView.CellValidating += itemInfoGridView_CellValidating;
            itemInfoGridView.MouseClick += ItemInfoGridView_MouseClick;
            itemInfoGridView.SelectionChanged += ItemInfoGridView_SelectionChanged;
            itemInfoGridView.CellBeginEdit += ItemInfoGridView_CellBeginEdit;
            itemInfoGridView.CellEndEdit += ItemInfoGridView_CellEndEdit;
        }



        public static void SetDoubleBuffered(Control c)
        {
            System.Reflection.PropertyInfo aProp =
                  typeof(Control).GetProperty(
                        "DoubleBuffered",
                        System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance);

            aProp.SetValue(c, true, null);
        }

        private void InitializeItemInfoFilters()
        {
            Dictionary<String, String> filterItems = new()
            {
                { "-1", UiLocalizer.T("All") }
            };

            var types = Enum.GetValues(typeof(ItemType));
            foreach (ItemType type in types)
            {
                filterItems.Add(((byte)type).ToString(), DatabaseEditorText.EnumName(type));
            }

            drpFilterType.DataSource = new BindingSource(filterItems, null);
            drpFilterType.DisplayMember = "Value";
            drpFilterType.ValueMember = "Key";
        }

        private void InitializeItemInfoGridView()
        {
            itemInfoGridView.AutoGenerateColumns = false;
            Modified.ValueType = typeof(bool);
            ItemIndex.ValueType = typeof(int);
            ItemIndex.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            ItemIndex.Width = 68;
            ItemName.ValueType = typeof(string);
            ItemName.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            ItemName.Width = 225;
            DatabaseEditorDisplayCell.Use(ItemName, value => DatabaseEditorText.Item((string)value));
            ItemRandomStatsId.ValueType = typeof(byte);
            ItemRequiredAmount.ValueType = typeof(byte);
            ItemImage.ValueType = typeof(ushort);
            ItemShape.ValueType = typeof(short);
            ItemEffect.ValueType = typeof(byte);
            ItemStackSize.ValueType = typeof(ushort);
            ItemSlots.ValueType = typeof(byte);
            ItemWeight.ValueType = typeof(byte);

            ItemLightIntensity.ValueType = typeof(byte);
            ItemLightRange.ValueType = typeof(byte);
            ItemDurability.ValueType = typeof(ushort);
            ItemPrice.ValueType = typeof(uint);
            ItemToolTip.ValueType = typeof(string);

            StartItem.ValueType = typeof(bool);
            NeedIdentify.ValueType = typeof(bool);
            ShowGroupPickup.ValueType = typeof(bool);
            GlobalDropNotify.ValueType = typeof(bool);
            ClassBased.ValueType = typeof(bool);
            LevelBased.ValueType = typeof(bool);
            CanMine.ValueType = typeof(bool);
            CanFastRun.ValueType = typeof(bool);
            CanAwakening.ValueType = typeof(bool);

            //Basic
            ItemType.ValueType = typeof(ItemType);
            ItemType.DataSource = Enum2DataTable<ItemType>();
            ItemType.ValueMember = "Value";
            ItemType.DisplayMember = "Display";

            ItemGrade.ValueType = typeof(ItemGrade);
            ItemGrade.DataSource = Enum2DataTable<ItemGrade>();
            ItemGrade.ValueMember = "Value";
            ItemGrade.DisplayMember = "Display";

            ItemRequiredType.ValueType = typeof(RequiredType);
            ItemRequiredType.DataSource = Enum2DataTable<RequiredType>();
            ItemRequiredType.ValueMember = "Value";
            ItemRequiredType.DisplayMember = "Display";

            ItemRequiredGender.ValueType = typeof(RequiredGender);
            ItemRequiredGender.DataSource = Enum2DataTable<RequiredGender>();
            ItemRequiredGender.ValueMember = "Value";
            ItemRequiredGender.DisplayMember = "Display";

            ItemRequiredClass.ValueType = typeof(RequiredClass);
            ItemRequiredClass.DataSource = Enum2DataTable<RequiredClass>();
            ItemRequiredClass.ValueMember = "Value";
            ItemRequiredClass.DisplayMember = "Display";

            ItemSet.ValueType = typeof(ItemSet);
            ItemSet.DataSource = Enum2DataTable<ItemSet>();
            ItemSet.ValueMember = "Value";
            ItemSet.DisplayMember = "Display";
        }

        public static DataTable Enum2DataTable<T>() where T : Enum
        {
            DataTable enumTable = new DataTable();
            enumTable.Columns.Add(new DataColumn("Value", Enum.GetUnderlyingType(typeof(T))));
            enumTable.Columns.Add(new DataColumn("Display", typeof(string)));
            DataRow EnumRow;

            foreach (T E in Enum.GetValues(typeof(T)))
            {
                EnumRow = enumTable.NewRow();
                EnumRow["Value"] = E;
                EnumRow["Display"] = DatabaseEditorText.EnumName(E);
                enumTable.Rows.Add(EnumRow);
            }

            return enumTable;
        }

        private void CreateDynamicColumns()
        {
            foreach (Stat stat in StatEnums)
            {
                if (stat == Stat.Unknown) continue;

                var key = stat.ToString();
                var strKey = DatabaseEditorText.EnumName(stat);

                var sign = "";

                if (key.Contains("Percent"))
                    sign = "%";
                else if (key.Contains("Multiplier"))
                    sign = "x";

                var col = new DataGridViewTextBoxColumn
                {
                    HeaderText = $"{strKey} {sign}",
                    Name = "Stat" + stat.ToString(),
                    ValueType = typeof(int),
                    DataPropertyName = "Stat" + stat.ToString()
                };

                itemInfoGridView.Columns.Add(col);
            }

            foreach (BindMode bind in BindEnums)
            {
                if (bind == BindMode.None) continue;

                var col = new DataGridViewCheckBoxColumn
                {
                    HeaderText = DatabaseEditorText.EnumName(bind),
                    Name = "Bind" + bind.ToString(),
                    ValueType = typeof(bool),
                    DataPropertyName = "Bind" + bind.ToString()
                };

                itemInfoGridView.Columns.Add(col);
            }

            foreach (SpecialItemMode special in SpecialEnums)
            {
                if (special == SpecialItemMode.None) continue;

                var col = new DataGridViewCheckBoxColumn
                {
                    HeaderText = DatabaseEditorText.EnumName(special),
                    Name = "Special" + special.ToString(),
                    ValueType = typeof(bool),
                    DataPropertyName = "Special" + special.ToString()
                };

                itemInfoGridView.Columns.Add(col);
            }
        }

        private void PopulateTable()
        {
            Table = new DataTable("itemInfo");

            foreach (DataGridViewColumn col in itemInfoGridView.Columns)
            {
                Table.Columns.Add(col.DataPropertyName, col.ValueType);
            }

            DatabaseEditorText.AddNameSearch(Table, "ItemName", DatabaseEditorText.Item);
            Table.BeginLoadData();

            foreach (ItemInfo item in Envir.ItemInfoList)
            {
                DataRow row = Table.NewRow();

                row["Modified"] = false;

                row["ItemIndex"] = item.Index;
                row["ItemName"] = item.Name;

                row["ItemType"] = item.Type;
                row["ItemGrade"] = item.Grade;
                row["ItemRequiredType"] = item.RequiredType;
                row["ItemRequiredGender"] = item.RequiredGender;
                row["ItemRequiredClass"] = item.RequiredClass;
                row["ItemSet"] = item.Set;
                row["ItemRandomStatsId"] = item.RandomStatsId;
                row["ItemRequiredAmount"] = item.RequiredAmount;
                row["ItemImage"] = item.Image;
                row["ItemShape"] = item.Shape;
                row["ItemEffect"] = item.Effect;
                row["ItemStackSize"] = item.StackSize;
                row["ItemSlots"] = item.Slots;
                row["ItemWeight"] = item.Weight;
                row["ItemLightRange"] = (byte)(item.Light % 15);
                row["ItemLightIntensity"] = (byte)(item.Light / 15);
                row["ItemDurability"] = item.Durability;
                row["ItemPrice"] = item.Price;
                row["ItemToolTip"] = item.ToolTip;

                row["StartItem"] = item.StartItem;
                row["NeedIdentify"] = item.NeedIdentify;
                row["ShowGroupPickup"] = item.ShowGroupPickup;
                row["GlobalDropNotify"] = item.GlobalDropNotify;
                row["ClassBased"] = item.ClassBased;
                row["LevelBased"] = item.LevelBased;
                row["CanMine"] = item.CanMine;
                row["CanFastRun"] = item.CanFastRun;
                row["CanAwakening"] = item.CanAwakening;

                foreach (Stat stat in StatEnums)
                {
                    if (stat == Stat.Unknown) continue;

                    row["Stat" + stat.ToString()] = item.Stats[stat];
                }

                foreach (BindMode bind in BindEnums)
                {
                    if (bind == BindMode.None) continue;

                    row["Bind" + bind.ToString()] = item.Bind.HasFlag(bind);
                }

                foreach (SpecialItemMode special in SpecialEnums)
                {
                    if (special == SpecialItemMode.None) continue;

                    row["Special" + special.ToString()] = item.Unique.HasFlag(special);
                }

                Table.Rows.Add(row);
            }

            Table.EndLoadData();
            _pages = new DatabaseEditorPages(itemInfoGridView, Table);

            itemInfoGridView.Columns["Modified"].ReadOnly = true;
        }

        private void UpdateFilter()
        {
            if (itemInfoGridView.DataSource == null ||
                drpFilterType.SelectedItem is not KeyValuePair<string, string> type) return;

            string search = txtSearch.Text.Trim();
            string typeFilter = type.Key == "-1" ? string.Empty : $"[ItemType] = {type.Key}";
            string nameFilter = search.Length == 0 ? string.Empty : DatabaseEditorText.NameFilter(search);
            _pages.Filter(string.Join(" AND ", new[] { typeFilter, nameFilter }.Where(filter => filter.Length > 0)));
        }

        private void SaveForm()
        {
            int lastIndex = 0;
            if (Envir.ItemInfoList.Count > 0)
            {
                lastIndex = Envir.ItemInfoList.Max(x => x.Index);
            }

            foreach (DataRow row in Table.Rows)
            {
                if (row.RowState == DataRowState.Deleted || string.IsNullOrWhiteSpace(row.Field<string>("ItemName")))
                {
                    continue;
                }

                ItemInfo item;

                if (row.IsNull("ItemIndex"))
                {
                    Envir.ItemInfoList.Add(item = new ItemInfo());

                    item.Index = ++lastIndex;
                }
                else
                {
                    int index = (int)row["ItemIndex"];

                    item = Envir.ItemInfoList.FirstOrDefault(x => x.Index == index);

                    if (item == null || row.IsNull("Modified") || !(bool)row["Modified"]) continue;
                }

                item.Name = (string)row["ItemName"];
                item.Type = (ItemType)row["ItemType"];
                item.Grade = (ItemGrade)row["ItemGrade"];
                item.RequiredType = (RequiredType)row["ItemRequiredType"];
                item.RequiredGender = (RequiredGender)row["ItemRequiredGender"];
                item.RequiredClass = (RequiredClass)row["ItemRequiredClass"];
                item.Set = (ItemSet)row["ItemSet"];
                item.RandomStatsId = (byte)row["ItemRandomStatsId"];
                item.RequiredAmount = (byte)row["ItemRequiredAmount"];
                item.Image = (ushort)row["ItemImage"];
                item.Shape = (short)row["ItemShape"];
                item.Effect = (byte)row["ItemEffect"];
                item.StackSize = (ushort)row["ItemStackSize"];
                item.Slots = (byte)row["ItemSlots"];
                item.Weight = (byte)row["ItemWeight"];

                item.StartItem = (bool)row["StartItem"];
                item.NeedIdentify = (bool)row["NeedIdentify"];
                item.ShowGroupPickup = (bool)row["ShowGroupPickup"];
                item.GlobalDropNotify = (bool)row["GlobalDropNotify"];
                item.ClassBased = (bool)row["ClassBased"];
                item.LevelBased = (bool)row["LevelBased"];
                item.CanMine = (bool)row["CanMine"];
                item.CanFastRun = (bool)row["CanFastRun"];
                item.CanAwakening = (bool)row["CanAwakening"];

                var light = ((byte)row["ItemLightRange"] % 15) + ((byte)row["ItemLightIntensity"] * 15);
                item.Light = (byte)Math.Min(byte.MaxValue, light);
                item.Durability = (ushort)row["ItemDurability"];
                item.Price = (uint)row["ItemPrice"];
                item.ToolTip = row["ItemToolTip"].ToString();

                item.Stats.Clear();
                item.Bind = BindMode.None;
                item.Unique = SpecialItemMode.None;

                foreach (DataGridViewColumn col in itemInfoGridView.Columns)
                {
                    if (col.Name.StartsWith("Stat"))
                    {
                        var stat = col.Name.Substring(4);

                        Stat enumStat = (Stat)Enum.Parse(typeof(Stat), stat);

                        item.Stats[enumStat] = (int)row[col.DataPropertyName];
                    }
                    else if (col.Name.StartsWith("Bind"))
                    {
                        var bind = col.Name.Substring(4);

                        BindMode enumBind = (BindMode)Enum.Parse(typeof(BindMode), bind);

                        if ((bool)row[col.DataPropertyName])
                        {
                            item.Bind |= enumBind;
                        }
                    }
                    else if (col.Name.StartsWith("Special"))
                    {
                        var special = col.Name.Substring(7);

                        SpecialItemMode enumSpecial = (SpecialItemMode)Enum.Parse(typeof(SpecialItemMode), special);

                        if ((bool)row[col.DataPropertyName])
                        {
                            item.Unique |= enumSpecial;
                        }
                    }
                }
            }
            SaveDropRecipeQuestFiles();
        }

        private DataRow FindRowByItemName(string value)
        {
            foreach (DataRow row in Table.Rows)
            {
                var val = row["ItemName"];

                if (val?.ToString().Equals(value) ?? false)
                {
                    return row;
                }
            }

            return null;
        }
        private DataRow FindRowByItemIndex(string value)
        {
            foreach (DataRow row in Table.Rows)
            {
                var val = row["ItemIndex"];

                if (val?.ToString().Equals(value) ?? false)
                {
                    return row;
                }
            }

            return null;
        }

        private void itemInfoGridView_CellValidating(object sender, DataGridViewCellValidatingEventArgs e)
        {
            var col = itemInfoGridView.Columns[e.ColumnIndex];

            if (col.Name.Equals("Modified", comparisonType: StringComparison.CurrentCultureIgnoreCase) ||
                col.Name.Equals("ItemIndex", comparisonType: StringComparison.CurrentCultureIgnoreCase))
            {
                return;
            }

            var cell = itemInfoGridView.Rows[e.RowIndex].Cells[col.Name];

            var val = e.FormattedValue.ToString();

            itemInfoGridView.Rows[e.RowIndex].ErrorText = "";

            if (cell.OwningColumn.Name == "ItemName")
            {
                var existingRow = FindRowByItemName(val);
                if (existingRow != null)
                {
                    var existingIndex = existingRow["ItemIndex"].ToString();
                    var currentIndex = itemInfoGridView.Rows[e.RowIndex].Cells["ItemIndex"].Value?.ToString() ?? "";
                    if (existingIndex != currentIndex)
                    {
                        e.Cancel = true;
                        itemInfoGridView.Rows[e.RowIndex].ErrorText = UiLocalizer.T("An item with this name already exists.");
                    }
                }
            }
            //Only AttackSpeed stat can be negative
            else if (col.ValueType == typeof(int) && col.Name != "StatAttackSpeed" && int.TryParse(val, out int val1) && val1 < 0)
            {
                e.Cancel = true;
                itemInfoGridView.Rows[e.RowIndex].ErrorText = UiLocalizer.T("the value must be a positive integer");
            }
            else if (col.ValueType == typeof(int) && !int.TryParse(val, out _))
            {
                e.Cancel = true;
                itemInfoGridView.Rows[e.RowIndex].ErrorText = UiLocalizer.T("the value must be an integer");
            }
            else if (col.ValueType == typeof(byte) && !byte.TryParse(val, out _))
            {
                e.Cancel = true;
                itemInfoGridView.Rows[e.RowIndex].ErrorText = UiLocalizer.T("the value must be a byte");
            }
            else if (col.ValueType == typeof(short) && !short.TryParse(val, out _))
            {
                e.Cancel = true;
                itemInfoGridView.Rows[e.RowIndex].ErrorText = UiLocalizer.T("the value must be a short");
            }
            else if (col.ValueType == typeof(ushort) && !ushort.TryParse(val, out _))
            {
                e.Cancel = true;
                itemInfoGridView.Rows[e.RowIndex].ErrorText = UiLocalizer.T("the value must be a ushort");
            }
            else if (col.ValueType == typeof(long) && !long.TryParse(val, out _))
            {
                e.Cancel = true;
                itemInfoGridView.Rows[e.RowIndex].ErrorText = UiLocalizer.T("the value must be a long");
            }

            if (!e.Cancel)
            {
                itemInfoGridView.Rows[e.RowIndex].Cells["Modified"].Value = true;
            }
        }

        private void rbtnViewAll_CheckedChanged(object sender, EventArgs e)
        {
            if (rbtnViewAll.Checked)
            {
                foreach (DataGridViewColumn col in itemInfoGridView.Columns)
                {
                    if (col.Name == "Modified") continue;

                    col.Visible = true;
                    continue;
                }
            }
        }

        private void rbtnViewBasic_CheckedChanged(object sender, EventArgs e)
        {
            if (rbtnViewBasic.Checked)
            {
                foreach (DataGridViewColumn col in itemInfoGridView.Columns)
                {
                    if (col.Name == "ItemIndex" || col.Name == "ItemName" || col.Name == "Modified")
                    {
                        continue;
                    }

                    if (col.Name.StartsWith("Item"))
                    {
                        col.Visible = true;
                        continue;
                    }

                    col.Visible = false;
                }
            }
        }

        private void rbtnViewStats_CheckedChanged(object sender, EventArgs e)
        {
            if (rbtnViewStats.Checked)
            {
                foreach (DataGridViewColumn col in itemInfoGridView.Columns)
                {
                    if (col.Name == "ItemIndex" || col.Name == "ItemName" || col.Name == "Modified")
                    {
                        continue;
                    }

                    if (col.Name.StartsWith("Stat"))
                    {
                        col.Visible = true;
                        continue;
                    }

                    col.Visible = false;
                }
            }
        }

        private void rbtnViewBinding_CheckedChanged(object sender, EventArgs e)
        {
            if (rbtnViewBinding.Checked)
            {
                foreach (DataGridViewColumn col in itemInfoGridView.Columns)
                {
                    if (col.Name == "ItemIndex" || col.Name == "ItemName" || col.Name == "Modified")
                    {
                        continue;
                    }

                    if (col.Name.StartsWith("Bind"))
                    {
                        col.Visible = true;
                        continue;
                    }

                    col.Visible = false;
                }
            }
        }

        private void rBtnViewSpecial_CheckedChanged(object sender, EventArgs e)
        {
            var specialCols = new string[]
            {
                "StartItem", "NeedIdentify", "ShowGroupPickup", "GlobalDropNotify", "ClassBased", "LevelBased", "CanMine", "CanFastRun", "CanAwakening"
            };

            if (rBtnViewSpecial.Checked)
            {
                foreach (DataGridViewColumn col in itemInfoGridView.Columns)
                {
                    if (col.Name == "ItemIndex" || col.Name == "ItemName" || col.Name == "Modified")
                    {
                        continue;
                    }

                    if (col.Name.StartsWith("Special"))
                    {
                        col.Visible = true;
                        continue;
                    }

                    if (specialCols.Contains(col.Name))
                    {
                        col.Visible = true;
                        continue;
                    }

                    col.Visible = false;
                }
            }
        }

        private void drpFilterType_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (itemInfoGridView.DataSource == null)
            {
                return;
            }

            UpdateFilter();

            if (drpFilterType.SelectedItem is KeyValuePair<string, string> type &&
                type.Key == ((byte)global::ItemType.Gem).ToString())
            {
                SwapGemContext(true);
            }
            else
            {
                SwapGemContext(false);
            }

        }

        private void txtSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                UpdateFilter();

                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private async void btnImport_Click(object sender, EventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog();
            ofd.Filter = "CSV (*.csv)|*.csv";

            if (ofd.ShowDialog() == DialogResult.OK)
            {
                var fileName = ofd.FileName;
                bool fileError = false;

                var rows = File.ReadAllLines(fileName);

                if (rows.Length > 1)
                {
                    var columns = rows[0].Split(',');

                    if (columns.Length < 2)
                    {
                        fileError = true;
                        MessageBox.Show(UiLocalizer.T("No columns to import."));
                    }

                    if (!fileError)
                    {
                        itemInfoGridView.EditMode = DataGridViewEditMode.EditProgrammatically;

                        int rowsEdited = 0;

                        this.itemInfoGridView.CurrentCell = this.itemInfoGridView[1, 0];
                        var formTitle = this.Text;

                        await Task.Run(() =>
                        {
                            for (int i = 1; i < rows.Length; i++)
                            {
                                var row = rows[i];

                                var cells = row.Split(',');

                                if (string.IsNullOrWhiteSpace(cells[0]))
                                {
                                    continue;
                                }

                                if (cells.Length != columns.Length)
                                {
                                    fileError = true;
                                    MessageBox.Show(UiLocalizer.F("Row {0} column count does not match the headers column count.", i));
                                    break;
                                }

                                var dataRow = FindRowByItemIndex(cells[0]);

                                try
                                {
                                    var progress = ((rowsEdited + 1) / (double)(rows.Length - 1)) * 100;
                                    Invoke(() => this.Text = $"{formTitle} - Importing Progress: {(int)progress}% ({rowsEdited + 1}/{rows.Length - 1})");
                                    Invoke(() => itemInfoGridView.BeginEdit(true));
                                    bool isNew = false;
                                    if (dataRow == null)
                                    {
                                        dataRow = Table.NewRow();
                                        isNew = true;
                                    }

                                    for (int j = 1; j < columns.Length; j++)
                                    {
                                        var column = columns[j];

                                        if (string.IsNullOrWhiteSpace(column))
                                        {
                                            continue;
                                        }

                                        var dataColumn = itemInfoGridView.Columns[column];

                                        if (dataColumn == null)
                                        {
                                            throw new Exception($"Column {column} was not found.");
                                        }
                                        if (dataColumn.Name == "ItemName")
                                        {
                                            var existingRow = FindRowByItemName(cells[j]);
                                            if (existingRow != null)
                                            {
                                                var existingIndex = existingRow["ItemIndex"].ToString();
                                                var currentIndex = dataRow["ItemIndex"].ToString() ?? "";
                                                if (existingIndex != currentIndex)
                                                {
                                                    throw new Exception($"An item named {cells[j]} already exists.");
                                                }
                                            }
                                            if (!isNew) ItemNameChange(dataRow[column].ToString(), cells[j]);
                                        }
                                        if (dataColumn.ValueType.IsEnum)
                                        {
                                            dataRow[column] = Enum.Parse(dataColumn.ValueType, cells[j]);
                                        }
                                        else
                                        {
                                            if (dataColumn.Name == "ItemToolTip")
                                            {
                                                dataRow[column] = cells[j].Trim('"').Replace("\\r\\n", "\r\n");
                                            }
                                            else
                                            {
                                                dataRow[column] = cells[j];
                                            }
                                        }
                                    }
                                    dataRow["Modified"] = true;
                                    if (isNew)
                                    {
                                    {
                                        dataRow[DatabaseEditorPages.ShowingColumn] = false;
                                        Table.Rows.Add(dataRow);
                                    }
                                    }
                                    rowsEdited++;

                                }
                                catch (Exception ex)
                                {
                                    fileError = true;

                                    MessageBox.Show(UiLocalizer.F("Error when importing item {0}. {1}", cells[0], ex.Message));

                                    break;
                                }
                                finally
                                {
                                    Invoke(() => itemInfoGridView.EndEdit());
                                }
                            }
                        });



                        itemInfoGridView.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
                        if (!fileError)
                        {
                            MessageBox.Show(UiLocalizer.F("{0} items have been imported.", rowsEdited));
                        }
                        else
                        {
                            itemInfoGridView.ClearSelection();
                            _pages.Refresh();
                        }
                        this.Text = formTitle;
                    }
                }
                else
                {
                    MessageBox.Show(UiLocalizer.T("No rows to import."));
                }
            }
        }

        private void btnExport_Click(object sender, EventArgs e)
        {
            if (_pages.Results.Count > 0)
            {
                SaveFileDialog sfd = new SaveFileDialog();
                sfd.Filter = "CSV (*.csv)|*.csv";
                sfd.FileName = "ItemInfo Output.csv";
                bool fileError = false;
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    if (File.Exists(sfd.FileName))
                    {
                        try
                        {
                            File.Delete(sfd.FileName);
                        }
                        catch (IOException ex)
                        {
                            fileError = true;
                            MessageBox.Show(UiLocalizer.T("It wasn't possible to write the data to the disk.") + ex.Message);
                        }
                    }
                    if (!fileError)
                    {
                        try
                        {
                            int columnCount = itemInfoGridView.Columns.Count;
                            string columnNames = "";
                            var outputCsv = new List<string>(_pages.Results.Count + 1);
                            for (int i = 1; i < columnCount; i++)
                            {
                                columnNames += itemInfoGridView.Columns[i].Name.ToString() + ",";
                            }
                            outputCsv.Add(columnNames);

                            var line = new StringBuilder();
                            for (int i = 1; (i - 1) < _pages.Results.Count; i++)
                            {
                                line.Clear();

                                DataRowView row = _pages.Results[i - 1];

                                var name = row["ItemName"];
                                if (name == null || name.GetType() == typeof(System.DBNull) || string.IsNullOrWhiteSpace((string)name))
                                {
                                    continue;
                                }

                                for (int j = 1; j < columnCount; j++)
                                {
                                    object value = row[itemInfoGridView.Columns[j].DataPropertyName];

                                    var col = itemInfoGridView.Columns[j];

                                    var valueType = col.ValueType;
                                    if (valueType.IsEnum)
                                    {
                                        line.Append(((Enum.ToObject(valueType, value == DBNull.Value ? 0 : value))?.ToString() ?? "") + ",");
                                    }
                                    else
                                    {
                                        var val = value?.ToString() ?? "";

                                        if (col.Name == "ItemToolTip")
                                        {
                                            line.Append($"\"{val.Replace("\r\n", "\\r\\n")}\",");
                                        }
                                        else
                                        {
                                            line.Append($"{val},");
                                        }
                                    }
                                }

                                if (line.Length > 0)
                                    outputCsv.Add(line.ToString());
                            }

                            File.WriteAllLines(sfd.FileName, outputCsv, Encoding.UTF8);
                            MessageBox.Show(UiLocalizer.T("Data Exported Successfully."), UiLocalizer.T("Info"));
                        }
                        catch (Exception ex)
                        {
                            MessageBox.Show(UiLocalizer.T("Error :") + ex.Message);
                        }
                    }
                }
            }
            else
            {
                MessageBox.Show(UiLocalizer.T("No Items To Export."), UiLocalizer.T("Info"));
            }
        }

        private void itemInfoGridView_DefaultValuesNeeded(object sender, DataGridViewRowEventArgs e)
        {
            var row = e.Row;

            row.Cells["Modified"].Value = (bool)true;
            row.Cells["ItemName"].Value = "";

            row.Cells["ItemType"].Value = (ItemType)0;
            row.Cells["ItemGrade"].Value = (ItemGrade)0;
            row.Cells["ItemRequiredType"].Value = (RequiredType)0;
            row.Cells["ItemRequiredGender"].Value = RequiredGender.None;
            row.Cells["ItemRequiredClass"].Value = RequiredClass.None;
            row.Cells["ItemSet"].Value = (ItemSet)0;
            row.Cells["ItemRandomStatsId"].Value = (byte)0;
            row.Cells["ItemRequiredAmount"].Value = (byte)0;
            row.Cells["ItemImage"].Value = (ushort)0;
            row.Cells["ItemShape"].Value = (short)0;
            row.Cells["ItemEffect"].Value = (byte)0;
            row.Cells["ItemStackSize"].Value = (ushort)1;
            row.Cells["ItemSlots"].Value = (byte)0;
            row.Cells["ItemWeight"].Value = (byte)0;
            row.Cells["ItemLightRange"].Value = (byte)0;
            row.Cells["ItemLightIntensity"].Value = (byte)0;
            row.Cells["ItemDurability"].Value = (ushort)0;
            row.Cells["ItemPrice"].Value = (uint)0;
            row.Cells["ItemToolTip"].Value = (string)"";

            row.Cells["StartItem"].Value = false;
            row.Cells["NeedIdentify"].Value = false;
            row.Cells["ShowGroupPickup"].Value = false;
            row.Cells["GlobalDropNotify"].Value = false;
            row.Cells["ClassBased"].Value = false;
            row.Cells["LevelBased"].Value = false;
            row.Cells["CanMine"].Value = false;
            row.Cells["CanFastRun"].Value = false;
            row.Cells["CanAwakening"].Value = false;

            foreach (Stat stat in StatEnums)
            {
                if (stat == Stat.Unknown) continue;

                row.Cells["Stat" + stat.ToString()].Value = 0;
            }

            foreach (BindMode bind in BindEnums)
            {
                if (bind == BindMode.None) continue;

                row.Cells["Bind" + bind.ToString()].Value = false;
            }

            foreach (SpecialItemMode special in SpecialEnums)
            {
                if (special == SpecialItemMode.None) continue;

                row.Cells["Special" + special.ToString()].Value = false;
            }
        }

        private void ItemInfoGridView_MouseClick(object sender, MouseEventArgs e)
        {

            if (e.Button == MouseButtons.Right &&
                itemInfoGridView.SelectedRows.Count > 1)
            {
                var mouseOverRow = itemInfoGridView.HitTest(e.X, e.Y).RowIndex;
                var mouseOverCol = itemInfoGridView.HitTest(e.X, e.Y).ColumnIndex;

                if (mouseOverRow >= 0 &&
                    mouseOverCol >= 0)
                {
                    var colName = itemInfoGridView.Rows[mouseOverRow].Cells[mouseOverCol].OwningColumn.Name;

                    if (colName == "Modified" ||
                        colName == "ItemIndex" ||
                        colName == "ItemName" ||
                        itemInfoGridView.Rows[mouseOverRow].Cells[mouseOverCol] is DataGridViewComboBoxCell
                        )
                    {
                        return;
                    }

                    string promptText = UiLocalizer.F("Enter new value for column [{0}]:", itemInfoGridView.Columns[mouseOverCol].HeaderText);
                    if (itemInfoGridView.Rows[mouseOverRow].Cells[mouseOverCol] is DataGridViewCheckBoxCell)
                    {
                        promptText += Environment.NewLine + UiLocalizer.T("Enter 1 for tick or 0 for untick");
                    }

                    var updateValue = Interaction.InputBox(promptText,
                                                        UiLocalizer.T("Bulk Update"),
                                                        String.Empty);

                    if (!String.IsNullOrEmpty(updateValue))
                    {
                        foreach (DataGridViewRow selectedRow in itemInfoGridView.SelectedRows)
                        {
                            selectedRow.Cells[mouseOverCol].Value = updateValue;
                        }

                        // for some reason datagridview doesn't reflect selected cell value updating like this
                        // so re-assigning value fixes it. 
                        if (itemInfoGridView.Rows[mouseOverRow].Cells[mouseOverCol] is DataGridViewCheckBoxCell)
                        {
                            itemInfoGridView.Rows[mouseOverRow].Cells[mouseOverCol].Value = updateValue;
                        }
                    }
                }
            }
        }

        private void itemInfoGridView_UserDeletingRow(object sender, DataGridViewRowCancelEventArgs e)
        {
            var row = e.Row;

            if (row.Cells["ItemIndex"].Value != null)
            {
                int index = (int)row.Cells["ItemIndex"].Value;

                var item = Envir.ItemInfoList.FirstOrDefault(x => x.Index == index);

                Envir.ItemInfoList.Remove(item);
            }
        }

        private void itemInfoGridView_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {

        }
        private void Gameshop_button_Click(object sender, EventArgs e)
        {
            foreach (DataGridViewRow row in itemInfoGridView.Rows)
            {
                if (row.Selected && row.Cells["ItemIndex"].Value != null)
                {
                    int index = (int)row.Cells["ItemIndex"].Value;

                    var item = Envir.ItemInfoList.FirstOrDefault(x => x.Index == index);

                    Envir.AddToGameShop(item);
                }
            }

            Envir.SaveDB();
        }

        private void CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 ||
                itemInfoGridView.Columns[e.ColumnIndex].Name == "Modified") return;
            if (itemInfoGridView.Rows[e.RowIndex].DataBoundItem is DataRowView entry)
                entry.Row["Modified"] = true;
        }

        private void ItemInfoGridView_SelectionChanged(object sender, EventArgs e)
        {
            if (itemInfoGridView.CurrentRow != null &&
                itemInfoGridView.CurrentRow.Index != -1)
            {
                var itemType = itemInfoGridView.CurrentRow.Cells["ItemType"];
                bool isGemSelected = itemType.Value is not null && itemType.Value != DBNull.Value &&
                    (global::ItemType)itemType.Value == global::ItemType.Gem;
                SwapGemContext(isGemSelected);
            }
        }

        private void CurrentCellDirtyStateChanged(object sender, EventArgs e)
        {
            if (itemInfoGridView.IsCurrentCellDirty)
            {
                itemInfoGridView.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        }

        private void ItemInfoFormNew_FormClosing(object sender, FormClosingEventArgs e)
        {
            List<String> inError = new();
            int indexColumn = itemInfoGridView.Columns["ItemIndex"].Index;
            int nameColumn = itemInfoGridView.Columns["ItemName"].Index;

            for (int i = 0; i < itemInfoGridView.RowCount; i++)
            {
                if (!String.IsNullOrEmpty(itemInfoGridView.Rows[i].ErrorText))
                {
                    inError.Add($"Index: [{itemInfoGridView.Rows[i].Cells[indexColumn].Value}] Item: [{itemInfoGridView.Rows[i].Cells[nameColumn].Value}]");
                }
            }

            if (inError.Count > 0)
            {
                String msg = string.Join(Environment.NewLine, inError);
                if (MessageBox.Show(UiLocalizer.F("The following items are invalid: {0}", msg), UiLocalizer.T("Discard Invalid Items?"), MessageBoxButtons.OKCancel) != DialogResult.OK)
                {
                    e.Cancel = true;
                    return;
                }
            }

            SaveForm();
            Envir.SaveDB();
        }

        private void MapHeaderText()
        {
            for (int i = 0; i < itemInfoGridView.ColumnCount; i++)
            {
                var col = itemInfoGridView.Columns[i];

                _defaultItemHeaderMappings.Add(i, col.HeaderText);
            }

            foreach (var entry in _defaultItemHeaderMappings)
            {
                switch (itemInfoGridView.Columns[entry.Key].Name)
                {
                    case "Special" + nameof(SpecialItemMode.Paralize):
                        _gemItemHeaderMappings.Add(entry.Key, UiLocalizer.T("Weapon"));
                        break;
                    case "Special" + nameof(SpecialItemMode.Teleport):
                        _gemItemHeaderMappings.Add(entry.Key, UiLocalizer.T("Armour"));
                        break;
                    case "Special" + nameof(SpecialItemMode.ClearRing):
                        _gemItemHeaderMappings.Add(entry.Key, UiLocalizer.T("Helmet"));
                        break;
                    case "Special" + nameof(SpecialItemMode.Protection):
                        _gemItemHeaderMappings.Add(entry.Key, UiLocalizer.T("Necklace"));
                        break;
                    case "Special" + nameof(SpecialItemMode.Revival):
                        _gemItemHeaderMappings.Add(entry.Key, UiLocalizer.T("Bracelet"));
                        break;
                    case "Special" + nameof(SpecialItemMode.Muscle):
                        _gemItemHeaderMappings.Add(entry.Key, UiLocalizer.T("Ring"));
                        break;
                    case "Special" + nameof(SpecialItemMode.Flame):
                        _gemItemHeaderMappings.Add(entry.Key, UiLocalizer.T("Amulet"));
                        break;
                    case "Special" + nameof(SpecialItemMode.Healing):
                        _gemItemHeaderMappings.Add(entry.Key, UiLocalizer.T("Belt"));
                        break;
                    case "Special" + nameof(SpecialItemMode.Probe):
                        _gemItemHeaderMappings.Add(entry.Key, UiLocalizer.T("Boots"));
                        break;
                    case "Special" + nameof(SpecialItemMode.Skill):
                        _gemItemHeaderMappings.Add(entry.Key, UiLocalizer.T("Stone"));
                        break;
                    case "Special" + nameof(SpecialItemMode.NoDuraLoss):
                        _gemItemHeaderMappings.Add(entry.Key, UiLocalizer.T("Torch"));
                        break;
                    case "StatCriticalDamage":
                        _gemItemHeaderMappings.Add(entry.Key, UiLocalizer.T("Max Stats (All)"));
                        break;
                    case "StatCriticalRate":
                        _gemItemHeaderMappings.Add(entry.Key, UiLocalizer.T("Base Rate %"));
                        break;
                    case "StatReflect":
                        _gemItemHeaderMappings.Add(entry.Key, UiLocalizer.T("Success Drop"));
                        break;
                    case "StatHPDrainRatePercent":
                        _gemItemHeaderMappings.Add(entry.Key, UiLocalizer.T("Max Gem Stat"));
                        break;
                }
            }
        }

        private void SwapGemContext(bool showGemInfo)
        {
            // are we already showing correct field names?
            if ((showGemInfo && _isInGemContext) ||
                (!showGemInfo && !_isInGemContext))
            {
                return;
            }

            foreach (var entry in _gemItemHeaderMappings)
            {
                var col = itemInfoGridView.Columns[entry.Key];

                col.HeaderText = showGemInfo ?
                                   _gemItemHeaderMappings[entry.Key] :
                                   _defaultItemHeaderMappings[entry.Key];

                col.DefaultCellStyle.BackColor = showGemInfo ?
                                                    Color.Yellow :
                                                    Color.Empty;
            }

            _isInGemContext = showGemInfo;
        }

        private Dictionary<string, string[]> dropFilesContent;
        private Dictionary<string, string[]> recipeFilesContent;
        private Dictionary<string, string[]> questScriptFilesContent;
        private Dictionary<string, string[]> npcScriptFilesContent;
        private bool dropFileChange, recipeFileChange, questFileChange, npcFileChange;
        private readonly HashSet<string> dirtyDropFiles = new HashSet<string>();
        private readonly HashSet<string> dirtyRecipeFiles = new HashSet<string>();
        private readonly HashSet<string> dirtyQuestFiles = new HashSet<string>();
        private readonly HashSet<string> dirtyNpcFiles = new HashSet<string>();
        private string ItemNameCellOldValue;
        private DataRow itemNameEditedRow;
        private void ItemInfoGridView_CellBeginEdit(object sender, DataGridViewCellCancelEventArgs e)
        {
            itemNameEditedRow = null;
            if (itemInfoGridView.Columns[e.ColumnIndex].Name != "ItemName") return;

            var bound = itemInfoGridView.Rows[e.RowIndex].DataBoundItem as DataRowView;
            itemNameEditedRow = bound?.Row;
            ItemNameCellOldValue = itemNameEditedRow?.Field<string>("ItemName");
        }
        private void ItemInfoGridView_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            if (itemNameEditedRow == null) return;
            DataRow row = itemNameEditedRow;
            itemNameEditedRow = null;
            ItemNameChange(ItemNameCellOldValue, row.Field<string>("ItemName"));
        }
        private Dictionary<string, string[]> LoadScriptFiles(string path, string searchPattern)
        {
            var filesContent = new Dictionary<string, string[]>();
            if (!Directory.Exists(path)) return filesContent;
            foreach (var file in Directory.EnumerateFiles(path, searchPattern, SearchOption.AllDirectories))
            {
                filesContent.Add(file, File.ReadAllLines(file));
            }
            return filesContent;
        }
        private void SaveScriptFile(Dictionary<string, string[]> files, HashSet<string> dirtyFiles)
        {
            foreach (var file in files)
            {
                // Only rewrite the files a rename actually touched. Writing the whole snapshot back
                // would clobber any edit made elsewhere while this form was open.
                if (!dirtyFiles.Contains(file.Key)) continue;

                File.WriteAllLines(file.Key, file.Value);
            }
        }
        private void LoadDropRecipeQuestFiles()
        {
            if (npcScriptFilesContent != null) return;

            dropFilesContent = LoadScriptFiles(Settings.DropPath, "*.txt");

            recipeFilesContent = LoadScriptFiles(Settings.RecipePath, "*.txt");

            questScriptFilesContent = LoadScriptFiles(Settings.QuestPath, "*.txt");

            npcScriptFilesContent = LoadScriptFiles(Settings.NPCPath, "*.txt");
        }

        private void SaveDropRecipeQuestFiles()
        {
            if (dropFileChange) SaveScriptFile(dropFilesContent, dirtyDropFiles);
            if (recipeFileChange) SaveScriptFile(recipeFilesContent, dirtyRecipeFiles);
            if (questFileChange) SaveScriptFile(questScriptFilesContent, dirtyQuestFiles);
            if (npcFileChange) SaveScriptFile(npcScriptFilesContent, dirtyNpcFiles);
        }

        private void RenameRecipeFile(string oldName, string newName)
        {
            var oldFilePath = recipeFilesContent.Keys.FirstOrDefault(x => Path.GetFileNameWithoutExtension(x).Equals(oldName, StringComparison.OrdinalIgnoreCase));
            if (oldFilePath != null)
            {
                var newFilePath = Path.Combine(Path.GetDirectoryName(oldFilePath), newName + Path.GetExtension(oldFilePath));

                // Never overwrite a recipe file that already carries the target name.
                if (File.Exists(newFilePath)) return;

                File.Move(oldFilePath, newFilePath);
                recipeFilesContent[newFilePath] = recipeFilesContent[oldFilePath];
                recipeFilesContent.Remove(oldFilePath);
                dirtyRecipeFiles.Remove(oldFilePath);
                dirtyRecipeFiles.Add(newFilePath);
            }
        }

        private void ItemNameChange(string oldName, string newName)
        {
            if (!string.IsNullOrWhiteSpace(oldName) && !string.IsNullOrWhiteSpace(newName) && !oldName.Equals(newName, StringComparison.OrdinalIgnoreCase))
            {
                // The script files separate fields with whitespace, so a name containing whitespace or
                // control characters cannot be written without shifting every field after it. Skip the
                // sync instead of corrupting the line. Format characters (zero width space, BOM, ...)
                // are invisible but still break the name lookup, so they are rejected too.
                if (newName.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format))
                {
                    return;
                }

                // Only a committed internal-name change needs to inspect script text.
                LoadDropRecipeQuestFiles();
                foreach (var file in dropFilesContent)
                {
                    var lines = file.Value;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        var line = lines[i];
                        var match = Regex.Match(line, @"^\d+/\d+\s+(\S+)");
                        if (match.Success && match.Groups[1].Value.Equals(oldName, StringComparison.OrdinalIgnoreCase))
                        {
                            var itemName = match.Groups[1].Value;
                            if (itemName.Equals(oldName, StringComparison.OrdinalIgnoreCase))
                            {
                                var group = match.Groups[1];
                                lines[i] = line.Substring(0, group.Index) + newName + line.Substring(group.Index + group.Length);
                                dropFileChange = true;
                                dirtyDropFiles.Add(file.Key);
                            }
                        }
                    }
                }

                foreach (var file in recipeFilesContent.Keys.ToList())
                {
                    if (!recipeFilesContent.ContainsKey(file)) continue;
                    var lines = recipeFilesContent[file];

                    for (int i = 0; i < lines.Length; i++)
                    {
                        var line = lines[i];
                        if (!string.IsNullOrWhiteSpace(line) && !line.StartsWith("["))
                        {
                            var match = Regex.Match(line, @"^([^\s|[]+)(?=\s?)");
                            if (match.Success)
                            {
                                string itemName = match.Groups[1].Value;
                                if (itemName.Equals(oldName, StringComparison.OrdinalIgnoreCase))
                                {
                                    var group = match.Groups[1];
                                    lines[i] = line.Substring(0, group.Index) + newName + line.Substring(group.Index + group.Length);
                                    recipeFileChange = true;
                                    dirtyRecipeFiles.Add(file);
                                }
                            }
                        }
                    }

                    if (Path.GetFileNameWithoutExtension(file).Equals(oldName, StringComparison.OrdinalIgnoreCase))
                    {
                        RenameRecipeFile(oldName, newName);
                        recipeFileChange = true;
                    }
                }

                foreach (var file in questScriptFilesContent)
                {
                    var lines = file.Value;
                    bool isItem = false;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        var line = lines[i];
                        if (line.StartsWith("[@ItemTasks]") || line.StartsWith("[@CarryItems]") || line.StartsWith("[@FixedRewards]") || line.StartsWith("[@SelectRewards]"))
                        {
                            isItem = true;
                        }
                        else if (string.IsNullOrWhiteSpace(line) || line.StartsWith("["))
                        {
                            isItem = false;
                        }
                        else if (isItem)
                        {
                            var match = Regex.Match(line, @"^([^\s|[]+)(?=\s?)");
                            if (match.Success)
                            {
                                string itemName = match.Groups[1].Value;
                                if (itemName.Equals(oldName, StringComparison.OrdinalIgnoreCase))
                                {
                                    var group = match.Groups[1];
                                    lines[i] = line.Substring(0, group.Index) + newName + line.Substring(group.Index + group.Length);
                                    questFileChange = true;
                                    dirtyQuestFiles.Add(file.Key);
                                }
                            }
                        }
                    }
                }

                foreach (var file in npcScriptFilesContent)
                {
                    var lines = file.Value;
                    bool isConversion = false;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        var line = lines[i];
                        if (string.IsNullOrWhiteSpace(line))
                        {
                            continue;
                        }
                        else if (line.StartsWith("[RECIPE]") || line.StartsWith("[Trade]"))
                        {
                            isConversion = true;
                        }
                        else if (isConversion && line.StartsWith("["))
                        {
                            isConversion = false;
                        }
                        else if (isConversion)
                        {
                            var match = Regex.Match(line, @"^(\S+)(?=\s?)");
                            if (match.Success)
                            {
                                string itemName = match.Groups[1].Value;
                                if (itemName.Equals(oldName, StringComparison.OrdinalIgnoreCase))
                                {
                                    var group = match.Groups[1];
                                    lines[i] = line.Substring(0, group.Index) + newName + line.Substring(group.Index + group.Length);
                                    npcFileChange = true;
                                    dirtyNpcFiles.Add(file.Key);
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}
