namespace Server
{
    public partial class AccountInfoForm
    {
        private void ArrangeAccountLayout()
        {
            SuspendLayout();
            AccountInfoPanel.SuspendLayout();
            Text = "账号管理";
            ClientSize = new Size(1130, 705);
            MinimumSize = new Size(930, 570);
            Padding = new Padding(10);
            StartPosition = FormStartPosition.CenterParent;

            components ??= new System.ComponentModel.Container();
            var unavailable = new ToolTip(components) { ShowAlways = true };
            var accountPage = new TabPage("账号信息") { Name = "AccountDetailsPage" };
            var accessPage = new TabPage("登录与封禁") { Name = "AccountAccessPage" };
            var charactersPage = new TabPage("角色") { Name = "AccountCharactersPage" };
            var details = new TabControl { Dock = DockStyle.Fill, Padding = new Point(12, 4) };
            details.TabPages.AddRange(new[] { accountPage, accessPage, charactersPage });

            M2OptionLayout.ArrangePage(accountPage,
                new[]
                {
                    M2OptionLayout.Group("账号资料",
                        ("账号", AccountIDTextBox), ("用户名称", UserNameTextBox),
                        ("生日", BirthDateTextBox), ("电子邮箱", EMailTextBox)),
                    M2OptionLayout.Group("密码与仓库",
                        (null, setPasswordButton), (null, PasswordChangeCheckBox), (null, ClearStoragePasswordButton))
                },
                new[]
                {
                    M2OptionLayout.Group("密保",
                        ("问题一", QuestionTextBox), ("答案一", AnswerTextBox))
                },
                new[]
                {
                    M2OptionLayout.Group("扩展资料",
                        ("身份证号", UnavailableAccountField(unavailable, "身份证号")),
                        ("电话", UnavailableAccountField(unavailable, "电话")),
                        ("移动电话", UnavailableAccountField(unavailable, "移动电话")),
                        ("备注一", UnavailableAccountField(unavailable, "备注一"))),
                    M2OptionLayout.Group("扩展资料（续）",
                        ("备注二", UnavailableAccountField(unavailable, "备注二")),
                        ("问题二", UnavailableAccountField(unavailable, "问题二")),
                        ("答案二", UnavailableAccountField(unavailable, "答案二")))
                });
            M2OptionLayout.ArrangePage(accessPage,
                new[]
                {
                    M2OptionLayout.Group("登录记录",
                        ("创建时间", CreationDateTextBox), ("创建 IP", AddressField(CreationIPTextBox, CreationIPSearch)),
                        ("最后登录", LastDateTextBox), ("最后登录 IP", AddressField(LastIPTextBox, LastIPSearch)))
                },
                new[]
                {
                    M2OptionLayout.Group("账号权限",
                        (null, AdminCheckBox), (null, Delaccbtn)),
                    M2OptionLayout.Group("封禁",
                        (null, BannedCheckBox), ("到期时间", ExpiryDateTextBox), ("封禁原因", BanReasonTextBox),
                        (null, AccountRow(DayBanButton, WeekBanButton, PermBanButton)))
                });

            CharactersListView.Dock = DockStyle.Fill;
            charactersPage.Controls.Add(CharactersListView);
            foreach (Control previous in AccountInfoPanel.Controls.Cast<Control>().ToArray())
                previous.Dispose();
            AccountInfoPanel.Dock = DockStyle.Fill;
            AccountInfoPanel.Controls.Add(details);

            var results = new GroupBox { Text = "查询结果", Dock = DockStyle.Fill, Padding = new Padding(8) };
            AccountInfoListView.Dock = DockStyle.Fill;
            results.Controls.Add(AccountInfoListView);
            var work = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            work.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
            work.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
            work.Controls.Add(results, 0, 0);
            work.Controls.Add(AccountInfoPanel, 1, 0);

            label1.Text = "账号";
            label15.Text = "角色";
            label16.Text = "IP";
            var search = AccountRow(label1, FilterTextBox, label15, FilterPlayerTextBox, label16, FilterIPTextBox,
                MatchFilterCheckBox, RefreshButton, CreateButton);
            search.Dock = DockStyle.Top;
            search.Padding = new Padding(8);
            var statistics = AccountRow(TotalServerGold, ServerGoldTextBox, TotalServerCredit, ServerCreditTextBox,
                WipeCharButton);
            statistics.Dock = DockStyle.Bottom;
            statistics.Padding = new Padding(8);

            Controls.Add(work);
            Controls.Add(search);
            Controls.Add(statistics);
            Controls.SetChildIndex(work, 0);
            AccountInfoPanel.ResumeLayout(true);
            ResumeLayout(true);
        }

        private static FlowLayoutPanel AccountRow(params Control[] controls)
        {
            var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            foreach (Control control in controls)
            {
                if (control is Button button)
                    button.AutoSize = true;
                control.Anchor = AnchorStyles.Left;
                row.Controls.Add(control);
            }
            return row;
        }

        private static Control AddressField(TextBox value, Button lookup)
        {
            var row = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 1 };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            value.Dock = DockStyle.Fill;
            lookup.AutoSize = true;
            row.Controls.Add(value, 0, 0);
            row.Controls.Add(lookup, 1, 0);
            return row;
        }

        private static Control UnavailableAccountField(ToolTip toolTip, string caption)
        {
            const string hint = "暂未实现";
            var host = new Panel { AccessibleName = caption, AccessibleDescription = hint, Height = 26 };
            host.Controls.Add(new TextBox { Text = hint, Dock = DockStyle.Fill, Enabled = false, TabStop = false });
            toolTip.SetToolTip(host, hint);
            return host;
        }
    }
}

