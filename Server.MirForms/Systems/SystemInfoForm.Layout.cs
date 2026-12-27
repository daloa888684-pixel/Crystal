using Server.Database;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server
{
    public partial class SystemInfoForm
    {
        internal const int RecycleSettingsTab = 9;

        private void ArrangeRecycleSettings()
        {
            var options = RecycleSystem.ReadProtectionOptions();
            var strengthened = new CheckBox { AutoSize = true, Text = "允许回收已强化装备", Checked = options.Strengthened };
            var equipped = new CheckBox { AutoSize = true, Text = "允许手动回收身上装备", Checked = options.Equipped };
            var bagSlots = new CheckBox { AutoSize = true, Text = "允许手动回收专属格物品", Checked = options.BagSlots };
            var note = new Label { AutoSize = true, Text = "保存后重启服务端生效。自动回收只检查普通背包。" };
            var page = new TabPage("一键回收");
            tabControl1.TabPages.Add(page);
            M2OptionLayout.ArrangePage(page, new Control[]
            {
                M2OptionLayout.Group("物品保护", (null, strengthened), (null, equipped), (null, bagSlots), (null, note))
            });

            FormClosing += (_, e) =>
            {
                var selected = (strengthened.Checked, equipped.Checked, bagSlots.Checked);
                if (!e.Cancel && selected != options)
                    RecycleSystem.SaveProtectionOptions(selected.Item1, selected.Item2, selected.Item3);
            };
        }

        private void ArrangeM2Features()
        {
            SuspendLayout();
            Text = "功能设置";
            tabPage1.Text = "钓鱼";
            tabPage2.Text = "邮件";
            tabPage3.Text = "商店转卖";
            tabPage4.Text = "升级武器（精炼）";
            tabPage5.Text = "婚姻";
            tabPage6.Text = "师徒";
            tabPage7.Text = "宝石";
            tabPage8.Text = "刷怪计时";
            tabPage9.Text = "英雄";

            MailFreeWithStampCheckbox.Text = "使用邮票时免邮费";
            MailAutoSendItemsCheckbox.Text = "自动邮寄物品";
            MailAutoSendGoldCheckbox.Text = "自动邮寄金币";
            GoodsOnCheckBox.Text = "启用物品转卖";
            WeaponOnly_checkbox.Text = "仅允许精炼武器";
            LoverRecall_checkbox.Text = "允许通过婚戒召回伴侣";
            MenteeSkillBoost_checkbox.Text = "师徒同队时徒弟技能熟练度翻倍";
            GemStatCheckBox.Text = "宝石属性独立判定";

            FishingMobIndexComboBox.FormattingEnabled = true;
            FishingMobIndexComboBox.Format += (_, e) =>
            {
                if (e.ListItem is MonsterInfo monster)
                    e.Value = DatabaseEditorText.Monster(monster);
            };

            M2OptionLayout.ArrangePage(tabPage1,
                new Control[]
                {
                    M2OptionLayout.Group("钓鱼规则", ("每轮尝试次数", FishingAttemptsTextBox),
                        ("初始成功率（%）", FishingSuccessRateStartTextBox),
                        ("成功率倍率", FishingSuccessRateMultiplierTextBox), ("间隔（毫秒）", FishingDelayTextBox))
                },
                new Control[]
                {
                    M2OptionLayout.Group("钓鱼遇怪", ("刷出怪物", FishingMobIndexComboBox),
                        ("刷怪概率（%）", MonsterSpawnChanceTextBox))
                });
            M2OptionLayout.ArrangePage(tabPage2,
                new Control[]
                {
                    M2OptionLayout.Group("邮费与保险", (null, MailFreeWithStampCheckbox),
                        ("每千金币邮费", MailCostPer1kTextBox), ("物品保险费率（%）", MailInsurancePercentageTextBox)),
                    M2OptionLayout.Group("自动邮寄", (null, MailAutoSendItemsCheckbox), (null, MailAutoSendGoldCheckbox))
                });
            var buyPercent = new NumericUpDown { Minimum = 1, Maximum = 1000, Value = Settings.GoodsBuyPercent };
            // 卖出最高填到买入的两倍，再高就是买了马上卖也赚钱。
            var sellPercent = new NumericUpDown { Minimum = 1, Maximum = Settings.MaxSellPercent(Settings.GoodsBuyPercent),
                Value = Math.Min(Settings.GoodsSellPercent, Settings.MaxSellPercent(Settings.GoodsBuyPercent)) };
            buyPercent.ValueChanged += (_, _) =>
            {
                Settings.GoodsBuyPercent = (uint)buyPercent.Value;
                sellPercent.Maximum = Settings.MaxSellPercent(Settings.GoodsBuyPercent);
                GoodsChanged = true;
            };
            sellPercent.ValueChanged += (_, _) =>
            {
                Settings.GoodsSellPercent = (uint)sellPercent.Value;
                GoodsChanged = true;
            };
            M2OptionLayout.ArrangePage(tabPage3,
                new Control[]
                {
                    M2OptionLayout.Group("转卖", (null, GoodsOnCheckBox), ("最多保留商品数", GoodsMaxStoredTextBox)),
                    M2OptionLayout.Group("回购", ("回购时限（分钟）", GoodsBuyBackTimeTextBox),
                        ("最多保留回购物品数", GoodsBuyBackMaxStoredTextBox)),
                    M2OptionLayout.Group("NPC 金币价格（默认值待调）", ("玩家买入倍率（%）", buyPercent),
                        ("玩家卖出倍率（%）", sellPercent))
                });
            var baseUpgrade = WeaponUpgradeRules.Current;
            var maximum = UpgradeNumber("MaxPoints", baseUpgrade.MaxPoints, 65535);
            var days = UpgradeNumber("ExpireDays", baseUpgrade.ExpireDays, 3650);
            var attack = UpgradeRate("攻击力升级", "DC", baseUpgrade.DC, out var readAttack);
            var tao = UpgradeRate("道术升级", "SC", baseUpgrade.SC, out var readTao);
            var magic = UpgradeRate("魔法升级", "MC", baseUpgrade.MC, out var readMagic);
            var breakWeapon = new CheckBox { Name = "BreakWeapon", AutoSize = true, Text = "失败碎武器", Checked = Settings.RefineFailureBreakWeapon };
            var protectItem = new TextBox { Name = "ProtectionItem", Text = Settings.RefineProtectionItem };
            var protectCount = new NumericUpDown { Name = "ProtectionCount", Minimum = 1, Maximum = ushort.MaxValue, Value = Settings.RefineProtectionCount };
            // 只编辑表单草稿。不能让逐字录入的空名称、半个数字或未保存的碎武器开关影响在线试炼。
            var file = Path.Combine(Settings.ConfigPath, "RefineSystem.ini");
            var document = new M2FeatureIni(file, true);
            var numeric = new (TextBox Box, string Key, string Title, int Min, int Max)[]
            {
                (RefineTime_textbox, "Time", "精炼时间", 0, 1000),
                (RefineCost_textbox, "RefineCost", "费用系数", 0, 2000),
                (BaseChance_textbox, "BaseChance", "基础成功率", 0, 100),
                (NormalStat_textbox, "StatIncrease", "普通属性增量", 1, 255),
                (CritChance_textbox, "CritChance", "暴击概率", 0, 100),
                (CritMultiplier_textbox, "CritIncrease", "暴击增量倍率", 1, 255),
                (WepDimReturn_textbox, "WepStatReducedChance", "武器衰减系数", 0, 100),
                (ItemDimReturn_textbox, "ItemStatReducedChance", "其他装备衰减系数", 0, 100)
            };
            static bool Valid(TextBox box, int min, int max) =>
                int.TryParse(box.Text, out int value) && value >= min && value <= max;
            foreach (var field in numeric)
                field.Box.TextChanged += (_, _) => field.Box.BackColor = Valid(field.Box, field.Min, field.Max)
                    ? SystemColors.Window : Color.MistyRose;

            (WeaponUpgradeRules Rules, string[] Inputs) Draft() =>
                (new WeaponUpgradeRules((int)maximum.Value, (int)days.Value, readAttack(), readTao(), readMagic()),
                    numeric.Select(f => f.Box.Text).Concat([WeaponOnly_checkbox.Checked.ToString(), OreName_textbox.Text,
                        breakWeapon.Checked.ToString(), protectItem.Text, protectCount.Value.ToString()]).ToArray());
            var before = Draft();
            _saveUpgrade = () =>
            {
                var next = Draft();
                if (next.Rules == before.Rules && next.Inputs.SequenceEqual(before.Inputs)) return;
                if (baseUpgrade != WeaponUpgradeRules.Current)
                    throw new InvalidOperationException("武器升级设置已在其他窗口改变，请重新打开。");
                WeaponUpgradeRules.Validate(next.Rules);
                var edits = new List<(string, string, string)>();
                foreach (var (box, key, title, min, max) in numeric)
                {
                    if (!Valid(box, min, max)) throw new ArgumentException($"{title}须为 {min} 至 {max} 的整数。");
                    edits.Add(("Config", key, int.Parse(box.Text).ToString()));
                }

                string ore = OreName_textbox.Text.Trim(), protect = protectItem.Text.Trim();
                WeaponUpgradeRules.ValidateName(Envir, ore, "矿石");
                if (protect.Length > 0) WeaponUpgradeRules.ValidateName(Envir, protect, "保护物");
                edits.Add(("Config", "OnlyRefineWeapon", WeaponOnly_checkbox.Checked.ToString()));
                edits.Add(("Ore", "OreName", ore));
                edits.Add(("Config", "FailureBreakWeapon", breakWeapon.Checked.ToString()));
                edits.Add(("Config", "ProtectionItem", protect));
                edits.Add(("Config", "ProtectionCount", ((int)protectCount.Value).ToString()));
                edits.AddRange(next.Rules.Fields());
                document.Save(edits);
                Settings.LoadRefine();
                baseUpgrade = WeaponUpgradeRules.Current;
                before = next;
            };
            FormClosing += (_, e) =>
            {
                if (e.Cancel) return;
                try { _saveUpgrade(); }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
                {
                    tabControl1.SelectedTab = tabPage4;
                    e.Cancel = MessageBox.Show(this, error.Message + "\r\n要放弃本页修改并关闭吗？", "武器升级未保存",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes;
                }
            };

            M2OptionLayout.ArrangePage(tabPage4,
                new Control[]
                {
                    M2OptionLayout.Group("条件与费用（默认值待调）", (null, WeaponOnly_checkbox),
                        ("精炼时间（分钟）", RefineTime_textbox), ("所需矿石内部名", OreName_textbox), ("费用系数（需求×10）", RefineCost_textbox),
                        ("武器最高点数（0 不限）", maximum), ("取回过期天数（0 不限）", days)),
                    M2OptionLayout.Group("结果与属性（默认值待调）", ("基础成功率（%）", BaseChance_textbox),
                        ("普通属性增量", NormalStat_textbox), ("暴击概率（%）", CritChance_textbox),
                        ("暴击增量倍率", CritMultiplier_textbox), ("武器衰减系数", WepDimReturn_textbox),
                        ("其他装备衰减系数", ItemDimReturn_textbox)),
                    M2OptionLayout.Group("失败保护（默认值待调）", (null, breakWeapon),
                        ("保护物品名（留空停用）", protectItem), ("每次保护消耗数量", protectCount))
                }, new Control[] { attack, tao, magic });
            M2OptionLayout.ArrangePage(tabPage5,
                new Control[]
                {
                    M2OptionLayout.Group("结婚条件", ("最低等级", RequiredLevel_textbox),
                        ("结婚冷却（天）", MarriageCooldown_textbox)),
                    M2OptionLayout.Group("婚戒与收益", (null, LoverRecall_checkbox),
                        ("补发婚戒费用", ReplaceRingCost_textbox), ("同队经验加成（%）", LoverBonusEXP_textbox))
                });
            M2OptionLayout.ArrangePage(tabPage6,
                new Control[]
                {
                    M2OptionLayout.Group("师徒条件", ("师徒最低等级差", MentorLevelGap_textbox),
                        ("关系时长（天）", MentorLength_textbox)),
                    M2OptionLayout.Group("同队与结算收益", (null, MenteeSkillBoost_checkbox),
                        ("师父伤害加成（%）", MentorDamageBoost_textbox), ("徒弟经验加成（%）", MenteeExpBoost_textbox),
                        ("师父结算经验（%）", MenteeExpBank_textbox))
                });
            M2OptionLayout.ArrangePage(tabPage7,
                new Control[] { M2OptionLayout.Group("镶嵌规则", (null, GemStatCheckBox)) });

            ArrangeRespawnSettings();
            ArrangeHeroSettings();
            ArrangeRecycleSettings();

            var close = new Button { Text = "关闭并保存" };
            close.Click += (_, _) => Close();
            M2OptionLayout.AddFooter(this, tabControl1, close);
            M2OptionLayout.ArrangeWindow(this, tabControl1, new Size(830, 570), new Size(710, 440));
            ResumeLayout(true);
        }

        private Action _saveUpgrade;

        private static NumericUpDown UpgradeNumber(string key, int value, int max = 100) =>
            new() { Name = "Upgrade" + key, Minimum = 0, Maximum = max, Value = value };

        private static GroupBox UpgradeRate(string title, string key, WeaponUpgradeRules.Rate value,
            out Func<WeaponUpgradeRules.Rate> read)
        {
            var enabled = new CheckBox { Name = "Upgrade" + key + "Enabled", Text = "使用独立机率", AutoSize = true, Checked = value.Enabled };
            var chance = UpgradeNumber(key + "Success", value.Success);
            var two = UpgradeNumber(key + "Two", value.Two);
            var three = UpgradeNumber(key + "Three", value.Three);
            read = () => new WeaponUpgradeRules.Rate(enabled.Checked, (int)chance.Value, (int)two.Value, (int)three.Value);
            return M2OptionLayout.Group(title + "（默认值待调）", (null, enabled), ("成功机率（%）", chance),
                ("二点机率（%）", two), ("三点机率（%）", three));
        }

        private void ArrangeRespawnSettings()
        {
            btnSpawnTickAdd.Text = "新增规则";
            btnSpawnTickRemove.Text = "删除规则";
            label30.Text = "在线人数至少";
            label31.Text = "间隔倍数";
            pnlSpawnTickConfig.MinimumSize = new Size(260, 72);
            lbSpawnTickList.Format += (_, e) =>
            {
                if (e.ListItem is RespawnTickOption option)
                    e.Value = $"在线人数 ≥ {option.UserCount}";
            };

            toolTip1.SetToolTip(txtSpawnTickDefault, "无玩家或没有命中规则时使用的默认间隔，单位为分钟。");
            toolTip1.SetToolTip(txtSpawnTickSpeed, "1.0 使用默认间隔，0.9 表示间隔缩短至默认值的 90%。");
            toolTip1.SetToolTip(txtSpawnTickUsers, "达到此在线人数后适用选中的间隔倍数。");

            var actions = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            btnSpawnTickAdd.AutoSize = true;
            btnSpawnTickRemove.AutoSize = true;
            actions.Controls.Add(btnSpawnTickAdd);
            actions.Controls.Add(btnSpawnTickRemove);

            M2OptionLayout.ArrangePage(tabPage8,
                new Control[]
                {
                    M2OptionLayout.Group("在线人数规则", (null, lbSpawnTickList), (null, actions)),
                    M2OptionLayout.Group("计时设置", ("默认间隔（分钟）", txtSpawnTickDefault),
                        (null, pnlSpawnTickConfig))
                });
        }

        private void ArrangeHeroSettings()
        {
            AllowNewHero_checkBox.Text = "允许创建英雄";
            AllowWarriorHero_checkBox.Text = "战士";
            AllowWizardHero_checkBox.Text = "法师";
            AllowTaoistHero_checkBox.Text = "道士";
            AllowAssassinHero_checkBox.Text = "刺客";
            AllowArcherHero_checkBox.Text = "弓手";
            label36.Text = "@ADDHERO 添加英雄";
            label37.Text = "@DELETEHERO 删除所选英雄";
            label38.Text = "@REVIVEHERO 复活所选英雄";
            label39.Text = "@MANAGEHERO 打开英雄管理";
            label40.Text = "@SEALHERO 将当前英雄存入英雄封印道具";

            HeroSealItem_ComboBox.FormattingEnabled = true;
            HeroSealItem_ComboBox.Format += (_, e) =>
            {
                if (e.ListItem is ItemInfo item)
                    e.Value = DatabaseEditorText.Item(item);
            };

            M2OptionLayout.ArrangePage(tabPage9,
                new Control[]
                {
                    M2OptionLayout.Group("英雄职业", (null, AllowNewHero_checkBox), (null, AllowWarriorHero_checkBox),
                        (null, AllowWizardHero_checkBox), (null, AllowTaoistHero_checkBox),
                        (null, AllowAssassinHero_checkBox), (null, AllowArcherHero_checkBox)),
                    M2OptionLayout.Group("创建与封印", ("玩家最低等级", MinPlayerLevelHero_textBox),
                        ("英雄数量上限（0–9）", MaxPlayerHeroCount_textBox), ("最大封印次数", MaxHeroSealCount_textBox))
                },
                new Control[]
                {
                    M2OptionLayout.Group("英雄封印道具", ("封印道具", HeroSealItem_ComboBox))
                },
                new Control[]
                {
                    M2OptionLayout.Group("NPC 命令", (null, label36), (null, label37), (null, label38),
                        (null, label39), (null, label40))
                });
        }
    }
}
