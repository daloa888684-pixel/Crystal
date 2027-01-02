using System.Drawing;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Server.MirDatabase;

namespace Server.MirEnvir
{
    /// <summary>一转的规则（Configs\RebirthTitle.ini 里的 [Rebirth1]、[Rebirth2] …）。</summary>
    public class RebirthRule
    {
        public int Level;
        public ushort ReqLevel;
        public ushort LevelAfter;
        public uint Gold;
        public string ItemName = string.Empty;
        public ushort ItemCount;
        public Stats Stats = new Stats();
        public string StatsText = string.Empty;
        public byte Effect; //0=无 1/2/3 = 自带的转生光环 Rebirth1/2/3
    }

    /// <summary>称号、时装、翅膀共用的一条定义（Configs\Titles.txt / Fashion.txt / Wings.txt 里的一行）。</summary>
    public class ExtraLookInfo
    {
        public byte Kind; //0=称号 1=时装 2=翅膀
        public short Index;
        public string Name = string.Empty;
        public Color Colour = Color.White;
        public Stats Stats = new Stats();
        public string StatsText = string.Empty;
        public short Armour = -1;  //时装：衣服外观（CArmour 库编号），-1 不改
        public short Weapon = -1;  //时装：武器外观，-1 不改
        public byte Wing;          //翅膀：翅膀特效编号（CHumEffect 库编号+1），0 不改
        public string Description = string.Empty;
        public bool TitleStatsWhileOwned;
        public bool TitleFreeOnly;
        public bool TitleHideOverheadName;
    }

    /// <summary>
    /// 转生 + 称号 + 时装 + 翅膀 的配置。
    /// 总开关和转生规则：Configs\RebirthTitle.ini
    /// 列表：Configs\Titles.txt、Configs\Fashion.txt、Configs\Wings.txt
    /// 文件不存在时自动生成一份带中文说明的默认配置（默认值都是占位，按自己服调整）。
    /// </summary>
    public static class RebirthTitleConfig
    {
        public static string IniPath => Path.Combine(Settings.ConfigPath, "RebirthTitle.ini");
        public static string TitlesPath => Path.Combine(Settings.ConfigPath, "Titles.txt");
        public static string FashionPath => Path.Combine(Settings.ConfigPath, "Fashion.txt");
        public static string WingsPath => Path.Combine(Settings.ConfigPath, "Wings.txt");

        //转生
        public static bool RebirthEnabled = true;
        public static int MaxRebirth = 10;
        public static bool RebirthPlayerCommand = true;
        public static bool RebirthAnnounce = true;
        public static bool RebirthShowOverHead = true;
        public static bool RebirthCumulativeStats = true;
        public static string RebirthTagFormat = "{0}转";
        public static string RebirthAnnounceFormat = "恭喜【{0}】完成第 {1} 次转生！";
        public static readonly Dictionary<int, RebirthRule> RebirthRules = new Dictionary<int, RebirthRule>();

        //称号 / 时装 / 翅膀
        public static bool TitleEnabled = true, FashionEnabled = true, WingEnabled = true;
        public static bool TitleOnlyActiveStats = true, FashionOnlyActiveStats = true, WingOnlyActiveStats = true;
        public static bool TitleShowOverHead = true;

        public static readonly Dictionary<short, ExtraLookInfo> Titles = new Dictionary<short, ExtraLookInfo>();
        public static readonly Dictionary<short, ExtraLookInfo> Fashions = new Dictionary<short, ExtraLookInfo>();
        public static readonly Dictionary<short, ExtraLookInfo> Wings = new Dictionary<short, ExtraLookInfo>();

        public static Dictionary<short, ExtraLookInfo> GetList(byte kind)
        {
            switch (kind)
            {
                case 0: return Titles;
                case 1: return Fashions;
                default: return Wings;
            }
        }

        public static string KindName(byte kind)
        {
            switch (kind)
            {
                case 0: return "称号";
                case 1: return "时装";
                default: return "翅膀";
            }
        }

        public static bool KindEnabled(byte kind)
        {
            switch (kind)
            {
                case 0: return TitleEnabled;
                case 1: return FashionEnabled;
                default: return WingEnabled;
            }
        }

        public static bool KindOnlyActiveStats(byte kind)
        {
            switch (kind)
            {
                case 0: return TitleOnlyActiveStats;
                case 1: return FashionOnlyActiveStats;
                default: return WingOnlyActiveStats;
            }
        }

        public static RebirthRule GetRule(int level)
        {
            if (level <= 0) return null;
            if (RebirthRules.TryGetValue(level, out RebirthRule rule)) return rule;
            return null;
        }

        public static void Load()
        {
            try
            {
                if (!Directory.Exists(Settings.ConfigPath)) Directory.CreateDirectory(Settings.ConfigPath);

                if (!File.Exists(IniPath)) File.WriteAllText(IniPath, DefaultIni(), new UTF8Encoding(false));
                if (!File.Exists(TitlesPath)) File.WriteAllText(TitlesPath, DefaultTitles, new UTF8Encoding(false));
                if (!File.Exists(FashionPath)) File.WriteAllText(FashionPath, DefaultFashion, new UTF8Encoding(false));
                if (!File.Exists(WingsPath)) File.WriteAllText(WingsPath, DefaultWings, new UTF8Encoding(false));

                LoadIni();
                LoadList(TitlesPath, 0, Titles);
                LoadList(FashionPath, 1, Fashions);
                LoadList(WingsPath, 2, Wings);

                MessageQueue.Instance.Enqueue(string.Format("转生/称号：最高 {0} 转，规则 {1} 条，称号 {2} 个，时装 {3} 个，翅膀 {4} 个。",
                    MaxRebirth, RebirthRules.Count, Titles.Count, Fashions.Count, Wings.Count));
            }
            catch (Exception ex)
            {
                MessageQueue.Instance.Enqueue("转生/称号配置读取失败：" + ex.Message);
            }
        }

        private static void LoadIni()
        {
            InIReader reader = new InIReader(IniPath);

            RebirthEnabled = reader.ReadBoolean("Rebirth", "Enabled", true, false);
            MaxRebirth = Math.Max(0, Math.Min(250, reader.ReadInt32("Rebirth", "MaxRebirth", 10, false)));
            RebirthPlayerCommand = reader.ReadBoolean("Rebirth", "PlayerCommand", true, false);
            RebirthAnnounce = reader.ReadBoolean("Rebirth", "Announce", true, false);
            RebirthShowOverHead = reader.ReadBoolean("Rebirth", "ShowOverHead", true, false);
            RebirthCumulativeStats = reader.ReadBoolean("Rebirth", "CumulativeStats", true, false);
            RebirthTagFormat = reader.ReadString("Rebirth", "TagFormat", "{0}转", false) ?? "{0}转";
            RebirthAnnounceFormat = reader.ReadString("Rebirth", "AnnounceFormat", RebirthAnnounceFormat, false) ?? RebirthAnnounceFormat;

            RebirthRules.Clear();
            RebirthRule last = null;
            for (int i = 1; i <= MaxRebirth; i++)
            {
                string section = "Rebirth" + i;
                RebirthRule rule = new RebirthRule { Level = i };

                //没写的转数沿用上一转的规则，等级要求 +2
                ushort defReq = last == null ? (ushort)60 : (ushort)Math.Min(ushort.MaxValue, last.ReqLevel + 2);
                rule.ReqLevel = reader.ReadUInt16(section, "ReqLevel", defReq, false);
                rule.LevelAfter = reader.ReadUInt16(section, "LevelAfter", last?.LevelAfter ?? 40, false);
                rule.Gold = reader.ReadUInt32(section, "Gold", last?.Gold ?? 0, false);
                rule.ItemName = (reader.ReadString(section, "Item", last?.ItemName ?? string.Empty, false) ?? string.Empty).Trim();
                rule.ItemCount = reader.ReadUInt16(section, "ItemCount", last?.ItemCount ?? 0, false);
                rule.StatsText = reader.ReadString(section, "Stats", last?.StatsText ?? string.Empty, false) ?? string.Empty;
                rule.Stats = ParseStats(rule.StatsText);
                rule.Effect = (byte)Math.Min(3, (int)reader.ReadByte(section, "Effect", last?.Effect ?? 0, false));

                if (rule.LevelAfter < 1) rule.LevelAfter = 1;
                if (rule.ItemCount == 0 && rule.ItemName.Length > 0) rule.ItemCount = 1;

                RebirthRules[i] = rule;
                last = rule;
            }

            TitleEnabled = reader.ReadBoolean("Title", "Enabled", true, false);
            TitleOnlyActiveStats = reader.ReadBoolean("Title", "OnlyActiveStats", true, false);
            TitleShowOverHead = reader.ReadBoolean("Title", "ShowOverHead", true, false);
            FashionEnabled = reader.ReadBoolean("Fashion", "Enabled", true, false);
            FashionOnlyActiveStats = reader.ReadBoolean("Fashion", "OnlyActiveStats", true, false);
            WingEnabled = reader.ReadBoolean("Wing", "Enabled", true, false);
            WingOnlyActiveStats = reader.ReadBoolean("Wing", "OnlyActiveStats", true, false);
        }

        /// <summary>
        /// 每行：编号|名称|颜色|属性|说明|持有加成|仅免费授予|隐藏头顶文字（称号，最后三项 0/1）
        ///       编号|名称|衣服外观|武器外观|属性|说明（时装）
        ///       编号|名称|翅膀特效|属性|说明（翅膀）
        /// ; 或 # 开头是注释。
        /// </summary>
        private static void LoadList(string path, byte kind, Dictionary<short, ExtraLookInfo> list)
        {
            list.Clear();
            int lineNumber = 0;
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                lineNumber++;
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#") || line.StartsWith("//")) continue;

                string[] p = line.Split('|');
                if (p.Length < 2 || !short.TryParse(p[0].Trim(), out short index) || index <= 0) continue;

                ExtraLookInfo info = new ExtraLookInfo { Kind = kind, Index = index, Name = p[1].Trim() };

                switch (kind)
                {
                    case 0:
                        if (p.Length > 2) info.Colour = ParseColour(p[2], Color.Gold);
                        if (p.Length > 3) info.StatsText = p[3].Trim();
                        if (p.Length > 4) info.Description = p[4].Trim();
                        if (p.Length > 5)
                        {
                            string mode = p[5].Trim();
                            if (mode == "1") info.TitleStatsWhileOwned = true;
                            else if (mode is not ("" or "0"))
                                MessageQueue.Instance.Enqueue($"称号配置错误｜{path}｜第 {lineNumber} 行｜持有加成只认 0 或 1");
                        }
                        if (p.Length > 6)
                        {
                            string mode = p[6].Trim();
                            // 配置有误也不打开收费。
                            info.TitleFreeOnly = mode is not ("" or "0");
                            if (mode is not ("" or "0" or "1"))
                                MessageQueue.Instance.Enqueue($"称号配置错误｜{path}｜第 {lineNumber} 行｜仅免费授予只认 0 或 1");
                        }
                        if (p.Length > 7)
                        {
                            string mode = p[7].Trim();
                            info.TitleHideOverheadName = mode == "1";
                            if (mode is not ("" or "0" or "1"))
                                MessageQueue.Instance.Enqueue($"称号配置错误｜{path}｜第 {lineNumber} 行｜隐藏头顶文字只认 0 或 1");
                        }
                        break;
                    case 1:
                        if (p.Length > 2 && short.TryParse(p[2].Trim(), out short armour)) info.Armour = armour;
                        if (p.Length > 3 && short.TryParse(p[3].Trim(), out short weapon)) info.Weapon = weapon;
                        if (p.Length > 4) info.StatsText = p[4].Trim();
                        if (p.Length > 5) info.Description = p[5].Trim();
                        info.Colour = Color.LightSkyBlue;
                        break;
                    default:
                        if (p.Length > 2 && byte.TryParse(p[2].Trim(), out byte wing)) info.Wing = wing;
                        if (p.Length > 3) info.StatsText = p[3].Trim();
                        if (p.Length > 4) info.Description = p[4].Trim();
                        info.Colour = Color.Violet;
                        break;
                }

                info.Stats = ParseStats(info.StatsText);
                list[index] = info;
            }
        }

        private static readonly Dictionary<string, Stat[]> StatAlias = new Dictionary<string, Stat[]>(StringComparer.OrdinalIgnoreCase)
        {
            { "攻击", new[] { Stat.MinDC, Stat.MaxDC } }, { "DC", new[] { Stat.MinDC, Stat.MaxDC } },
            { "魔法", new[] { Stat.MinMC, Stat.MaxMC } }, { "MC", new[] { Stat.MinMC, Stat.MaxMC } },
            { "道术", new[] { Stat.MinSC, Stat.MaxSC } }, { "SC", new[] { Stat.MinSC, Stat.MaxSC } },
            { "防御", new[] { Stat.MinAC, Stat.MaxAC } }, { "AC", new[] { Stat.MinAC, Stat.MaxAC } },
            { "魔御", new[] { Stat.MinMAC, Stat.MaxMAC } }, { "MAC", new[] { Stat.MinMAC, Stat.MaxMAC } },
            { "生命", new[] { Stat.HP } }, { "血", new[] { Stat.HP } },
            { "魔力", new[] { Stat.MP } }, { "蓝", new[] { Stat.MP } },
            { "准确", new[] { Stat.Accuracy } }, { "敏捷", new[] { Stat.Agility } },
            { "攻速", new[] { Stat.AttackSpeed } }, { "幸运", new[] { Stat.Luck } },
            { "暴击", new[] { Stat.CriticalRate } }, { "暴伤", new[] { Stat.CriticalDamage } },
            { "经验", new[] { Stat.ExpRatePercent } }, { "爆率", new[] { Stat.ItemDropRatePercent } },
            { "金币", new[] { Stat.GoldDropRatePercent } }, { "吸血", new[] { Stat.HPDrainRatePercent } },
            { "减伤", new[] { Stat.DamageReductionPercent } }, { "背包负重", new[] { Stat.BagWeight } },
            { "生命百分比", new[] { Stat.HPRatePercent } }, { "魔力百分比", new[] { Stat.MPRatePercent } },
        };

        /// <summary>
        /// 属性写法：用逗号分开，每项 名称:数值。
        ///   单个属性：MaxDC:3、HP:100、ExpRatePercent:10（名称就是 Stat 枚举名）
        ///   中文简写：攻击:1-3（下限1 上限3）、攻击:3（只加上限）、生命:100、经验:10（百分比）
        /// </summary>
        public static Stats ParseStats(string text)
        {
            Stats stats = new Stats();
            if (string.IsNullOrWhiteSpace(text)) return stats;

            foreach (string part in text.Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] kv = part.Split(new[] { ':', '：' }, 2);
                if (kv.Length != 2) continue;

                string key = kv[0].Trim();
                string value = kv[1].Trim();

                int min = 0, max;
                bool range = false;
                int dash = value.IndexOf('-', 1);
                if (dash > 0)
                {
                    if (!int.TryParse(value.Substring(0, dash), NumberStyles.Integer, CultureInfo.InvariantCulture, out min)) continue;
                    if (!int.TryParse(value.Substring(dash + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out max)) continue;
                    range = true;
                }
                else if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out max)) continue;

                if (StatAlias.TryGetValue(key, out Stat[] alias))
                {
                    if (alias.Length == 2)
                    {
                        if (range) stats[alias[0]] += min;
                        stats[alias[1]] += max;
                    }
                    else stats[alias[0]] += max;
                    continue;
                }

                if (NewStatInfo.TryParse(key, out Stat stat)) //新属性：倍攻、切割等中文名也认（claude/new-stats）
                    stats[stat] += max;
            }

            return stats;
        }

        private static readonly Dictionary<Stat, string> StatNames = new Dictionary<Stat, string>
        {
            { Stat.MinDC, "攻击下限" }, { Stat.MaxDC, "攻击" }, { Stat.MinMC, "魔法下限" }, { Stat.MaxMC, "魔法" },
            { Stat.MinSC, "道术下限" }, { Stat.MaxSC, "道术" }, { Stat.MinAC, "防御下限" }, { Stat.MaxAC, "防御" },
            { Stat.MinMAC, "魔御下限" }, { Stat.MaxMAC, "魔御" }, { Stat.HP, "生命" }, { Stat.MP, "魔力" },
            { Stat.Accuracy, "准确" }, { Stat.Agility, "敏捷" }, { Stat.AttackSpeed, "攻速" }, { Stat.Luck, "幸运" },
            { Stat.CriticalRate, "暴击" }, { Stat.CriticalDamage, "暴伤" }, { Stat.ExpRatePercent, "经验%" },
            { Stat.ItemDropRatePercent, "爆率%" }, { Stat.GoldDropRatePercent, "金币%" }, { Stat.HPDrainRatePercent, "吸血%" },
            { Stat.DamageReductionPercent, "减伤%" }, { Stat.HPRatePercent, "生命%" }, { Stat.MPRatePercent, "魔力%" },
        };

        public static string DescribeStats(Stats stats)
        {
            if (stats == null || stats.Values.Count == 0) return string.Empty;
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<Stat, int> pair in stats.Values)
            {
                if (pair.Value == 0) continue;
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(StatNames.TryGetValue(pair.Key, out string n) ? n : pair.Key.ToString());
                sb.Append(pair.Value > 0 ? "+" : "").Append(pair.Value);
            }
            return sb.ToString();
        }

        private static Color ParseColour(string text, Color def)
        {
            text = (text ?? string.Empty).Trim();
            if (text.Length == 0) return def;
            try
            {
                if (text.StartsWith("#")) text = text.Substring(1);
                if (text.Length == 6 && int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
                    return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
                Color named = Color.FromName(text);
                if (named.IsKnownColor) return named;
            }
            catch { }
            return def;
        }

        private static string DefaultIni()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("; ===== 转生 / 称号 / 时装 / 翅膀 总配置 =====");
            sb.AppendLine("; 改完重启服务端，或在游戏里用 GM 命令 @重载转生称号 生效。");
            sb.AppendLine("; 下面的数值都是占位默认值（参照常见传奇服），按自己的版本调整。");
            sb.AppendLine();
            sb.AppendLine("[Rebirth]");
            sb.AppendLine("; 是否开启转生");
            sb.AppendLine("Enabled=true");
            sb.AppendLine("; 最多几转（下面每一转一个 [RebirthN] 段，没写的段沿用上一转、等级要求 +2）");
            sb.AppendLine("MaxRebirth=10");
            sb.AppendLine("; 玩家能否自己输入 @转生；false = 只能找 NPC（脚本里用 #ACT REBIRTH）");
            sb.AppendLine("PlayerCommand=true");
            sb.AppendLine("; 转生成功是否全服公告");
            sb.AppendLine("Announce=true");
            sb.AppendLine("AnnounceFormat=恭喜【{0}】完成第 {1} 次转生！");
            sb.AppendLine("; 头顶名字上方显示几转");
            sb.AppendLine("ShowOverHead=true");
            sb.AppendLine("; 聊天提示里转生次数的写法（头顶固定显示“N转”）");
            sb.AppendLine("TagFormat={0}转");
            sb.AppendLine("; true = 每一转的属性累加（3转 = 1转+2转+3转）；false = 只算当前这一转那一段的属性");
            sb.AppendLine("CumulativeStats=true");
            sb.AppendLine();
            sb.AppendLine("; 每一转的规则：");
            sb.AppendLine(";   ReqLevel   需要的等级");
            sb.AppendLine(";   LevelAfter 转生后等级变成多少（经验清零）");
            sb.AppendLine(";   Gold       花费金币（0 = 不要钱）");
            sb.AppendLine(";   Item       需要的物品名（数据库里的英文内部名或物品名，留空 = 不要物品），ItemCount 数量");
            sb.AppendLine(";   Stats      这一转加的属性，写法见 Titles.txt 顶部说明");
            sb.AppendLine(";   Effect     身上光环：0 无，1/2/3 = 引擎自带的 Rebirth1/2/3 光环");

            for (int i = 1; i <= 10; i++)
            {
                sb.AppendLine();
                sb.AppendLine("[Rebirth" + i + "]");
                sb.AppendLine("ReqLevel=" + (58 + i * 2));
                sb.AppendLine("LevelAfter=40");
                sb.AppendLine("Gold=" + (i * 1000000));
                sb.AppendLine("Item=");
                sb.AppendLine("ItemCount=0");
                sb.AppendLine("Stats=攻击:2,魔法:2,道术:2,防御:1,魔御:1,生命:50,魔力:30");
                sb.AppendLine("Effect=" + (i <= 3 ? 1 : i <= 6 ? 2 : 3));
            }

            sb.AppendLine();
            sb.AppendLine("[Title]");
            sb.AppendLine("Enabled=true");
            sb.AppendLine("; true = 只有佩戴中的称号加属性；false = 拥有的所有称号属性都加");
            sb.AppendLine("OnlyActiveStats=true");
            sb.AppendLine("; 头顶显示佩戴的称号");
            sb.AppendLine("ShowOverHead=true");
            sb.AppendLine();
            sb.AppendLine("[Fashion]");
            sb.AppendLine("Enabled=true");
            sb.AppendLine("OnlyActiveStats=true");
            sb.AppendLine();
            sb.AppendLine("[Wing]");
            sb.AppendLine("Enabled=true");
            sb.AppendLine("OnlyActiveStats=true");
            return sb.ToString();
        }

        private const string StatsHelp =
            "; 属性写法：逗号分开，每项 名称:数值\n" +
            ";   中文简写：攻击/魔法/道术/防御/魔御:下限-上限（只写一个数 = 只加上限），生命、魔力、准确、敏捷、攻速、幸运、暴击、暴伤，\n" +
            ";             经验/爆率/金币/吸血/减伤/生命百分比/魔力百分比（这几个是百分比）\n" +
            ";   也可以直接写引擎属性名，例如 MaxDC:3,HP:100,ExpRatePercent:10\n";

        private const string DefaultTitles =
            "; ===== 称号列表 =====\n" +
            "; 每行：编号|名称|颜色|属性|说明\n" +
            "; 颜色：#RRGGBB 或英文颜色名（Gold、Red …）\n" +
            StatsHelp +
            "; 称号图片（可选）：客户端 Data\\Title\\{编号}.png，动画用 {编号}_0.png、{编号}_1.png …（每帧 100 毫秒）。\n" +
            ";   有图片就显示图片，没有就显示彩色文字【名称】。\n" +
            "; 给称号：GM 命令 @给称号 角色名 编号，或 NPC 脚本 #ACT GIVETITLE 编号\n" +
            "1|初入江湖|#C8C8C8|生命:20|新手称号（占位）\n" +
            "2|沙城勇士|#3CE65A|攻击:1-2,魔法:1-2,道术:1-2|占位\n" +
            "3|一代宗师|#2896FF|攻击:2-4,魔法:2-4,道术:2-4,生命:100|占位\n" +
            "4|武林至尊|#BE50FF|攻击:3-6,魔法:3-6,道术:3-6,防御:2,魔御:2,经验:10|占位\n" +
            "5|沙城霸主|#FFD228|攻击:5-10,魔法:5-10,道术:5-10,生命:300,爆率:10|占位，攻城胜利奖励\n";

        private const string DefaultFashion =
            "; ===== 时装列表 =====\n" +
            "; 每行：编号|名称|衣服外观|武器外观|属性|说明\n" +
            "; 衣服外观 = 客户端 Data\\CArmour\\ 里的库编号（00.Lib = 0，01.Lib = 1 …），和衣服物品的 Shape 一样；-1 = 不改衣服\n" +
            "; 武器外观 = Data\\CWeapon\\ 里的库编号；-1 = 不改武器\n" +
            "; 换成自己的时装图：用 LibraryEditor 把图做成新的 .Lib 放进 Data\\CArmour\\，编号写在这里。\n" +
            StatsHelp +
            "; 下面的外观编号只是借用引擎自带衣服做占位，换成自己的。\n" +
            "1|青衫时装(占位)|11|-1|生命:30|占位\n" +
            "2|紫霞时装(占位)|12|-1|防御:1,魔御:1|占位\n" +
            "3|金甲时装(占位)|13|-1|攻击:1-2,魔法:1-2,道术:1-2|占位\n";

        private const string DefaultWings =
            "; ===== 翅膀列表 =====\n" +
            "; 每行：编号|名称|翅膀特效|属性|说明\n" +
            "; 翅膀特效 = 和衣服物品的 Effect 一样：1 = 客户端 Data\\CHumEffect\\00.Lib，2 = 01.Lib …（弓箭手/刺客用 ARHumEffect/AHumEffect）\n" +
            "; 换成自己的翅膀图：用 LibraryEditor 做成新的 .Lib 放进 Data\\CHumEffect\\，编号写在这里。\n" +
            StatsHelp +
            "; 下面的特效编号只是借用引擎自带的衣服特效做占位。\n" +
            "1|天使之翼(占位)|1|生命:50|占位\n" +
            "2|恶魔之翼(占位)|2|攻击:1-3,魔法:1-3,道术:1-3|占位\n" +
            "3|凤凰之翼(占位)|3|攻击:2-5,魔法:2-5,道术:2-5,生命:100|占位\n";
    }

    /// <summary>每个角色的转生/称号/时装/翅膀数据。</summary>
    public class CharacterExtra
    {
        public int Rebirth { get; set; }
        public List<short> Titles { get; set; } = new List<short>();
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public HashSet<string> CrossSiegeTitleClaims { get; set; }
        public short Title { get; set; }
        public List<short> Fashions { get; set; } = new List<short>();
        public short Fashion { get; set; }
        public List<short> Wings { get; set; } = new List<short>();
        public short Wing { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? PrayerExpiresUtc { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public bool PersonalStallOpen { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string PersonalStallName { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public bool PersonalStallBanned { get; set; } //SETUSERSHOPBUSINESS（claude/gom-cmd5-life）
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public OfflinePlayRecord OfflinePlay { get; set; } //OFFLINEPLAY（claude/gom-cmd5-life）

        public List<short> Owned(byte kind)
        {
            switch (kind)
            {
                case 0: return Titles ??= new List<short>();
                case 1: return Fashions ??= new List<short>();
                default: return Wings ??= new List<short>();
            }
        }

        public short GetActive(byte kind)
        {
            switch (kind)
            {
                case 0: return Title;
                case 1: return Fashion;
                default: return Wing;
            }
        }

        public void SetActive(byte kind, short index)
        {
            switch (kind)
            {
                case 0: Title = index; break;
                case 1: Fashion = index; break;
                default: Wing = index; break;
            }
        }
    }

    /// <summary>
    /// 角色扩展数据单独存在服务端目录的 Server.MirExtra.json，不改 Server.MirADB 的格式
    /// （这样以后合并官方新版本不会坏账号库）。和账号库同一批提交。
    /// </summary>
    public static class CharacterExtraStore
    {
        public static readonly string FilePath = Path.Combine(".", "Server.MirExtra.json");
        private static Dictionary<int, CharacterExtra> _data = new Dictionary<int, CharacterExtra>();
        private static readonly object Lock = new object();

        internal static bool HasOpenStall(int role)
        {
            lock (Lock) return _data.TryGetValue(role, out var record) && record.PersonalStallOpen;
        }

        internal static bool IsStallNameTaken(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return false;
            lock (Lock)
            {
                return _data.Any(pair =>
                    string.Equals(pair.Value.PersonalStallName, title, StringComparison.OrdinalIgnoreCase) &&
                    Envir.Main.GetCharacterInfo(pair.Key) is { Deleted: false });
            }
        }

        internal static string TrySetStallName(CharacterInfo info, string title, bool rename = false)
        {
            lock (Lock)
            {
                var extra = Get(info);
                if (rename && title.Equals(extra.PersonalStallName, StringComparison.OrdinalIgnoreCase)) return null;
                if (!rename && !string.IsNullOrEmpty(extra.PersonalStallName)) return "你已经有个人商店。";
                if (IsStallNameTaken(title)) return "已有其他个人商店使用这个店名。";
                extra.PersonalStallName = title;
                return null;
            }
        }

        public static CharacterExtra Get(CharacterInfo info)
        {
            lock (Lock)
            {
                if (!_data.TryGetValue(info.Index, out CharacterExtra extra))
                {
                    extra = new CharacterExtra();
                    _data[info.Index] = extra;
                }
                return extra;
            }
        }

        private static readonly JsonStore<Dictionary<int, CharacterExtra>> Store = new(FilePath, Envir.Area.角色扩展, file =>
        {
            if (file.Values.Any(value => value == null)) throw new InvalidDataException("角色扩展记录为空");
        });

        public static void Load()
        {
            lock (Lock) _data = Store.Load();
        }

        internal static DurableStore.Extra Capture(bool recovery)
        {
            lock (Lock) return Store.Capture(Serialize, recovery);
        }

        public static bool TrySave()
        {
            lock (Lock) return Store.Save(Serialize);
        }

        private static string Serialize()
        {
            var keep = _data.Where(x => x.Value.Rebirth > 0 || (x.Value.Titles?.Count ?? 0) > 0 ||
                                        (x.Value.Fashions?.Count ?? 0) > 0 || (x.Value.Wings?.Count ?? 0) > 0 ||
                                        (x.Value.CrossSiegeTitleClaims?.Count ?? 0) > 0 || x.Value.PrayerExpiresUtc.HasValue ||
                                        x.Value.PersonalStallOpen || x.Value.PersonalStallName != null ||
                                        x.Value.PersonalStallBanned || x.Value.OfflinePlay != null)
                            .ToDictionary(x => x.Key, x => x.Value);
            return JsonSerializer.Serialize(keep, new JsonSerializerOptions { WriteIndented = false });
        }
    }
}
