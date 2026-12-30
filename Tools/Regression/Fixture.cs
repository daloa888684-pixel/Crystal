using System.Buffers.Binary;
using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static class Fixture
{
    public const int Sword = 1;
    public const int Potion = 2;
    public const int EquipmentMedal = 3;
    public const string Guide = "验收向导";
    public const string Appraiser = "鉴定验收";
    public const string Comparator = "比较验收";
    public const string AssetGuide = "资产验收";
    public const string Title = "自动验收地图";
    public const uint StartingGold = 1000;
    public const uint MarketGold = 25000;
    public const uint ExpiryBid = 8000;

    public const string FunctionReference = "#INSERT \"QaEtFunction.txt\"";
    internal static string FunctionPage(string message) =>
        $"[@_CustomCommand(QaEtEcho)]\n#ACT\nLOCALMESSAGE \"{message}\" System\n";

    public static readonly string LoginReference = "#INSERT [" + Path.Combine("SystemScripts", "00Default", "Login.txt") + "] @Main";
    internal static string LoginPage(string message) =>
        $"[@_Login]\n#ACT\nLOCALMESSAGE \"{message}\" System\n";

    public static void Build(int port, string profile)
    {
        Directory.CreateDirectory("Configs");
        if (profile == SampleRig.Profile) { SampleRig.Build(port); return; }
        bool cross = profile.StartsWith("cross-", StringComparison.Ordinal);
        bool castleFinance = profile is "castle-finance-default" or "castle-finance-capped" or "castle-overview";
        bool etSetHooks = profile == "equipment-sets-et";
        bool etTakeOn = profile == "et-take-on";
        bool etTakeOff = profile == "et-take-off";
        bool sets = profile is "equipment-sets-highest" or "equipment-sets-stacked" || etSetHooks;
        bool currency = profile is "currency-issue-default" or "currency-issue-closed";
        bool etShop = profile == "et-shop-price";
        if (profile == "qa-boss-timer")
        {
            File.WriteAllText("Configs/BossList.txt", "RegressionHen=演示首领\n");
            File.WriteAllText("Configs/BossTimer.ini", "[General]\nEnabled=True\n[Query]\nTitle=验收首领\nShowKiller=True\nShowKillTime=True\n[Script]\nEnabled=True\n");
        }
        if (profile == "et-mail-stack")
            File.WriteAllText("Configs/MailSystem.ini", "[General]\nMailCapacity=2\n");
        if (profile == "early-features")
        {
            File.WriteAllText("Configs/PKRules.ini", "[RedDeathDrop]\nEquipDropRate=1\nBagDropRate=0\nDropInSafeZone=1\n");
            File.WriteAllText("Configs/ExtraEquip.ini", "[ExtraEquip]\nEnabled=True\n[Slot1]\nName=斗笠\nTypes=斗笠\nDeathDrop=0\n[Slot2]\nName=勋章\nTypes=勋章\nDeathDrop=1\n");
            File.WriteAllText("Configs/Strengthen.ini", """
                [Strengthen]
                Enabled=True
                MaxLevel=5
                ProtectItem=QaEarlyStone
                ProtectCount=1
                [Level1]
                Rate=0
                Gold=0
                Item=QaEarlyStone
                ItemCount=1
                Fail=3
                """);
            File.WriteAllText("Configs/Dungeon.ini", """
                [设置]
                开启=1
                [宝宝塔]
                地图=regression
                入口=21,15
                出口地图=regression
                出口=20,20
                独立副本=1
                复制NPC=1
                组队=0
                时限=600
                通关=脚本
                通关停留=1
                """);
        }
        if (profile == "dungeon-commands")
            File.WriteAllText("Configs/Dungeon.ini", $"""
                [设置]
                开启=1
                最大副本数=4
                每日重置时间={(DateTime.Now.Hour + 12) % 24}
                结算面板=1
                下线回出口=1
                [验收塔]
                地图=regression
                入口=21,15
                出口地图=regression
                出口=16,16
                独立副本=1
                复制NPC=1
                组队=0
                每日次数=2
                时限=180
                通关=脚本
                评分方式=击杀
                评分=S:1
                保底评级=C
                失败评级=F
                通关停留=90
                失败停留=90
                [长塔]
                地图=regression
                入口=20,15
                出口地图=regression
                出口=16,16
                独立副本=1
                复制NPC=1
                每日次数=0
                时限=3000000
                通关=脚本
                失败停留=3000000
                失败评级=F
                """);
        if (profile == "player-commands")
            File.WriteAllText("Configs/Command.ini", "[Commands]\n[AccountLevels]\n");
        if (cross || profile is "merge" or "asset-limits" or "et-guild-list" or "et-flow" or "et-castle-events" or "gm-equipped-binding" or "castle-overview")
            File.WriteAllText("Configs/GuildSettings.ini", "[Guilds]\nMinimumLevel=1\n");
        int startLevel = profile is "compare" or "et-experience" ? 1 :
            profile == "level-rates" ? 21 : profile == "level-ceiling" ? 499 : 10;
        if (profile is "level-config" or "level-ceiling" or "level-rates")
        {
            File.WriteAllText("Configs/ExpList.ini", profile == "level-rates"
                ? "[Exp]\nLevel1=10000\n" : "[Exp]\nLevel1=100\n");
            File.WriteAllText("Configs/MonsterRarity.ini",
                "[General]\nEnabled=True\nUncommonChancePercent=0\nRareChancePercent=0\nEliteChancePercent=0\n");
        }
        if (profile == "et-flow")
            File.WriteAllText("Configs/GomScript.ini", "[Script]\nWhileLimit=5\n");
        bool killExperience = profile is "et-kill-exp" or "exp-Uncommon" or "exp-Rare" or "exp-Elite";
        if (killExperience)
        {
            File.WriteAllText("Configs/ExpList.ini", "[Exp]\nLevel1=10000\n");
            // 每次刷新都重新抽品级，重启时也会重抽。固定输入，并在客户端另验每一种品级。
            File.WriteAllText("Configs/MonsterRarity.ini", $"""
                [General]
                Enabled=True
                UncommonChancePercent={(profile == "exp-Uncommon" ? 100 : 0)}
                RareChancePercent={(profile == "exp-Rare" ? 100 : 0)}
                EliteChancePercent={(profile == "exp-Elite" ? 100 : 0)}
                """);
        }
        if (profile == "et-experience")
            File.WriteAllText("Configs/ExpList.ini", "[Exp]\nLevel1=200\nLevel2=400\n");
        uint startGold = profile switch { "compare" => 0, "market-assets" => MarketGold, _ => StartingGold };
        File.WriteAllText("Configs/Setup.ini", $"""
            [General]
            CheckVersion=False
            EnforceDBChecks=False
            TestServer=True
            TestStartLevel={startLevel}
            TestStartGold={startGold}
            {(profile == "worker-fresh" ? "" : "Multithreaded=True")}
            Language=Chinese
            [Network]
            IPAddress={Lab.Address(port)}
            Port={port}
            TimeOut=25000
            MaxUser=65
            MaxIP=65
            MaxPacket=2000
            StartHTTPService=False
            [Permission]
            AllowNewAccount=True
            AllowNewCharacter=True
            AllowStartGame=True
            """);

        if (profile == "auction-expiry-disabled")
            File.AppendAllText("Configs/Setup.ini", "\n[功能开关]\n寄售=False\n");
        if (profile == "observer-links")
            File.AppendAllText("Configs/Setup.ini", "\n[Observe]\nAllowObserve=True\n");
        if (etShop)
            File.AppendAllText("Configs/Setup.ini", "\n[Optional]\nGameShopFixedPriceIds=2\n");
        string pickupSettings = profile == "et-pickup-auto"
            ? "[General]\nEnabled=True\nAutoPickup=True\nRange=12\n[Speed]\nStartDelay=0\nInterval=100\n"
            : "[General]\nEnabled=False\nAutoPickup=False\n";
        File.WriteAllText("Configs/PickupSystem.ini", pickupSettings);
        bool noticeTemplate = profile is "drop-chat-template" or "drop-chat-template-plain";
        if (noticeTemplate)
            File.WriteAllText("Configs/DropVisibility.json", System.Text.Json.JsonSerializer.Serialize(new
            {
                DropItemHint = "QA-DROP-TEMPLATE %Item|%DBItem|%ShowItem|%ShowDBItem|%Name|%Map|%X,%Y",
                LinkRareAnnouncements = profile == "drop-chat-template",
            }));
        if (profile is "et-upgrade-reset" or "et-upgrade-break")
        {
            File.WriteAllText("Configs/Strengthen.ini", $"""
                [Strengthen]
                Enabled=True
                MaxLevel=2
                AnnounceFrom=0
                [Level1]
                Rate=100
                Gold=7
                Item=RegressionPotion
                ItemCount=1
                [Level2]
                Rate=0
                Gold=11
                Item=
                ItemCount=0
                Fail={(profile == "et-upgrade-break" ? 3 : 2)}
                """);
        }
        bool smith = profile.StartsWith("smith-", StringComparison.Ordinal);
        if (smith)
        {
            File.WriteAllText("Configs/RefineSystem.ini", $"""
                [Config]
                RefineCost=2
                Time={(profile is "smith-expiry" or "smith-offline" ? 1 : 0)}
                OnlyRefineWeapon=True
                FailureBreakWeapon={profile is "smith-expiry" or "smith-protection" or "smith-count"}
                ProtectionItem={(profile == "smith-protection" ? "验收重名首饰" : profile == "smith-count" ? "验收药水" : "")}
                ProtectionCount={(profile == "smith-count" ? 0 : 1)}
                BaseChance=100
                CritChance=100
                CritIncrease=20
                [Ore]
                OreName={(profile == "smith-directions" ? "验收矿石" : "QaOre")}
                [Weapon]
                MaxPoints=3
                ExpireDays=2
                [UpgradeDC]
                Enabled=True
                Success={(profile == "smith-zero" ? 0 : 100)}
                Two=0
                Three=100
                [UpgradeSC]
                Enabled=True
                Success={(profile == "smith-zero" ? 0 : 100)}
                Two=100
                Three=0
                [UpgradeMC]
                Enabled=True
                Success=100
                Two=0
                Three=0
                """);
        }
        bool refineBroken = profile is "refine-break" or "refine-partial";
        bool refine = profile == "refine-keep" || refineBroken;
        if (refine)
        {
            string protection = refineBroken ? "\nFailureBreakWeapon=True\nProtectionItem=RegressionPotion\nProtectionCount=2" : "";
            File.WriteAllText("Configs/RefineSystem.ini", $"[Config]\nRefineCost=233\nOnlyRefineWeapon=False{protection}\n");
        }
        bool etDeathEquipment = profile == "et-death-equipment";
        bool playerDrop = profile.StartsWith("player-drop-", StringComparison.Ordinal);
        bool pkLevel = profile.StartsWith("player-drop-pk-", StringComparison.Ordinal);
        bool ownProtection = profile == "et-own-protection" || playerDrop;
        bool deathTable = profile.StartsWith("death-table-", StringComparison.Ordinal);
        bool death = deathTable || etDeathEquipment || ownProtection || profile is "death-protection" or "death-protection-default";
        if (death)
        {
            bool protection = profile == "death-protection";
            File.WriteAllText("Configs/PKRules.ini", $"""
                [RedDeathDrop]
                EquipDropRate={(protection || etDeathEquipment || ownProtection ? 1 : 0)}
                BagDropRate={(ownProtection ? 1 : 0)}
                DropInSafeZone=1
                """);
            if (playerDrop)
            {
                bool blocked = profile == "player-drop-blocked";
                File.WriteAllText("Configs/PKRules.ini", $"""
                    [RedDeathDrop]
                    EquipDropWhenKilledByPlayer={profile != "player-drop-bag"}
                    EquipDropRate={(blocked ? 0 : 1000000)}
                    BagDropRate={(blocked ? 0 : 1000000)}
                    """);
            }
            if (deathTable)
            {
                File.WriteAllText("Configs/PKRules.ini", $"""
                    [RedDeathDrop]
                    EquipDropRate=1
                    BagDropRate=1
                    DropInSafeZone=1
                    [DeathProtection]
                    DropGold={profile == "death-table-white"}
                    ExtraGold=13
                    ProtectBag={profile == "death-table-red"}
                    MaxDropStacks={(profile == "death-table-red" ? 0 : 1)}
                    InsuranceItem={(profile == "death-table-insured" ? "RegressionPotion" : "")}
                    InsuranceLimit=1
                    [DeathSlots]
                    Enabled=1
                    RedMultiplier=20
                    Weapon={(profile is "death-table-white" or "death-table-insured" ? 100 : 0)}
                    Necklace={(profile == "death-table-stack" ? 0 : profile == "death-table-red" ? 50 : 100)}
                    BraceletL=100
                    """);
            }
            if (pkLevel && profile != "player-drop-pk-legacy")
            {
                File.WriteAllText("Configs/PKRules.ini", """
                    [RedDeathDrop]
                    EquipDropRate=0
                    BagDropRate=0

                    [PK]
                    DecayIntervalSeconds=600

                    [DeathProtection]
                    ProtectBag=True

                    [LevelProtection]
                    MinimumLevel=11
                    ProtectNormal=True
                    NormalLevel=10
                    RedLevel=10
                    LimitRedGap=True
                    RedGap=1

                    [LevelChange]
                    GainLevel=True
                    GainLevels=2
                    LoseLevel=True
                    LoseLevels=3
                    GainExperience=True
                    GainExp=28
                    LoseExperience=True
                    LoseExp=9
                    """);
            }
            if (protection)
            {
                var ini = new InIReader("Configs/PKRules.ini");
                ini.WriteBatch(() =>
                {
                    ini.Write("DeathProtection", "InsuranceItem", "RegressionPotion");
                    ini.Write("DeathProtection", "InsuranceLimit", 1);
                    ini.Write("DeathProtection", "ExtraGold", 17);
                });
            }
        }
        bool merchant = profile is "merchant-pricing" or "merchant-pricing-default" or "persist-live";
        if (merchant)
        {
            string rates = profile == "merchant-pricing" ? "BuyPercent=200\nSellPercent=200\n" : "";
            File.WriteAllText("Configs/GoodsSystem.ini", $"[Goods]\nMaxStored=12\n{rates}");
        }
        if (currency)
            File.WriteAllText("Configs/Currencies.ini", profile == "currency-issue-closed"
                ? "[Currency3]\nMaximum=8\nScriptCredit=False\n[Currency4]\nMaximum=11\n"
                : "[Currency3]\nMaximum=8\n[Currency4]\nMaximum=11\n");
        if (sets)
        {
            bool highest = profile == "equipment-sets-highest";
            File.WriteAllText("Configs/EquipmentSets.ini", $"""
                [General]
                HighestBonusOnly={highest}
                PrayerSeconds={(highest ? 5 : 0)}
                [Thresholds]
                Spirit=1
                TaoProtect=1
                WhiteGold=1
                """);
            if (etSetHooks)
            {
                File.AppendAllText("Configs/EquipmentSets.ini", """

                    [TriggerIds]
                    Mundane=101
                    TaoProtect=102
                    WhiteGold=103
                    [ET]
                    GroupItem0=Mundane
                    GroupItem1=TaoProtect
                    GroupItem2=WhiteGold
                    """);
            }
        }
        if (profile == "castle-overview")
        {
            File.WriteAllText("Configs/CastleFinance.ini", "[Gold]\nTreasuryLimit=2\nDailyTaxLimit=0\n[Energy]\nPerRepair=0\n");
            File.WriteAllText("Configs/CastleLevels.ini", "[Castle2]\nEnabled=True\nLevel=12\nKeep=原值\n[Castle3]\nEnabled=True\nLevel=65536\n");
        }
        if (castleFinance && profile == "castle-finance-capped")
            File.WriteAllText("Configs/CastleFinance.ini", "[Gold]\nTreasuryLimit=3\nDailyTaxLimit=2\n[Energy]\nDailyCapacity=2\nPerRepair=1\n");
        if (profile == "et-hit-elements")
            File.WriteAllText("Configs/NewStats.ini", "[总开关]\nEnabled=true\nDebug=true\n");
        if (profile == "et-spawn-control")
            File.WriteAllText("Configs/MonClearProtectList.txt", "EtProtectedHen\n");
        if (profile == "et-equipment-sockets")
            File.WriteAllText("Configs/RandomItemStats.ini", "[Item0]\nMaxDuraChance=0\nSlotMaxStat=3\n");
        if (profile == "grant-errors")
            File.WriteAllText("Configs/RecycleSystem.ini", "[General]\nTypes=Weapon,Potion\n");
        if (profile == "et-bag-reward")
        {
            File.WriteAllText("Configs/RecycleSystem.ini", "[General]\nTypes=Weapon,Helmet,Potion\n");
            File.WriteAllText("Configs/Currencies.ini", "[Currency3]\nMaximum=15\n");
            File.WriteAllText("Configs/NewStats.ini", "[总开关]\nEnabled=true\n");
        }
        if (profile == "m2-character-balances")
        {
            File.WriteAllText("Configs/Currencies.ini", "[Currency3]\nMaximum=8\n[Currency4]\nMaximum=11\n");
            File.WriteAllText("Configs/CharacterPanel.ini", "[Other]\nKeep=原值\n");
        }
        if (profile == "npc-role-tokens")
        {
            File.WriteAllText("Configs/CombatPower.ini", "[CombatPower]\nEnabled=True\nBase=103\nLevel=2\n");
            Directory.CreateDirectory("Localization");
            File.WriteAllText("Localization/Chinese.json", """
                {"Text":{"NoWeapon":"无武器","NoArmour":"无护甲","NoHelmet":"无头盔","NoTorch":"无火把","NoNecklace":"无项链","NoBracelet":"无手镯","NoRing":"无戒指","NoAmulet":"无护符","NoBelt":"无腰带","NoBoots":"无靴子","NoStone":"无宝石","NoMount":"无骑乘"},"Enum":{}}
                """);
        }
        if (profile == "npc-cosmetics")
        {
            File.WriteAllText("Configs/Titles.txt", "11|边城卫士|Gold|生命:3\n12|守城校尉|White|生命:7\n");
            File.WriteAllText("Configs/Fashion.txt", "21|青衣|3|4|生命:5\n22|紫衣|5|6|生命:11\n");
            File.WriteAllText("Configs/Wings.txt", "31|羽灵|1|生命:9\n32|飞羽|2|生命:13\n");
        }
        if (profile == "et-recycle-presets")
        {
            File.WriteAllText("Configs/RecyclePresets.ini", "[Presets]\n0=RegressionSword\n99=QaRecycleHelm\n");
            File.WriteAllText("Configs/RecycleList.txt", "RegressionSword=11,2,0\nQaRecycleHelm=17,3,0\n");
        }
        if (profile == "script-character-conditions")
            File.WriteAllText("Configs/PKRules.ini", "[PK]\nDecayAmount=0\n");
        if (profile == "chat-extra-style")
            File.AppendAllText("Configs/Setup.ini", "\n[Names]\nNationalNames1=青山\nNationalNames100=白水\n");
        if (profile == "player-attr-buff")
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "PlayerAttrBuffConfig.txt"),
                "Configs/CustomBuffs.ini", overwrite: true);
        LinuxPaths.ShareLocalization();
        if (profile == "box-added")
            File.WriteAllText("Configs/ItemBox.ini", "[附加属性]\nMaxValue=25\nMinValue=0\n");
        if (profile == "ini-errors")
        {
            File.AppendAllText("Configs/Setup.ini",
                "\n[Client]\nExtraEquipButtonX=-5\nExtraEquipButtonY=1200\nRebirthNameColourInterval=50000\n");
            File.WriteAllLines("Configs/BossTimer.ini", [
                "; 第一行", "[General]", "Enabled=错误开关", "", "[Query]", "AtBossMode=错误模式",
                "MaxRows=501", "RefreshCooldown=-5", "ShowKiller=True", "ShowKillTime=True", "Title=验收=倒计时",
                "[Script]", "Enabled=True"]);
            File.WriteAllText("原始设置行.txt", (Array.IndexOf(File.ReadAllLines("Configs/Setup.ini"), "ExtraEquipButtonX=-5") + 1).ToString());
        }
        if (profile == "persist-probe")
            File.AppendAllText("Configs/Setup.ini", "\n[Database]\nSaveDelay=0\n");
        if (profile == "archive-enabled")
            File.AppendAllText("Configs/Setup.ini", "\n[Archive]\nEnabled=True\n");
        if (profile == "archive-limit")
            File.AppendAllText("Configs/Setup.ini",
                "\n[Archive]\nEnabled=True\nInactiveCharacterMonths=2147483647\nDeletedCharacterMonths=2147483647\n");
        FixtureProfile.Find(profile)?.Config();
        // 最小验收库只有木剑和药。用库里实际存在的材料，专用场景仍用各自的建会设置。
        if (!File.Exists("Configs/GuildSettings.ini"))
            File.WriteAllText("Configs/GuildSettings.ini",
                "[Required-0]\nItemName=\nAmount=1000000\n[Required-1]\nItemName=RegressionSword\nAmount=1\n");
        Settings.Load();
        if (profile == "ini-errors")
            Check.That(BossTimer.Enabled && BossTimer.AtBossMode == "Window" && BossTimer.MaxRows == 500 &&
                BossTimer.RefreshCooldown == 0 && BossTimer.Title == "验收=倒计时", "首领配置未保留原有回退和范围");
        if (castleFinance)
        {
            var energy = new ConquestGuildInfo { Owner = 1 };
            if (profile == "castle-finance-capped")
            {
                Check.That(!energy.TryUseRepairEnergy(2) && energy.TodayEnergy == 2, "非归属行会扣除了能源");
                Check.That(energy.TryUseRepairEnergy(1) && energy.TryUseRepairEnergy(1) &&
                    !energy.TryUseRepairEnergy(1) && energy.TodayEnergy == 0, "能源未按次扣减或超额使用");
            }
            else
            {
                Check.That(CastleFinance.DailyEnergy == 0 && energy.TryUseRepairEnergy(1), "旧配置意外启用能源");
            }
        }
        if (currency)
        {
            CurrencySystem.Save(CurrencySystem.Rules);
            CurrencySystem.Load();
            Check.That(CurrencySystem.Rules[2].Maximum == 8 && CurrencySystem.Rules[3].Maximum == 11 &&
                CurrencySystem.Rules[2].ScriptCredit == (profile == "currency-issue-default") && CurrencySystem.Rules[3].ScriptCredit,
                "灵符和金刚石配置保存读回不符");
        }
        if (merchant)
        {
            uint expected = profile == "merchant-pricing" ? 200u : 100u;
            Check.That(Settings.GoodsBuyPercent == expected && Settings.GoodsSellPercent == expected,
                "商店买卖倍率读回不符");
            Settings.SaveGoods();
            Settings.GoodsBuyPercent = 101;
            Settings.GoodsSellPercent = 101;
            Settings.LoadGoods();
            Check.That(Settings.GoodsBuyPercent == expected && Settings.GoodsSellPercent == expected &&
                Settings.GoodsMaxStored == 12, "转卖页保存重读改变了原值");
        }
        if (refine)
        {
            Check.That(Settings.RefineCost == 233 && Settings.RefineFailureBreakWeapon == refineBroken,
                "旧费用或碎武器开关读回不符");
            Settings.SaveRefine();
            Settings.RefineFailureBreakWeapon = !Settings.RefineFailureBreakWeapon;
            Settings.RefineCost = 0;
            Settings.RefineProtectionItem = "overwrite";
            Settings.RefineProtectionCount = 3;
            Settings.LoadRefine();
            Check.That(Settings.RefineCost == 233 && (refineBroken
                ? Settings.RefineFailureBreakWeapon && Settings.RefineProtectionItem == "RegressionPotion" && Settings.RefineProtectionCount == 2
                : !Settings.RefineFailureBreakWeapon && Settings.RefineProtectionItem.Length == 0 && Settings.RefineProtectionCount == 1),
                "精炼页保存后重读不符");
        }
        if (noticeTemplate)
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "DropNoticeTemplate.txt"),
                Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        if (profile == "et-function")
        {
            File.WriteAllText(Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), FunctionReference);
            File.WriteAllText(Path.Combine(Settings.EnvirPath, "QaEtFunction.txt"), FunctionPage("QA-FUNCTION-OLD"));
        }
        if (profile is "et-safe-zone" or "world-coordinates" or "m2-extra-safe-zones")
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "EtSafeZone.txt"),
                Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        if (profile is "et-map-triggers" or "et-bag-buttons")
        {
            string functionScript = profile == "et-map-triggers" ? "EtMapTriggers.txt" : "EtBagButtons.txt";
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", functionScript),
                Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        }
        Settings.IPBlockSeconds = 0; // All simulated clients use the same loopback host.
        if (profile == "et-login")
        {
            string login = Path.Combine(Settings.EnvirPath, "SystemScripts", Settings.DefaultNPCFilename, "Login.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(login)!);
            File.WriteAllText(login, LoginPage("QA-LOGIN-OLD"));
            File.WriteAllText(Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"),
                FunctionPage("QA-FUNCTION-KEEP") + LoginReference);
        }
        var world = Envir.Main;
        var map = new MapInfo { Index = 1, FileName = "regression", Title = "Regression", Fight = true };
        if (pkLevel)
        {
            map.Fight = profile == "player-drop-pk-fight";
            map.NoExperience = profile == "player-drop-pk-noexp";
        }
        map.SafeZones.Add(new SafeZoneInfo { Location = new Point(15, 15), Size = 1, StartPoint = true, Info = map });
        world.NPCInfoList.Add(new NPCInfo { Index = 1, MapIndex = map.Index, FileName = "RegressionGuide",
            Name = "RegressionGuide", Location = new Point(17, 15), Conquest = castleFinance ? 1 : 0 });
        if (castleFinance)
        {
            world.ConquestInfoList.Add(new ConquestInfo { Index = 1, Name = "验收城堡", MapIndex = map.Index,
                PalaceIndex = map.Index, FullMap = true, Type = ConquestType.Request });
            Directory.CreateDirectory(Settings.ConquestsPath);
            using var writer = new BinaryWriter(File.Create(Path.Combine(Settings.ConquestsPath, "1.mcd")));
            new ConquestGuildInfo { Owner = 1, GoldStorage = 1, NPCRate = 50, AttackerID = -1 }.Save(writer);
        }
        if (profile == "weather-cycle")
        {
            map.Light = LightSetting.Day;
            map.WeatherParticles = WeatherSetting.Rain;
        }
        world.MapInfoList.Add(map);
        world.MapIndex = map.Index;
        world.NPCInfoList.Add(new NPCInfo { Index = 2, MapIndex = map.Index, FileName = "EquipmentAppraisalExample",
            Name = "RegressionAppraiser", Location = new Point(17, 17) });
        world.NPCInfoList.Add(new NPCInfo { Index = 3, MapIndex = map.Index, FileName = "CompareOperatorsExample",
            Name = "RegressionCompare", Location = new Point(15, 17) });
        world.NPCIndex = 3;
        if (profile == "asset-limits")
        {
            world.NPCInfoList.Add(new NPCInfo { Index = 4, MapIndex = map.Index, FileName = "AssetLimits",
                Name = AssetGuide, Location = new Point(15, 13) });
            world.NPCIndex = 4;
        }

        if (profile == "et-queries")
        {
            world.NPCInfoList.Add(new NPCInfo { Index = 4, MapIndex = map.Index, FileName = "EtQueries",
                Name = "ET 查询验收", Location = new Point(16, 13) });
            world.NPCIndex = 4;
        }

        var sword = new ItemInfo { Index = Sword, Name = "RegressionSword", Type = ItemType.Weapon,
            StartItem = true, Durability = profile == "wearable-zero" ? (ushort)1 : (ushort)50000,
            Price = 30, NeedIdentify = profile != "wearable-zero" };
        if (profile is "et-permanent-elements" or "et-timed-elements") sword.Stats[Stat.HPRatePercent] = 5;
        sword.Stats[Stat.MinDC] = profile == "et-death" ? 25 : 5;
        sword.Stats[Stat.MaxDC] = sword.Stats[Stat.MinDC];
        if (profile == "et-death" || playerDrop) sword.Stats[Stat.Accuracy] = 100;
        if (playerDrop) sword.Stats[Stat.MinDC] = sword.Stats[Stat.MaxDC] = 50;
        if (profile == "et-custom-elements") sword.Stats[Stat.EtCustom11] = 4;
        var potion = new ItemInfo { Index = Potion, Name = "RegressionPotion", Type = ItemType.Potion,
            StartItem = true, StackSize = profile is "et-queries" or "et-give-origin" or "et-mail-stack" or "death-table-stack" or "refine-partial" ? (ushort)10 : (ushort)1, Price = 2 };
        potion.GlobalDropNotify = profile == "drop-chat-style" || noticeTemplate;
        potion.Stats[Stat.HP] = 20;
        world.ItemInfoList.AddRange([sword, potion]);
        if (profile is "qa-boss-timer" or "personal-store" or "grant-errors" or "mail-diagnostics")
        {
            world.ItemInfoList.Add(new ItemInfo { Index = 50, Name = "QaDuplicateA", Type = ItemType.Potion, Price = 1 });
            world.ItemInfoList.Add(new ItemInfo { Index = 51, Name = "QaDuplicateB", Type = ItemType.Potion, Price = 1 });
            world.ItemIndex = 51;
        }
        else world.ItemIndex = Potion;
        if (profile == "early-features")
        {
            world.ItemInfoList.Add(new ItemInfo { Index = 40, Name = "QaEarlyHat", Type = ItemType.Hat, StartItem = true, Durability = 30000 });
            world.ItemInfoList.Add(new ItemInfo { Index = 41, Name = "QaEarlyMedal", Type = ItemType.Medal, StartItem = true, Durability = 30000 });
            world.ItemInfoList.Add(new ItemInfo { Index = 42, Name = "QaEarlyStone", Type = ItemType.CraftingMaterial, StackSize = 10, Price = 1 });
            world.ItemIndex = 42;
        }
        if (profile == "npc-equipment-slots")
        {
            world.ItemInfoList.Add(new ItemInfo { Index = EquipmentMedal, Name = "QaEquipMedal", Type = ItemType.Medal,
                StartItem = true, Durability = 30000 });
            world.ItemIndex = EquipmentMedal;
            File.WriteAllText(Path.Combine(Settings.ConfigPath, "ExtraEquip.ini"), "[ExtraEquip]\nEnabled=True\n[Slot1]\nName=勋章\nTypes=Medal\n");
            File.WriteAllText(Path.Combine(Settings.ConfigPath, "BagSlots.ini"), "[BagSlots]\nEnabled=True\n[Slot1]\nName=药品槽\nItems=RegressionPotion\n");
            ExtraEquipConfig.Load();
            BagSlotConfig.Load();
        }
        if (profile == "et-bag-reward")
        {
            world.ItemInfoList.Add(new ItemInfo { Index = 36, Name = "QaRecycleStone", Type = ItemType.Potion, StackSize = 10, Price = 1 });
            world.ItemInfoList.Add(new ItemInfo { Index = 37, Name = "QaProtected", Type = ItemType.Helmet, Bind = BindMode.DontSell, Price = 1 });
            world.ItemIndex = 37;
        }
        if (profile == "et-recycle-presets")
        {
            world.ItemInfoList.Add(new ItemInfo { Index = 36, Name = "QaRecycleHelm", Type = ItemType.Helmet, Price = 1 });
            world.ItemIndex = 36;
        }
        if (profile == "auto-potion-presets")
        {
            var large = new ItemInfo { Index = 34, Name = "PresetLargePotion", Type = ItemType.Potion, StartItem = true, Price = 6 };
            large.Stats[Stat.HP] = 70;
            var restricted = new ItemInfo { Index = 35, Name = "PresetLevelPotion", Type = ItemType.Potion, StartItem = true,
                Price = 9, RequiredType = RequiredType.Level, RequiredAmount = 50 };
            restricted.Stats[Stat.HP] = 90;
            world.ItemInfoList.AddRange([large, restricted]);
            world.ItemIndex = 35;
        }
        if (profile == "et-item-fields")
        {
            sword.Image = 320;
            sword.Shape = 4;
            sword.Weight = 9;
            world.ItemInfoList.Add(new ItemInfo { Index = 34, Name = "RegressionFieldArmour",
                Type = ItemType.Armour, StartItem = true, Shape = 2, Image = 321, Durability = 25000 });
            world.ItemIndex = 34;
        }
        if (profile == "et-teleport")
        {
            world.ItemInfoList.Add(new ItemInfo { Index = 33, Name = "RegressionTeleportRing", Type = ItemType.Ring,
                StartItem = true, Durability = 5000, Unique = SpecialItemMode.Teleport });
            world.ItemIndex = 33;
        }
        if (profile == "et-pierce-rings")
        {
            foreach (var (index, mode) in new[] { (51, SpecialItemMode.Protection), (52, SpecialItemMode.Revival) })
                world.ItemInfoList.Add(new ItemInfo { Index = index, Name = "QaRing" + index, Type = ItemType.Ring,
                    Durability = 5000, StartItem = true, Unique = mode, Bind = BindMode.DontDeathdrop });
        }
        if (profile is "status-controls" or "et-hit-elements")
        {
            world.ItemInfoList.Add(new ItemInfo { Index = 33, Name = "StatusTestFireBall", Type = ItemType.Book,
                StartItem = true, Shape = (byte)Spell.FireBall, Durability = 1 });
            world.ItemIndex = 33;
            world.MagicInfoList.Add(new MagicInfo { Name = "FireBall", Spell = Spell.FireBall, Level1 = 1,
                BaseCost = 1, PowerBase = 20, MPowerBase = (ushort)(profile == "et-hit-elements" ? 0 : 5), Range = 9 });
        }
        if (profile == "skill-delay")
        {
            foreach (var (id, spell) in new[] { (57, Spell.FireBall), (58, Spell.Fencing) })
            {
                world.ItemInfoList.Add(new ItemInfo { Index = id, Name = "QaBook" + id, Type = ItemType.Book,
                    StartItem = true, Shape = (byte)spell, Durability = 1 });
                world.MagicInfoList.Add(new MagicInfo { Name = spell.ToString(), Spell = spell, Level1 = 1,
                    BaseCost = 1, PowerBase = 20, Range = 9, DelayBase = 3300, DelayReduction = 1500 });
            }
            world.ItemIndex = 58;
        }
        if (profile == "npc-layout-more")
            world.ItemInfoList.Add(new ItemInfo { Index = 60, Name = "验收灵符", Type = ItemType.Amulet, Image = 7, StackSize = 1, Durability = 1000 });
        if (profile == "npc-role-tokens")
        {
            ItemType[] types = [ItemType.Weapon, ItemType.Armour, ItemType.Helmet, ItemType.Torch, ItemType.Necklace, ItemType.Bracelet, ItemType.Bracelet, ItemType.Ring, ItemType.Ring, ItemType.Amulet, ItemType.Belt, ItemType.Boots, ItemType.Stone, ItemType.Mount];
            string[] names = ["验收战刀", "验收布甲", "验收头盔", "验收火把", "验收项链", "验收左镯", "验收右镯", "验收左戒", "验收右戒", "验收灵符", "验收腰带", "验收布靴", "验收宝石", "验收坐骑"];
            for (int id = 1; id <= 2; id++)
            {
                var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = $"QaAccount{id:D3}",
                    Password = Lab.Password, Gold = (uint)(100 + id), Credit = (uint)(11 * id) };
                var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = $"QaRole{id:D3}",
                    Class = id == 1 ? MirClass.Warrior : MirClass.Wizard, AccountInfo = account, CreationIP = "127.0.0.1",
                    CreationDate = DateTime.UtcNow, Level = 10, Heroes = new HeroInfo[1] };
                if (id == 1)
                {
                    for (int i = 0; i < names.Length; i++)
                    {
                        var piece = new ItemInfo { Index = 51 + i, Type = types[i], Name = names[i], Durability = 3000 };
                        world.ItemInfoList.Add(piece);
                        role.Equipment[i] = world.CreateFreshItem(piece);
                    }
                    world.ItemIndex = 64;
                    role.Mail.Add(new MailInfo(role.Index) { Sender = "验收", DateSent = DateTime.UtcNow, Gold = 3 });
                }
                account.Characters.Add(role);
                world.AccountList.Add(account);
            }
        }
        if (profile == "et-field-resists")
        {
            foreach (var (id, spell) in new[] { (53, Spell.FireWall), (54, Spell.ElectricShock), (55, Spell.FireBall) })
            {
                world.ItemInfoList.Add(new ItemInfo { Index = id, Name = "WardBook" + id, Type = ItemType.Book,
                    StartItem = true, Shape = (byte)spell, Durability = 1 });
                world.MagicInfoList.Add(new MagicInfo { Name = spell.ToString(), Spell = spell, Level1 = 1,
                    BaseCost = 1, PowerBase = 20, Range = 9 });
            }
            world.ItemIndex = 55;
        }
        if (profile == "chat-extra-style")
        {
            world.ItemInfoList.Add(new ItemInfo { Index = 50, Name = "QaMapHorn", Type = ItemType.Scroll,
                Shape = 8, Durability = 1, StackSize = 1 });
            world.ItemInfoList.Add(new ItemInfo { Index = 51, Name = "QaServerHorn", Type = ItemType.Scroll,
                Shape = 9, Durability = 1, StackSize = 1 });
            world.ItemIndex = 51;
        }
        if (profile == "world-coordinates")
        {
            world.ItemInfoList.Add(new ItemInfo { Index = 33, Name = "CoordinateTestScroll", Type = ItemType.Scroll,
                StartItem = true, Shape = 1, Durability = 1, StackSize = 1 });
            world.ItemIndex = 33;
        }
        if (profile is "shop-assets" or "shop-description" || etShop)
        {
            world.GameShopList.Add(new GameShopItem
            {
                GIndex = 1, ItemIndex = potion.Index, Info = potion, Count = 1, Stock = 2,
                GoldPrice = 31, CreditPrice = 11, CanBuyGold = true, CanBuyCredit = true
            });
            world.GameshopIndex = 1;
            if (etShop || profile == "shop-description")
            {
                var secondProduct = etShop ? sword : potion;
                world.GameShopList.Add(new GameShopItem
                {
                    GIndex = 2, ItemIndex = secondProduct.Index, Info = secondProduct, Count = 1,
                    GoldPrice = 33, CreditPrice = 13, CanBuyGold = true, CanBuyCredit = true
                });
                world.GameshopIndex = 2;
            }
        }

        var monster = new MonsterInfo { Index = 1, Name = "RegressionHen", Image = Monster.Hen,
            Level = profile == "monster-level-display" ? (ushort)17 : (ushort)1,
            ViewRange = 1, MoveSpeed = ushort.MaxValue, DropPath = "RegressionHen" };
        monster.Stats[Stat.HP] = 1;
        if (killExperience) monster.Experience = 100;
        if (profile == "level-rates") monster.Experience = 150;
        if (profile == "et-death-monster")
        {
            monster.AI = 4;
            monster.ViewRange = 4;
            monster.MoveSpeed = 600;
            monster.AttackSpeed = 500;
            monster.Stats[Stat.HP] = 300;
            monster.Stats[Stat.MinDC] = 150;
            monster.Stats[Stat.MaxDC] = 150;
            monster.Stats[Stat.Accuracy] = 100;
        }
        world.MonsterInfoList.Add(monster);
        world.MonsterIndex = 1;
        if (profile == "m2-monster-speech")
        {
            var speaker = new MonsterInfo { Index = 2, Name = "QaSpeechSpider", Image = Monster.Hen,
                Level = 4, AI = 4, ViewRange = 5, MoveSpeed = 1500, AttackSpeed = 700 };
            speaker.Stats[Stat.HP] = 30;
            speaker.Stats[Stat.MinDC] = 3;
            speaker.Stats[Stat.MaxDC] = 3;
            world.MonsterInfoList.Add(speaker);
            world.MonsterIndex = 2;
        }
        if (profile == "et-spawn-control")
        {
            world.MonsterInfoList.Add(new MonsterInfo { Index = 2, Name = "EtScriptHen", Image = Monster.Hen,
                AI = 0, Level = 2, MoveSpeed = ushort.MaxValue });
            world.MonsterInfoList.Add(new MonsterInfo { Index = 3, Name = "EtProtectedHen", Image = Monster.Hen,
                AI = 0, Level = 2, MoveSpeed = ushort.MaxValue });
            world.MonsterInfoList.Add(new MonsterInfo { Index = 4, Name = "EtLargeHen", Image = Monster.Hen,
                AI = 0, Level = 20, MoveSpeed = ushort.MaxValue });
            foreach (var added in world.MonsterInfoList.Skip(1))
                added.Stats[Stat.HP] = 5;
            world.MonsterIndex = 4;
            world.RespawnTick.BaseSpawnRate = 1;
            world.RespawnTick.Respawn[0].DelayLoss = 0.01;
        }
        if (profile == "et-move-monsters")
        {
            // Tree AI cannot wander, regenerate or chase mid-assertion.
            foreach (var (name, level, movable) in new[] { ("QaPullLow", 2, true), ("QaPullHigh", 20, true), ("QaPullFixed", 2, false), ("QaPullRow", 2, true) })
            {
                var target = new MonsterInfo { Index = ++world.MonsterIndex, Name = name,
                    Image = Monster.Hen, AI = 3, Level = (ushort)level, CanPush = movable };
                target.Stats[Stat.HP] = 100;
                world.MonsterInfoList.Add(target);
            }
            var active = new MonsterInfo { Index = ++world.MonsterIndex, Name = "QaPullActive",
                AI = 4, Image = Monster.Hen, Level = 2, ViewRange = 3, MoveSpeed = ushort.MaxValue, AttackSpeed = 700 };
            active.Stats[Stat.HP] = 50;
            active.Stats[Stat.MinDC] = active.Stats[Stat.MaxDC] = 1;
            world.MonsterInfoList.Add(active);
        }
        if (profile == "et-field-resists")
        {
            var protectedTarget = new MonsterInfo { Index = ++world.MonsterIndex, Name = "WardTree", Image = Monster.Hen,
                AI = 3, Level = 1, CanTame = true };
            protectedTarget.Stats[Stat.HP] = 1500;
            protectedTarget.Stats[Stat.EtResistTame] = 100;
            world.MonsterInfoList.Add(protectedTarget);
            var spider = new MonsterInfo { Index = ++world.MonsterIndex, Name = "WardSpider", Image = Monster.Hen,
                AI = 85, Level = 3, ViewRange = 9, MoveSpeed = ushort.MaxValue, AttackSpeed = 600 };
            spider.Stats[Stat.HP] = 1500;
            spider.Stats[Stat.MinMC] = spider.Stats[Stat.MaxMC] = 15;
            spider.Stats[Stat.Accuracy] = 180;
            world.MonsterInfoList.Add(spider);
        }
        if (profile == "et-escape-monsters")
        {
            foreach (string name in new[] { "QaFixed", "QaRunner" })
            {
                var target = new MonsterInfo { Index = ++world.MonsterIndex, Name = name, Level = 2,
                    Image = Monster.Hen, AI = (byte)(name == "QaFixed" ? 3 : 0),
                    MoveSpeed = 350, AttackSpeed = 500, ViewRange = 5 };
                target.Stats[Stat.HP] = 100;
                world.MonsterInfoList.Add(target);
            }
        }
        if (profile == "monster-worker")
        {
            var watcher = new MonsterInfo { Index = ++world.MonsterIndex, Name = "QaWatcher", Image = Monster.Hen,
                AI = 3, Level = 2, CanTame = true, MoveSpeed = 1000, AttackSpeed = 1200, ViewRange = 1 };
            watcher.Stats[Stat.HP] = 100;
            world.MonsterInfoList.Add(watcher);
            Scenarios.CheckMonsterCursor(world);
        }
        if (profile is not ("et-castle-events" or "et-move-monsters" or "et-escape-monsters" or "monster-worker"))
            map.Respawns.Add(new RespawnInfo { MonsterIndex = monster.Index, Count = 1, Delay = 1,
                RespawnIndex = 1, Location = new Point(23, 15), RespawnTicks = (ushort)(profile == "et-spawn-control" ? 1 : 0) });
        world.RespawnIndex = 1;

        if (profile == "duel")
            File.WriteAllText("Configs/DuelArenas.json", """["regression"]""");

        if (profile == "et-castle-events")
        {
            var palace = new MapInfo { Index = 2, FileName = "regression-palace", Title = "验收皇宫", Fight = true };
            world.MapInfoList.Add(palace);
            world.MapIndex = palace.Index;
            map.Movements.Add(new MovementInfo { MapIndex = palace.Index, Source = new Point(24, 15),
                Destination = new Point(15, 15) });
            world.ConquestInfoList.Add(new ConquestInfo { Index = 3, Name = "ET验收沙城", MapIndex = map.Index,
                PalaceIndex = palace.Index, Location = new Point(15, 15), Size = 3, WarLength = 5, Game = ConquestGame.CapturePalace });
            world.ConquestIndex = 3;
            WriteMap(Path.Combine(Settings.MapPath, "regression-palace.map"));
            world.NPCInfoList.Add(new NPCInfo { Index = 4, MapIndex = palace.Index, FileName = "RegressionGuide",
                Name = "RegressionGuide", Location = new Point(16, 15) });
            world.NPCIndex = 4;
        }
        if (cross)
        {
            var palace = new MapInfo { Index = 2, FileName = "regression-palace", Title = "跨服验收皇宫", Fight = true };
            world.MapInfoList.Add(palace);
            world.MapIndex = palace.Index;
            map.Movements.Add(new MovementInfo { MapIndex = palace.Index, Source = new Point(26, 25),
                Destination = new Point(25, 25) });
            world.ConquestInfoList.Add(new ConquestInfo { Index = 1, MapIndex = map.Index, PalaceIndex = palace.Index,
                Name = "自动验收沙城", FullMap = true, Location = new Point(25, 25), Size = 8 });
            world.ConquestIndex = 1;
            if (profile == "cross-center") world.RespawnTick.CurrentTickcounter = 77; // 中心服和本区的开服时间不同
            ConfigureCrossSiege(profile);
            WriteMap(Path.Combine(Settings.MapPath, "regression-palace.map"));
        }
        if (profile == "chat-extra-style")
        {
            world.MapInfoList.Add(new MapInfo { Index = 2, FileName = "regression-route", Title = "喊话范围核对" });
            world.MapIndex = 2;
            WriteMap(Path.Combine(Settings.MapPath, "regression-route.map"));
        }
        if (profile is "et-routes" or "et-map-triggers" or "et-teleport")
        {
            var destination = new MapInfo { Index = 2, FileName = "regression-route", Title = "验收连接目标", Fight = true, NoRecall = profile == "et-teleport" };
            world.MapInfoList.Add(destination);
            world.MapIndex = destination.Index;
            world.NPCInfoList.Add(new NPCInfo { Index = 4, FileName = "EtRoute", MapIndex = map.Index,
                Name = "验收连接点", Location = new Point(15, 13) });
            world.NPCIndex = 4;
            WriteMap(Path.Combine(Settings.MapPath, $"{destination.FileName}.map"));
        }
        if (profile == "et-timers")
        {
            world.NPCInfoList.Add(new NPCInfo { Index = 4, FileName = "EtTimer", MapIndex = map.Index,
                Name = "验收个人定时器", Location = new Point(15, 13) });
            world.NPCIndex = 4;
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "EtTimerDefault.txt"),
                Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        }
        if (sets)
        {
            var equipped = new[]
            {
                (EquipmentSlot.Weapon, ItemType.Weapon, ItemSet.Spirit),
                (EquipmentSlot.Armour, ItemType.Armour, ItemSet.Mundane),
                (EquipmentSlot.Helmet, ItemType.Helmet, ItemSet.Mundane),
                (EquipmentSlot.Necklace, ItemType.Necklace, ItemSet.TaoProtect),
                (EquipmentSlot.RingL, ItemType.Ring, ItemSet.WhiteGold),
            };
            for (int id = 1; id <= 2; id++)
            {
                var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = $"QaAccount{id:D3}",
                    Password = Lab.Password, Gold = 100 };
                var character = new CharacterInfo { Index = ++world.NextCharacterID, Name = $"QaRole{id:D3}",
                    Class = MirClass.Warrior, CreationIP = "127.0.0.1", CreationDate = DateTime.UtcNow,
                    Level = 10, Heroes = new HeroInfo[1], AccountInfo = account };
                if (id == 1)
                {
                    for (int i = 0; i < equipped.Length; i++)
                    {
                        var (slot, type, set) = equipped[i];
                        var piece = new ItemInfo { Index = 40 + i, Name = $"QaSet{i}", Type = type, Set = set, Durability = 3000 };
                        world.ItemInfoList.Add(piece);
                        character.Equipment[(int)slot] = world.CreateFreshItem(piece);
                    }
                }
                account.Characters.Add(character);
                world.AccountList.Add(account);
            }
        }
        if (death)
        {
            var necklace = new ItemInfo { Index = 31, Name = "验收项链", Type = ItemType.Necklace, Durability = 3000 };
            var bracelet = new ItemInfo { Index = 32, Name = "验收绑定手镯", Type = ItemType.Bracelet, Durability = 3000,
                Bind = BindMode.DontDeathdrop };
            if (ownProtection) necklace.Stats[Stat.EtItemProtection] = 40;
            world.ItemInfoList.AddRange([necklace, bracelet]);
            for (int id = 1; id <= 2; id++)
            {
                var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = $"QaAccount{id:D3}",
                    Password = Lab.Password, Gold = 100 };
                var character = new CharacterInfo { Index = ++world.NextCharacterID, Name = $"QaRole{id:D3}",
                    Class = MirClass.Warrior, CreationIP = "127.0.0.1", CreationDate = DateTime.UtcNow,
                    Level = 10, Heroes = new HeroInfo[1], AccountInfo = account, PKPoints = 300 };
                character.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(sword);
                character.Equipment[(int)EquipmentSlot.Necklace] = world.CreateFreshItem(necklace);
                character.Equipment[(int)EquipmentSlot.BraceletL] = world.CreateFreshItem(bracelet);
                character.Inventory[0] = world.CreateFreshItem(potion);
                character.Inventory[1] = world.CreateFreshItem(potion);
                if (profile == "death-table-white") character.PKPoints = 0;
                if (profile == "death-table-stack") character.Inventory[0].Count = 5;
                if (pkLevel)
                {
                    account.AdminAccount = id == 1;
                    character.Level = (ushort)(id == 1 ? 12 : 10);
                    character.Experience = 63;
                }
                if (ownProtection) character.Inventory[0].AddedStats[Stat.EtItemProtection] = 100;
                account.Characters.Add(character);
                world.AccountList.Add(account);
            }
        }
        if (smith)
        {
            sword.RequiredAmount = 10;
            var ore = new ItemInfo { Index = 33, Name = "QaOre", Type = ItemType.Ore, Durability = 5000 };
            var materials = new[] { Stat.MaxDC, Stat.MaxSC, Stat.MaxMC }.Select((stat, i) =>
            {
                var ring = new ItemInfo { Index = 34 + i, Name = "QaRing" + i, Type = ItemType.Ring, Durability = 3000 };
                ring.Stats[stat] = 5;
                return ring;
            }).ToArray();
            world.ItemInfoList.Add(ore);
            world.ItemInfoList.AddRange(materials);
            world.ItemIndex = 36;
            for (int id = 1; id <= 2; id++)
            {
                var owner = new AccountInfo { Index = ++world.NextAccountID, AccountID = $"QaAccount{id:D3}", Password = Lab.Password, Gold = 1000 };
                var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = $"QaRole{id:D3}", AccountInfo = owner,
                    CreationIP = "127.0.0.1", CreationDate = DateTime.UtcNow, Level = 10, Heroes = new HeroInfo[1] };
                role.Inventory[0] = world.CreateFreshItem(sword);
                if ((profile is "smith-protection" or "smith-count") && id == 1)
                {
                    role.Inventory[0].RefineAdded = 1;
                    role.Inventory[0].RefinedValue = RefinedValue.DC;
                    role.Inventory[0].RefineSuccessChance = 0;
                }
                if (profile == "smith-limits" && id == 2) role.Inventory[0].AddedStats[Stat.MaxDC] = 2;
                if (profile == "smith-expiry") role.Inventory[0].AddedStats[Stat.Luck] = 1;
                role.Inventory[1] = world.CreateFreshItem(materials[profile == "smith-limits" ? id == 1 ? 2 : 0 : id - 1]);
                role.Inventory[2] = world.CreateFreshItem(ore);
                owner.Characters.Add(role);
                world.AccountList.Add(owner);
            }
        }
        ItemInfo accessory = null;
        if (refine)
        {
            accessory = new ItemInfo { Index = 33, Name = "验收精炼项链", Type = ItemType.Necklace, Durability = 3000 };
            world.ItemInfoList.Add(accessory);
        }
        if (profile == "et-equipment-sockets")
        {
            var socket = new ItemInfo { Index = 35, Name = "验收镶嵌青宝石", Type = ItemType.Socket, Shape = 1, Durability = 3000 };
            socket.Stats[Stat.MaxDC] = 3;
            world.ItemInfoList.Add(socket);
            world.ItemIndex = Math.Max(world.ItemIndex, socket.Index);
            for (int id = 1; id <= 2; id++)
            {
                var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = $"QaAccount{id:D3}",
                    Password = Lab.Password, Gold = StartingGold };
                var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = $"QaRole{id:D3}", Class = MirClass.Warrior,
                    CreationIP = "127.0.0.1", CreationDate = DateTime.UtcNow, Level = 10, Heroes = new HeroInfo[1], AccountInfo = account };
                var weapon = world.CreateFreshItem(sword);
                weapon.GemCount = 2;
                weapon.AddedStats[Stat.MaxDC] = 7;
                role.Equipment[(int)EquipmentSlot.Weapon] = weapon;
                role.Inventory[0] = world.CreateFreshItem(socket);
                account.Characters.Add(role);
                world.AccountList.Add(account);
            }
        }
        if (etTakeOn || etTakeOff)
            world.ItemInfoList.Add(new ItemInfo { Index = 34, Name = "验收拦截布甲", Type = ItemType.Armour,
                StartItem = true, Durability = 3000 });
        if (etTakeOff)
            world.ItemInfoList.Add(new ItemInfo { Index = 35, Name = "验收换装铁剑", Type = ItemType.Weapon,
                StartItem = true, Durability = 3000 });
        if (profile == "quality-tables")
        {
            var types = new[] { ItemType.Armour, ItemType.Necklace, ItemType.Bracelet, ItemType.Ring, ItemType.Helmet, ItemType.Boots, ItemType.Belt, ItemType.Shield, ItemType.Mount, ItemType.Necklace, ItemType.Ring, ItemType.Ring, ItemType.Bracelet, ItemType.Helmet, ItemType.Potion };
            for (int i = 0; i < types.Length; i++)
                world.ItemInfoList.Add(new ItemInfo { Index = 51 + i, Name = $"QaTable{i + 51}", Type = types[i], Durability = 16000 });
            world.ItemIndex = 65;
        }
        if (profile == "element-rolls")
        {
            world.ItemInfoList.Add(new ItemInfo { Index = 47, Name = "RollNecklace", Type = ItemType.Necklace, Durability = 18000 });
            world.ItemInfoList.Add(new ItemInfo { Index = 48, Name = "RollHelmet", Type = ItemType.Helmet, Durability = 18000 });
            world.ItemInfoList.Add(new ItemInfo { Index = 49, Name = "RollRing", Type = ItemType.Ring, Durability = 18000 });
            world.ItemIndex = 49;
        }
        // 从空目录建区时先生成世界库，再统一写入预置账号。
        world.SaveDB();
        if (FixtureProfile.Find(profile) is { } extra)
        {
            extra.World(world);
            world.SaveDB(); //没加东西就不再存：多存一次会留下备份，「首次建库」那类场景就不是空目录了
        }
        Check.That(File.Exists(Envir.DatabasePath), "验收世界库没有生成");
        if (world.AccountList.Count > 0) world.SaveAccounts();
        if (profile is "auction-expiry" or "auction-expiry-disabled") SeedExpiredAuctions(world, sword);
        if (profile.StartsWith("archive-", StringComparison.Ordinal)) Scenarios.SetupRoleProbe(world, profile);
        if (profile is "gm-equipped-binding" or "chat-extra-style" or "tooltip-display" or "console-page" or "equipment-names")
        {
            var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = "QaAccount002",
                Password = Lab.Password, Gold = StartingGold, AdminAccount = true };
            var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = "QaRole002", Level = 10,
                Class = MirClass.Warrior, AccountInfo = account, Heroes = new HeroInfo[1], CreationDate = DateTime.UtcNow,
                CreationIP = "127.0.0.1", CurrentMapIndex = map.Index, CurrentLocation = new Point(16, 15),
                BindMapIndex = map.Index, BindLocation = new Point(16, 15) };
            account.Characters.Add(role);
            world.AccountList.Add(account);
            world.SaveAccounts();
        }
        if (refine)
        {
            for (int id = 1; id <= 2; id++)
            {
                var owner = new AccountInfo { Index = ++world.NextAccountID, AccountID = $"QaAccount{id:D3}",
                    Password = Lab.Password, Gold = 767 };
                var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = $"QaRole{id:D3}",
                    Class = MirClass.Warrior, CreationIP = "127.0.0.1", CreationDate = DateTime.UtcNow,
                    Level = 10, Heroes = new HeroInfo[1], AccountInfo = owner };
                var weapon = world.CreateFreshItem(sword);
                weapon.AddedStats[Stat.MaxDC] = 3;
                weapon.RefinedValue = RefinedValue.DC;
                weapon.RefineSuccessChance = 0;
                weapon.RefineAdded = 1;
                role.Inventory[0] = weapon;
                var necklace = world.CreateFreshItem(accessory);
                necklace.RefinedValue = RefinedValue.DC;
                necklace.RefineAdded = 1;
                role.Inventory[3] = necklace;
                if (profile == "refine-partial")
                {
                    role.Inventory[1] = world.CreateFreshItem(potion);
                    role.Inventory[1].Count = (ushort)(id == 1 ? 3 : 1);
                }
                else if (id == 1)
                {
                    role.Inventory[1] = world.CreateFreshItem(potion);
                    role.Inventory[2] = world.CreateFreshItem(potion);
                }
                owner.Characters.Add(role);
                world.AccountList.Add(owner);
            }
            world.SaveAccounts();
        }
        if (profile.StartsWith("load-", StringComparison.Ordinal) &&
            int.TryParse(profile.AsSpan(5), out int accounts) && accounts is >= 2 and <= 50)
        {
            for (int id = 1; id <= accounts; id++)
            {
                var owner = new AccountInfo { Index = ++world.NextAccountID,
                    AccountID = $"QaAccount{id:D3}", Password = Lab.Password };
                owner.Characters.Add(new CharacterInfo
                {
                    Index = ++world.NextCharacterID, Name = $"QaRole{id:D3}", Class = MirClass.Warrior,
                    CreationIP = "127.0.0.1", CreationDate = DateTime.UtcNow, Heroes = new HeroInfo[1],
                    AccountInfo = owner
                });
                world.AccountList.Add(owner);
            }
            world.SaveAccounts();
        }
        WriteMap(Path.Combine(Settings.MapPath, "regression.map"), profile == "et-routes" ? (short)30 : (short)96);

        Directory.CreateDirectory("Localization/Chinese");
        File.WriteAllText("Localization/Chinese/Maps.txt", $"regression\t{Title}\n");
        File.WriteAllText("Localization/Chinese/NPCs.txt", $"RegressionGuide\t{Guide}\nRegressionAppraiser\t{Appraiser}\nRegressionCompare\t{Comparator}\n");
        File.WriteAllText("Localization/Chinese/Items.txt", "RegressionSword\t验收木剑\nRegressionPotion\t验收药水\n");
        if (profile == "npc-equipment-slots")
            File.AppendAllText("Localization/Chinese/Items.txt", "QaEquipMedal\t验收勋章\n");
        if (profile == "auto-potion-presets")
            File.AppendAllText("Localization/Chinese/Items.txt", "PresetLargePotion\t验收大红药\nPresetLevelPotion\t验收高等级药\n");
        File.WriteAllText("Localization/Chinese/Monsters.txt", "RegressionHen\t验收鸡\n");
        File.WriteAllText("Localization/Chinese/NPCDialog.txt", "Welcome to regression.\t欢迎来到自动验收区。\n");
        string fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        foreach (string script in new[] { "RegressionGuide.txt", "EquipmentAppraisalExample.txt", "CompareOperatorsExample.txt", "AssetLimits.txt", "EtQueries.txt", "EtRoute.txt", "EtRoute-regression.txt", "EtTimer.txt" })
            File.Copy(Path.Combine(fixtures, script), Path.Combine(Settings.NPCPath, script));
        if (profile == "et-flow")
        {
            File.Copy(Path.Combine(fixtures, "EtFlowGuide.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
            File.Copy(Path.Combine(fixtures, "EtFlow.txt"), Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        }
        if (profile == "et-experience")
        {
            File.Copy(Path.Combine(fixtures, "EtExperienceGuide.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
            File.Copy(Path.Combine(fixtures, "EtExperience.txt"), Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        }
        if (profile == "early-features")
            File.Copy(Path.Combine(fixtures, "EarlyFeatures.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "dungeon-commands")
        {
            File.Copy(Path.Combine(fixtures, "DungeonGuide.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
            File.Copy(Path.Combine(fixtures, "DungeonDefault.txt"), Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        }
        if (profile == "et-teleport")
        {
            File.Copy(Path.Combine(fixtures, "EtTeleportGuide.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
            File.Copy(Path.Combine(fixtures, "EtTeleport.txt"), Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        }
        if (profile == "item-amounts")
            File.Copy(Path.Combine(fixtures, "ItemAmounts.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-item-fields")
            File.Copy(Path.Combine(fixtures, "EtItemFieldsGuide.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-stall")
        {
            File.Copy(Path.Combine(fixtures, "EtStallGuide.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
            File.Copy(Path.Combine(fixtures, "EtStallQf.txt"),
                Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        }
        if (profile == "status-controls")
            File.Copy(Path.Combine(fixtures, "StatusControlsGuide.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "world-coordinates")
            File.Copy(Path.Combine(fixtures, "WorldCoordinatesGuide.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (etTakeOn)
        {
            File.Copy(Path.Combine(fixtures, "EtTakeOnGuide.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
            File.Copy(Path.Combine(fixtures, "EtTakeOn.txt"),
                Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        }
        if (profile is "et-upgrade-reset" or "et-upgrade-break")
        {
            File.Copy(Path.Combine(fixtures, "EtUpgradeGuide.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
            File.Copy(Path.Combine(fixtures, "EtUpgrade.txt"), Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        }
        if (profile is "et-death" or "et-death-monster")
        {
            File.Copy(Path.Combine(fixtures, "EtDeathGuide.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
            File.Copy(Path.Combine(fixtures, "EtDeath.txt"), Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        }
        if (profile == "et-player-vars")
        {
            File.Copy(Path.Combine(fixtures, "EtHumanVars.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
            string directory = Path.Combine(Settings.EnvirPath, "QuestDiary");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "EtRankingInput.ini"),
                "[QaRole001]\n累计积分=17\n[QaRole002]\n累计积分=-4\n[QaHistory]\n累计积分=42\n");
        }
        if (profile == "et-give-origin")
        {
            File.Copy(Path.Combine(fixtures, "EtGiveGuide.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
            File.WriteAllText(Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"),
                "[@ETGIVE]\n#ACT\nLINKPICKUPITEM\nCHANGEITEMNAME -1 验收来源木剑\nLOCALMESSAGE \"QA-ET-GIFT-<$CURRTEMNAME>\" System\n");
        }
        if (profile == "et-pickup-hooks")
            File.Copy(Path.Combine(fixtures, "EtPickupHooks.txt"),
                Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        if (etTakeOff)
            File.Copy(Path.Combine(fixtures, "EtTakeOff.txt"),
                Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        if (etSetHooks)
            File.Copy(Path.Combine(fixtures, "EtSetHooks.txt"),
                Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        if (currency)
            File.Copy(Path.Combine(fixtures, "CurrencyIssuance.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (etShop)
        {
            File.Copy(Path.Combine(fixtures, "EtShopPrice.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
            File.WriteAllText(Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"),
                "[@ET购买商品物品]\n#ACT\nLOCALMESSAGE \"QA-SHOP-<$STR(S$ET购买商品名称)>\" System\n");
        }
        if (merchant || castleFinance)
            File.Copy(Path.Combine(fixtures, "MerchantPricing.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (death)
            File.Copy(Path.Combine(fixtures, playerDrop ? "EtPlayerDrop.txt" : ownProtection ? "EtDropProtection.txt" : etDeathEquipment ? "EtDeathEquipment.txt" : "DeathProtection.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (etDeathEquipment)
            File.Copy(Path.Combine(fixtures, "EtTakeOff.txt"),
                Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        if (profile == "et-move-monsters")
            File.Copy(Path.Combine(fixtures, "EtMoveMonsters.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "monster-worker")
            File.Copy(Path.Combine(fixtures, "MonsterWorker.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-escape-monsters")
            File.Copy(Path.Combine(fixtures, "EtEscapeMonsters.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-spawn-control")
            File.Copy(Path.Combine(fixtures, "EtSpawnControl.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "script-value-commands")
            File.Copy(Path.Combine(fixtures, "ScriptValueCommands.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "m2-monster-speech")
            File.Copy(Path.Combine(fixtures, "M2MonsterSpeech.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-remove-items")
            File.Copy(Path.Combine(fixtures, "EtRemoveItems.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-bag-reward")
            File.Copy(Path.Combine(fixtures, "EtBagReward.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "m2-character-balances")
            File.Copy(Path.Combine(fixtures, "M2Balances.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "npc-role-tokens")
            File.Copy(Path.Combine(fixtures, "NpcRoleTokens.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "npc-cosmetics")
            File.Copy(Path.Combine(fixtures, "NpcCosmetics.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "castle-overview")
            File.Copy(Path.Combine(fixtures, "CastleOverview.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-recycle-presets")
            File.Copy(Path.Combine(fixtures, "EtRecyclePresets.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-upgrade-count")
            File.Copy(Path.Combine(fixtures, "EtUpgradeCount.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-timed-elements")
            File.Copy(Path.Combine(fixtures, "EtTimedItemElements.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile is "et-mail" or "et-mail-stack" or "merge")
        {
            File.Copy(Path.Combine(fixtures, "EtMailRewards.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
            File.Copy(Path.Combine(fixtures, "EtMailTriggers.txt"),
                Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        }
        if (profile == "chat-extra-style")
            File.Copy(Path.Combine(fixtures, "ExtraChatColours.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-custom-elements")
            File.Copy(Path.Combine(fixtures, "EtCustomElements.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "visual-rules")
            File.Copy(Path.Combine(fixtures, "ScriptVisualFlow.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile is "level-config" or "level-ceiling" or "level-rates")
            File.Copy(Path.Combine(fixtures, "LevelRules.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "skill-delay")
            File.Copy(Path.Combine(fixtures, "SkillDelay.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "notice-pages")
            File.Copy(Path.Combine(fixtures, "NoticePages.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "weather-cycle")
            File.Copy(Path.Combine(fixtures, "WeatherAndLights.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "qa-boss-timer")
        {
            File.Copy(Path.Combine(fixtures, "BossTimer.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
            File.WriteAllLines(Path.Combine(Settings.EnvirPath, "QaBossInsert.txt"),
                ["; 底板说明｜开头占行", "", "[@External]", "#INCLUDE \"QaBossInclude.txt\" @Check", "", "#ELSEACT",
                 "CALLEX QaBossRoutine.txt @Child", "OPENBOSSTIMER 不该有参数", "LOCALMESSAGE \"QA-BOSS:OUT\" System"]);
            File.WriteAllLines(Path.Combine(Settings.EnvirPath,"QaBossInclude.txt"),
                ["; 第一行", "[@Check]", "{", "#IF", "", "CHKBOSSTIME RegressionHen < abc", "#ACT",
                 "LOCALMESSAGE \"QA-BOSS:WRONG\" System", "#ELSEACT", "LOCALMESSAGE \"QA-BOSS:IN\" System", "}"]);
            File.WriteAllLines(Path.Combine(Settings.EnvirPath,"QaBossRoutine.txt"),
                ["", "[@Child]", "; 注释", "#IF", "CHECKBOSSTIME 验收鸡 > abc", "#ACT", "RETURN 8", "#ELSEACT", "RETURN 2"]);
            File.AppendAllText("Localization/Chinese/Items.txt", "QaDuplicateA\t同名药水\nQaDuplicateB\t同名药水\n");
        }
        if (profile == "grant-errors")
            File.Copy(Path.Combine(fixtures, "GrantErrors.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "mail-diagnostics")
            File.Copy(Path.Combine(fixtures, "MailDiagnostic.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile is "personal-store" or "grant-errors" or "mail-diagnostics")
            File.AppendAllText("Localization/Chinese/Items.txt", "QaDuplicateA\t同名药水\nQaDuplicateB\t同名药水\n");
        if (profile == "personal-store")
            File.Copy(Path.Combine(fixtures, "PersonalStore.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-status-elements")
            File.Copy(Path.Combine(fixtures, "EtStatusResistance.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "player-attr-buff")
            File.Copy(Path.Combine(fixtures, "PlayerAttrBuff.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (killExperience)
            File.Copy(Path.Combine(fixtures, "EtKillExperienceBonus.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "auto-panel")
            File.Copy(Path.Combine(fixtures, "AutoPanel.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-hit-elements")
            File.Copy(Path.Combine(fixtures, "EtHitElements.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "quality-tables")
            File.Copy(Path.Combine(fixtures, "EquipmentQualityTables.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "element-rolls")
        {
            File.Copy(Path.Combine(fixtures, "EquipmentRolls.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        }
        if (profile == "tooltip-display")
            File.Copy(Path.Combine(fixtures, "TooltipDisplay.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-pierce-rings")
            File.Copy(Path.Combine(fixtures, "EtPierceRings.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-field-resists")
            File.Copy(Path.Combine(fixtures, "EtFieldResists.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "rank-text")
            File.Copy(Path.Combine(fixtures, "PersonalRanking.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "main-button-test")
        {
            File.Copy(Path.Combine(fixtures, "MainButtonScript.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
            File.WriteAllText(Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"),
                "[@_MainButton(入口)]\n#ACT\nLOCALMESSAGE \"QA-MAIN:CLICK\" System\n");
            File.WriteAllText("Configs/MainButtons.ini", """
                [MainButtons]
                Enabled=True
                ClickCooldown=400
                [Button1]
                Name=入口
                Text=默认入口
                [Button2]
                Name=活动
                Text=备用
                Show=False
                """);
            MainButtons.Load();
        }
        if (profile == "equipment-names")
            File.Copy(Path.Combine(fixtures, "EquipmentNames.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "box-added")
            File.Copy(Path.Combine(fixtures, "ItemBoxStats.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-dialogs")
            File.Copy(Path.Combine(fixtures, "EtClientDialogs.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-npc-fields")
        {
            var fields = Enumerable.Range(1, 40).Select(i =>
                $"<INPUTNUM:{i}:{25 + (i - 1) % 4 * 148}:{22 + (i - 1) / 4 * 22}:110:18:0:249:255:0:100:填写整数:数量:160>");
            var script = File.ReadAllText(Path.Combine(fixtures, "EtNpcFields.txt"));
            File.WriteAllText(Path.Combine(Settings.NPCPath, "RegressionGuide.txt"),
                script.Replace("%FORTY_FIELDS%", string.Join(Environment.NewLine, fields)));
        }
        if (profile == "npc-layout-more")
            File.Copy(Path.Combine(fixtures, "NpcLayoutMore.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-npc-input-prompts")
            File.Copy(Path.Combine(fixtures, "EtNpcInputPrompts.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "npc-equipment-slots")
            File.Copy(Path.Combine(fixtures, "NpcEquipmentSlots.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-permanent-elements")
            File.Copy(Path.Combine(fixtures, "EtPermanentItemElements.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "script-character-conditions")
            File.Copy(Path.Combine(fixtures, "ScriptCharacterConditions.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "script-identity-lists")
        {
            string diary = Path.Combine(Settings.EnvirPath, "QuestDiary");
            Directory.CreateDirectory(diary);
            void Seed(string file, string data) => File.WriteAllText(Path.Combine(diary, file), data);
            Seed("qa-role-ip.txt", "; QaRole002 127.0.0.2\nqarole001 127.0.0.*\nQaRole002 127.0.0.1\n");
            Seed("qa-account-ip.txt", "// QaAccount002 127.0.0.2\nqaaccount001\t127.0.0.1\nQaAccount002 127.0.0.3\n");
            Seed("qa-swords.txt", "木剑||铁剑|木剑");
            Seed("qa-rows.txt", "木剑|青铜剑\n铁剑||木剑");
            Seed("qa-multi.txt", " 甲::乙\r\n丙::::丁:: ");
            Seed("qa-invalid-key.txt", "不应写入\nQaMark\n" + new string('长', 257));
            Seed("qa-scores.txt", "[Red]\n积分=888\n[积分]\nBlue=-8\nRed=42\nGreen=42\nGold=9223372036854775807\n");
            Seed("qa-players.txt", "[Red]\n积分=42\n[Green]\n积分=42\n[Blue]\n积分=-8\n");
            Seed("qa-bad-scores.txt", "[积分]\nBlue=81\nblue=82\n");
            File.Copy(Path.Combine(fixtures, "IdentityLists.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        }
        if (profile == "script-text-files")
        {
            Directory.CreateDirectory(Settings.NameListPath);
            File.WriteAllText(Path.Combine(Settings.NameListPath, "qa-script-names.txt"), string.Empty);
            File.Copy(Path.Combine(fixtures, "ScriptTextFiles.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        }
        if (profile is "m2-character-numbers" or "m2-character-strings")
            File.Copy(Path.Combine(fixtures, "M2CharacterVariables.txt"), Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "m2-global-variables")
            File.Copy(Path.Combine(fixtures, "M2GlobalVariables.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-equipment-sockets")
            File.Copy(Path.Combine(fixtures, "EtEquipmentSocketsGuide.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "et-castle-events")
        {
            File.Copy(Path.Combine(fixtures, "EtCastleEventsGuide.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
            File.Copy(Path.Combine(fixtures, "EtCastleEventsHooks.txt"),
                Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        }
        if (profile == "script-instance-box")
            File.Copy(Path.Combine(fixtures, "ScriptItemInstanceBox.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (profile == "script-zone-name")
            File.Copy(Path.Combine(fixtures, "ScriptZoneName.txt"),
                Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), overwrite: true);
        if (smith)
            File.AppendAllText("Localization/Chinese/Items.txt", "QaOre\t验收矿石\nQaRing0\t验收重名首饰\nQaRing1\t验收重名首饰\n");
        if (smith)
            File.WriteAllText(Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), """
                [@Main]
                #SAY
                <精炼/@REFINE> <取回/@REFINECOLLECT> <试炼/@REFINECHECK>

                [@REFINE]
                #SAY
                放入材料

                [@REFINECOLLECT]
                #SAY
                取回原物

                [@REFINECHECK]
                #SAY
                试炼武器
                """);
        if (refine)
            File.WriteAllText(Path.Combine(Settings.NPCPath, "RegressionGuide.txt"),
                "[@Main]\n#SAY\n<试炼/@REFINECHECK>\n\n[@REFINECHECK]\n#SAY\n请选择要试炼的武器。\n");
        File.WriteAllText(Path.Combine(Settings.DropPath, "RegressionHen.txt"),
            profile is "element-rolls" or "quality-tables" ? "1/1 RegressionSword\n" :
            profile == "et-timed-elements" ? "1/100000000 RegressionPotion\n" : "1/1 RegressionPotion\n");
        FixtureProfile.Find(profile)?.Scripts();
        DisplayNames.Load("Localization/Chinese");
    }

    private static void SeedExpiredAuctions(Envir world, ItemInfo sword)
    {
        const uint price = 6000;
        var seller = MakeRole(1, MarketGold - 2 * Globals.AuctionCost);
        var buyer = MakeRole(2, MarketGold - ExpiryBid);
        var expiredAt = world.Now.AddDays(-Globals.ConsignmentLength).AddMinutes(-1);
        var noBid = new AuctionInfo(seller, world.CreateFreshItem(sword), price, MarketItemType.Auction)
        {
            ConsignmentDate = expiredAt
        };
        var withBid = new AuctionInfo(seller, world.CreateFreshItem(sword), price, MarketItemType.Auction)
        {
            ConsignmentDate = expiredAt,
            CurrentBuyerIndex = buyer.Index,
            CurrentBid = ExpiryBid
        };
        world.Auctions.AddLast(noBid);
        world.Auctions.AddLast(withBid);
        world.SaveAccounts();

        CharacterInfo MakeRole(int id, uint gold)
        {
            var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = $"QaAccount{id:D3}",
                Password = Lab.Password, Gold = gold };
            var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = $"QaRole{id:D3}",
                Class = MirClass.Warrior, CreationIP = "127.0.0.1", CreationDate = DateTime.UtcNow,
                Level = 10, Heroes = new HeroInfo[1], AccountInfo = account };
            account.Characters.Add(role);
            world.AccountList.Add(account);
            return role;
        }
    }

    private static void ConfigureCrossSiege(string profile)
    {
        bool center = profile == "cross-center";
        string zone = profile == "cross-origin-b" ? "B" : "A";
        var now = DateTime.Now;
        var start = now.AddSeconds(-now.Second).AddMinutes(now.Second > 35 ? 2 : 1);
        var shared = Path.GetFullPath(Path.Combine("..", "cross-ledger"));
        Directory.CreateDirectory(shared);
        File.WriteAllText("Configs/CrossSiege.ini", $"""
            [CrossSiege]
            Enabled=True
            Mode={(center ? "Center" : "Origin")}
            ZoneId={(center ? "C" : zone)}
            AllowedZones=A,B
            SharedDirectory={shared}
            CenterAddress={Lab.Address(Lab.LastPort)}
            CenterPort={LabPorts.Current(Lab.LastPort)}
            Map=regression
            EntryX=25
            EntryY=25
            [CrossSiegeWar]
            Enabled=True
            ConquestIndex=1
            Day={start.DayOfWeek}
            StartTime={start:HH:mm}
            DurationMinutes=1
            [CrossSiegeRewards]
            Enabled=True
            MemberGold=17
            MemberCredit=3
            """);
    }

    private static void WriteMap(string path, short dimension = 96)
    {
        // The engine's legacy uncompressed layout uses a 52-byte header and 12 bytes per tile.
        var tiles = new byte[52 + dimension * dimension * 12];
        BinaryPrimitives.WriteInt16LittleEndian(tiles.AsSpan(0, 2), dimension);
        BinaryPrimitives.WriteInt16LittleEndian(tiles.AsSpan(2, 2), dimension);
        File.WriteAllBytes(path, tiles);
    }
}
