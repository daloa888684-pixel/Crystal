using Server.MirEnvir;
using System.Net;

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
            var classes = Settings.AllowedCreationClasses;
            _createWarrior.Checked = classes.Allows(MirClass.Warrior);
            _createWizard.Checked = classes.Allows(MirClass.Wizard);
            _createTaoist.Checked = classes.Allows(MirClass.Taoist);
            AllowAssassinCheckBox.Checked = classes.Allows(MirClass.Assassin);
            AllowArcherCheckBox.Checked = classes.Allows(MirClass.Archer);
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
            foreach (var box in new[] { IPAddressTextBox, PortTextBox, TimeOutTextBox, MaxUserTextBox, maxConnectionsPerIP, HTTPIPAddressTextBox,
                         HTTPTrustedIPAddressTextBox, Resolution_textbox, tbRestedPeriod, tbRestedBuffLength, tbRestedExpBonus, tbMaxRestedBonus })
                _shownTexts[box] = box.Text;
        }

        private readonly Dictionary<TextBox, string> _shownTexts = new();

        // 填错的格子要说清是哪一格，不能关了窗口像存好了一样。没动过的格子不拦。
        private void Need(TextBox box, string name, bool valid, string rule)
        {
            if (!valid && box.Text != _shownTexts[box]) throw new FormatException($"「{name}」{rule}");
        }

        private void NeedNumber(TextBox box, string name, int minimum, int maximum) =>
            Need(box, name, int.TryParse(box.Text, out int value) && value >= minimum && value <= maximum, $"请填 {minimum} 到 {maximum} 的整数。");

        private const int MaximumRate = 100000;
        private const int MaximumNoticeMinutes = 1440;
        private const int MaximumRestedMinutes = int.MaxValue / 60000;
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

            Need(IPAddressTextBox, "绑定地址", IPAddress.TryParse(IPAddressTextBox.Text, out _), "请填 IP 地址，例如 0.0.0.0。");
            NeedNumber(PortTextBox, "游戏端口", 1, ushort.MaxValue);
            NeedNumber(TimeOutTextBox, "超时（毫秒）", 1, ushort.MaxValue);
            NeedNumber(maxConnectionsPerIP, "每 IP 连接上限", 1, ushort.MaxValue);
            NeedNumber(MaxUserTextBox, "最大在线人数", 1, ushort.MaxValue);
            Need(HTTPIPAddressTextBox, "监听地址", tryParseHttp(), "请以 http:// 或 https:// 开头，以 / 结尾。");
            Need(HTTPTrustedIPAddressTextBox, "可信 IP 地址", tryParseTrustedHttp(), "请填 IP 地址，例如 127.0.0.1。");
            NeedNumber(Resolution_textbox, "最大分辨率", Settings.MinimumResolution, int.MaxValue);
            NeedNumber(tbRestedPeriod, "恢复周期（分钟）", 0, Settings.MaximumItemMinutes);
            NeedNumber(tbRestedBuffLength, "加成时长（分钟）", 0, MaximumRestedMinutes);
            NeedNumber(tbRestedExpBonus, "经验加成（%）", 0, int.MaxValue);
            NeedNumber(tbMaxRestedBonus, "累计时长上限倍数", 0, MaximumRestedMinutes);
            if (int.TryParse(tbRestedBuffLength.Text, out int restedLength) && int.TryParse(tbMaxRestedBonus.Text, out int restedTimes))
                Need(tbRestedBuffLength.Text != _shownTexts[tbRestedBuffLength] ? tbRestedBuffLength : tbMaxRestedBonus, "休息经验",
                    (long)restedLength * restedTimes <= MaximumRestedMinutes, $"加成时长乘累计倍数最多 {MaximumRestedMinutes} 分钟。");

            if (!_interfaceSet.TrySelection(out var skin)) throw new FormatException(InterfaceSetPicker.Error);
            Settings.InterfaceSkin = skin;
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
            var classes = CreationClasses.None;
            if (_createWarrior.Checked) classes |= CreationClasses.Warrior;
            if (_createWizard.Checked) classes |= CreationClasses.Wizard;
            if (_createTaoist.Checked) classes |= CreationClasses.Taoist;
            if (AllowAssassinCheckBox.Checked) classes |= CreationClasses.Assassin;
            if (AllowArcherCheckBox.Checked) classes |= CreationClasses.Archer;
            Settings.AllowedCreationClasses = classes;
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
            Settings.RestedPeriod = int.Parse(tbRestedPeriod.Text);
            Settings.RestedBuffLength = int.Parse(tbRestedBuffLength.Text);
            Settings.RestedExpBonus = int.Parse(tbRestedExpBonus.Text);
            Settings.RestedMaxBonus = int.Parse(tbMaxRestedBonus.Text);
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
            return Settings.ValidTrustedAddress(HTTPTrustedIPAddressTextBox.Text);
        }

        // 按保存才生效，点一下不改设置。
        private void StartHTTPCheckBox_CheckedChanged(object sender, EventArgs e)
        {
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
            string dropPath = Settings.DropPath;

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
                    // 爆率文件有 UTF-8 也有 GBK，存回去要保持原来的编码。
                    var lines = GomTextFiles.ReadLines(filePath, out string error) ?? throw new IOException(error);
                    bool modified = false;

                    for (int i = 0; i < lines.Count; i++)
                    {
                        string originalLine = lines[i].Trim();
                        if (string.IsNullOrWhiteSpace(originalLine)) continue;

                        bool isCommented = originalLine.StartsWith(";");
                        string workingLine = isCommented ? originalLine.Substring(1).TrimStart() : originalLine;

                        // 只动「1/100 物品名」这样的行，别把写着物品名的说明文字放开。
                        if (!System.Text.RegularExpressions.Regex.IsMatch(workingLine, @"^\d+/\d+\s")) continue;

                        string itemName = workingLine.Split()
                            .Select(part => part.Trim())
                            .FirstOrDefault(part => itemLookup.Contains(part));

                        if (string.IsNullOrEmpty(itemName)) continue;

                        foreach (ItemInfo item in itemLookup[itemName])
                        {
                            // 别的职业也能用的不动。
                            if (item.RequiredClass != targetClass) continue;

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
                        if (!GomTextFiles.WriteLines(filePath, lines, out error, atomic: true)) throw new IOException(error);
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
		}
	}
}
