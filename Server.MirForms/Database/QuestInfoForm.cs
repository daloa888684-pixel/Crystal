using Server.Database;
using Server.MirDatabase;
using Server.MirEnvir;
using System.Diagnostics;

namespace Server
{
    public partial class QuestInfoForm : Form
    {
        public string QuestListPath = Path.Combine(Settings.ExportPath, "QuestList.csv");

        public Envir Envir => SMain.EditEnvir;

        private List<QuestInfo> _selectedQuestInfos;
        private readonly Dictionary<TextBox, (Func<QuestInfo, string> Read, Func<string, string> Display)> _previews = new();
        private readonly ToolTip _previewTip = new();
        private bool _settingPreview;

        public QuestInfoForm()
        {
            InitializeComponent();
            UiLocalizer.Apply(this);

            DatabaseEditorText.Format<QuestInfo>(QuestInfoListBox, quest => $"{quest.Index}: {DatabaseEditorText.Quest(quest.Name)}");
            DatabaseEditorText.Format<QuestInfo>(RequiredQuestComboBox, quest =>
                quest.Index == 0 && quest.Name == "None" ? UiLocalizer.T("None") : DatabaseEditorText.Quest(quest.Name));
            DatabaseEditorText.Format<Enum>(QTypeComboBox, DatabaseEditorText.EnumName);
            DatabaseEditorText.Format<Enum>(RequiredClassComboBox, DatabaseEditorText.EnumName);

            Preview(QNameTextBox, quest => quest.Name, DatabaseEditorText.Quest);
            Preview(QGotoTextBox, quest => quest.GotoMessage, DatabaseEditorText.QuestText);
            Preview(QKillTextBox, quest => quest.KillMessage, DatabaseEditorText.QuestText);
            Preview(QItemTextBox, quest => quest.ItemMessage, DatabaseEditorText.QuestText);
            Preview(QFlagTextBox, quest => quest.FlagMessage, DatabaseEditorText.QuestText);
            Disposed += (_, _) => _previewTip.Dispose();

            QTypeComboBox.Items.AddRange(Enum.GetValues(typeof(QuestType)).Cast<object>().ToArray());
            RequiredClassComboBox.Items.AddRange(Enum.GetValues(typeof(RequiredClass)).Cast<object>().ToArray());
            
            QuestInfoListBox.SelectionMode = SelectionMode.One;
            QuestSearchBox_TextChanged(this, EventArgs.Empty);

            UpdateInterface();
        }

        private void Preview(TextBox box, Func<QuestInfo, string> read, Func<string, string> display)
        {
            _previews.Add(box, (read, display));
            _previewTip.SetToolTip(box, UiLocalizer.T("Chinese preview. Focus this field to edit the original text."));
            box.Enter += (_, _) => SetPreview(box, edit: true);
            box.Leave += (_, _) =>
            {
                SetPreview(box, edit: false);
                if (box == QNameTextBox) RefreshQuestList();
            };
        }

        private void SetPreview(TextBox box, bool edit)
        {
            var field = _previews[box];
            var quest = _selectedQuestInfos?.FirstOrDefault();
            string raw = quest == null ? string.Empty : field.Read(quest);
            if (quest != null && _selectedQuestInfos.Any(entry => field.Read(entry) != raw))
                raw = string.Empty;

            _settingPreview = true;
            try
            {
                box.Text = edit ? raw : field.Display(raw);
            }
            finally
            {
                _settingPreview = false;
            }
        }

        private void AddButton_Click(object sender, EventArgs e)
        {
            Envir.CreateQuestInfo();

            if (!string.IsNullOrWhiteSpace(QuestSearchBox.Text))
                QuestSearchBox.Text = string.Empty;

            RefreshQuestList(preserveSelection: false);

            QuestInfoListBox.ClearSelected();
            int index = Envir.QuestInfoList.Count - 1;
            if (index >= 0)
            {
                QuestInfoListBox.SelectedIndex = index;
                QuestInfoListBox.TopIndex = Math.Max(0, index - 3);
            }

            UpdateInterface();
        }
        private void RemoveButton_Click(object sender, EventArgs e)
        {
            if (_selectedQuestInfos.Count == 0) return;

            if (MessageBox.Show(UiLocalizer.T("Are you sure you want to remove the selected Quests?"), UiLocalizer.T("Remove Quests?"), MessageBoxButtons.YesNo) != DialogResult.Yes) return;

            for (int i = 0; i < _selectedQuestInfos.Count; i++) Envir.Remove(_selectedQuestInfos[i]);

            if (Envir.QuestInfoList.Count == 0) Envir.QuestIndex = 0;

            RefreshQuestList();
            QuestInfoListBox.ClearSelected();
            UpdateInterface();
        }

        private void UpdateInterface()
        {
            // Get selected quests from the ListBox
            _selectedQuestInfos = QuestInfoListBox.SelectedItems.Cast<QuestInfo>().ToList();

            if (_selectedQuestInfos.Count == 0)
            {
                ClearInterface();
                return;
            }

            QuestInfo info = _selectedQuestInfos[0];

            // Enable the panel and populate fields with selected quest details
            QuestInfoPanel.Enabled = true;
            QuestIndexTextBox.Text = info.Index.ToString();
            QFileNameTextBox.Text = info.FileName;
            QGroupTextBox.Text = info.Group;
            QTypeComboBox.SelectedItem = info.Type;

            foreach (TextBox box in _previews.Keys) SetPreview(box, box.Focused);

            RequiredMinLevelTextBox.Text = info.RequiredMinLevel.ToString();
            RequiredMaxLevelTextBox.Text = info.RequiredMaxLevel.ToString();

            if (Convert.ToInt32(RequiredMaxLevelTextBox.Text) <= 0)
                RequiredMaxLevelTextBox.Text = byte.MaxValue.ToString();

            QuestInfo tempQuest = Envir.QuestInfoList.FirstOrDefault(c => c.Index == info.RequiredQuest);

            RequiredQuestComboBox.Items.Clear();
            RequiredQuestComboBox.Items.Add(new QuestInfo { Index = 0, Name = "None" });
            RequiredQuestComboBox.Items.AddRange(Envir.QuestInfoList.ToArray());
            RequiredQuestComboBox.SelectedItem = tempQuest ?? RequiredQuestComboBox.Items[0];
            RequiredClassComboBox.SelectedItem = info.RequiredClass;

            TimeLimitTextBox.Text = info.TimeLimitInSeconds.ToString();

            for (int i = 1; i < _selectedQuestInfos.Count; i++)
            {
                info = _selectedQuestInfos[i];

                if (QFileNameTextBox.Text != info.FileName) QFileNameTextBox.Text = string.Empty;
                if (QGroupTextBox.Text != info.Group) QGroupTextBox.Text = string.Empty;

                if (QTypeComboBox.SelectedItem != null &&
                    (QuestType)QTypeComboBox.SelectedItem != info.Type)
                {
                    QTypeComboBox.SelectedItem = null;
                }

                if (RequiredMinLevelTextBox.Text != info.RequiredMinLevel.ToString())
                    RequiredMinLevelTextBox.Text = string.Empty;

                if (RequiredMaxLevelTextBox.Text != info.RequiredMaxLevel.ToString())
                    RequiredMaxLevelTextBox.Text = byte.MaxValue.ToString();

                // BUG 2: items are QuestInfo objects; compare selected item's Index
                if (RequiredQuestComboBox.SelectedItem is QuestInfo selReq &&
                    selReq.Index != info.RequiredQuest)
                {
                    RequiredQuestComboBox.SelectedItem = null;
                }

                if (RequiredClassComboBox.SelectedItem != null &&
                    (RequiredClass)RequiredClassComboBox.SelectedItem != info.RequiredClass)
                {
                    RequiredClassComboBox.SelectedItem = null;
                }

                // BUG 3: use Text, not SelectedText, and don't force "0" unless mismatched
                if (TimeLimitTextBox.Text != info.TimeLimitInSeconds.ToString())
                    TimeLimitTextBox.Text = "0";
            }
        }

        // Method to clear the interface
        private void ClearInterface()
        {
            QuestInfoPanel.Enabled = false;
            QuestIndexTextBox.Text = string.Empty;
            QFileNameTextBox.Text = string.Empty;
            QGroupTextBox.Text = string.Empty;
            QTypeComboBox.SelectedItem = null;

            foreach (TextBox box in _previews.Keys) SetPreview(box, box.Focused);

            RequiredMinLevelTextBox.Text = string.Empty;
            RequiredMaxLevelTextBox.Text = string.Empty;
            RequiredQuestComboBox.SelectedItem = null;
            RequiredClassComboBox.SelectedItem = null;

            TimeLimitTextBox.Text = string.Empty;
        }

        private void RefreshQuestList(bool preserveSelection = true)
        {
            var selected = preserveSelection ? QuestInfoListBox.SelectedItem : null;
            string search = QuestSearchBox.Text.Trim();

            QuestInfoListBox.SelectedIndexChanged -= QuestInfoListBox_SelectedIndexChanged;
            QuestInfoListBox.BeginUpdate();
            try
            {
                QuestInfoListBox.Items.Clear();
                QuestInfoListBox.Items.AddRange(Envir.QuestInfoList.Where(quest =>
                    DatabaseEditorText.Matches(DatabaseEditorText.Quest(quest.Name), search) ||
                    DatabaseEditorText.Matches(quest.FileName, search)).ToArray());
                if (selected != null) QuestInfoListBox.SelectedItem = selected;
            }
            finally
            {
                QuestInfoListBox.EndUpdate();
                QuestInfoListBox.SelectedIndexChanged += QuestInfoListBox_SelectedIndexChanged;
            }
        }

        private void QuestInfoListBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateInterface();
        }

        private void QuestInfoForm_FormClosed(object sender, FormClosedEventArgs e)
        {
            Envir.SaveDB();
        }

        private void PasteMButton_Click(object sender, EventArgs e)
        {
            string data = Clipboard.GetText();

            if (!data.StartsWith("Quest", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(UiLocalizer.T("Cannot Paste, Copied data is not Quest Information."));
                return;
            }


            string[] npcs = data.Split(new[] { '\t' }, StringSplitOptions.RemoveEmptyEntries);


            //for (int i = 1; i < npcs.Length; i++)
            //    NPCInfo.FromText(npcs[i]);
            RefreshQuestList();
            UpdateInterface();
        }


        private void ExportAllButton_Click(object sender, EventArgs e)
        {
            ExportQuests(Envir.QuestInfoList);
        }

        private void ExportSelected_Click(object sender, EventArgs e)
        {
            var list = QuestInfoListBox.SelectedItems.Cast<QuestInfo>().ToList();

            ExportQuests(list);
        }

        public void ExportQuests(List<QuestInfo> Quests)
        {
            if (Quests.Count == 0) return;

            SaveFileDialog sfd = new SaveFileDialog();
            sfd.InitialDirectory = Path.Combine(Application.StartupPath, "Exports");
            sfd.FileName = "QuestInfoExport.csv";
            sfd.Filter = "CSV File|*.csv";
            sfd.ShowDialog();

            if (sfd.FileName == string.Empty) return;

            using (StreamWriter sw = File.CreateText(sfd.FileNames[0]))
            {
                sw.WriteLine("Index,Name,Group,Type,FileName,GotoMessage,KillMessage,ItemMessage,FlagMessage,RequiredMinLevel,RequiredMaxLevel,RequiredQuest,RequiredClass");
                for (int j = 0; j < Quests.Count; j++)
                {
                    sw.WriteLine(Quests[j].ToText());
                }
            }
            MessageBox.Show(UiLocalizer.T("Quest Export complete"));
        }


        private void ImportButton_Click(object sender, EventArgs e)
        {
            string Path = string.Empty;

            OpenFileDialog ofd = new OpenFileDialog();
            ofd.Filter = "CSV File|*.csv";
            ofd.ShowDialog();

            if (ofd.FileName == string.Empty) return;

            Path = ofd.FileName;

            foreach (var m in File.ReadAllLines(Path).Skip(1))
                QuestInfo.FromText(m);

            RefreshQuestList();
            UpdateInterface();
            MessageBox.Show(UiLocalizer.T("Quest Import complete"));
        }

        private void QNameTextBox_TextChanged(object sender, EventArgs e)
        {
            if (_settingPreview || ActiveControl != sender) return;

            for (int i = 0; i < _selectedQuestInfos.Count; i++)
                _selectedQuestInfos[i].Name = ActiveControl.Text;
        }

        private void QGroupTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            for (int i = 0; i < _selectedQuestInfos.Count; i++)
                _selectedQuestInfos[i].Group = ActiveControl.Text;
        }

        private void QTypeComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            for (int i = 0; i < _selectedQuestInfos.Count; i++)
                _selectedQuestInfos[i].Type = (QuestType)QTypeComboBox.SelectedItem;
        }

        private void QFileNameTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            for (int i = 0; i < _selectedQuestInfos.Count; i++)
                _selectedQuestInfos[i].FileName = ActiveControl.Text;

        }

        private void QGotoTextBox_TextChanged(object sender, EventArgs e)
        {
            if (_settingPreview || ActiveControl != sender) return;

            for (int i = 0; i < _selectedQuestInfos.Count; i++)
                _selectedQuestInfos[i].GotoMessage = ActiveControl.Text;

        }

        private void QKillTextBox_TextChanged(object sender, EventArgs e)
        {
            if (_settingPreview || ActiveControl != sender) return;

            for (int i = 0; i < _selectedQuestInfos.Count; i++)
                _selectedQuestInfos[i].KillMessage = ActiveControl.Text;

        }

        private void QItemTextBox_TextChanged(object sender, EventArgs e)
        {
            if (_settingPreview || ActiveControl != sender) return;

            for (int i = 0; i < _selectedQuestInfos.Count; i++)
                _selectedQuestInfos[i].ItemMessage = ActiveControl.Text;
        }

        private void QFlagTextBox_TextChanged(object sender, EventArgs e)
        {
            if (_settingPreview || ActiveControl != sender) return;

            for (int i = 0; i < _selectedQuestInfos.Count; i++)
                _selectedQuestInfos[i].FlagMessage = ActiveControl.Text;
        }


        private void RequiredMinLevelTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            int temp;

            if (!int.TryParse(ActiveControl.Text, out temp) || temp > Convert.ToInt32(RequiredMaxLevelTextBox.Text) || temp < byte.MinValue)
            {
                ActiveControl.BackColor = Color.Red;
                return;
            }
            ActiveControl.BackColor = SystemColors.Window;

            for (int i = 0; i < _selectedQuestInfos.Count; i++)
                _selectedQuestInfos[i].RequiredMinLevel = temp;
        }

        private void RequiredMaxLevelTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            int temp;

            if (!int.TryParse(ActiveControl.Text, out temp) || temp < Convert.ToInt32(RequiredMinLevelTextBox.Text) || temp > byte.MaxValue)
            {
                ActiveControl.BackColor = Color.Red;
                return;
            }
            ActiveControl.BackColor = SystemColors.Window;

            for (int i = 0; i < _selectedQuestInfos.Count; i++)
                _selectedQuestInfos[i].RequiredMaxLevel = temp;
        }

        private void RequiredQuestComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender || RequiredQuestComboBox.SelectedItem is not QuestInfo required) return;

            foreach (QuestInfo quest in _selectedQuestInfos)
                quest.RequiredQuest = required.Index;
        }

        private void RequiredClassComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            for (int i = 0; i < _selectedQuestInfos.Count; i++)
                _selectedQuestInfos[i].RequiredClass = (RequiredClass)RequiredClassComboBox.SelectedItem;
        }

        private void OpenQButton_Click(object sender, EventArgs e)
        {
            if (QFileNameTextBox.Text == string.Empty) return;

            var scriptPath = Path.Combine(Settings.QuestPath, QFileNameTextBox.Text + ".txt");

            if (File.Exists(scriptPath))
            {
                Shared.Helpers.FileIO.OpenScript(scriptPath, true);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(scriptPath));

                File.Create(scriptPath).Close();

                File.WriteAllText(scriptPath,
                    $"{"[@Description]"}\r\n\r\n{"[@TaskDescription]"}\r\n\r\n{"[@Completion]"}\r\n\r\n{"[@KillTasks]"}\r\n\r\n{"[@ItemTasks]"}\r\n\r\n{"[@FlagTasks]"}\r\n\r\n{"[@CarryItems]"}\r\n\r\n{"[@FixedRewards]"}\r\n\r\n{"[@SelectRewards]"}\r\n\r\n{"[@ExpReward]"}\r\n\r\n{"[@GoldReward]"}");

                Shared.Helpers.FileIO.OpenScript(scriptPath, true);
            }
        }

        private void TimeLimitTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            int temp;

            if (!int.TryParse(ActiveControl.Text, out temp))
            {
                ActiveControl.BackColor = Color.Red;
                return;
            }
            ActiveControl.BackColor = SystemColors.Window;

            for (int i = 0; i < _selectedQuestInfos.Count; i++)
                _selectedQuestInfos[i].TimeLimitInSeconds = temp;
        }

        #region Quest Search
        private void QuestSearchBox_TextChanged(object sender, EventArgs e)
        {
            RefreshQuestList();
            UpdateInterface();
        }
        #endregion
    }
}
