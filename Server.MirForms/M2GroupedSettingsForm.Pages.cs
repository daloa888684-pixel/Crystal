using Server.MirEnvir;
using System.Globalization;

namespace Server
{
    internal sealed partial class M2GroupedSettingsForm
    {
        private const string Restart = "重启 M2 生效。";
        private const string Reload = "运行中保存后重读，停服时保存则在下一次开服时加载。";

        private void AddGamePages()
        {
            AddRatePage();
            AddEquipmentSetsPage();
            IniPage("个人摊位", PersonalStallRules.Filename, Restart,
                ("金币结算（默认值待调）", new[]
                {
                    Number("卖家成交手续费率（%）", "Gold", "SellerCommissionPercent", PersonalStallRules.DefaultCommission, 0, 100),
                    Number("每账号最多挂单", "Stall", "MaximumListings", PersonalStallRules.DefaultMaximumListings, 1, 200),
                }));
            IniPage("PK 控制", "PKRules.ini", Reload,
                ("人物等级与经验联动（默认值待调）", new[]
                {
                    Flag("杀人增加等级", "LevelChange", "GainLevel", false),
                    Number("增加等级数", "LevelChange", "GainLevels", 0, 0, 500),
                    Flag("被杀减少等级", "LevelChange", "LoseLevel", false),
                    Number("减少等级数", "LevelChange", "LoseLevels", 0, 0, 500),
                    Flag("杀人增加经验", "LevelChange", "GainExperience", false),
                    Number("增加经验数", "LevelChange", "GainExp", 0, 0, int.MaxValue),
                    Flag("被杀减少经验", "LevelChange", "LoseExperience", false),
                    Number("减少经验数", "LevelChange", "LoseExp", 0, 0, int.MaxValue),
                }),
                ("等级保护（默认值待调）", new[]
                {
                    Number("PK 等级（双方最低）", "LevelProtection", "MinimumLevel", 0, 0, 500),
                    Flag("普通 PK 保护", "LevelProtection", "ProtectNormal", false),
                    Number("PK 保护等级（含）", "LevelProtection", "NormalLevel", 0, 0, 500),
                    Number("红名 PK 保护等级（含）", "LevelProtection", "RedLevel", 0, 0, 500),
                    Flag("红名保护等级差规则", "LevelProtection", "LimitRedGap", false),
                    Number("攻方最多高出红名几级", "LevelProtection", "RedGap", 0, 0, 500),
                }),
                ("PK 点数", new[]
                {
                    Number("击杀增加点数", "PK", "KillAddPoints", 100, 0, 1000000),
                    Number("黄名阈值", "PK", "YellowThreshold", 100, 0, int.MaxValue),
                    Number("红名阈值", "PK", "RedThreshold", 200, 1, int.MaxValue),
                    Number("衰减间隔（秒，0 沿用旧值）", "PK", "DecayIntervalSeconds", 0, 0, 86400),
                    Number("每次减少点数", "PK", "DecayAmount", 1, 0, 1000000),
                    Number("狱中每次减少（0 沿用）", "PK", "JailDecayAmount", 0, 0, 1000000),
                    Number("褐名持续（秒）", "PK", "BrownSeconds", 60, 0, 86400),
                    Number("武器诅咒几率分母", "PK", "WeaponCurseRate", 4, 0, 1000000),
                }),
                ("红名活动", new[]
                {
                    Choose("安全区规则", "Restrict", "RedSafeZone", "0", ("允许", "0"), ("送监狱", "1")),
                    Flag("红名可以交易", "Restrict", "RedCanTrade", true),
                    Flag("红名可使用 NPC", "Restrict", "RedCanUseNPC", true),
                    Flag("红名可进入副本", "Restrict", "RedCanEnterDungeon", false),
                    Flag("允许使用监狱地图里的 NPC", "Restrict", "RedNPCOnJailMap", true),
                }));

            bool oldGold = uint.TryParse(IniDocument("PKRules.ini").Read("DeathProtection", "ExtraGold", "0"),
                NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && amount > 0;
            IniPage("人物死亡与坐标", "PKRules.ini", Reload,
                ("死亡掉物品规则（默认值待调）", new[]
                {
                    Flag("保护背包物品", "DeathProtection", "ProtectBag", false),
                    Flag("死亡掉金币", "DeathProtection", "DropGold", oldGold),
                    Number("死亡最多掉落（堆，0 不限）", "DeathProtection", "MaxDropStacks", 0, 0, 1000),
                    Flag("开启单独装备机率掉落", "DeathSlots", "Enabled", false),
                    Number("红名倍率（除以 10）", "DeathSlots", "RedMultiplier", 10, 0, 1000)
                }),
                ("按装备位置控制爆率（%，留空沿用，默认值待调）", PKRules.SlotFields.Take(9)
                    .Select(slot => TextValue(slot.Caption, "DeathSlots", slot.Key, "", ValidDeathPercent)).ToArray()),
                ("按装备位置控制爆率（续，默认值待调）", PKRules.SlotFields.Skip(9)
                    .Select(slot => TextValue(slot.Caption, "DeathSlots", slot.Key, "", ValidDeathPercent)).ToArray()),
                ("红名死亡掉落", new[]
                {
                    Number("装备掉落几率分母", "RedDeathDrop", "EquipDropRate", 10, 0, 1000000),
                    Number("背包掉落几率分母", "RedDeathDrop", "BagDropRate", 1, 0, 1000000),
                    Flag("被玩家击杀时掉装备", "RedDeathDrop", "EquipDropWhenKilledByPlayer", false),
                    Flag("安全区死亡也按红名规则掉落", "RedDeathDrop", "DropInSafeZone", true),
                }),
                ("死亡投保和金币（默认值待调）", new[]
                {
                    TextValue("保险物品名（留空停用）", "DeathProtection", "InsuranceItem"),
                    Number("每次死亡保护上限", "DeathProtection", "InsuranceLimit", 1, 0, 1),
                    TextValue("额外掉落金币", "DeathProtection", "ExtraGold", "0", value =>
                        uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _)),
                }),
                ("监狱坐标", new[]
                {
                    TextValue("地图文件名（空沿用旧设置）", "Jail", "Map"),
                    Number("X（-1 沿用旧设置）", "Jail", "X", -1, -1, 100000),
                    Number("Y（-1 沿用旧设置）", "Jail", "Y", -1, -1, 100000),
                    Flag("红名复活送监狱", "Jail", "ReviveToJail", true),
                    Flag("转为红名时送监狱", "Jail", "JailOnTurnRed", false),
                    Flag("红名登录时送监狱", "Jail", "JailOnLogin", false),
                }));

            AddCastlePage();
            AddTimeAndFeePage();
            IniPage("脚本环境", "ScriptLang.ini", Restart,
                ("脚本时间", new[] { TextValue("UTC 偏移小时（默认 8，Local 用系统时区）", "Time", "UtcOffset",
                    ScriptLang.DefaultUtcOffset.ToString(CultureInfo.InvariantCulture),
                    isValid: value => value.Trim().Length == 0 || value.Trim().Equals("Local", StringComparison.OrdinalIgnoreCase) ||
                        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double offset) && offset >= -14 && offset <= 14) }),
                ("脚本限制", new[]
                {
                    Number("变量排序最多名次", "Rank", "MaxRank", 100, 1, 1000),
                    Number("单行权重选项上限", "Random", "MaxWeightItems", 100, 2, 1000),
                }));
            AddFeatureFilesPage();
            AddGameReferencePages();
        }

        private void AddEquipmentSetsPage()
        {
            var groups = new List<(string Group, Field[] Fields)>
            {
                ("套装和祈祷（默认值待调）", new[]
                {
                    Flag("相同属性取最高套装加成", "General", "HighestBonusOnly", true),
                    Number("祈祷生效秒数（0 为穿戴期间生效）", "General", "PrayerSeconds",
                        EquipmentSetRules.DefaultPrayerSeconds, 0, EquipmentSetRules.MaxPrayerSeconds),
                }),
            };
            groups.Add(("ET 旧版触发别名", Enumerable.Range(0, 3).Select(index =>
                TextValue($"GroupItem{index} 套装内部名", "ET", $"GroupItem{index}", "None", input =>
                    Enum.TryParse(input, true, out ItemSet set) &&
                    (set == ItemSet.None || EquipmentSetRules.SupportedSets.Contains(set)))).ToArray()));
            foreach (var sets in EquipmentSetRules.SupportedSets.Chunk(6))
            {
                groups.Add(("生效件数及 ET 编号", sets.SelectMany(set => new[]
                {
                    Number(Database.DatabaseEditorText.EnumName(set) + " 件数（0 沿用原组合）", "Thresholds", set.ToString(),
                        0, 0, ExtraEquipTable.TotalSlots),
                    Number(Database.DatabaseEditorText.EnumName(set) + " 编号（-1 沿用内部编号）", "TriggerIds", set.ToString(),
                        -1, -1, byte.MaxValue)
                }).ToArray()));
            }
            IniPage("装备套装", "EquipmentSets.ini", Restart, groups.ToArray());
        }

        private void AddFeatureFilesPage()
        {
            var page = Page("专项功能", "打开对应原配置，可维护多条规则、编号和动态分组。");
            Button Config(string title, string filename)
            {
                var button = Open(title, () => new M2FeatureFileForm(filename));
                button.Enabled = File.Exists(Path.Combine(Settings.ConfigPath, filename));
                return button;
            }

            M2OptionLayout.ArrangePage(page, new Control[]
            {
                M2OptionLayout.Group("怪物与副本",
                    (null, Open("BOSS 刷新与公告", () => new M2GroupedSettingsForm(Section.Boss))),
                    (null, Open("副本规则", () => new M2GroupedSettingsForm(Section.Dungeons)))),
                M2OptionLayout.Group("人物与装备",
                    (null, Config("战斗力权重", "CombatPower.ini")),
                    (null, Config("物品附加属性框", "ItemBox.ini")),
                    (null, Config("背包专属栏", "BagSlots.ini")),
                    (null, Config("扩展装备槽", "ExtraEquip.ini"))),
            }, new Control[]
            {
                M2OptionLayout.Group("脚本和自定义规则",
                    (null, Config("自定义状态", "CustomBuffs.ini")),
                    (null, Config("脚本变量", "ScriptVars.ini")),
                    (null, Config("脚本触发", "GomTriggers.ini"))),
                M2OptionLayout.Group("逐级表与费用",
                    (null, Config("角色经验表", "ExpList.ini")),
                    (null, Config("英雄经验表", "HeroExpList.ini")),
                    (null, Config("行会规则与费用", "GuildSettings.ini"))),
            });
        }

        private void AddRatePage()
        {
            IniPage("升级经验与倍率", "LevelLimits.ini", Restart, new Control[]
            {
                M2OptionLayout.Group("全局倍率与休息经验",
                    (null, Open("打开经验和爆率参数", () => new ConfigForm(ConfigForm.Section.Game)))),
                M2OptionLayout.Group("公告、职业爆率和免助跑",
                    (null, Open("打开游戏功能参数", () => new ConfigForm(ConfigForm.Section.Features)))),
            },
                ("杀怪经验（默认值待调）", new[]
                {
                    Flag("高等级杀怪经验保持不变", "Control", "FullSolo", false),
                    Flag("高等级组队经验保持不变", "Control", "FullGroup", false)
                }),
                ("最高等级限制（默认值待调）", new[]
                {
                    Number("最高等级（0 沿用经验表）", "Control", "HighLevel", 0, 0, 500),
                    Number("封顶后每次杀怪经验", "Control", "HighLevelGetExp", 1, 0, int.MaxValue),
                    Flag("限制 ChangeExp", "Control", "LimitChangeExp", false)
                }),
                ("连续升级控制（默认值待调）", new[]
                {
                    Number("一次最多升级（0 不限）", "Control", "LevelsPerAward", 0, 0, 500)
                }));            IniPage("个人与地图倍率", "GomAdminRates.ini", Reload,
                ("倍率", new[]
                {
                    Flag("启用个人和地图倍率", "GomAdminRates", "Enabled", true),
                    Flag("下线后仍按真实时间扣除", "GomAdminRates", "OfflineTick", false),
                    Number("倍率上限（100 表示 1 倍）", "GomAdminRates", "MaxRate", 10000, 100, 1000000),
                    Flag("英雄沿用主人个人经验倍率", "GomAdminRates", "HeroFollowOwnerExp", true),
                    Flag("组队经验各用自身倍率", "GomAdminRates", "GroupUseOwnRate", true),
                    Flag("爆率同时影响金币", "GomAdminRates", "BurstAffectGold", false),
                }));
        }

        private void AddTimeAndFeePage()
        {
            var saveDelay = Spin("SaveDelay", Settings.SaveDelay, 1, int.MaxValue);
            var itemDelay = Spin("ItemTimeOut", Settings.ItemTimeOut, 1, Settings.MaximumItemMinutes);
            var deathDelay = Spin("PlayerDiedItemTimeOut", Settings.PlayerDiedItemTimeOut, 1, Settings.MaximumItemMinutes);
            var npcFee = Spin("TeleportToNPCCost", Settings.TeleportToNPCCost, 0, int.MaxValue);
            var normalRepair = new CheckBox { Name = "NormalRepairLosesDurability", Text = "普通修理扣最大持久", AutoSize = true,
                Checked = Settings.NormalRepairLosesDurability };
            var specialRepair = Spin("SpecialRepairPriceMultiplier", Settings.SpecialRepairPriceMultiplier, 1,
                ServerPackets.NPCSRepair.MaximumMultiplier);
            var tab = Page("时间与费用", "Setup.ini · 新的存档周期、掉落和传送使用已保存的值。", () => Settings.ApplySetup(() =>
            {
                Settings.SaveDelay = (int)saveDelay.Value;
                Settings.ItemTimeOut = (int)itemDelay.Value;
                Settings.PlayerDiedItemTimeOut = (int)deathDelay.Value;
                Settings.TeleportToNPCCost = (int)npcFee.Value;
                Settings.NormalRepairLosesDurability = normalRepair.Checked;
                Settings.SpecialRepairPriceMultiplier = (int)specialRepair.Value;
            }));
            M2OptionLayout.ArrangePage(tab, new Control[]
            {
                M2OptionLayout.Group("时间控制",
                    ("存档间隔（分钟）", saveDelay),
                    ("普通掉落留地（分钟）", itemDelay),
                    ("人物死亡掉落留地（分钟）", deathDelay)),
                M2OptionLayout.Group("价格费用", ("传送到 NPC（金币）", npcFee)),
            }, new Control[]
            {
                UnavailableGroup("其他时间控制", "攻城结束提示时间", "禁止占领时长", "人物退出释放时长"),
                M2OptionLayout.Group("修理物品", (null, normalRepair), ("特殊修理价格倍数", specialRepair)),
            });
        }

        private void AddClientPages()
        {
            AddClientDisplayPage();

            IniPage("内挂控制", "AutoPlay.ini", Restart,
                ("内挂权限", new[]
                {
                    Flag("允许使用内挂", "General", "Enabled", true),
                    Flag("允许自动打怪", "General", "AllowAttack", true),
                    Number("挂机最大半径（格）", "General", "MaxRadius", 15, 0, Globals.DataRange * 2),
                }),
                ("地图限制", new[]
                {
                    TextValue("禁挂地图（逗号分隔）", "Maps", "DisabledMaps"),
                    TextValue("进入禁挂地图提示", "Maps", "DisabledMessage", "本地图禁止挂机"),
                }),
                ("服务端校验", new[]
                {
                    Flag("校验挂机状态和自动用药", "Enforce", "ServerCheck", true),
                    Number("允许的额外走位（格）", "Enforce", "RadiusSlack", 3, 0, 10),
                    Flag("记录违规日志", "Enforce", "LogViolations", true),
                    Flag("检测禁挂、禁药地图的异常行为", "Enforce", "SuspectCheck", true),
                    Number("持续攻击判定（分钟）", "Enforce", "SuspectMinutes", 30, 1, 1440),
                    Number("计时重置间隔（秒）", "Enforce", "SuspectGapSeconds", 60, 5, 3600),
                    Choose("异常处理", "Enforce", "SuspectAction", "0", ("记录日志", "0"), ("记录并拦截", "1")),
                    Number("拦截时长（秒）", "Enforce", "SuspectBlockSeconds", 60, 5, 3600),
                }),
                ("内挂界面（默认值待调）", new[]
                {
                    Flag("允许呼出内挂界面（脚本）", "Panel", "AllowWindow", false),
                    Flag("禁止修改客户端内挂", "Panel", "LockSettings", false),
                    Choose("默认内挂样式", "Panel", "ClassicStyle", "0", ("默认内挂", "0"), ("仿及时雨内挂", "1")),
                }),
                ("动作时间（毫秒，默认值待调）", new[]
                {
                    Number("移动动作", "Panel", "MoveMs", 0, 0, ServerPackets.AutoPlayPanelOptions.MaxMs),
                    Number("攻击动作", "Panel", "AttackMs", 0, 0, ServerPackets.AutoPlayPanelOptions.MaxMs),
                    Number("魔法动作", "Panel", "MagicMs", 0, 0, ServerPackets.AutoPlayPanelOptions.MaxMs),
                }),
                ("额外显示与操作（默认值待调）", new[]
                {
                    Flag("Tab 获取角色名称", "Panel", "TabName", false),
                    Flag("顶部绿字样式", "Panel", "TopGreen", false),
                    Flag("仿盛大免 Shift", "Panel", "NoShift", false),
                }));

            AddExtraEquipmentPage();

            IniPage("内挂药品设置", "AutoPlay.ini", Restart,
                ("全服药品列表（默认值待调）", new[]
                {
                    TextValue("预设药品名称（按顺序优先、逗号分隔）", "Potion", "PresetNames", isValid: AutoPotionSelection.IsValidList),
                }),
                ("自动喝药与保护", new[]
                {
                    Flag("允许自动用药和低血保护", "General", "AllowPotion", true),
                    TextValue("禁药地图（逗号分隔）", "Maps", "NoPotionMaps"),
                }),
                ("禁药地图判定", new[]
                {
                    Number("连续异常用药次数", "Enforce", "SuspectPotionCount", 8, 3, 50),
                    Number("计算异常的最大血量差（%）", "Enforce", "SuspectPotionSpread", 3, 0, 20),
                }));

            AddWeatherPage();

            IniPage("内挂控制二", "PickupSystem.ini", Restart, PickupDisplayReferences(),
                ("保护与伤害显示（默认值待调）", new[]
                {
                    Flag("怪物受击数字显血", "Panel", "ShowMonsterHp", false),
                    Flag("人物受击数字显血", "Panel", "ShowPlayerHp", false),
                    Flag("关闭自动卷轴保护", "Panel", "DisableScroll", false),
                    Flag("关闭小退保护", "Panel", "DisableLogout", false),
                }),
                ("人物 · 获得物品（默认值待调）", new[]
                {
                    Flag("显示获得物品浮字", "NoticeItem", "Enabled", false),
                    Number("文字颜色", "NoticeItem", "Foreground", 250, 0, 255),
                    Number("背景颜色", "NoticeItem", "Background", 26, 0, 255),
                    Number("X 坐标", "NoticeItem", "X", 850, 0, 4096),
                    Number("Y 坐标", "NoticeItem", "Y", 400, 0, 4096),
                    Flag("X 从右侧起算", "NoticeItem", "FromRight", false),
                }),
                ("人物 · 获得经验（默认值待调）", new[]
                {
                    Flag("显示获得经验浮字", "NoticeExperience", "Enabled", false),
                    Number("文字颜色", "NoticeExperience", "Foreground", 252, 0, 255),
                    Number("背景颜色", "NoticeExperience", "Background", 155, 0, 255),
                    Number("X 坐标", "NoticeExperience", "X", 30, 0, 4096),
                    Number("Y 坐标", "NoticeExperience", "Y", 300, 0, 4096),
                    Flag("X 从右侧起算", "NoticeExperience", "FromRight", false),
                }),
                ("人物 · 升级（默认值待调）", new[]
                {
                    Flag("显示升级浮字", "NoticeLevel", "Enabled", false),
                    Number("文字颜色", "NoticeLevel", "Foreground", 2, 0, 255),
                    Number("背景颜色", "NoticeLevel", "Background", 26, 0, 255),
                    Number("X 坐标", "NoticeLevel", "X", 30, 0, 4096),
                    Number("Y 坐标", "NoticeLevel", "Y", 200, 0, 4096),
                    Flag("X 从右侧起算", "NoticeLevel", "FromRight", false),
                }),
                ("属性框显示选项（默认值待调）", new[]
                {
                    Flag("暴击几率", "Panel", "Element0", false),
                    Flag("攻击伤害", "Panel", "Element1", false),
                    Flag("物理减伤", "Panel", "Element2", false),
                    Flag("魔法减伤", "Panel", "Element3", false),
                    Flag("忽视防御", "Panel", "Element4", false),
                    Flag("所有伤害反弹", "Panel", "Element5", false),
                    Flag("增加目标爆率", "Panel", "Element6", false),
                    Flag("人物体力", "Panel", "Element7", false),
                    Flag("人物魔力", "Panel", "Element8", false),
                }),
                ("包裹与提示（默认值待调）", new[]
                {
                    Flag("在游戏界面显示元宝余额", "Display", "ShowCreditOverlay", false),
                    Number("元宝信息 X", "Display", "CreditOverlayX", ServerPackets.ClientDisplayOptions.DefaultCreditOverlayX,
                        0, ServerPackets.ClientDisplayOptions.MaximumOverlayCoordinate),
                    Number("元宝信息 Y", "Display", "CreditOverlayY", ServerPackets.ClientDisplayOptions.DefaultCreditOverlayY,
                        0, ServerPackets.ClientDisplayOptions.MaximumOverlayCoordinate),
                    Flag("经验信息显示在聊天框", "Display", "ExperienceInChat", false),
                    Flag("锁定客户端音量控制", "Display", "LockVolumeControls", false),
                }),
                ("地图操作", new[]
                {
                    Flag("小地图自动寻路开关", "Map", "AllowMiniMapPath", true),
                }),
                ("拾取范围", new[]
                {
                    Flag("启用范围拾取", "General", "Enabled", true),
                    Flag("启用自动拾取", "General", "AutoPickup", true),
                    Number("最大范围（格）", "General", "Range", 8, 0, Globals.DataRange),
                }),
                ("拾取速度", new[]
                {
                    Number("开始延时（毫秒）", "Speed", "StartDelay", 1500, 0, int.MaxValue),
                    Number("拾取间隔（毫秒）", "Speed", "Interval", 150, 50, int.MaxValue),
                    Number("手动拾取持续时间（毫秒）", "Speed", "ManualDuration", 10000, 1000, int.MaxValue),
                    Flag("显示拾取飞行效果", "Speed", "FlyEffect", true),
                    Number("飞行效果持续时间（毫秒）", "Speed", "FlyTime", 450, 100, 3000),
                }),
                ("拾取条件", new[]
                {
                    Flag("允许自动拾取金币", "Filter", "Gold", true),
                    Flag("仅拾取自己有归属的物品", "Filter", "OwnOnly", false),
                    Flag("拾取时检查负重", "Filter", "CheckWeight", true),
                    Flag("允许安全区内拾取", "Filter", "InSafeZone", true),
                }));

            IniPage("自定义属性", "NewStats.ini", Reload,
                ("绑定属性显示名（默认值待调）", new[]
                {
                    Choose("全服名称", "DisplayNames", "DisplayMode", "0",
                        ("关闭", "0"), ("仅补空名", "1"), ("统一显示", "2")),
                    TextValue("1 · 防御", "DisplayNames", "MaxAC", isValid: EquipmentCaptions.IsValid),
                    TextValue("2 · 魔防", "DisplayNames", "MaxMAC", isValid: EquipmentCaptions.IsValid),
                    TextValue("3 · 攻击", "DisplayNames", "MaxDC", isValid: EquipmentCaptions.IsValid),
                    TextValue("4 · 魔法", "DisplayNames", "MaxMC", isValid: EquipmentCaptions.IsValid),
                    TextValue("5 · 道术", "DisplayNames", "MaxSC", isValid: EquipmentCaptions.IsValid),
                    TextValue("6 · 生命", "DisplayNames", "HP", isValid: EquipmentCaptions.IsValid),
                    TextValue("7 · 魔力", "DisplayNames", "MP", isValid: EquipmentCaptions.IsValid),
                }),
                ("无绑定显示名（默认值待调）", new[]
                {
                    TextValue("8 · 无属性 1", "DisplayNames", "Free1", isValid: EquipmentCaptions.IsValid),
                    TextValue("9 · 无属性 2", "DisplayNames", "Free2", isValid: EquipmentCaptions.IsValid),
                    TextValue("10 · 无属性 3", "DisplayNames", "Free3", isValid: EquipmentCaptions.IsValid),
                    TextValue("11 · 无属性 4", "DisplayNames", "Free4", isValid: EquipmentCaptions.IsValid),
                    TextValue("12 · 无属性 5", "DisplayNames", "Free5", isValid: EquipmentCaptions.IsValid),
                    TextValue("13 · 无属性 6", "DisplayNames", "Free6", isValid: EquipmentCaptions.IsValid),
                    TextValue("14 · 无属性 7", "DisplayNames", "Free7", isValid: EquipmentCaptions.IsValid),
                    TextValue("15 · 无属性 8", "DisplayNames", "Free8", isValid: EquipmentCaptions.IsValid),
                    TextValue("16 · 无属性 9", "DisplayNames", "Free9", isValid: EquipmentCaptions.IsValid),
                    TextValue("17 · 无属性 10", "DisplayNames", "Free10", isValid: EquipmentCaptions.IsValid),
                }),
                ("计算规则", new[]
                {
                    Flag("启用扩展属性", "总开关", "Enabled", true),
                    Number("最小伤害", "总开关", "MinDamage", 1, 0, 1000000),
                    Choose("倍攻模式", "倍攻", "Mode", "0", ("常驻", "0"), ("按几率", "1")),
                    Number("默认触发几率（%）", "倍攻", "DefaultRate", 0, 0, 100),
                    Number("倍攻百分比上限", "倍攻", "MaxPercent", 500, 0, 100000),
                    Number("切割数值上限", "切割", "MaxValue", 0, 0, int.MaxValue),
                }),
                ("伤害限制", new[]
                {
                    Number("反伤百分比上限", "反伤", "MaxPercent", 50, 0, 1000),
                    Number("反伤数值上限", "反伤", "MaxDamage", 0, 0, int.MaxValue),
                    Number("对玩家减伤百分比上限", "减伤", "PvPMaxPercent", 80, 0, 100),
                    Number("对怪物减伤百分比上限", "减伤", "PvEMaxPercent", 80, 0, 100),
                    Number("破防百分比上限", "破防", "MaxPercent", 100, 0, 100),
                }));
        }

        private void AddExtraEquipmentPage()
        {
            const string file = "ExtraEquip.ini";
            var groups = new List<(string Group, Field[] Fields)>
            {
                ("悬浮框外观（默认值待调）", new[]
                {
                    Flag("启用装备提示框设置", "Tooltip", "UseTooltip", false),
                    Choose("快速设置", "Tooltip", "Preset", "0", ("手动设置", "0"), ("盛大模式", "1"), ("GameOfMir 模式", "2")),
                    Choose("显示样式", "Tooltip", "Layout", "0", ("旧模式", "0"), ("悬浮式", "1")),
                    Choose("悬浮框样式", "Tooltip", "Style", "0", ("默认样式", "0"), ("样式 1 · 金色", "1"), ("样式 2 · 青色", "2")),
                    Flag("显示边框", "Tooltip", "Border", true),
                    Flag("显示分隔线", "Tooltip", "Separators", true),
                    Number("背景颜色（色号）", "Tooltip", "Colour", 0, 0, 255),
                    Number("背景不透明度", "Tooltip", "Alpha", 204, 0, 255),
                }),
                ("悬浮框内容（默认值待调）", new[]
                {
                    Flag("显示附加属性", "Tooltip", "ShowAdded", true),
                    Flag("位置跟随鼠标", "Tooltip", "FollowMouse", true),
                    Flag("在分隔线上显示持久进度", "Tooltip", "Progress", false),
                    Flag("显示攻击魔法道术条件", "Tooltip", "Requirements", true),
                    Flag("拿起物品时显示序列号", "Tooltip", "Serial", false),
                }),
                ("扩展装备界面", new[]
                {
                    Flag("启用装备扩展栏", "ExtraEquip", "Enabled", true),
                    TextValue("入口按钮文字", "ExtraEquip", "ButtonText", "扩展装备"),
                    TextValue("面板标题", "ExtraEquip", "Title", "扩展装备"),
                }),
            };

            var ini = IniDocument(file);
            var defaults = new ExtraEquipTable();
            for (int index = 0; index < ExtraEquipTable.MaxSlots; index++)
            {
                string section = $"Slot{index + 1}";
                if (!ini.HasSection(section)) continue;
                groups.Add(($"扩展装备位 {index + 1}", new[]
                {
                    Flag("启用该装备位", section, "Enabled", true),
                    TextValue("装备位名称", section, "Name", defaults.Slots[index].Name),
                    TextValue("允许类型（空白停用）", section, "Types", isValid: ValidateExtraEquipTypes),
                    Flag("参与死亡掉落规则", section, "DeathDrop", false),
                }));
            }

            IniPage("装备信息显示", file, Reload, groups.ToArray());
        }

        private static bool ValidateExtraEquipTypes(string value) => value
            .Split(new[] { ',', '，', '|', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .All(type => ExtraEquipTable.TryParseType(type, out _));

        private void AddClientDisplayPage()
        {
            var current = Settings.ClientDisplay;
            var combatPower = new CheckBox { Name = "ShowCombatPower", Text = "显示战斗力", AutoSize = true, Checked = current.ShowCombatPower };
            var gmEffect = new CheckBox { Name = "GameMasterEffect", Text = "显示管理员效果", AutoSize = true, Checked = Settings.GameMasterEffect };
            var cycleNameColour = new CheckBox
            {
                Name = "CycleRebirthNameColour", Text = "自动切换转生角色的名称颜色", AutoSize = true,
                Checked = current.CycleRebirthNameColour
            };
            var nameColourInterval = Spin("RebirthNameColourInterval", current.RebirthNameColourInterval,
                ServerPackets.ClientDisplayOptions.MinimumRebirthNameColourInterval,
                ServerPackets.ClientDisplayOptions.MaximumRebirthNameColourInterval);
            var x = Spin("ExtraEquipButtonX", current.ExtraButtonX, 0, ServerPackets.ClientDisplayOptions.MaximumCoordinate);
            var y = Spin("ExtraEquipButtonY", current.ExtraButtonY, 0, ServerPackets.ClientDisplayOptions.MaximumCoordinate);
            var resolution = Spin("MaxResolution", Settings.AllowedResolution, Settings.MinimumResolution, int.MaxValue);
            var inventory = new BagLayoutPicker { Name = "InventoryLayout", Selected = current.BagLayout };
            var interfaceSet = new InterfaceSetPicker();
            var playerInventory = new CheckBox
            {
                Name = "PlayerInventoryLayout", Text = BagLayoutPicker.PlayerChoiceCaption, AutoSize = true,
                Checked = current.PlayerBagLayout
            };

            var view = Page("界面显示", "Setup.ini · 人物面板和背包在线更新。分辨率在重新进游戏时生效。", () => Settings.ApplySetup(() =>
            {
                if (!interfaceSet.TrySelection(out var skin)) throw new InvalidOperationException(InterfaceSetPicker.Error);
                Settings.InterfaceSkin = skin;
                Settings.ClientDisplay = Settings.ClientDisplay.WithBagLayout(inventory.Selected) with
                {
                    ShowCombatPower = combatPower.Checked,
                    ExtraButtonX = (int)x.Value,
                    ExtraButtonY = (int)y.Value,
                    PlayerBagLayout = playerInventory.Checked,
                    CycleRebirthNameColour = cycleNameColour.Checked,
                    RebirthNameColourInterval = (int)nameColourInterval.Value,
                };
                Settings.AllowedResolution = (int)resolution.Value;
                Settings.GameMasterEffect = gmEffect.Checked;
            }));
            var references = ClientDisplayReferences();
            M2OptionLayout.ArrangePage(view, new Control[]
            {
                M2OptionLayout.Group("人物面板",
                    (null, combatPower), ("扩展装备按钮 X", x), ("扩展装备按钮 Y", y)),
                M2OptionLayout.Group("客户端显示",
                    ("最大分辨率宽度", resolution), (null, gmEffect)),
                M2OptionLayout.Group("转生名称变色", (null, cycleNameColour),
                    ("切换间隔（毫秒）", nameColourInterval)),
            }, new Control[]
            {
                M2OptionLayout.Group("背包 · 显示方式", (null, inventory), (null, playerInventory)),
                interfaceSet.Group()
            }, new Control[]
            {
                M2OptionLayout.Group("主界面按钮",
                    (null, Open("编辑常驻按钮布局和文字", () => new M2GroupedSettingsForm(Section.Buttons)))),
            }, references[..2], references[2..]);
        }

        private void AddWeatherPage()
        {
            var maps = new ComboBox { Name = "ClimateMap", AutoCompleteSource = AutoCompleteSource.ListItems, AutoCompleteMode = AutoCompleteMode.SuggestAppend };
            var lights = new ComboBox { Name = "ClimateLight", DropDownStyle = ComboBoxStyle.DropDownList };
            var particles = new CheckedListBox { Name = "WeatherParticles", CheckOnClick = true, Height = 205 };
            var mapList = SMain.EditEnvir.MapInfoList.ToArray();
            maps.Items.AddRange(mapList.Select(map => (object)$"{Database.DatabaseEditorText.Map(map)} · {map.FileName} ({map.Index})").ToArray());
            var lightChoices = Enum.GetValues<LightSetting>();
            lights.Items.AddRange(lightChoices.Select(light => (object)Database.DatabaseEditorText.EnumName(light)).ToArray());
            var weatherChoices = Enum.GetValues<WeatherSetting>().Where(weather => weather != WeatherSetting.None).ToArray();
            foreach (var weather in weatherChoices) particles.Items.Add(Database.DatabaseEditorText.EnumName(weather));

            maps.SelectedIndexChanged += (_, _) =>
            {
                if (maps.SelectedIndex < 0) return;
                var map = mapList[maps.SelectedIndex];
                lights.SelectedIndex = Array.IndexOf(lightChoices, map.Light);
                for (int i = 0; i < weatherChoices.Length; i++)
                    particles.SetItemChecked(i, map.WeatherParticles.HasFlag(weatherChoices[i]));
            };
            if (mapList.Length > 0) maps.SelectedIndex = 0;
            var ini = IniDocument(WeatherCycle.FileName);
            WeatherCycle original;
            string readError = null;
            try { original = WeatherCycle.Read(ini.Read); }
            catch (FormatException error)
            {
                original = WeatherCycle.Read((_, _, fallback) => fallback);
                readError = error.Message;
            }
            var hours = Enumerable.Range(0, 24).Select(i => original[i]).ToArray();
            var forbid = new CheckBox { Name = "ForbidAlwaysDay", AutoSize = true, Text = "禁止免蜡（固定白昼图跟随全服）",
                Checked = original.ForbidAlwaysDay };
            var schedule = new CheckBox { Name = "UseSchedule", AutoSize = true, Text = "使用每日时段表（主机时间）", Checked = original.UseSchedule };
            var times = new ListBox { Name = "LightHours", IntegralHeight = false, Height = 310 };
            string Caption(int i) => $"{i:D2} 时    {WeatherCycle.Captions[(int)hours[i] - 1]}";
            for (int i = 0; i < 24; ++i) times.Items.Add(Caption(i));
            var choices = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            bool selecting = false;
            for (int i = 0; i < 4; ++i)
            {
                int index = i;
                var radio = new RadioButton { Name = $"Brightness{i + 1}", Text = WeatherCycle.Captions[i], AutoSize = true };
                choices.Controls.Add(radio);
                radio.CheckedChanged += (_, _) =>
                {
                    int h = times.SelectedIndex;
                    if (h < 0 || !radio.Checked || selecting) return;
                    hours[h] = (LightSetting)(index + 1);
                    times.Items[h] = Caption(h);
                };
            }
            times.SelectedIndexChanged += (_, _) =>
            {
                if (times.SelectedIndex < 0) return;
                selecting = true;
                try { ((RadioButton)choices.Controls[(int)hours[times.SelectedIndex] - 1]).Checked = true; }
                finally { selecting = false; }
            };
            times.SelectedIndex = 0;
            if (readError != null)
            {
                times.Enabled = choices.Enabled = schedule.Enabled = forbid.Enabled = false;
            }
            var tab = Page("天气系统", "全服昼夜重启 M2 生效。地图天气和照明在下次入图时生效。", () =>
            {
                if (mapList.Length > 0 && (maps.SelectedIndex < 0 || lights.SelectedIndex < 0))
                    throw new InvalidOperationException("请选择地图和照明值。");
                var weather = WeatherSetting.None;
                foreach (int i in particles.CheckedIndices) weather |= weatherChoices[i];

                var map = maps.SelectedIndex >= 0 ? mapList[maps.SelectedIndex] : null;
                var oldLight = map?.Light ?? LightSetting.Normal;
                var oldWeather = map?.WeatherParticles ?? WeatherSetting.None;
                bool mapChanged = map != null && (oldLight != lightChoices[lights.SelectedIndex] || oldWeather != weather);
                var edits = new List<(string Section, string Key, string Value)>();
                if (forbid.Checked != original.ForbidAlwaysDay || schedule.Checked != original.UseSchedule ||
                    Enumerable.Range(0, 24).Any(i => hours[i] != original[i]))
                {
                    edits.Add(("Cycle", "Tuning", "默认值待调"));
                    edits.Add(("Cycle", "ForbidAlwaysDay", forbid.Checked ? "1" : "0"));
                    edits.Add(("Cycle", "UseSchedule", schedule.Checked ? "1" : "0"));
                    for (int i = 0; i < 24; ++i)
                        edits.Add(("Hours", WeatherCycle.Key(i), WeatherCycle.Captions[(int)hours[i] - 1]));
                }
                if (mapChanged) Envir.SaveMapClimate(map.Index, lightChoices[lights.SelectedIndex], weather);
                try
                {
                    if (edits.Count != 0)
                    {
                        ini.Save(edits);
                        original = WeatherCycle.Read(ini.Read);
                    }
                }
                catch
                {
                    if (mapChanged) Envir.SaveMapClimate(map.Index, oldLight, oldWeather);
                    throw;
                }
            });
            M2OptionLayout.ArrangePage(tab, new Control[]
            {
                M2OptionLayout.Group("是否免蜡（默认值待调）", (null, forbid), (null, schedule),
                    (null, new Label { AutoSize = true, Text = readError ?? "未启用时沿用原昼夜循环。\n选时段后点亮度，整页一次保存。" })),
                M2OptionLayout.Group("白天黑夜", ("每日时段", times)),
                M2OptionLayout.Group("亮度", (null, choices)),
            }, new Control[]
            {
                M2OptionLayout.Group("地图与照明", ("地图", maps), ("照明", lights),
                    (null, Open("打开完整地图信息", () => new MapInfoForm()))),
                M2OptionLayout.Group("天气粒子", (null, particles)),
            });
        }

        private void AddButtonsPage()
        {
            const string file = "MainButtons.ini";
            const string reload = Reload;
            IniPage("按钮布局", file, reload,
                ("布局", new[]
                {
                    Flag("显示主界面常驻按钮", "MainButtons", "Enabled", true),
                    Choose("锚点", "MainButtons", "Anchor", "右下",
                        ("左上", "左上"), ("右上", "右上"), ("左下", "左下"), ("右下", "右下"), ("上方居中", "上中")),
                    Number("横向偏移", "MainButtons", "OffsetX", 0, -4000, 4000),
                    Number("纵向偏移", "MainButtons", "OffsetY", 0, -4000, 4000),
                    Number("每行按钮数", "MainButtons", "PerLine", 6, 1, 50),
                    Number("按钮间距", "MainButtons", "Spacing", 4, 0, 100),
                }),
                ("按钮", new[]
                {
                    Number("默认宽度", "MainButtons", "Width", 48, 8, 400),
                    Number("默认高度", "MainButtons", "Height", 48, 8, 400),
                    Number("点击间隔（毫秒）", "MainButtons", "ClickCooldown", 500, 0, 60000),
                    Flag("竖排常驻按钮", "MainButtons", "Vertical", false),
                }));

            var ini = IniDocument(file);
            var groups = new List<(string Group, Field[] Fields)>();
            var appearance = new List<(string Group, Field[] Fields)>();
            for (int slot = 1; slot <= MainButtons.MaxButtons; slot++)
            {
                string section = $"Button{slot}";
                string name = ini.Read(section, "Name", "");
                if (name.Length == 0) continue;
                string title = $"按钮 {slot} · {name}";
                appearance.Add((title, MainButtonAppearance(section)));
                groups.Add((title, new[]
                {
                    Flag("启用按钮", section, "Enabled", true),
                    Flag("默认显示按钮", section, "Show", true),
                    Flag("死亡时允许点击", section, "AllowDead", false),
                    TextValue("显示文字", section, "Text"),
                    TextValue("悬浮说明", section, "Hint"),
                    TextValue("NPC 页面", section, "Page"),
                    TextValue("聊天命令（@ 开头）", section, "Chat",
                        isValid: value => value.Trim().Length == 0 || value.TrimStart().StartsWith('@')),
                    Number("显示顺序", section, "Order", slot, int.MinValue, int.MaxValue),
                }));
            }
            if (groups.Count > 0) IniPage("现有按钮", file, reload, groups.ToArray());
            if (appearance.Count > 0) IniPage("按钮外观与位置", file, reload, appearance.ToArray());
        }

        private static Field[] MainButtonAppearance(string section)
        {
            var libraries = new[] { "Prguse", "Prguse2", "Prguse3", "UI_32bit", "BuffIcon", "Help", "Title", "MagIcon", "MagIcon2", "Items", "StateItems" };
            static bool Coordinate(string value) => string.IsNullOrWhiteSpace(value)
                || int.TryParse(value, out int position) && position is >= -4000 and <= 4000;
            static bool ButtonColour(string value) => string.IsNullOrWhiteSpace(value)
                || MainButtons.ParseColour(value, 0) != 0 || MainButtons.ParseColour(value, 1) != 1;

            return new[]
            {
                Choose("图库", section, "Library", "Prguse", libraries.Select(library => (library, library)).ToArray()),
                Number("普通图（-1 为文字）", section, "Image", -1, -1, int.MaxValue),
                Number("悬停图（-1 沿用普通图）", section, "HoverImage", -1, -1, int.MaxValue),
                Number("按下图（-1 沿用普通图）", section, "PressImage", -1, -1, int.MaxValue),
                Number("宽度（0 为默认）", section, "Width", 0, 0, 400),
                Number("高度（0 为默认）", section, "Height", 0, 0, 400),
                TextValue("固定 X（空白自动）", section, "X", isValid: Coordinate),
                TextValue("固定 Y（空白自动）", section, "Y", isValid: Coordinate),
                TextValue("文字颜色", section, "TextColor", isValid: ButtonColour),
                TextValue("背景颜色", section, "BackColor", isValid: ButtonColour),
            };
        }

        private void AddPerformancePage()
        {
            var multi = new CheckBox { Name = "Multithreaded", Text = "多线程处理怪物（人少不用开）", Checked = Settings.Multithreaded, AutoSize = true };
            var alone = new CheckBox { Name = "MonsterProcessWhenAlone", Text = "无人在线时仍处理怪物", Checked = Settings.MonsterProcessWhenAlone, AutoSize = true };
            var threads = Spin("ThreadLimit", Settings.ThreadLimit, 1, int.MaxValue);
            var tab = Page("怪物处理与线程", "Setup.ini · 先停服再保存，线程数在重启 M2 后生效。", () =>
            {
                if (Envir.Main.Running) throw new InvalidOperationException("请先停止服务端，再保存线程参数。");
                Settings.ApplySetup(() =>
                {
                    Settings.Multithreaded = multi.Checked;
                    Settings.MonsterProcessWhenAlone = alone.Checked;
                    Settings.ThreadLimit = (int)threads.Value;
                });
            });
            M2OptionLayout.ArrangePage(tab, new Control[]
            {
                UnavailableGroup("处理时间分配（毫秒）", "人物处理", "怪物处理", "怪物刷新", "数据传输", "NPC 处理", "保留处理"),
                UnavailableGroup("怪物处理控制", "刷怪倍数", "处理间隔", "刷怪间隔", "怪物运行"),
            }, new Control[]
            {
                UnavailableGroup("网关数据传输", "负载测试", "保留数据块", "自检数据块", "数据块大小",
                    "数据压缩后发送到网关", "使用多线程发送数据", "优化发送到网关的数据"),
                UnavailableGroup("日志显示", "显示游戏速度异常信息", "显示非法登录信息"),
            }, new Control[]
            {
                M2OptionLayout.Group("雄哥怪物处理与线程",
                    (null, alone), (null, multi), ("怪物处理线程上限", threads)),
            });
        }

        private static NumericUpDown Spin(string name, int value, int min, int max) =>
            new() { Name = name, Maximum = max, Minimum = min, Value = Math.Clamp(value, min, max) };
    }
}
