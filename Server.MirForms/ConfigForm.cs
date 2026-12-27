using Server.MirEnvir;
using System.Net;
using System.Text.RegularExpressions;

namespace Server
{
    public partial class ConfigForm : Form
    {
        public enum SetupPage { Network, Permissions, Version, Maintenance }

        public ConfigForm() : this(Section.Basic) { }

        public ConfigForm(SetupPage page) : this(Section.Basic)
        {
            configTabs.SelectedTab = page switch
            {
                SetupPage.Network => tabPage2,
                SetupPage.Permissions => tabPage3,
                SetupPage.Version => tabPage1,
                SetupPage.Maintenance => configTabs.TabPages["MaintenanceSettingsPage"],
                _ => throw new ArgumentOutOfRangeException(nameof(page)),
            };
        }

        internal ConfigForm(Section section)
        {
            InitializeComponent();
            UiLocalizer.Apply(this);

            VPathTextBox.Text = Settings.VersionPath;
            VersionCheckBox.Checked = Settings.CheckVersion;
            RelogDelayTextBox.Text = Settings.RelogDelay.ToString();

            IPAddressTextBox.Text = Settings.IPAddress;
            PortTextBox.Text = Settings.Port.ToString();
            TimeOutTextBox.Text = Settings.TimeOut.ToString();
            MaxUserTextBox.Text = Settings.MaxUser.ToString();

            StartHTTPCheckBox.Checked = Settings.StartHTTPService;
            HTTPIPAddressTextBox.Text = Settings.HTTPIPAddress;
            HTTPTrustedIPAddressTextBox.Text = Settings.HTTPTrustedIPAddress;

            AccountCheckBox.Checked = Settings.AllowNewAccount;
            PasswordCheckBox.Checked = Settings.AllowChangePassword;
            LoginCheckBox.Checked = Settings.AllowLogin;
            NCharacterCheckBox.Checked = Settings.AllowNewCharacter;
            DCharacterCheckBox.Checked = Settings.AllowDeleteCharacter;
            StartGameCheckBox.Checked = Settings.AllowStartGame;
            AllowAssassinCheckBox.Checked = Settings.AllowCreateAssassin;
            AllowArcherCheckBox.Checked = Settings.AllowCreateArcher;
            WarehousePasswordCheckBox.Checked = Settings.RequireStoragePassword;
            Resolution_textbox.Text = Settings.AllowedResolution.ToString();
            ObserveCheckBox.Checked = Settings.AllowObserve;

            SafeZoneBorderCheckBox.Checked = Settings.SafeZoneBorder;
            SafeZoneHealingCheckBox.Checked = Settings.SafeZoneHealing;
            gameMasterEffect_CheckBox.Checked = Settings.GameMasterEffect;
            lineMessageTimeTextBox.Text = Settings.LineMessageTimer.ToString();

            SaveDelayTextBox.MaxLength = 10;
            SaveDelayTextBox.Text = Settings.SaveDelay.ToString();

            string version = Application.ProductVersion;
            int build = version.IndexOf('+');
            ServerVersionLabel.Text = build >= 0 && version.Length > build + 9 ? version[..(build + 9)] : version;
            DBVersionLabel.Text = MirEnvir.Envir.LoadVersion.ToString() + ((MirEnvir.Envir.LoadVersion < MirEnvir.Envir.Version) ? "（需要更新）" : "");
            maxConnectionsPerIP.Text = Settings.MaxIP.ToString();
            expRateInput.Maximum = dropRateInput.Maximum = MaximumRate;
            dropRateInput.Minimum = 0.01M;
            _shownExpRate = expRateInput.Value = ShownRate(Settings.ExpRate, expRateInput.Minimum);
            _shownDropRate = dropRateInput.Value = ShownRate(Settings.DropRate, dropRateInput.Minimum);
            tbRestedPeriod.Text = Settings.RestedPeriod.ToString();
            tbRestedBuffLength.Text = Settings.RestedBuffLength.ToString();
            tbRestedExpBonus.Text = Settings.RestedExpBonus.ToString();
            tbMaxRestedBonus.Text = Settings.RestedMaxBonus.ToString();
            _globalFastRun.Checked = Settings.GlobalFastRun;
            var panel = Settings.ClientDisplay;
            _showCombatPower.Checked = panel.ShowCombatPower;
            _extraEquipButtonX.Value = panel.ExtraButtonX;
            _extraEquipButtonY.Value = panel.ExtraButtonY;
            _inventoryLayout.Selected = panel.BagLayout;
            _playerInventoryLayout.Checked = panel.PlayerBagLayout;
            ArrangeM2Settings(section);
        }

        private const int MaximumRate = 100000;
        private const int MaximumNoticeMinutes = 1440;
        // 打开窗口时显示的数。没动过的格子不写回，免得把配置里手写的值悄悄改掉。
        private decimal _shownExpRate, _shownDropRate;

        private static decimal ShownRate(float value, decimal minimum) => float.IsFinite(value)
            ? Math.Round((decimal)Math.Clamp(value, (float)minimum, MaximumRate), 2) : 1M;

        private void SaveButton_Click(object sender, EventArgs e)
        {
            try
            {
                Settings.ApplySetup(Save);
                Settings.LoadVersion();
                Close();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or OverflowException)
            {
                MessageBox.Show(this, $"设置保存失败：{error.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public void Save()
        {
            if (!int.TryParse(SaveDelayTextBox.Text, out int minutes) || minutes < 1)
                throw new FormatException("存档间隔请填写至少 1 分钟的整数。");
            if (!int.TryParse(lineMessageTimeTextBox.Text, out int noticeMinutes) || noticeMinutes != Settings.LineMessageTimer &&
                noticeMinutes is < 0 or > MaximumNoticeMinutes)
                throw new FormatException($"公告滚动间隔请填写 0 到 {MaximumNoticeMinutes} 分钟的整数，0 是关掉。");
            if (!Settings.TryNormalizeM2HintBackground(_m2HintBackground.Text, out string hintBackground))
                throw new FormatException("弹出说明文本框颜色请填 #RRGGBB，或留空使用原色。");

            Settings.M2HintBackground = hintBackground;
            Settings.VersionPath = VPathTextBox.Text;
            Settings.CheckVersion = VersionCheckBox.Checked;

            IPAddress tempIP;
            if (IPAddress.TryParse(IPAddressTextBox.Text, out tempIP))
                Settings.IPAddress = tempIP.ToString();

            Settings.StartHTTPService = StartHTTPCheckBox.Checked;
            if (tryParseHttp())
                Settings.HTTPIPAddress = HTTPIPAddressTextBox.Text.ToString();

            if (tryParseTrustedHttp())
                Settings.HTTPTrustedIPAddress = HTTPTrustedIPAddressTextBox.Text.ToString();

            ushort tempshort;
            int tempint;

            if (ushort.TryParse(PortTextBox.Text, out tempshort))
                Settings.Port = tempshort;

            if (ushort.TryParse(TimeOutTextBox.Text, out tempshort))
                Settings.TimeOut = tempshort;

            if (ushort.TryParse(MaxUserTextBox.Text, out tempshort))
                Settings.MaxUser = tempshort;
            Settings.TestStartLevel = (ushort)_testStartLevel.Value;
            Settings.TestStartGold = (uint)_testStartGold.Value;
            Settings.TestMaxConnections = (ushort)_testMaxConnections.Value;

            if (ushort.TryParse(RelogDelayTextBox.Text, out tempshort))
                Settings.RelogDelay = tempshort;

            Settings.SaveDelay = minutes;

            Settings.AllowNewAccount = AccountCheckBox.Checked;
            Settings.AllowChangePassword = PasswordCheckBox.Checked;
            Settings.AllowLogin = LoginCheckBox.Checked;
            Settings.AllowNewCharacter = NCharacterCheckBox.Checked;
            Settings.AllowDeleteCharacter = DCharacterCheckBox.Checked;
            Settings.AllowStartGame = StartGameCheckBox.Checked;
            Settings.AllowCreateAssassin = AllowAssassinCheckBox.Checked;
            Settings.AllowCreateArcher = AllowArcherCheckBox.Checked;
            Settings.RequireStoragePassword = WarehousePasswordCheckBox.Checked;
            Settings.AllowObserve = ObserveCheckBox.Checked;

            if (int.TryParse(Resolution_textbox.Text, out tempint))
                Settings.AllowedResolution = tempint;

            Settings.SafeZoneBorder = SafeZoneBorderCheckBox.Checked;
            Settings.SafeZoneHealing = SafeZoneHealingCheckBox.Checked;
            Settings.GlobalFastRun = _globalFastRun.Checked;
            Settings.ClientDisplay = Settings.ClientDisplay.WithBagLayout(_inventoryLayout.Selected) with
            {
                ShowCombatPower = _showCombatPower.Checked,
                ExtraButtonX = (int)_extraEquipButtonX.Value,
                ExtraButtonY = (int)_extraEquipButtonY.Value,
                PlayerBagLayout = _playerInventoryLayout.Checked
            };
            Settings.GameMasterEffect = gameMasterEffect_CheckBox.Checked;
            Settings.LineMessageTimer = noticeMinutes;
            if (ushort.TryParse(maxConnectionsPerIP.Text, out tempshort))
                Settings.MaxIP = tempshort;
            if (expRateInput.Value != _shownExpRate) Settings.ExpRate = (float)expRateInput.Value;
            if (dropRateInput.Value != _shownDropRate) Settings.DropRate = (float)dropRateInput.Value;
            Settings.RestedPeriod = Convert.ToInt32(tbRestedPeriod.Text);
            Settings.RestedBuffLength = Convert.ToInt32(tbRestedBuffLength.Text);
            Settings.RestedExpBonus = Convert.ToInt32(tbRestedExpBonus.Text);
            Settings.RestedMaxBonus = Convert.ToInt32(tbMaxRestedBonus.Text);
        }

        private void IPAddressCheck(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            IPAddress temp;

            ActiveControl.BackColor = !IPAddress.TryParse(ActiveControl.Text, out temp) ? Color.Red : SystemColors.Window;
        }

        private void CheckUShort(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            bool valid = sender == SaveDelayTextBox
                ? int.TryParse(ActiveControl.Text, out int minutes) && minutes >= 1
                : ushort.TryParse(ActiveControl.Text, out _);
            ActiveControl.BackColor = valid ? SystemColors.Window : Color.Red;
        }

        private void VPathBrowseButton_Click(object sender, EventArgs e)
        {
            if (VPathDialog.ShowDialog() == DialogResult.OK)
            {
                VPathTextBox.Text = string.Join(",", VPathDialog.FileNames);
            }
        }

        private void Resolution_textbox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;

            int temp;

            ActiveControl.BackColor = !int.TryParse(ActiveControl.Text, out temp) ? Color.Red : SystemColors.Window;

        }

        private void tabPage3_Click(object sender, EventArgs e)
        {

        }

        private void SafeZoneBorderCheckBox_CheckedChanged(object sender, EventArgs e)
        {

        }

        private void SafeZoneHealingCheckBox_CheckedChanged(object sender, EventArgs e)
        {

        }

        private void HTTPIPAddressTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;
            ActiveControl.BackColor = !tryParseHttp() ? Color.Red : SystemColors.Window;
        }


        private void HTTPTrustedIPAddressTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ActiveControl != sender) return;
            ActiveControl.BackColor = !tryParseTrustedHttp() ? Color.Red : SystemColors.Window;
        }

        bool tryParseHttp()
        {
            if ((HTTPIPAddressTextBox.Text.StartsWith("http://") || HTTPIPAddressTextBox.Text.StartsWith("https://")) && HTTPIPAddressTextBox.Text.EndsWith("/"))
            {
                return true;
            }
            return false;
        }

        bool tryParseTrustedHttp()
        {
            string pattern = @"[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}";
            return Regex.IsMatch(HTTPTrustedIPAddressTextBox.Text, pattern);
        }

        private void StartHTTPCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            Settings.StartHTTPService = StartHTTPCheckBox.Checked;
        }

        private void expRateInput_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (e.KeyChar == ',')
                e.Handled = true;
        }

        private void dropRateInput_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (e.KeyChar == ',')
                e.Handled = true;
        }

        private void expRateInput_ValueChanged(object sender, EventArgs e)
        {
            expRateInput.Value = Math.Round(expRateInput.Value, 2);
        }

        private void dropRateInput_ValueChanged(object sender, EventArgs e)
        {
            dropRateInput.Value = Math.Round(dropRateInput.Value, 2);
        }

        private void tbRestedPeriod_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                e.Handled = true;
        }

        private void tbRestedBuffLength_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                e.Handled = true;
        }

        private void tbRestedExpBonus_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                e.Handled = true;
        }

        private void tbMaxRestedBonus_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                e.Handled = true;
        }

        #region Drop Adjuster
        private Envir Envir => SMain.EditEnvir;
        private void ProcessFiles(RequiredClass targetClass, bool comment)
        {
            string dropPath = Path.Combine(Application.StartupPath, "Envir", "Drops");

            if (!Directory.Exists(dropPath))
            {
                MessageBox.Show("找不到爆率目录。");
                return;
            }

            try
            {
                var itemLookup = Envir.ItemInfoList.ToLookup(
                    i => i.Name.Trim(),
                    StringComparer.OrdinalIgnoreCase
                );

                int totalModified = 0;

                foreach (string filePath in Directory.GetFiles(dropPath, "*.txt", SearchOption.AllDirectories))
                {
                    var lines = File.ReadAllLines(filePath);
                    bool modified = false;

                    for (int i = 0; i < lines.Length; i++)
                    {
                        string originalLine = lines[i].Trim();
                        if (string.IsNullOrWhiteSpace(originalLine)) continue;

                        bool isCommented = originalLine.StartsWith(";");
                        string workingLine = isCommented ? originalLine.Substring(1).TrimStart() : originalLine;

                        string itemName = workingLine.Split()
                            .Select(part => part.Trim())
                            .FirstOrDefault(part => itemLookup.Contains(part));

                        if (string.IsNullOrEmpty(itemName)) continue;

                        foreach (ItemInfo item in itemLookup[itemName])
                        {
                            if (item.RequiredClass == RequiredClass.None) continue;
                            if (!item.RequiredClass.HasFlag(targetClass)) continue;

                            if (comment && !isCommented)
                            {
                                lines[i] = ";" + lines[i];
                                modified = true;
                                totalModified++;
                            }
                            else if (!comment && isCommented)
                            {
                                lines[i] = workingLine;
                                modified = true;
                                totalModified++;
                            }
                            break;
                        }
                    }

                    if (modified)
                    {
                        File.WriteAllLines(filePath, lines);
                    }
                }

                MessageBox.Show($"处理完成，已修改 {totalModified} 条记录。");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"处理爆率失败：{ex.Message}");
            }
        }
        private void RemoveSinDrops_Click(object sender, EventArgs e)
        {
            ProcessFiles(RequiredClass.Assassin, true);
        }

        private void ReaddSinDrops_Click(object sender, EventArgs e)
        {
            ProcessFiles(RequiredClass.Assassin, false);
        }

        private void RemoveArcDrops_Click(object sender, EventArgs e)
        {
            ProcessFiles(RequiredClass.Archer, true);
        }

        private void ReaddArcDrops_Click(object sender, EventArgs e)
        {
            ProcessFiles(RequiredClass.Archer, false);
        }
		#endregion

		private void VersionCheckBox_CheckedChanged(object sender, EventArgs e)
		{
			Settings.CheckVersion = VersionCheckBox.Checked;
		}
	}
}
