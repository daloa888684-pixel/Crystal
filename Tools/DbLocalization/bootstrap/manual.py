# -*- coding: utf-8 -*-
# 手工补充/修正的译名。key = 去掉末尾数字和 [..] 后的内部名（物品）、去掉数字和 - 的内部名（怪物）。

ITEM_FIX = {
    # 自动对照里明显错的
    "VioletOrb": "紫魔玉",
    "NephriteBelt": "软玉腰带", "NephriteShoes": "软玉靴", "NephriteNecklace": "软玉项链",
    "NephriteBracelet": "软玉手镯", "NephriteRing": "软玉戒指",
    "RedJadeBelt": "赤玉腰带", "RedJadeShoes": "赤玉靴", "RedJadeNecklace": "赤玉项链",
    "RedJadeBracelet": "赤玉手镯", "RedJadeRing": "赤玉戒指",
    "CheongboHelmet(ARCH)": "青宝冠(神射)", "CheongboBelt(ARCH)": "青宝腰带(神射)", "CheongboBoots(ARCH)": "青宝靴(神射)",
    "LightLeatherArmour": "轻皮甲", "TemperedArmour": "锻甲", "StuddedArmour": "镶钉甲",
    "LightTemperedArmour": "轻锻甲", "ScaledArmour": "鳞甲", "LeatherArmour": "皮甲",
    "ThickArmour": "重盔", "HeavenArmour": "天衣无缝",
    "EvilDragonRing": "邪龙戒指", "RDragonRing": "赤龙戒指", "EvilDragonBracelet": "邪龙手镯",
    "KnowledgeTorch": "智慧火把",
    "WonderDrug(EXP)": "奇异药水(经验)", "WonderDrug(DROP)": "奇异药水(爆率)", "WonderDrug(HP)": "奇异药水(生命)",
    "WonderDrug(MP)": "奇异药水(魔法)", "WonderDrug(AC)": "奇异药水(防御)", "WonderDrug(MAC)": "奇异药水(魔御)",
    "WonderDrug(A.SPEED)": "奇异药水(攻速)",
    "PKPointReduction": "PK值清洗卷", "ElixirOfGinseng": "雪霜强化水",
    "Footballer": "足球先生", "DevilGirl": "白衣女侠", "Formal2(M)": "黑衣刺客",
    "DestructionLiquor": "破坏强化水", "MagicalLiquor": "魔力强化水", "SoulLiquor": "道力强化水",
    "HealthWine": "生命强化水", "GalePotion": "狂风药水",
    # 弓
    "WoodenBow": "木弓", "EbonyBow": "乌木弓", "ShortBow": "短弓", "BoneBow": "骨弓", "CompoundBow": "复合弓",
    "LongBow": "长弓", "ZumaFiendBow": "祖玛魔弓", "FiendBow": "魔弓", "CursedMaleficBow": "诅咒邪弓",
    "LitheBow": "轻灵弓", "MaleficBow": "邪弓", "BowOfForce": "破军弓", "GrimBow": "冥弓", "LethalBow": "绝命弓",
    "ApusBow": "天燕弓", "DeathBow": "死神弓", "BloodThirstyBow": "嗜血弓", "StiffWoodenBow": "硬木弓",
    "StrongWoodenBow": "强木弓", "ElkWoodenBow": "鹿角弓", "ToughBow": "坚韧弓", "ToughLongBow": "坚韧长弓",
    "SilverBow": "银弓", "SolidSilverBow": "精锐银弓", "DreadBow": "恐惧之弓", "RedMoonBow": "赤月弓",
    "IceDragonSkyBow": "冰龙天弓", "IronThornBow": "铁棘弓", "PhoenixBow": "凤凰弓", "RetsuenBow": "烈炎弓",
    "YellowDragonBow": "金龙弓", "GonRyunHolyLightBow": "昆仑圣光弓",
    # 其它武器
    "TheRipper": "开膛手", "RedMoonSword": "赤月剑", "RedMoonBlades": "赤月刀",
    "BluishGreenBloodSlaughterPike": "碧血屠戮枪", "InfernalBloodBlades": "炼狱血刃", "SoulEaterStaff": "噬魂杖",
    "IceDragonSkyKnife": "冰龙天刀", "IceDragonSkySword": "冰龙天剑", "IceDragonSkyRod": "冰龙天杖",
    "IceDragonSkyBayonet": "冰龙天刺", "GonRyunHolyLightBlades": "昆仑圣光刃", "GonRyunHolyLightSword": "昆仑圣光剑",
    "DualTitanAmulet": "泰坦双轮", "WildTitanAmulet": "狂暴泰坦轮",
    # 首饰/防具
    "HardenedRing": "坚硬戒指", "SurvivalRing": "生存戒指", "CraftRing": "工匠戒指",
    "SurvivalBracelet": "生存手镯", "GoldenDragonBrace": "金龙手镯", "SurvivalNecklace": "生存项链",
    "DragonNecklace": "龙之项链", "DragonPendant": "龙之吊坠", "HelmetOfKings": "王者头盔",
    "HelmetOfSorcery": "巫术头盔", "PurifiedMask": "净化面具", "FlamingGrasp": "烈焰腰带", "RottenShoes": "破旧的鞋",
    "DemonShadow": "魔影", "BlackDragonArmor": "黑龙战甲", "LeopardTattooSuit": "豹纹装",
    "SnowUnderpants": "雪花内裤", "Underpants": "内裤", "YellowUnderpants": "黄色内裤", "PinkUnderpants": "粉色内裤",
    "UnstablePearll(+9)": "不稳定的珍珠(+9)", "Unstable Pearll(+9)": "不稳定的珍珠(+9)", "UnstablePearl(+9)": "不稳定的珍珠(+9)",
    "UnstablePearll(+6)": "不稳定的珍珠(+6)", "UnstablePearll(+3)": "不稳定的珍珠(+3)",
    "HyeoncheonSuhoSteel": "玄天守护钢", "Hyeoncheon Maseok": "玄天魔石",
    "GonryunHePublication": "昆仑靴", "GonryunEunhyung": "昆仑腰带", "GonryunSanggwan": "昆仑冠",
    "GonryunYeoseonru": "昆仑项链", "Gonryunpasackle": "昆仑手镯", "GonryunDoubleFlower": "昆仑双花戒",
    "GonryunYeongokhwan": "昆仑玉环", "Gonryunyongdrama": "昆仑龙袍", "DoubleFlower": "双花戒",
    "The essence of Doom": "末日精华", "BallOfDoom": "末日之球", "TheFairyRing": "仙女戒指",
    "HwayoungOkhwan": "火影玉环", "Nokyoungokhwan": "绿影玉环", "PoisonDemonRing": "毒魔戒指",
    "HeroRing": "英雄戒指", "SkyHeroRing": "天英雄戒指", "StoneMonster": "石魔手镯",
    # 药水/消耗
    "(HP)PotionSmall": "金创药水(小)", "(MP)PotionSmall": "魔法药水(小)", "(HP)PotionMedium": "金创药水(中)",
    "(MP)PotionMedium": "魔法药水(中)", "SpencerDrug": "特效药", "HerbalTea": "草药茶",
    "RepairOil": "修复油", "WarGodOil": "战神油", "GreenPoison": "绿色毒药", "RedPoison": "红色毒药",
    "Invitation": "请柬", "GTTeleport": "庄园传送卷", "GtInvite": "庄园邀请函", "CreditToken": "元宝令牌",
    "EXP30%": "经验药水30%", "EXP50%": "经验药水50%", "EXP20%": "经验药水20%", "ExtraDrop20%": "爆率卷轴20%",
    "BoxofHolyWater": "圣水宝箱", "ElixirOfMight": "力量强化水", "ElixirOfDefensive": "防御强化水",
    "BlueMarshmallow": "蓝色棉花糖", "PinkMarshmallow": "粉色棉花糖",
    "Redrecoverywater": "红色恢复水", "Bluerecoverywater": "蓝色恢复水",
    "Tinker": "小鱼", "SmallGobby": "小虾虎鱼", "Gobby": "虾虎鱼", "Mackeral": "鲭鱼", "Mackerel": "鲭鱼",
    # 坐骑
    "BlueTiger": "蓝虎", "BlackLeopard": "黑豹", "IceLeopard": "冰豹", "PantheraTiger": "猛虎",
    "BrownWolf": "棕狼", "BlueWolf": "蓝狼", "BlackWolf": "黑狼", "LeatherBridle": "皮马鞭",
    "BronzeBell": "铜铃铛", "SilverBell": "银铃铛", "BlueRibbon": "蓝蝴蝶结", "BlackRibbon": "黑蝴蝶结",
    "LeatherMask": "皮面甲", "WhiteMask": "白面甲", "BlackMask": "黑面甲", "SilverMask": "银面甲",
    # 合成/材料/任务
    "ArmourBook(ACC)": "盔甲之书(准确)", "Translucent": "透明结晶", "HavocCrystal": "浩劫水晶",
    "BookofMana": "法力之书", "BookofSpirit": "精神之书", "ArmourCastTool": "盔甲铸造工具", "MossyBox": "青苔盒子",
    "AdamintineOre": "金刚矿", "EmeraldOre": "翡翠矿", "OlivineOre": "橄榄石矿", "UnknownOrb": "未知宝珠",
    "GuardianOrb": "守护宝珠", "Feather": "羽毛", "HealingLetter": "治疗信件", "SpiderLeg": "蜘蛛腿",
    "AncientLeather": "远古皮革", "CraftingBook": "合成之书", "SealedHero": "封印的英雄",
    "String": "细绳", "PigEar": "猪耳朵", "PigHoof": "猪蹄", "CannibalPoison": "食人花毒液", "AncientScyther": "远古镰刀",
    "EnternalFlame": "永恒之火", "Carnation": "康乃馨", "BlessCarnation": "祝福康乃馨",
    # 宠物
    "BabyPigEgg": "小猪蛋", "ChickEgg": "小鸡蛋", "KittenEgg": "小猫蛋", "SkeletonEgg": "小骷髅蛋", "BaekdonEgg": "白豚蛋",
    "WimaenEgg": "威曼蛋", "BlackKittenEgg": "黑猫蛋", "BabyDragonEgg": "小龙蛋", "OlympicEgg": "圣火蛋",
    "SnowManEgg": "雪人蛋", "FrogEgg": "青蛙蛋", "CreatureMirror": "灵物之镜", "BlackCreatureStone": "黑色灵物石",
    "CreatureNuts": "灵物坚果", "FairyMoss": "仙女苔", "FreshwaterClam": "淡水蛤", "Cherries": "樱桃",
    "WonderPill": "奇异药丸",
    # 变身
    "CostumeGirl": "时装少女", "BlackTiger": "黑虎", "Bossy": "老大", "GymnasticsQueen": "体操女王",
    "OldFisherman": "老渔夫", "Pig": "小猪", "SkiKid": "滑雪少年", "Sportsman": "运动员", "Yizhili": "意志力",
    "Rabbit": "兔子",
}

# 物品名尾部后缀（括号）的中文
SUFFIX = {
    "(H)": "(H)", "(S)": "(小)", "(L)": "(大)", "(XL)": "(特大)", "(F)": "(女)",
    "(寶)": "(宝)", "(聖)": "(圣)", "(神)": "(神)", "(寶物)": "(宝物)", "(聖物)": "(圣物)", "(神物)": "(神物)",
}
PREFIX = {"(金龍)": "(金龙)", "(幻影當籤)": "(幻影)", "(新)": "(新)", "(慶)": "(庆)", "(진)": "(真)"}

MAGIC = {
    "FastMove": "瞬移", "Blink": "闪现", "Focus": "专注", "StraightShot": "直射箭", "DoubleShot": "连珠箭",
    "ExplosiveTrap": "爆炸陷阱", "DelayedExplosion": "延迟爆炸", "Meditation": "冥想", "ElementalShot": "元素箭",
    "Concentration": "凝神", "ElementalBarrier": "元素护盾", "BackStep": "后跃步", "BindingShot": "束缚箭",
    "SummonVampire": "召唤吸血蜘蛛", "VampireShot": "吸血箭", "SummonToad": "召唤蟾蜍", "PoisonShot": "毒箭",
    "CrippleShot": "残废箭", "SummonSnakes": "召唤蛇群", "NapalmShot": "烈焰箭", "OneWithNature": "天人合一",
    "MentalState": "心境", "Portal": "传送门", "StormEscape": "雷遁", "ImmortalSkin": "金刚不坏",
    "BattleCry": "战吼", "FireBounce": "弹射火焰", "MeteorShower": "流星雨", "HealingCircle": "治疗光环",
    "MoonMist": "月雾", "CatTongue": "猫舌斩", "StoneTrap": "石牢", "UltimateEnchancer": "无极真气",
    "CresentSlash": "猫舌兰", "CrescentSlash": "猫舌兰",
}

MONSTER = {
    "Clone": "分身", "AssassinClone": "刺客分身", "CharmedSnake": "魅惑之蛇", "BabyPig": "小猪", "Chick": "小鸡",
    "Kitten": "小猫", "BabySkeleton": "小骷髅", "Baekdon": "白豚", "Wimaen": "威曼", "BlackKitten": "黑猫",
    "BabyDragon": "小龙", "OlympicFlame": "圣火", "BabySnowMan": "小雪人", "GreaterWeaver": "巨型织网蜘蛛",
    "EvilMir": "赤月恶魔", "MirStatue": "天龙雕像", "ManectricHammer": "冰狱刀斧手", "ManectricClub": "冰狱棍兵",
    "ManectricClaw": "冰狱爪兵", "ManectricStaff": "冰狱法师", "ManectricSlave": "冰狱奴隶", "Demon": "恶魔",
    "ManectricBlest": "冰狱祭司", "ManectricKing": "冰狱魔王", "FrozenDoor": "冰封之门", "IcePilar": "冰柱",
    "HellSlasher": "地狱刀客", "HellPirate": "地狱海盗", "HellCannibal": "地狱食人魔", "HellBolt": "地狱雷灵",
    "WitchDoctor": "巫医", "CaveWitch": "洞穴女巫", "HellKeeper": "地狱守门人", "BeastKing": "兽王",
    "Hydra": "九头蛇", "SmallDrake": "小飞龙", "Manticore": "蝎尾狮", "KeelWarrior": "龙骨战士", "KeelArcher": "龙骨弓手",
    "Lamia": "蛇女", "Slave": "奴隶", "FineSoul": "精魂", "Bear": "熊", "TurtleGrass": "龟草", "Leopard": "豹",
    "Chieftain_Warrior": "首领·战士", "Chieftain_Warlock": "首领·法师", "Chieftain_Priest": "首领·祭司",
    "Chieftain_Rouge": "首领·刺客", "Chieftain_Archer": "首领·弓手", "Master_DragonYang": "龙阳宗师", "Jar": "陶罐",
    "FightingCat": "斗猫", "FireCat": "火猫", "CatWidow": "猫寡妇", "StainHammerCat": "铁锤猫", "BlackHammerCat": "黑锤猫",
    "StrayCat": "流浪猫", "CatShaman": "猫巫师", "SeedingsGeneral": "幼苗将军", "RestlessJar": "躁动陶罐",
    "GeneralMeowMeow": "喵喵将军", "TucsonEgg": "图森蛋", "YoungTucson": "小图森", "Armadillo": "犰狳",
    "ArmadilloElder": "犰狳长老", "SandSnail": "沙蜗牛", "CannibalTentacles": "食人触手", "Tucson": "图森",
    "TucsonFighter": "图森斗士", "TucsonMage": "图森法师", "TucsonWarrior": "图森战士", "TucsonGeneral": "图森将军",
    "FrozenSolider": "冰封士兵", "FrozenFighter": "冰封斗士", "FrozenArcher": "冰封弓手", "FrozenKnight": "冰封骑士",
    "FrozenGolem": "冰封魔像", "IcePhantom": "冰魂", "SnowWolf": "雪狼", "FrozenWarewolf": "冰封狼人",
    "FrozenMiner": "冰封矿工", "FrozenAxeman": "冰封斧兵", "FrozenMagician": "冰封法师", "SnowYeti": "雪人",
    "IceCrystalSolider": "冰晶士兵", "DarkWraith": "暗黑幽灵", "DarkSpirit": "暗黑之灵", "SinseokMiner": "神石矿工",
    "GameShop_Guard": "商城护卫", "Football": "足球", "PKSpirit": "PK之灵", "Frog": "青蛙", "RedTurtle": "红龟",
    "GreenTurtle": "绿龟", "BlueTurtle": "蓝龟", "TowerTurtle": "塔龟", "FinialTurtle": "龟王", "Hugger": "抱脸虫",
    "PoisonHugger": "毒抱脸虫", "MutatedHugger": "变异抱脸虫", "HellKnight": "地狱骑士", "HellBomb": "地狱炸弹",
    "HellLord": "地狱领主", "Hydrax": "九头魔龙", "HornedSorceror": "角魔术士", "HornedArcher": "角魔弓手",
    "HornedCommander": "角魔统领", "HornedMage": "角魔法师", "HornedWarrior": "角魔战士", "BoulderSpirit": "巨石之灵",
    "WarriorScroll": "战士卷轴", "TaoistScroll": "道士卷轴", "WizardScroll": "法师卷轴", "AssassinScroll": "刺客卷轴",
    "Michelangelo": "米开朗基罗", "Raphael": "拉斐尔", "Donatello": "多纳泰罗", "SeaTurtle": "海龟",
    "TreeQueen": "树后", "Ancient_ZumaTaurus": "远古祖玛教主", "Frozen_ZumaStatue": "冰封祖玛雕像",
    "Frozen_ZumaGuardian": "冰封祖玛卫士", "Frozen_RedZuma": "冰封赤祖玛", "StoneTrap": "石牢", "SabukGate": "沙巴克城门",
    "PalaceWallLeft": "皇宫左墙", "PalaceWall": "皇宫城墙", "MudZombie": "泥沼僵尸",
    "SandStorm": "沙暴", "Minion_Warrior": "爪牙·战士", "Minion_Warlock": "爪牙·法师", "Minion_Priest": "爪牙·祭司",
    "Minion_Rouge": "爪牙·刺客",
}

# 地图：按标题（FileName 对不上时用）
MAP_TITLE = {
    "HellFire_1F": "炼狱火海一层", "HellFire_2F": "炼狱火海二层", "HellFire_3F": "炼狱火海三层",
    "HellFire_KingsRoom": "炼狱火海王座",
    "RedCavern_KR": "赤色洞窟王座", "WaitingRoom": "等候室", "InfiniteBout": "无尽擂台", "GameMaster": "管理员地图",
    "PenalCavern": "惩戒洞窟", "CraftingVillage": "工匠村", "ArchersHideout": "弓手藏身处", "GTCourt": "庄园",
    "GT1F": "庄园一层", "GT2F": "庄园二层", "GT3F": "庄园三层", "DogYoArena": "道窑竞技场", "DogYoHyun": "道窑县",
    "DogYoMineLobby": "道窑矿区大厅", "DY_Pharmacy": "道窑药店", "DY_Craft": "道窑工坊", "DY_Head": "道窑县衙",
    "DY_MedStorage": "道窑药库", "DY_Smithy": "道窑铁匠铺", "DY_Weapon": "道窑武器店", "DY_Wearhouse": "道窑仓库",
    "DogYoMineLift": "道窑矿区升降梯", "DYMine4Boss": "道窑矿区首领室",
    "Inn": "客栈", "2FofInn": "客栈二层", "Tavern": "酒馆", "GroceryStore": "杂货店", "MageHouse": "法师之家",
    "PotionStore": "药店", "DraperyStore": "服装店", "Blacksmith": "铁匠铺", "WoomyonWoods(N)": "沃玛森林(北)",
    "WoomyonWoods(S)": "沃玛森林(南)", "B1ofMine": "矿区地下一层",
}
CN_NUM = ["", "一", "二", "三", "四", "五", "六", "七", "八", "九", "十", "十一", "十二"]

QUEST_FIX = {
    "The Smith's 1st Test": "铁匠的第一个考验", "Smith's 2nd Test": "铁匠的第二个考验",
    "Meet the Archer Instructor": "拜访弓箭手教官", "Test for Focus Skill": "专注技能试炼",
    "Help Blacksmith Jang": "帮助铁匠", "Help Sandford": "帮助药剂师", "Help the Lumberer": "帮助伐木工",
    "!Attack Oma": "讨伐半兽人", "Antique Book": "古书", "Find More Antique Books": "寻找更多古书",
    "Meet with Mr.Wang": "拜访王老板", "Mobs from Prajna": "苍月岛的怪物", "Ingredient from Prajna": "苍月岛的药材",
    "AncientOmaCavern": "远古兽人洞穴", "Emperors Problem": "皇帝的难题", "Messenger": "信使",
    "Wipe Out": "清剿", "Revenge on Zombies": "向僵尸复仇", "Free the Souls from Zombies": "解救被僵尸困住的灵魂",
    "Saftey of Secret Path": "秘密通道的安全", "Secret Path": "秘密通道", "Mobs": "怪物",
}

# NPC：按角色前缀（Name 里 '_' 前面那段）
NPC_ROLE = {
    "Accessory": "首饰商", "Administrator": "管理员", "Alchemist": "炼金师", "Assistant": "助手", "BichonInspector": "比奇巡查",
    "BichonSoldier": "比奇士兵", "BichonWall": "比奇城公告牌", "Blacksmith": "铁匠", "Book": "书店老板",
    "BorderVillage": "边境村公告牌", "Captain": "队长", "CaveGuide": "洞穴向导", "Challange": "挑战", "Commander": "指挥官",
    "CraftingVillage": "工匠村传送员", "CraftsLady": "工艺师", "Drapery": "服装商", "Emperor": "皇帝", "Examiner": "考官",
    "Excavenger": "拾荒者", "FishMonger": "鱼贩", "GM": "管理员", "GTMerchant": "庄园商人", "GTStore": "庄园商店",
    "GT": "庄园", "Gt": "庄园", "General": "将军", "Grocery": "杂货商", "Hairdresser": "理发师", "HighAssassin": "高级刺客",
    "HighPriest": "大祭司", "InnKeeper": "客栈老板", "Inspector": "巡查", "Investigator": "调查员", "LeadTrainer": "总教头",
    "LeftEscort": "左护卫", "Librarian": "图书管理员", "Lottery": "彩票商", "MasterMK": "武术宗师", "MasterMage": "高级法师",
    "Master": "宗师", "MaterialDealer": "材料商", "MirGuide": "传奇向导", "MongchonDelegate": "盟重使者",
    "MongchonScout": "盟重斥候", "MudWall": "土城公告牌", "Mysterious": "神秘人", "OldFisherman": "老渔夫",
    "PetMaster": "宠物大师", "PotionShop": "药剂师", "Premium": "会员服务", "Prison": "狱卒", "Protector": "守护者",
    "RightEscort": "右护卫", "Sailor": "水手", "Sir": "爵士", "Solider": "士兵", "Specialist": "专家", "SquadLeader": "小队长",
    "StableGirl": "马厩管理员", "Storage": "仓库管理员", "SubjagationManager": "讨伐管理员", "SubjugationLead": "讨伐队长",
    "Teleport": "传送员", "TheWatcher": "守望者", "Transport": "车夫", "Traveller": "旅行者",
    "TravellingMerchant": "行商", "TrustMerchant": "寄售商人", "VillageChief": "村长", "VulnerableSon": "体弱的儿子",
    "Wanderer": "流浪者", "Warehouse": "仓库管理员", "WickedTrader": "黑心商人", "WiseFisherman": "智慧渔夫",
    "John": "约翰", "Luke": "卢克",
}
NPC_WHOLE = {
    "Apprentice": "学徒", "Ashes": "灰烬", "BigTaoist": "大道士", "Bones": "白骨", "BrokenCarriage": "破损的马车",
    "ChaosNode": "混沌节点", "CrushedBones": "碎骨", "GTTransporter": "庄园传送员", "GuardianRock": "守护石",
    "LostSoul": "迷失的灵魂", "MissDo": "多小姐", "MissMi": "米小姐", "MissRe": "瑞小姐", "Monument": "纪念碑",
    "MysteriousPillar": "神秘石柱", "MysteriousStone": "神秘石头", "OddOldMan": "怪老头", "OldSkeleton": "老骷髅",
    "OldSkull": "老头骨", "Pillar": "石柱", "Proceeder": "引导员", "Signpost": "路标", "SkeletonPile": "骷髅堆",
    "SkullPile": "头骨堆", "Stairs": "楼梯", "StrangeMan": "怪人", "StrangePillar": "奇怪的石柱", "TimeStone": "时间之石",
    "TrainerTaoist": "道士教官", "WierdPillar": "古怪的石柱", "_Shinsu(Jude)": "神兽", "GT_BulletinBoard": "庄园公告牌",
    "Gt_BulletinBoard": "庄园公告牌", "GT_Peddler": "庄园货郎", "GT_Steward": "庄园管家", "Challange_OldMan": "挑战老人",
    "Administrator_SabukOfficer": "沙巴克官员", "Emperor_Far": "皇帝", "John_Schwartz": "约翰", "Luke_Thompson": "卢克",
    "Mysterious_Grim": "神秘人", "Mysterious_Yu": "神秘人", "Sir_Mogu": "蘑菇爵士",
}
# Merchant_xxx 按脚本文件名最后一段判断卖什么
MERCHANT_BY_FILE = [
    ("weaponsmith", "武器商"), ("weapon", "武器商"), ("blacksmith", "铁匠"), ("clothing", "服装商"), ("clothes", "服装商"),
    ("drapery", "服装商"), ("jewellery", "首饰商"), ("ring", "首饰商"), ("necklace", "首饰商"), ("bracelet", "首饰商"),
    ("helmet", "头盔商"), ("potion", "药剂师"), ("butcher", "肉店老板"), ("grocery", "杂货商"), ("peddlar", "货郎"),
    ("pedlar", "货郎"), ("stones", "宝石商"), ("pearlstore", "珍珠商"), ("1gime", "商人"), ("merchant", "商人"),
]
ITEM_FIX.update({"FastMove": "瞬移", "UltimateEnhancer": "无极真气", "CatTognue": "猫舌斩"})
QUEST_FIX.update({"Hunt for the Butcher": "替屠夫打猎", "Uniform Order Status": "制服订单进度", "Help Needed": "求助",
    "CorpsFlower": "尸花", "Wanted!": "通缉令", "Skeleton Hunt 1": "猎杀骷髅（一）", "Skeleton Hunt 2": "猎杀骷髅（二）",
    "Dangerous as ever": "依然危险", "Force Recruit": "强行征兵", "Visit the VillageChief": "拜访村长",
    "The VillageChief's Request": "村长的请求", "Talk with the Butcher": "与屠夫交谈", "SerpentValley": "毒蛇山谷",
    "Exterminate": "清除害虫", "Ingredient from Prajna": "苍月岛的药材", "Mobs from Prajna": "苍月岛的怪物",
    "Messenger": "信使", "Collect Information": "打探消息"})
QUEST_FIX.update({"Boss Mob Hunt": "猎杀首领", "Boss Mob of Woomyon": "沃玛森林的首领"})
