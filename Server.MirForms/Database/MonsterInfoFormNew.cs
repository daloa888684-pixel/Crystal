using System.Data;
using System.Text;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.Database
{
    public partial class MonsterInfoFormNew : Form
    {
        public Envir Envir => SMain.EditEnvir;

        private readonly Array StatEnums = Enum.GetValues(typeof(Stat));

        private DataTable Table;
        private DatabaseEditorPages _pages;

        public MonsterInfoFormNew()
        {
            InitializeComponent();
            UiLocalizer.Apply(this);

            SetDoubleBuffered(monsterInfoGridView);

            InitializeItemInfoGridView();

            CreateDynamicColumns();

            PopulateTable();

            rbtnViewBasic.Checked = true;
            monsterInfoGridView.CellBeginEdit += MonsterInfoGridView_CellBeginEdit;
            monsterInfoGridView.CellEndEdit += MonsterInfoGridView_CellEndEdit;
        }

        public static void SetDoubleBuffered(System.Windows.Forms.Control c)
        {
            System.Reflection.PropertyInfo aProp =
                  typeof(System.Windows.Forms.Control).GetProperty(
                        "DoubleBuffered",
                        System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance);

            aProp.SetValue(c, true, null);
        }

        private void InitializeItemInfoGridView()
        {
            monsterInfoGridView.AutoGenerateColumns = false;
            Modified.ValueType = typeof(bool);
            MonsterIndex.ValueType = typeof(int);
            MonsterIndex.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            MonsterIndex.Width = 68;
            MonsterName.ValueType = typeof(string);
            MonsterName.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            MonsterName.Width = 225;
            MonsterAI.ValueType = typeof(byte);
            MonsterAI.Width = 145;
            DatabaseEditorDisplayCell.Use(MonsterName, value => DatabaseEditorText.Monster((string)value));
            DatabaseEditorDisplayCell.Use(MonsterAI, value => DatabaseEditorText.MonsterAi((byte)value));
            MonsterEffect.ValueType = typeof(byte);
            MonsterLevel.ValueType = typeof(ushort);
            MonsterLight.ValueType = typeof(byte);
            MonsterAttackSpeed.ValueType = typeof(ushort);
            MonsterMoveSpeed.ValueType = typeof(ushort);
            MonsterViewRange.ValueType = typeof(byte);
            MonsterCoolEye.ValueType = typeof(byte);
            MonsterExperience.ValueType = typeof(uint);
            MonsterCanPush.ValueType = typeof(bool);
            MonsterAutoRev.ValueType = typeof(bool);
            MonsterUndead.ValueType = typeof(bool);
            MonsterCanTame.ValueType = typeof(bool);
            MonsterIsBoss.ValueType = typeof(bool);
            MonsterRecall.ValueType = typeof(bool);
            MonsterDropPath.ValueType = typeof(string);

            //Basic
            this.MonsterImage.ValueType = typeof(Monster);
            this.MonsterImage.DataSource = Enum2DataTable<Monster>(true);
            this.MonsterImage.ValueMember = "Value";
            this.MonsterImage.DisplayMember = "Display";
        }

        public static DataTable Enum2DataTable<T>(bool sort = false) where T : Enum
        {
            DataTable enumTable = new DataTable();
            enumTable.Columns.Add(new DataColumn("Value", Enum.GetUnderlyingType(typeof(T))));
            enumTable.Columns.Add(new DataColumn("Display", typeof(string)));
            DataRow EnumRow;

            var values = Enum.GetValues(typeof(T)).Cast<T>();

            if (sort)
            {
                values = values.OrderBy(x => x.ToString());
            }

            foreach (T e in values)
            {
                EnumRow = enumTable.NewRow();
                EnumRow["Value"] = e;
                EnumRow["Display"] = DatabaseEditorText.EnumName(e);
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

                monsterInfoGridView.Columns.Add(col);
            }

        }

        private void PopulateTable()
        {
            Table = new DataTable("monsterInfo");

            foreach (DataGridViewColumn col in monsterInfoGridView.Columns)
            {
                Table.Columns.Add(col.DataPropertyName, col.ValueType);
            }

            DatabaseEditorText.AddNameSearch(Table, "MonsterName", DatabaseEditorText.Monster);
            Table.BeginLoadData();

            foreach (MirDatabase.MonsterInfo item in Envir.MonsterInfoList)
            {
                DataRow row = Table.NewRow();

                row["Modified"] = false;

                row["MonsterIndex"] = item.Index;
                row["MonsterName"] = item.Name;

                row["MonsterImage"] = item.Image;
                row["MonsterAI"] = item.AI;
                row["MonsterLevel"] = item.Level;
                row["MonsterEffect"] = item.Effect;
                row["MonsterLight"] = item.Light;
                row["MonsterAttackSpeed"] = item.AttackSpeed;
                row["MonsterMoveSpeed"] = item.MoveSpeed;
                row["MonsterViewRange"] = item.ViewRange;
                row["MonsterCoolEye"] = item.CoolEye;
                row["MonsterExperience"] = item.Experience;
                row["MonsterCanPush"] = item.CanPush;
                row["MonsterCanTame"] = item.CanTame;
                row["MonsterIsBoss"] = item.IsBoss;
                row["MonsterUndead"] = item.Undead;
                row["MonsterAutoRev"] = item.AutoRev;
                row["MonsterRecall"] = item.CanRecall;
                row["MonsterDropPath"] = item.DropPath;

                foreach (Stat stat in StatEnums)
                {
                    if (stat == Stat.Unknown) continue;

                    row["Stat" + stat.ToString()] = item.Stats[stat];
                }

                Table.Rows.Add(row);
            }

            Table.EndLoadData();
            _pages = new DatabaseEditorPages(monsterInfoGridView, Table);
        }

        private void UpdateFilter()
        {
            string search = txtSearch.Text.Trim();
            _pages.Filter(search.Length == 0 ? string.Empty : DatabaseEditorText.NameFilter(search));
        }

        private void SaveForm()
        {
            foreach (DataRow row in Table.Rows)
            {
                if (row.RowState == DataRowState.Deleted || string.IsNullOrWhiteSpace(row.Field<string>("MonsterName")))
                {
                    continue;
                }

                MonsterInfo monster;

                if (row.IsNull("MonsterIndex"))
                {
                    Envir.MonsterInfoList.Add(monster = new MonsterInfo());

                    monster.Index = ++Envir.MonsterIndex;
                }
                else
                {
                    int index = (int)row["MonsterIndex"];

                    monster = Envir.MonsterInfoList.FirstOrDefault(x => x.Index == index);

                    if (monster == null || row.IsNull("Modified") || !(bool)row["Modified"]) continue;
                }

                monster.Name = (string)row["MonsterName"];
                monster.Image = (Monster)row["MonsterImage"];
                monster.AI = (byte)row["MonsterAI"];
                monster.Level = (ushort)row["MonsterLevel"];
                monster.Effect = (byte)row["MonsterEffect"];
                monster.Light = (byte)row["MonsterLight"];
                monster.AttackSpeed = (ushort)row["MonsterAttackSpeed"];
                monster.MoveSpeed = (ushort)row["MonsterMoveSpeed"];
                monster.ViewRange = (byte)row["MonsterViewRange"];
                monster.CoolEye = (byte)row["MonsterCoolEye"];
                monster.Experience = (uint)row["MonsterExperience"];
                monster.CanPush = (bool)row["MonsterCanPush"];
                monster.CanTame = (bool)row["MonsterCanTame"];
                monster.IsBoss = row["MonsterIsBoss"] != null && (bool)row["MonsterIsBoss"];
                monster.Undead = (bool)row["MonsterUndead"];
                monster.AutoRev = (bool)row["MonsterAutoRev"];
                monster.CanRecall = row["MonsterRecall"] != null && (bool)row["MonsterRecall"];
                monster.DropPath = row["MonsterDropPath"]?.ToString() ?? string.Empty;

                monster.Stats.Clear();

                foreach (DataGridViewColumn col in monsterInfoGridView.Columns)
                {
                    if (col.Name.StartsWith("Stat"))
                    {
                        var stat = col.Name.Substring(4);

                        Stat enumStat = (Stat)Enum.Parse(typeof(Stat), stat);

                        monster.Stats[enumStat] = (int)row[col.DataPropertyName];
                    }
                }
            }
            SaveQuestScript();
        }

        private DataRow FindRowByMonsterName(string value)
        {
            foreach (DataRow row in Table.Rows)
            {
                var val = row["MonsterName"];

                if (val?.ToString().Equals(value) ?? false)
                {
                    return row;
                }
            }

            return null;
        }
        private DataRow FindRowByMonsterIndex(string index)
        {
            foreach (DataRow row in Table.Rows)
            {
                var val = row["MonsterIndex"];

                if (val?.ToString().Equals(index) ?? false)
                {
                    return row;
                }
            }

            return null;
        }
        private void monsterInfoGridView_CellValidating(object sender, DataGridViewCellValidatingEventArgs e)
        {
            var col = monsterInfoGridView.Columns[e.ColumnIndex];

            var cell = monsterInfoGridView.Rows[e.RowIndex].Cells[col.Name];

            if (cell.FormattedValue != null && e.FormattedValue != null && cell.FormattedValue.ToString() == e.FormattedValue.ToString())
            {
                return;
            }

            monsterInfoGridView.Rows[e.RowIndex].Cells["Modified"].Value = true;

            var val = e.FormattedValue.ToString();

            monsterInfoGridView.Rows[e.RowIndex].ErrorText = "";

            if (col.ValueType == typeof(int) && int.TryParse(val, out int val1) && val1 < 0)
            {
                e.Cancel = true;
                monsterInfoGridView.Rows[e.RowIndex].ErrorText = UiLocalizer.T("the value must be a positive integer");
            }

            if (col.ValueType == typeof(int) && !int.TryParse(val, out _))
            {
                e.Cancel = true;
                monsterInfoGridView.Rows[e.RowIndex].ErrorText = UiLocalizer.T("the value must be an integer");
            }
            else if (col.ValueType == typeof(byte) && !byte.TryParse(val, out _))
            {
                e.Cancel = true;
                monsterInfoGridView.Rows[e.RowIndex].ErrorText = UiLocalizer.T("the value must be a byte");
            }
            else if (col.ValueType == typeof(short) && !short.TryParse(val, out _))
            {
                e.Cancel = true;
                monsterInfoGridView.Rows[e.RowIndex].ErrorText = UiLocalizer.T("the value must be a short");
            }
            else if (col.ValueType == typeof(ushort) && !ushort.TryParse(val, out _))
            {
                e.Cancel = true;
                monsterInfoGridView.Rows[e.RowIndex].ErrorText = UiLocalizer.T("the value must be a ushort");
            }
            else if (col.ValueType == typeof(uint) && !uint.TryParse(val, out _))
            {
                e.Cancel = true;
                monsterInfoGridView.Rows[e.RowIndex].ErrorText = UiLocalizer.T("the value must be a positive integer");
            }
            else if (col.ValueType == typeof(long) && !long.TryParse(val, out _))
            {
                e.Cancel = true;
                monsterInfoGridView.Rows[e.RowIndex].ErrorText = UiLocalizer.T("the value must be a long");
            }
        }

        private void rbtnViewAll_CheckedChanged(object sender, EventArgs e)
        {
            if (rbtnViewAll.Checked)
            {
                foreach (DataGridViewColumn col in monsterInfoGridView.Columns)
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
                foreach (DataGridViewColumn col in monsterInfoGridView.Columns)
                {
                    if (col.Name == "MonsterIndex" || col.Name == "MonsterName" || col.Name == "Modified")
                    {
                        continue;
                    }

                    if (col.Name.StartsWith("Monster"))
                    {
                        col.Visible = true;
                        continue;
                    }

                    if (col.Name.Equals("StatHP") ||
                        col.Name.Equals("StatMinAC") || col.Name.Equals("StatMaxAC") ||
                        col.Name.Equals("StatMinMAC") || col.Name.Equals("StatMaxMAC") ||
                        col.Name.Equals("StatMinDC") || col.Name.Equals("StatMaxDC") ||
                        col.Name.Equals("StatMinMC") || col.Name.Equals("StatMaxMC") ||
                        col.Name.Equals("StatMinSC") || col.Name.Equals("StatMaxSC") ||
                        col.Name.Equals("StatAccuracy") || col.Name.Equals("StatAgility"))
                    {
                        col.Visible = true;
                        continue;
                    }

                    col.Visible = false;
                }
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

        private void btnImport_Click(object sender, EventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog();
            ofd.Filter = "CSV (*.csv)|*.csv";

            if (ofd.ShowDialog() == DialogResult.OK)
            {
                var fileName = ofd.FileName;
                bool fileError = false;

                var rows = Server.MirDatabase.EditorCsv.ReadLines(fileName);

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
                        monsterInfoGridView.EditMode = DataGridViewEditMode.EditProgrammatically;

                        int rowsEdited = 0;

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

                            var dataRow = FindRowByMonsterIndex(cells[0]);

                            try
                            {
                                monsterInfoGridView.BeginEdit(true);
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

                                    var dataColumn = monsterInfoGridView.Columns[column];

                                    if (dataColumn == null)
                                    {
                                        throw new Exception($"Column {column} was not found.");
                                    }
                                    if (dataColumn.Name == "MonsterName")
                                    {
                                        var existingRow = FindRowByMonsterName(cells[j]);
                                        if (existingRow != null)
                                        {
                                            var existingIndex = existingRow["MonsterIndex"].ToString();
                                            var currentIndex = dataRow["MonsterIndex"].ToString() ?? "";
                                            if (existingIndex != currentIndex)
                                            {
                                                throw new Exception($"An monster named {cells[j]} already exists.");
                                            }
                                        }
                                        if (!isNew) MonsterNameChange(dataRow[column].ToString(), cells[j]);
                                    }
                                    if (dataColumn.ValueType.IsEnum)
                                    {
                                        dataRow[column] = Enum.Parse(dataColumn.ValueType, cells[j]);
                                    }
                                    else
                                    {
                                        dataRow[column] = cells[j];
                                    }
                                }

                                dataRow["Modified"] = true;

                                monsterInfoGridView.EndEdit();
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
                                monsterInfoGridView.EndEdit();

                                MessageBox.Show(UiLocalizer.F("Error when importing item {0}. {1}", cells[0], ex.Message));
                                break;
                            }
                        }

                        monsterInfoGridView.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
                        if (!fileError)
                        {
                            MessageBox.Show(UiLocalizer.F("{0} monsters have been imported.", rowsEdited));
                        }
                        else
                        {
                            monsterInfoGridView.ClearSelection();
                            _pages.Refresh();
                        }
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
                sfd.FileName = "MonsterInfo Output.csv";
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
                            int columnCount = monsterInfoGridView.Columns.Count;
                            string columnNames = "";
                            string[] outputCsv = new string[_pages.Results.Count + 1];
                            for (int i = 1; i < columnCount; i++)
                            {
                                columnNames += monsterInfoGridView.Columns[i].Name.ToString() + ",";
                            }
                            outputCsv[0] += columnNames;

                            for (int i = 1; (i - 1) < _pages.Results.Count; i++)
                            {
                                for (int j = 1; j < columnCount; j++)
                                {
                                    object value = _pages.Results[i - 1][monsterInfoGridView.Columns[j].DataPropertyName];

                                    var valueType = monsterInfoGridView.Columns[j].ValueType;
                                    if (valueType.IsEnum)
                                    {
                                        outputCsv[i] += ((Enum.ToObject(valueType, value == DBNull.Value ? 0 : value))?.ToString() ?? "") + ",";
                                    }
                                    else
                                    {
                                        outputCsv[i] += (value?.ToString() ?? "") + ",";
                                    }
                                }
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
                MessageBox.Show(UiLocalizer.T("No Monsters To Export."), UiLocalizer.T("Info"));
            }
        }

        private void monsterInfoGridView_DefaultValuesNeeded(object sender, DataGridViewRowEventArgs e)
        {
            var row = e.Row;

            row.Cells["Modified"].Value = (bool)true;

            row.Cells["MonsterName"].Value = "";
            row.Cells["MonsterImage"].Value = (Monster)0;
            row.Cells["MonsterAI"].Value = (byte)0;
            row.Cells["MonsterLevel"].Value = (ushort)0;
            row.Cells["MonsterEffect"].Value = (byte)0;
            row.Cells["MonsterLight"].Value = (byte)0;
            row.Cells["MonsterAttackSpeed"].Value = (ushort)2500;
            row.Cells["MonsterMoveSpeed"].Value = (ushort)1800;
            row.Cells["MonsterViewRange"].Value = (byte)7;
            row.Cells["MonsterCoolEye"].Value = (byte)0;
            row.Cells["MonsterExperience"].Value = (uint)0;
            row.Cells["MonsterCanPush"].Value = (bool)true;
            row.Cells["MonsterCanTame"].Value = (bool)true;
            row.Cells["MonsterIsBoss"].Value = (bool)false;
            row.Cells["MonsterUndead"].Value = (bool)false;
            row.Cells["MonsterAutoRev"].Value = (bool)true;
            row.Cells["MonsterRecall"].Value = (bool)false;
            row.Cells["MonsterDropPath"].Value = "";

            foreach (Stat stat in StatEnums)
            {
                if (stat == Stat.Unknown) continue;

                row.Cells["Stat" + stat.ToString()].Value = 0;
            }
        }

        private void monsterInfoGridView_UserDeletingRow(object sender, DataGridViewRowCancelEventArgs e)
        {
            var row = e.Row;

            if (row.Cells["MonsterIndex"].Value != null)
            {
                int index = (int)row.Cells["MonsterIndex"].Value;

                var item = Envir.MonsterInfoList.FirstOrDefault(x => x.Index == index);

                Envir.MonsterInfoList.Remove(item);
            }
        }

        private void monsterInfoFormNew_FormClosed(object sender, FormClosedEventArgs e)
        {
            SaveForm();
            Envir.SaveDB();
        }

        private void monsterInfoGridView_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {

        }

        private Dictionary<string, string[]> questScriptFilesContent;
        private bool questFileChange;
        private readonly HashSet<string> dirtyQuestFiles = new();
        private string monsterNameCellOldValue;
        private DataRow monsterNameEditedRow;
        private void MonsterInfoGridView_CellBeginEdit(object sender, DataGridViewCellCancelEventArgs e)
        {
            monsterNameEditedRow = null;
            if (monsterInfoGridView.Columns[e.ColumnIndex].Name != "MonsterName") return;

            var bound = monsterInfoGridView.Rows[e.RowIndex].DataBoundItem as DataRowView;
            monsterNameEditedRow = bound?.Row;
            monsterNameCellOldValue = monsterNameEditedRow?.Field<string>("MonsterName");
        }
        private void MonsterInfoGridView_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            if (monsterNameEditedRow == null) return;
            DataRow row = monsterNameEditedRow;
            monsterNameEditedRow = null;
            string name = row.Field<string>("MonsterName");
            KeepDrops(row, monsterNameCellOldValue, name);
            MonsterNameChange(monsterNameCellOldValue, name);
        }

        // 没填爆率路径的怪物按名字找爆率文件，改了名就找不到了。把原来的名字记进路径，掉的东西不变。
        private static void KeepDrops(DataRow row, string oldName, string newName)
        {
            if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName) || oldName == newName) return;
            if (!string.IsNullOrEmpty(row["MonsterDropPath"] as string)) return;
            if (File.Exists(Path.Combine(Settings.DropPath, oldName + ".txt")) && !File.Exists(Path.Combine(Settings.DropPath, newName + ".txt")))
                row["MonsterDropPath"] = oldName;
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
        private void SaveScriptFile(Dictionary<string, string[]> files)
        {
            foreach (var file in files)
            {
                // 只写改到的。整批写回去会把窗口开着时别处改过的任务文件盖掉。
                if (!dirtyQuestFiles.Contains(file.Key)) continue;
                File.WriteAllLines(file.Key, file.Value);
            }
        }

        private void LoadQuestScript()
        {
            questScriptFilesContent ??= LoadScriptFiles(Settings.QuestPath, "*.txt");
        }

        private void SaveQuestScript()
        {
            if (questFileChange) SaveScriptFile(questScriptFilesContent);
        }

        private void MonsterNameChange(string oldName, string newName)
        {
            if (!string.IsNullOrWhiteSpace(oldName) && !string.IsNullOrWhiteSpace(newName) && !oldName.Equals(newName, StringComparison.OrdinalIgnoreCase))
            {

                LoadQuestScript();
                foreach (var file in questScriptFilesContent)
                {
                    var lines = file.Value;
                    bool isMonster = false;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        var line = lines[i];
                        if (line.StartsWith("[@KillTasks]"))
                        {
                            isMonster = true;
                        }
                        else if (string.IsNullOrWhiteSpace(line) || line.StartsWith("["))
                        {
                            isMonster = false;
                        }
                        else if (isMonster)
                        {
                            var match = Regex.Match(line, @"^([^\s|[]+)(?=\s?)");
                            if (match.Success)
                            {
                                string monsterName = match.Groups[1].Value;
                                if (monsterName.Equals(oldName, StringComparison.OrdinalIgnoreCase))
                                {
                                    lines[i] = newName + line[monsterName.Length..];
                                    questFileChange = true;
                                    dirtyQuestFiles.Add(file.Key);
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}