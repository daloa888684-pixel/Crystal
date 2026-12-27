using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using System.Globalization;
using System.Security.Principal;

namespace Server
{
    public partial class AccountInfoForm : Form
    {
        private List<AccountInfo> _selectedAccountInfos;

        public Envir AccountEnvir => SMain.Envir;
        public AccountInfoForm()
        {
            InitializeComponent();
            UiLocalizer.Apply(this);

            Setup();
        }

        public AccountInfoForm(string accountId, bool match = false)
        {
            InitializeComponent();
            UiLocalizer.Apply(this);

            FilterTextBox.Text = accountId;
            MatchFilterCheckBox.Checked = match;

            Setup();
        }

        private void Setup()
        {
            ArrangeAccountLayout();
            RefreshInterface();
            AutoResize();

            AccountIDTextBox.MaxLength = Globals.MaxAccountIDLength;

            UserNameTextBox.MaxLength = 20;
            BirthDateTextBox.MaxLength = 10;
            QuestionTextBox.MaxLength = 30;
            AnswerTextBox.MaxLength = 30;
            EMailTextBox.MaxLength = 50;
        }

        private void AutoResize()
        {
            indexHeader.Width = -2;
            accountIDHeader.Width = -2;
            userNameHeader.Width = -2;
            bannedHeader.Width = -2;
            banReasonHeader.Width = -2;
            expiryDateHeader.Width = -2;
            Gold.Width = -2;
            GameGold.Width = -2;
        }

        private void Update(ListViewItem ListItem, AccountInfo account)
        {
            ListItem.SubItems[0].Text = account.Index.ToString();
            ListItem.SubItems[1].Text = account.AccountID;
            ListItem.SubItems[2].Text = account.UserName;
            ListItem.SubItems[3].Text = account.AdminAccount.ToString();
            ListItem.SubItems[4].Text = account.Banned.ToString();
            ListItem.SubItems[5].Text = account.BanReason;
            ListItem.SubItems[6].Text = account.ExpiryDate.ToString();
            ListItem.SubItems[7].Text = account.Gold.ToString();
            ListItem.SubItems[8].Text = account.Credit.ToString();
        }

        private ListViewItem CreateListView(AccountInfo account)
        {
            ListViewItem ListItem = new ListViewItem(account.Index.ToString()) { Tag = account };

            ListItem.SubItems.Add(account.AccountID);
            ListItem.SubItems.Add(account.UserName);
            ListItem.SubItems.Add(account.AdminAccount.ToString());
            ListItem.SubItems.Add(account.Banned.ToString());
            ListItem.SubItems.Add(account.BanReason);
            ListItem.SubItems.Add(account.ExpiryDate.ToString());
            ListItem.SubItems.Add(account.Gold.ToString());
            ListItem.SubItems.Add(account.Credit.ToString());

            return ListItem;
        }

        public void RefreshInterface()
        {
            if (InvokeRequired)
            {
                Invoke(new MethodInvoker(RefreshInterface));
                return;
            }

            // 玩家随时在注册和建角色，这里在锁里抄一份再算。
            List<AccountInfo> accounts;
            long totalGold, totalCredit;
            lock (Envir.AccountLock)
            {
                var counted = SMain.Envir.AccountList.Where(account => !account.AdminAccount && !account.Banned).ToList();
                totalGold = counted.Sum(account => (long)account.Gold);
                totalCredit = counted.Sum(account => (long)account.Credit);

                if (FilterTextBox.Text.Length > 0)
                    accounts = SMain.Envir.MatchAccounts(FilterTextBox.Text, MatchFilterCheckBox.Checked);
                else if (FilterPlayerTextBox.Text.Length > 0)
                    accounts = SMain.Envir.MatchAccountsByPlayer(FilterPlayerTextBox.Text, MatchFilterCheckBox.Checked).Distinct().ToList();
                else if (FilterIPTextBox.Text.Length > 0)
                    accounts = SMain.Envir.MatchAccountsByIP(FilterIPTextBox.Text, MatchFilterCheckBox.Checked);
                else
                    accounts = SMain.Envir.AccountList.ToList();
            }

            ServerGoldTextBox.Text = totalGold.ToString("N0", CultureInfo.GetCultureInfo("en-GB"));
            ServerCreditTextBox.Text = totalCredit.ToString("N0", CultureInfo.GetCultureInfo("en-GB"));

            ShowAccounts(accounts);
            ShowSelected();
        }

        // 还在名单里的行留着不动，选中的也留着，只加减变了的。
        private void ShowAccounts(List<AccountInfo> accounts)
        {
            AccountInfoListView.SelectedIndexChanged -= AccountInfoListView_SelectedIndexChanged;
            AccountInfoListView.BeginUpdate();
            try
            {
                var wanted = accounts.ToHashSet();
                var selected = AccountInfoListView.SelectedItems.Cast<ListViewItem>().Select(row => (AccountInfo)row.Tag).ToHashSet();
                for (int i = AccountInfoListView.Items.Count - 1; i >= 0; i--)
                    if (!wanted.Contains((AccountInfo)AccountInfoListView.Items[i].Tag)) AccountInfoListView.Items.RemoveAt(i);

                // 剩下的行正好是新名单开头那一段就接着往后加，不然整张重排。
                int kept = AccountInfoListView.Items.Count;
                if (!AccountInfoListView.Items.Cast<ListViewItem>().Select(row => (AccountInfo)row.Tag).SequenceEqual(accounts.Take(kept)))
                {
                    AccountInfoListView.Items.Clear();
                    kept = 0;
                }
                for (int i = 0; i < kept; i++) Update(AccountInfoListView.Items[i], accounts[i]);
                var added = accounts.Skip(kept).Select(CreateListView).ToArray();
                AccountInfoListView.Items.AddRange(added);
                foreach (var row in added.Where(row => selected.Contains((AccountInfo)row.Tag))) row.Selected = true;
            }
            finally
            {
                AccountInfoListView.EndUpdate();
                AccountInfoListView.SelectedIndexChanged += AccountInfoListView_SelectedIndexChanged;
            }
        }

        private void ShowSelected()
        {
            _selectedAccountInfos = new List<AccountInfo>();
            CharactersListView.Items.Clear();


            for (int i = 0; i < AccountInfoListView.SelectedItems.Count; i++)
                _selectedAccountInfos.Add(AccountInfoListView.SelectedItems[i].Tag as AccountInfo);



            if (_selectedAccountInfos.Count == 0)
            {
                AccountInfoPanel.Enabled = false;

                AccountIDTextBox.Text = string.Empty;

                UserNameTextBox.Text = string.Empty;
                BirthDateTextBox.Text = string.Empty;
                QuestionTextBox.Text = string.Empty;
                AnswerTextBox.Text = string.Empty;
                EMailTextBox.Text = string.Empty;
                return;
            }


            AccountInfo info = _selectedAccountInfos[0];

            AccountInfoPanel.Enabled = true;

            AccountIDTextBox.Enabled = _selectedAccountInfos.Count == 1;
            AccountIDTextBox.Text = info.AccountID;

            UserNameTextBox.Text = info.UserName;
            BirthDateTextBox.Text = info.BirthDate.ToShortDateString();
            QuestionTextBox.Text = info.SecretQuestion;
            AnswerTextBox.Text = info.SecretAnswer;
            EMailTextBox.Text = info.EMailAddress;

            CreationIPTextBox.Text = info.CreationIP;
            CreationDateTextBox.Text = info.CreationDate.ToString();

            LastIPTextBox.Text = info.LastIP;
            LastDateTextBox.Text = info.LastDate.ToString();

            BanReasonTextBox.Text = info.BanReason;
            BannedCheckBox.CheckState = info.Banned ? CheckState.Checked : CheckState.Unchecked;
            ExpiryDateTextBox.Text = info.ExpiryDate.ToString();
            AdminCheckBox.CheckState = info.AdminAccount ? CheckState.Checked : CheckState.Unchecked;
            PasswordChangeCheckBox.CheckState = info.RequirePasswordChange ? CheckState.Checked : CheckState.Unchecked;

            for (int i = 0; i < _selectedAccountInfos.Count; i++)
            {
                info = _selectedAccountInfos[i];

                if (AccountIDTextBox.Text != info.AccountID) AccountIDTextBox.Text = string.Empty;
                if (UserNameTextBox.Text != info.UserName) UserNameTextBox.Text = string.Empty;
                if (BirthDateTextBox.Text != info.BirthDate.ToShortDateString()) BirthDateTextBox.Text = string.Empty;
                if (QuestionTextBox.Text != info.SecretQuestion) QuestionTextBox.Text = string.Empty;
                if (AnswerTextBox.Text != info.SecretAnswer) AnswerTextBox.Text = string.Empty;
                if (EMailTextBox.Text != info.EMailAddress) EMailTextBox.Text = string.Empty;

                if (CreationIPTextBox.Text != info.CreationIP) CreationIPTextBox.Text = string.Empty;
                if (CreationDateTextBox.Text != info.CreationDate.ToString()) CreationDateTextBox.Text = string.Empty;


                if (LastIPTextBox.Text != info.LastIP) LastIPTextBox.Text = string.Empty;
                if (LastDateTextBox.Text != info.LastDate.ToString()) LastDateTextBox.Text = string.Empty;


                if (BanReasonTextBox.Text != info.BanReason) BanReasonTextBox.Text = string.Empty;
                if (BannedCheckBox.Checked != info.Banned) BannedCheckBox.CheckState = CheckState.Indeterminate;
                if (ExpiryDateTextBox.Text != info.ExpiryDate.ToString()) ExpiryDateTextBox.Text = string.Empty;
                if (AdminCheckBox.Checked != info.AdminAccount) AdminCheckBox.CheckState = CheckState.Indeterminate;
                if (PasswordChangeCheckBox.Checked != info.RequirePasswordChange) PasswordChangeCheckBox.CheckState = CheckState.Indeterminate;

                CharacterInfo[] characters;
                lock (Envir.AccountLock) characters = info.Characters.ToArray();

                foreach (var character in characters)
                {
                    var listItem = new ListViewItem(character.Name) { Tag = character };
                    listItem.SubItems.Add(character.Class.ToString());
                    listItem.SubItems.Add(character.Level.ToString());
                    listItem.SubItems.Add(character.PKPoints.ToString());

                    GuildObject guild = null;
                    if (character.GuildIndex != -1)
                    {
                        guild = AccountEnvir.GetGuild(character.GuildIndex);
                        if (guild != null)
                        {
                            listItem.SubItems.Add(guild.Name.ToString());
                        }
                    }
                    else
                    {
                        listItem.SubItems.Add("No Guild");
                    }

                    string status = $"";

                    if (character.LastLoginDate > character.LastLogoutDate)
                    {
                        status = $"Online: {(SMain.Envir.Now - character.LastLoginDate).TotalMinutes.ToString("##")} minutes";
                        listItem.ForeColor = Color.Green;
                    }
                    else
                    {
                        status = $"Offline: {character.LastLogoutDate}";
                    }

                    if (character.Deleted)
                    {
                        status = $"Deleted: {character.DeleteDate}";
                        listItem.ForeColor = Color.Red;
                    }

                    listItem.SubItems.Add(status.ToString());

                    CharactersListView.Items.Add(listItem);
                }
            }
        }

        private void AccountInfoListView_SelectedIndexChanged(object sender, EventArgs e)
        {
            // 点行时不能动名单：控件还在处理这次点击，行一重建就会报错。
            ShowSelected();
        }

        private void CreateButton_Click(object sender, EventArgs e)
        {
            MainLoop.Run(this, "新建账号", () =>
            {
                lock (Envir.AccountLock) SMain.Envir.CreateAccountInfo();
            }, RefreshInterface);
        }

        private void AccountIDTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;
            if (_selectedAccountInfos.Count != 1) return;

            lock (Envir.AccountLock)
            {
                if (SMain.Envir.AccountExists(ActiveControl.Text))
                {
                    ActiveControl.BackColor = Color.Red;
                    return;
                }
                AccountInfoListView.BeginUpdate();

                ActiveControl.BackColor = SystemColors.Window;
                _selectedAccountInfos[0].AccountID = ActiveControl.Text;
                Update(AccountInfoListView.SelectedItems[0], _selectedAccountInfos[0]);

                AutoResize();
                AccountInfoListView.EndUpdate();
            }
        }

        private void UserNameTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            AccountInfoListView.BeginUpdate();
            for (int i = 0; i < _selectedAccountInfos.Count; i++)
            {
                _selectedAccountInfos[i].UserName = ActiveControl.Text;
                Update(AccountInfoListView.SelectedItems[i], _selectedAccountInfos[i]);
            }

            AutoResize();
            AccountInfoListView.EndUpdate();
        }

        private void BirthDateTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            DateTime temp;

            if (!DateTime.TryParse(ActiveControl.Text, out temp))
            {
                ActiveControl.BackColor = Color.Red;
                return;
            }
            ActiveControl.BackColor = SystemColors.Window;

            for (int i = 0; i < _selectedAccountInfos.Count; i++)
                _selectedAccountInfos[i].BirthDate = temp;
        }

        private void QuestionTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            for (int i = 0; i < _selectedAccountInfos.Count; i++)
                _selectedAccountInfos[i].SecretQuestion = ActiveControl.Text;
        }

        private void AnswerTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            for (int i = 0; i < _selectedAccountInfos.Count; i++)
                _selectedAccountInfos[i].SecretAnswer = ActiveControl.Text;
        }

        private void EMailTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;


            for (int i = 0; i < _selectedAccountInfos.Count; i++)
                _selectedAccountInfos[i].EMailAddress = ActiveControl.Text;
        }

        private void DayBanButton_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show("Are you sure you want to ban the selected Accounts?", "Ban Selected.", MessageBoxButtons.YesNoCancel) != DialogResult.Yes) return;

            DateTime expiry = SMain.Envir.Now.AddDays(1);

            AccountInfoListView.BeginUpdate();
            for (int i = 0; i < _selectedAccountInfos.Count; i++)
            {
                _selectedAccountInfos[i].Banned = true;
                _selectedAccountInfos[i].ExpiryDate = expiry;
                Update(AccountInfoListView.SelectedItems[i], _selectedAccountInfos[i]);
            }

            RefreshInterface();
            AutoResize();
            AccountInfoListView.EndUpdate();
        }

        private void WeekBanButton_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show("Are you sure you want to ban the selected Accounts?", "Ban Selected.", MessageBoxButtons.YesNoCancel) != DialogResult.Yes) return;

            DateTime expiry = SMain.Envir.Now.AddDays(7);

            AccountInfoListView.BeginUpdate();
            for (int i = 0; i < _selectedAccountInfos.Count; i++)
            {
                _selectedAccountInfos[i].Banned = true;
                _selectedAccountInfos[i].ExpiryDate = expiry;
                Update(AccountInfoListView.SelectedItems[i], _selectedAccountInfos[i]);
            }

            RefreshInterface();
            AutoResize();
            AccountInfoListView.EndUpdate();
        }

        private void PermBanButton_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show("Are you sure you want to ban the selected Accounts?", "Ban Selected.", MessageBoxButtons.YesNoCancel) != DialogResult.Yes) return;


            AccountInfoListView.BeginUpdate();
            for (int i = 0; i < _selectedAccountInfos.Count; i++)
            {
                _selectedAccountInfos[i].Banned = true;
                _selectedAccountInfos[i].ExpiryDate = DateTime.MaxValue;
                Update(AccountInfoListView.SelectedItems[i], _selectedAccountInfos[i]);
            }

            RefreshInterface();
            AutoResize();
            AccountInfoListView.EndUpdate();
        }

        private void BannedCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            AccountInfoListView.BeginUpdate();
            for (int i = 0; i < _selectedAccountInfos.Count; i++)
            {
                _selectedAccountInfos[i].Banned = false;
                Update(AccountInfoListView.SelectedItems[i], _selectedAccountInfos[i]);
            }
            AutoResize();
            AccountInfoListView.EndUpdate();
        }

        private void BanReasonTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            AccountInfoListView.BeginUpdate();
            for (int i = 0; i < _selectedAccountInfos.Count; i++)
            {
                _selectedAccountInfos[i].BanReason = ActiveControl.Text;
                Update(AccountInfoListView.SelectedItems[i], _selectedAccountInfos[i]);
            }

            AutoResize();
            AccountInfoListView.EndUpdate();
        }

        private void ExpiryDateTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            DateTime temp;

            if (!DateTime.TryParse(ActiveControl.Text, out temp))
            {
                ActiveControl.BackColor = Color.Red;
                return;
            }
            ActiveControl.BackColor = SystemColors.Window;

            AccountInfoListView.BeginUpdate();
            for (int i = 0; i < _selectedAccountInfos.Count; i++)
            {
                _selectedAccountInfos[i].ExpiryDate = temp;
                Update(AccountInfoListView.SelectedItems[i], _selectedAccountInfos[i]);
            }

            AutoResize();
            AccountInfoListView.EndUpdate();
        }

        private void RefreshButton_Click(object sender, EventArgs e)
        {
            RefreshInterface();
        }

        private void AccountInfoForm_FormClosed(object sender, FormClosedEventArgs e)
        {
            if (!SMain.Envir.TryFinishAccountEdit())
                MessageBox.Show("账号资料没有保存。请检查 M2 的存档报警与日志，确认已完整读取账号库。", "账号资料",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void AdminCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            AccountInfoListView.BeginUpdate();
            for (int i = 0; i < _selectedAccountInfos.Count; i++)
            {
                _selectedAccountInfos[i].AdminAccount = AdminCheckBox.CheckState == CheckState.Checked ? true : false;
                Update(AccountInfoListView.SelectedItems[i], _selectedAccountInfos[i]);
            }
            AutoResize();
            AccountInfoListView.EndUpdate();
        }

        private void WipeCharButton_Click(object sender, EventArgs e)
        {
            if (SMain.Envir.Running)
            {
                MessageBox.Show("Cannot wipe characters whilst the server is running", "Notice",
                MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
                return;
            }

            if (MessageBox.Show("Are you sure you want to wipe all characters from the database?", "Notice",
                 MessageBoxButtons.YesNo, MessageBoxIcon.Asterisk) == DialogResult.Yes)
            {
                for (int i = 0; i < SMain.Envir.AccountList.Count; i++)
                {
                    AccountInfo account = SMain.Envir.AccountList[i];

                    account.Characters.Clear();
                }

                SMain.Envir.Auctions.Clear();
                SMain.Envir.GuildList.Clear();

                MessageBox.Show("All characters and associated data has been cleared", "Notice", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);

            }
        }

        private void button1_Click(object sender, EventArgs e)
        {
            ChangePasswordDialog PasswordDialog = new ChangePasswordDialog();

            if (PasswordDialog.ShowDialog(this) == DialogResult.OK && PasswordDialog.PasswordTextBox.Text.Length > 0)
            {
                AccountInfoListView.BeginUpdate();
                for (int i = 0; i < _selectedAccountInfos.Count; i++)
                {
                    _selectedAccountInfos[i].Password = PasswordDialog.PasswordTextBox.Text;
                    _selectedAccountInfos[i].RequirePasswordChange = true;
                    PasswordChangeCheckBox.CheckState = CheckState.Checked;
                    Update(AccountInfoListView.SelectedItems[i], _selectedAccountInfos[i]);
                    MessageBox.Show("Password Changed");
                }

                AutoResize();
                AccountInfoListView.EndUpdate();
            }
        }

        private void ClearStoragePasswordButton_Click(object sender, EventArgs e)
        {
            if (_selectedAccountInfos == null || _selectedAccountInfos.Count == 0) return;

            if (MessageBox.Show("Clear storage password for selected account(s)?", "Notice",
                MessageBoxButtons.YesNo, MessageBoxIcon.Asterisk) != DialogResult.Yes)
                return;

            for (int i = 0; i < _selectedAccountInfos.Count; i++)
            {
                AccountInfo account = _selectedAccountInfos[i];
                account.ClearStoragePassword();

                foreach (var character in account.Characters)
                {
                    if (character?.Player == null) continue;

                    character.Player.SetStorageUnlocked(false);
                    character.Player.ResetStorageUnlock();
                    character.Player.Enqueue(new ServerPackets.StoragePasswordResult
                    {
                        Result = 4,
                        Removing = true,
                        HasPassword = false,
                        LastSetTime = DateTime.MinValue
                    });
                }
            }

            MessageBox.Show("Storage password cleared.", "Notice", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
        }

        private void PasswordChangeCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            AccountInfoListView.BeginUpdate();
            for (int i = 0; i < _selectedAccountInfos.Count; i++)
            {
                _selectedAccountInfos[i].RequirePasswordChange = PasswordChangeCheckBox.CheckState == CheckState.Checked;
                Update(AccountInfoListView.SelectedItems[i], _selectedAccountInfos[i]);
            }
            AutoResize();
            AccountInfoListView.EndUpdate();
        }

        #region IPSearch
        private void CreationIPSearch_Click(object sender, EventArgs e)
        {
            string ipAddress = CreationIPTextBox.Text;

            string url = $"https://whatismyipaddress.com/ip/{ipAddress}";

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url)
                {
                    UseShellExecute = true
                });

            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error opening URL: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void LastIPSearch_Click(object sender, EventArgs e)
        {
            string ipAddress = LastIPTextBox.Text;

            string url = $"https://whatismyipaddress.com/ip/{ipAddress}";

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url)
                {
                    UseShellExecute = true
                });

            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error opening URL: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        #endregion

        private void Delaccbtn_Click(object sender, EventArgs e)
        {
            if (AccountInfoListView.SelectedItems.Count > 0)
            {
                // Ask for confirmation
                DialogResult result = MessageBox.Show("Are you sure you want to delete this account?", "Confirmation", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (result == DialogResult.Yes)
                {
                    // Get the selected account from the ListViewItem's Tag property
                    AccountInfo accInfo = (AccountInfo)AccountInfoListView.SelectedItems[0].Tag;

                    // Remove the selected account from AccountList
                    ListViewItem row = AccountInfoListView.SelectedItems[0];
                    MainLoop.Run(this, "删除账号", () =>
                    {
                        lock (Envir.AccountLock) SMain.Envir.AccountList.Remove(accInfo);
                    }, row.Remove);
                }
            }
            else
            {
                MessageBox.Show("Please select an account to remove.");
            }
        }
    }
}
