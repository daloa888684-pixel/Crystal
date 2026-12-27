using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using System.Diagnostics;
using System.Drawing.Text;
using System.Numerics;

namespace Server
{
    public partial class PlayerInfoForm : Form
    {
        CharacterInfo Character = null;

        public PlayerInfoForm()
        {
            InitializeComponent();
            UiLocalizer.Apply(this);
            ArrangeCharacterDetails();
        }

        public PlayerInfoForm(uint playerId)
        {
            InitializeComponent();
            UiLocalizer.Apply(this);
            ArrangeCharacterDetails();

            PlayerObject player = SMain.Envir.GetPlayer(playerId);

            if (player == null)
            {
                Close();
                return;
            }

            Character = SMain.Envir.GetCharacterInfo(player.Name);

            UpdateTabs();
        }

        #region PlayerInfo
        private Server.MirEnvir.M2BasicText _shownBasic;
        private string _shownExpiry;
        private Server.MirEnvir.M2BasicText BasicText() => new(NameTextBox.Text, LevelTextBox.Text, PKPointsTextBox.Text,
            GoldTextBox.Text, GameGoldTextBox.Text);

        private void UpdatePlayerInfo()
        {
            Text = $"{Character.Name} · 在线角色详情";
            IndexTextBox.Text = Character.Index.ToString();
            NameTextBox.Text = Character.Name;
            LevelTextBox.Text = Character.Level.ToString();
            PKPointsTextBox.Text = Character.PKPoints.ToString();
            GoldTextBox.Text = $"{Character.AccountInfo.Gold:n0}";
            GameGoldTextBox.Text = String.Format("{0:n0}", Character.AccountInfo.Credit);
            _shownBasic = BasicText();


            if (Character?.Player != null)
            {
                CurrentMapLabel.Text = $"{Character.Player.CurrentMap.Info.Title} / {Character.Player.CurrentMap.Info.FileName}";
                CurrentXY.Text = $"X:{Character.CurrentLocation.X}: Y:{Character.CurrentLocation.Y}";

                ExpTextBox.Text = $"{string.Format("{0:#0.##%}", Character.Player.Experience / (double)Character.Player.MaxExperience)}";
                ACBox.Text = $"{Character.Player.Stats[Stat.MinAC]}-{Character.Player.Stats[Stat.MaxAC]}";
                AMCBox.Text = $"{Character.Player.Stats[Stat.MinMAC]}-{Character.Player.Stats[Stat.MaxMAC]}";
                DCBox.Text = $"{Character.Player.Stats[Stat.MinDC]}-{Character.Player.Stats[Stat.MaxDC]}";
                MCBox.Text = $"{Character.Player.Stats[Stat.MinMC]}-{Character.Player.Stats[Stat.MaxMC]}";
                SCBox.Text = $"{Character.Player.Stats[Stat.MinSC]}-{Character.Player.Stats[Stat.MaxSC]}";
                ACCBox.Text = $"{Character.Player.Stats[Stat.Accuracy]}";
                AGILBox.Text = $"{Character.Player.Stats[Stat.Agility]}";
                ATKSPDBox.Text = $"{Character.Player.Stats[Stat.AttackSpeed]}";
            }
            else
            {
                CurrentMapLabel.Text = UiLocalizer.T("OFFLINE");
                CurrentXY.Text = UiLocalizer.T("OFFLINE");
            }

            CurrentIPLabel.Text = Character.AccountInfo.LastIP;
            OnlineTimeLabel.Text = Character.LastLoginDate > Character.LastLogoutDate
                ? $"{(SMain.Envir.Now - Character.LastLoginDate).TotalMinutes:0} 分钟"
                : UiLocalizer.T("OFFLINE");

            DateTime expiry = ChatBanStore.GetExpiry(Character.Index);
            ChatBanExpiryTextBox.Text = _shownExpiry = expiry == default ? "" : expiry.ToString("yyyy-MM-dd HH:mm:ss");
        }
        #endregion

        #region PlayerPets
        private void UpdatePetInfo()
        {
            ClearPetInfo();

            if (Character?.Player == null) return;

            foreach (MonsterObject Pet in Character.Player.Pets.ToArray())
            {
                if (Pet?.CurrentMap == null) continue;
                var listItem = new ListViewItem(Pet.Name) { Tag = Pet };
                listItem.SubItems.Add(Pet.PetLevel.ToString());
                listItem.SubItems.Add($"{Pet.Health}/{Pet.MaxHealth}");
                listItem.SubItems.Add($"Map: {Pet.CurrentMap.Info.Title}, X: {Pet.CurrentLocation.X}, Y: {Pet.CurrentLocation.Y}");

                PetView.Items.Add(listItem);
            }
        }

        private void ClearPetInfo()
        {
            PetView.Items.Clear();
        }
        #endregion

        #region PlayerMagics
        private void UpdatePlayerMagics()
        {
            MagicListViewNF.Items.Clear();

            foreach (UserMagic magic in Character.Magics.ToArray())
            {
                if (magic?.Info == null) continue;

                ListViewItem ListItem = new ListViewItem(magic.Info.Name.ToString()) { Tag = this };

                ListItem.SubItems.Add(magic.Level.ToString());

                switch (magic.Level)
                {
                    case 0:
                        ListItem.SubItems.Add($"{magic.Experience}/{magic.Info.Need1}");
                        break;
                    case 1:
                        ListItem.SubItems.Add($"{magic.Experience}/{magic.Info.Need2}");
                        break;
                    case 2:
                        ListItem.SubItems.Add($"{magic.Experience}/{magic.Info.Need3}");
                        break;
                    default:
                        ListItem.SubItems.Add($"-");
                        break;
                }

                if (magic.Key > 8)
                {
                    var key = magic.Key % 8;

                    ListItem.SubItems.Add(string.Format("CTRL+F{0}", key != 0 ? key : 8));
                }
                else if (magic.Key > 0)
                {
                    ListItem.SubItems.Add(string.Format("F{0}", magic.Key));
                }
                else if (magic.Key == 0)
                {
                    ListItem.SubItems.Add(string.Format("No Key", magic.Key));
                }

                ListItem.SubItems.Add(magic.Key.ToString());
                MagicListViewNF.Items.Add(ListItem);
            }
        }
        #endregion

        #region PlayerQuests
        private const string MissingQuest = "（任务库里已经没有这个任务）";

        private void UpdatePlayerQuests()
        {
            QuestInfoListViewNF.Items.Clear();

            foreach (int completedQuestID in Character.CompletedQuests.ToArray())
            {
                QuestInfo completedQuest = SMain.Envir.GetQuestInfo(completedQuestID);

                ListViewItem item = new ListViewItem(completedQuestID.ToString());
                item.SubItems.Add("Completed");
                item.SubItems.Add(completedQuest?.Name ?? MissingQuest);
                QuestInfoListViewNF.Items.Add(item);
            }

            foreach (QuestProgressInfo currentQuest in Character.CurrentQuests.ToArray())
            {
                ListViewItem item = new ListViewItem(currentQuest.Index.ToString());
                item.SubItems.Add("In Progress");
                item.SubItems.Add(currentQuest.Info?.Name ?? MissingQuest);
                QuestInfoListViewNF.Items.Add(item);
            }
        }
        #endregion

        #region PlayerItems
        private void UpdatePlayerItems()
        {
            PlayerItemInfoListViewNF.Items.Clear();
            _bagItems.Items.Clear();
            _storedItems.Items.Clear();
            _equippedItems.Items.Clear();

            if (Character == null) return;

            for (int i = 0; i < Character.Inventory.Length; i++)
            {
                UserItem inventoryItem = Character.Inventory[i];

                if (inventoryItem == null) continue;

                ListViewItem inventoryItemListItem = new ListViewItem($"{inventoryItem.UniqueID}");

                if (i < 6)
                {
                    inventoryItemListItem.SubItems.Add($"快捷栏 · {i + 1}");
                }
                else if (i >= 6 && i < 46)
                {
                    inventoryItemListItem.SubItems.Add($"背包一 · {i - 5}");
                }
                else
                {
                    inventoryItemListItem.SubItems.Add($"背包二 · {i - 45}");
                }

                inventoryItemListItem.SubItems.Add($"{inventoryItem.FriendlyName}");
                inventoryItemListItem.SubItems.Add($"{inventoryItem.Count}/{inventoryItem.Info.StackSize}");
                inventoryItemListItem.SubItems.Add($"{inventoryItem.CurrentDura}/{inventoryItem.MaxDura}");

                PlayerItemInfoListViewNF.Items.Add(inventoryItemListItem);
                _bagItems.Items.Add((ListViewItem)inventoryItemListItem.Clone());
            }


            for (int i = 0; i < Character.QuestInventory.Length; i++)
            {
                UserItem questItem = Character.QuestInventory[i];

                if (questItem == null) continue;

                ListViewItem questItemListItem = new ListViewItem($"{questItem.UniqueID}");
                questItemListItem.SubItems.Add($"任务背包 · {i + 1}");

                questItemListItem.SubItems.Add($"{questItem.FriendlyName}");
                questItemListItem.SubItems.Add($"{questItem.Count}/{questItem.Info.StackSize}");
                questItemListItem.SubItems.Add($"{questItem.CurrentDura}/{questItem.MaxDura}");

                PlayerItemInfoListViewNF.Items.Add(questItemListItem);
                _bagItems.Items.Add((ListViewItem)questItemListItem.Clone());
            }

            for (int i = 0; i < Character.AccountInfo.Storage.Length; i++)
            {
                UserItem storeItem = Character.AccountInfo.Storage[i];

                if (storeItem == null) continue;

                ListViewItem storeItemListItem = new ListViewItem($"{storeItem.UniqueID}");

                if (i < 80)
                {
                    storeItemListItem.SubItems.Add($"仓库一 · {i + 1}");
                }
                else
                {
                    storeItemListItem.SubItems.Add($"仓库二 · {i - 79}");
                }

                storeItemListItem.SubItems.Add($"{storeItem.FriendlyName}");
                storeItemListItem.SubItems.Add($"{storeItem.Count}/{storeItem.Info.StackSize}");
                storeItemListItem.SubItems.Add($"{storeItem.CurrentDura}/{storeItem.MaxDura}");

                PlayerItemInfoListViewNF.Items.Add(storeItemListItem);
                _storedItems.Items.Add((ListViewItem)storeItemListItem.Clone());
            }

            for (int i = 0; i < Character.Equipment.Length; i++)
            {
                UserItem equipItem = Character.Equipment[i];

                if (equipItem == null) continue;

                ListViewItem equipItemListItem = new ListViewItem($"{equipItem.UniqueID}");

                equipItemListItem.SubItems.Add($"身上装备 · {i + 1}");

                equipItemListItem.SubItems.Add($"{equipItem.FriendlyName}");
                equipItemListItem.SubItems.Add($"{equipItem.Count}/{equipItem.Info.StackSize}");
                equipItemListItem.SubItems.Add($"{equipItem.CurrentDura}/{equipItem.MaxDura}");

                PlayerItemInfoListViewNF.Items.Add(equipItemListItem);
                _equippedItems.Items.Add((ListViewItem)equipItemListItem.Clone());
            }
        }
        #endregion

        #region Buttons
        private void UpdateButton_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show(this, "确认修改人物基础资料和账号金币、元宝？", "更新资料",
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            var (role, before, after) = (Character, _shownBasic, BasicText());
            MainLoop.Run(this, "资料未保存", () => M2BasicProfile.Apply(role, before, after), UpdateTabs);
        }

        // 点按钮到主循环执行之间人物可能已经下线，执行时再看一次。
        private void WithPlayer(string title, Action<PlayerObject> work, Action done = null)
        {
            var player = Character?.Player;
            if (player == null) return;
            MainLoop.Run(this, title, () =>
            {
                if (player.Node != null && player.Info?.Player == player) work(player);
            }, done);
        }

        private void SendMessageButton_Click(object sender, EventArgs e)
        {
            if (Character?.Player == null) return;

            if (SendMessageTextBox.Text.Length < 1) return;

            string text = SendMessageTextBox.Text;
            WithPlayer("发送消息", player => player.ReceiveChat(text, ChatType.Announcement));
        }

        private void KickButton_Click(object sender, EventArgs e)
        {
            if (Character?.Player == null) return;

            WithPlayer("踢人下线", player => player.Connection?.SendDisconnect(4));
            //also update account so player can't log back in for x minutes?
        }

        private void KillButton_Click(object sender, EventArgs e)
        {
            if (Character?.Player == null) return;

            WithPlayer("杀死人物", player => player.Die());
        }

        private void KillPetsButton_Click(object sender, EventArgs e)
        {
            if (Character?.Player == null) return;

            WithPlayer("杀死宠物", player =>
            {
                foreach (var pet in player.Pets.ToArray()) pet.Die();
            }, ClearPetInfo);
        }
        private void SafeZoneButton_Click(object sender, EventArgs e)
        {
            if (Character?.Player == null) return;

            WithPlayer("传送回城", player => player.Teleport(SMain.Envir.GetMap(player.Info.BindMapIndex), player.Info.BindLocation));
        }

        private void ChatBanButton_Click(object sender, EventArgs e)
        {
            if (Character?.Player == null) return;
            if (Character.AccountInfo.AdminAccount) return;

            if (!DateTime.TryParse(ChatBanExpiryTextBox.Text, System.Globalization.CultureInfo.CurrentCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal,
                out DateTime expiry))
            {
                MessageBox.Show(this, "请填写有效的 UTC 到期时间。", "禁言");
                return;
            }

            try { ChatBanStore.Set(Character.Index, expiry); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                MessageBox.Show(this, error.Message, "禁言");
            }
        }

        private void ChatBanExpiryTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            DateTime temp;

            if (!DateTime.TryParse(ActiveControl.Text, out temp))
            {
                ActiveControl.BackColor = Color.Red;
                return;
            }
            ActiveControl.BackColor = SystemColors.Window;
        }

        private void OpenAccountButton_Click(object sender, EventArgs e)
        {
            string accountId = Character.AccountInfo.AccountID;

            AccountInfoForm form = new AccountInfoForm(accountId, true);

            form.ShowDialog();
        }

        private void CurrentIPLabel_Click(object sender, EventArgs e)
        {
            string ipAddress = CurrentIPLabel.Text;

            string url = $"https://whatismyipaddress.com/ip/{ipAddress}";

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url)
                {
                    UseShellExecute = true
                });

                CurrentIPLabel.ForeColor = Color.Blue;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error opening URL: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void AccountBanButton_Click(object sender, EventArgs e)
        {
            var account = Character.AccountInfo;
            if (account.AdminAccount)
            {
                MessageBox.Show(this, "管理员账号不能在这里封。", "封号");
                return;
            }

            // 时间留空是永久封。填错了要说，不能当成已经到期。
            string text = ChatBanExpiryTextBox.Text.Trim();
            DateTime until = DateTime.MaxValue;
            if (text.Length > 0 && !DateTime.TryParse(text, out until) || until <= SMain.Envir.Now)
            {
                MessageBox.Show(this, "到期时间要填以后的时间（UTC），永久封号就留空。", "封号");
                return;
            }
            if (MessageBox.Show(this, $"确认封掉账号 {account.AccountID}？\n到期：{(text.Length == 0 ? "永久" : $"{until:yyyy-MM-dd HH:mm:ss}（UTC）")}", "封号",
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

            var role = Character;
            MainLoop.Run(this, "封号", () =>
            {
                account.Banned = true;
                account.ExpiryDate = until;
                role.Player?.Connection?.SendDisconnect(6);
            });
        }
        #endregion

        #region PlayerFlagSearch
        private List<ListViewItem> allFlagItems = new List<ListViewItem>();
        private void PopulatePlayerFlagsListView()
        {
            PlayerFlagsListView.Items.Clear();
            allFlagItems.Clear();

            for (int flagNumber = 1; flagNumber <= 1000; flagNumber++)
            {
                ListViewItem listItem = new ListViewItem(flagNumber.ToString());

                bool isFlagActive = flagNumber >= 0 && flagNumber < Character.Flags.Length && Character.Flags[flagNumber];

                listItem.SubItems.Add(isFlagActive ? "Active" : "Not Active");

                listItem.ForeColor = isFlagActive ? Color.Green : Color.Red;

                allFlagItems.Add(listItem);
            }

            FilterFlags();
        }
        private void FilterFlags()
        {
            PlayerFlagsListView.Items.Clear();

            foreach (var item in allFlagItems)
            {
                bool showItem = true;

                if (ActiveFlagsCheckBox.Checked && item.SubItems[1].Text != "Active")
                {
                    showItem = false;
                }

                if (!string.IsNullOrEmpty(FlagSearchBox.Text))
                {
                    if (int.TryParse(FlagSearchBox.Text, out int searchFlagNumber))
                    {
                        if (int.Parse(item.SubItems[0].Text) != searchFlagNumber)
                        {
                            showItem = false;
                        }
                    }
                    else
                    {
                        showItem = false;
                    }
                }

                if (showItem)
                {
                    PlayerFlagsListView.Items.Add(item);
                }
            }
        }

        private void ActiveFlagsCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            FilterFlags();
        }
        private void FlagSearchBox_TextChanged(object sender, EventArgs e)
        {
            FilterFlags();
        }
        private void OpenFlagsButton_Click(object sender, EventArgs e)
        {
            string filePath = Path.Combine("Envir", "SET [].txt");

            if (!File.Exists(filePath))
            {
                using (StreamWriter writer = new StreamWriter(filePath))
                {
                    for (int i = 1; i <= 1999; i++)
                    {
                        writer.WriteLine($"[{i:D3}] -");
                    }
                }
            }

            Process.Start("notepad.exe", filePath);
        }
        private void SetFlag(ListViewItem row, int flag, bool on)
        {
            var role = Character;
            MainLoop.Run(this, "标记", () => role.Flags[flag] = on, () =>
            {
                row.SubItems[1].Text = on ? "Active" : "Not Active";
                row.ForeColor = on ? Color.Green : Color.Red;
            });
        }
        private void EnableSelectedFlag_Click(object sender, EventArgs e)
        {
            if (PlayerFlagsListView.SelectedItems.Count > 0)
            {
                ListViewItem selectedItem = PlayerFlagsListView.SelectedItems[0];
                int flagIndex = int.Parse(selectedItem.Text);

                var result = MessageBox.Show("Are you sure you want to enable this flag?", "Confirm Action", MessageBoxButtons.YesNo);

                if (result == DialogResult.Yes)
                {
                    if (flagIndex >= 0 && flagIndex < Character.Flags.Length)
                    {
                        SetFlag(selectedItem, flagIndex, true);
                    }
                    else
                    {
                        MessageBox.Show("Invalid flag index.");
                    }
                }
            }
            else
            {
                MessageBox.Show("Please select a flag to enable.");
            }
        }
        private void DisableSelectedFlag_Click(object sender, EventArgs e)
        {
            if (PlayerFlagsListView.SelectedItems.Count > 0)
            {
                ListViewItem selectedItem = PlayerFlagsListView.SelectedItems[0];
                int flagIndex = int.Parse(selectedItem.Text);

                var result = MessageBox.Show("Are you sure you want to disable this flag?", "Confirm Action", MessageBoxButtons.YesNo);

                if (result == DialogResult.Yes)
                {
                    if (flagIndex >= 0 && flagIndex < Character.Flags.Length)
                    {
                        SetFlag(selectedItem, flagIndex, false);
                    }
                    else
                    {
                        MessageBox.Show("Invalid flag index.");
                    }
                }
            }
            else
            {
                MessageBox.Show("Please select a flag to disable.");
            }
        }
        #endregion

        #region UpdateTabs
        private void UpdateTabs() => UpdateTabs(false);

        // 换页时刷新一遍，但不冲掉填了还没点更新的格子。
        private void UpdateTabs(bool keepTyped)
        {
            if (Character == null)
            {
                Close();
                return;
            }

            if (!keepTyped || BasicText() == _shownBasic && ChatBanExpiryTextBox.Text == _shownExpiry) UpdatePlayerInfo();
            PopulatePlayerFlagsListView();
            UpdatePetInfo();
            UpdatePlayerItems();
            UpdatePlayerMagics();
            UpdatePlayerQuests();
            UpdateHeroInfo();
        }
        #endregion

        private void tabControl1_SelectedIndexChanged(object sender, EventArgs e) => UpdateTabs(true);

        #region Hero List
        private void UpdateHeroInfo()
        {
            if (Character?.Player != null && Character.Player.Hero != null)
                {
                HeroNameTextBox.Text = Character.Player.Hero.Name;
                HeroLevelTextBox.Text = Character.Player.Hero.Level.ToString();
                HeroClassTextBox.Text = $"{Character.Player.Hero.Class}";

                HeroCurrentMapLabel.Text = $"{Character.Player.Hero.CurrentMap.Info.Title} / {Character.Player.Hero.CurrentMap.Info.FileName}";
                HeroCurrentXY.Text = $"X:{Character.Player.Hero.CurrentLocation.X}: Y:{Character.Player.Hero.CurrentLocation.Y}";

                HeroExpTextBox.Text = $"{string.Format("{0:#0.##%}", Character.Player.Hero.Experience / (double)Character.Player.Hero.MaxExperience)}";
                HeroACBox.Text = $"{Character.Player.Hero.Stats[Stat.MinAC]}-{Character.Player.Hero.Stats[Stat.MaxAC]}";
                HeroAMCBox.Text = $"{Character.Player.Hero.Stats[Stat.MinMAC]}-{Character.Player.Hero.Stats[Stat.MaxMAC]}";
                HeroDCBox.Text = $"{Character.Player.Hero.Stats[Stat.MinDC]}-{Character.Player.Hero.Stats[Stat.MaxDC]}";
                HeroMCBox.Text = $"{Character.Player.Hero.Stats[Stat.MinMC]}-{Character.Player.Hero.Stats[Stat.MaxMC]}";
                HeroSCBox.Text = $"{Character.Player.Hero.Stats[Stat.MinSC]}-{Character.Player.Hero.Stats[Stat.MaxSC]}";
                HeroACCBox.Text = $"{Character.Player.Hero.Stats[Stat.Accuracy]}";
                HeroAGILBox.Text = $"{Character.Player.Hero.Stats[Stat.Agility]}";
                HeroATKSPDBox.Text = $"{Character.Player.Hero.Stats[Stat.AttackSpeed]}";

                UpdateHeroMagic();
                UpdateHeroItems();
            }
            else
            {
                HeroCurrentMapLabel.Text = UiLocalizer.T("OFFLINE");
                HeroCurrentXY.Text = UiLocalizer.T("OFFLINE");
            }
        }
        private void UpdateHeroMagic()
        {
            HeroMagicList.Items.Clear();

            if (Character == null || Character.Heroes == null) return;

            foreach (HeroInfo hero in Character.Heroes)
            {
                if (hero == null) continue;

                foreach (UserMagic magic in hero.Magics)
                {
                    if (magic == null) continue;

                    ListViewItem listItem = new ListViewItem(magic.Info.Name.ToString()) { Tag = this };

                    listItem.SubItems.Add(magic.Level.ToString());

                    switch (magic.Level)
                    {
                        case 0:
                            listItem.SubItems.Add($"{magic.Experience}/{magic.Info.Need1}");
                            break;
                        case 1:
                            listItem.SubItems.Add($"{magic.Experience}/{magic.Info.Need2}");
                            break;
                        case 2:
                            listItem.SubItems.Add($"{magic.Experience}/{magic.Info.Need3}");
                            break;
                        case 3:
                            listItem.SubItems.Add("-");
                            break;
                    }

                    if (magic.Key > 8)
                    {
                        var key = magic.Key % 8;
                        listItem.SubItems.Add(string.Format("CTRL+F{0}", key != 0 ? key : 8));
                    }
                    else if (magic.Key > 0)
                    {
                        listItem.SubItems.Add(string.Format("F{0}", magic.Key));
                    }
                    else
                    {
                        listItem.SubItems.Add("No Key");
                    }

                    listItem.SubItems.Add(magic.Key.ToString());

                    HeroMagicList.Items.Add(listItem);
                }
            }
        }
        private void UpdateHeroItems()
        {
            HeroItemInfoListViewNF.Items.Clear();

            if (Character == null || Character.Heroes == null) return;

            HeroInfo selectedHero = Character.Heroes.FirstOrDefault();
            if (selectedHero == null) return;

            for (int i = 0; i < selectedHero.Inventory.Length; i++)
            {
                UserItem inventoryItem = selectedHero.Inventory[i];

                if (inventoryItem == null) continue;

                ListViewItem inventoryItemListItem = new ListViewItem($"{inventoryItem.UniqueID}");

                if (i < 6)
                {
                    inventoryItemListItem.SubItems.Add($"Belt | Slot: [{i + 1}]");
                }
                else if (i >= 6 && i < 46)
                {
                    inventoryItemListItem.SubItems.Add($"Inventory Bag I | Slot: [{i - 5}]");
                }
                else
                {
                    inventoryItemListItem.SubItems.Add($"Inventory Bag II | Slot: [{i - 45}]");
                }

                inventoryItemListItem.SubItems.Add($"{inventoryItem.FriendlyName}");
                inventoryItemListItem.SubItems.Add($"{inventoryItem.Count}/{inventoryItem.Info.StackSize}");
                inventoryItemListItem.SubItems.Add($"{inventoryItem.CurrentDura}/{inventoryItem.MaxDura}");

                HeroItemInfoListViewNF.Items.Add(inventoryItemListItem);
            }

            for (int i = 0; i < selectedHero.Equipment.Length; i++)
            {
                UserItem equipItem = selectedHero.Equipment[i];

                if (equipItem == null) continue;

                ListViewItem equipItemListItem = new ListViewItem($"{equipItem.UniqueID}");

                equipItemListItem.SubItems.Add($"Equipment | Slot: [{i + 1}]");

                equipItemListItem.SubItems.Add($"{equipItem.FriendlyName}");
                equipItemListItem.SubItems.Add($"{equipItem.Count}/{equipItem.Info.StackSize}");
                equipItemListItem.SubItems.Add($"{equipItem.CurrentDura}/{equipItem.MaxDura}");

                HeroItemInfoListViewNF.Items.Add(equipItemListItem);
            }
        }
        private void HeroUpdateButton_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show("Are you sure you want to Update?", "Update.", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            HeroSaveChanges();
        }
        private void HeroSaveChanges()
        {
            if (Character == null || Character.Heroes == null) return;

            HeroInfo selectedHero = Character.Heroes.FirstOrDefault();
            if (selectedHero == null) return;

            selectedHero.Name = HeroNameTextBox.Text;
            selectedHero.Level = Convert.ToByte(HeroLevelTextBox.Text);

            UpdateTabs();
        }

        #endregion
    }
}
