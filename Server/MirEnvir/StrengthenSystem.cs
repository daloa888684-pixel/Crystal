using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    /// <summary>
    /// 全部位强化（+1 ~ +N）。
    /// 配置：Configs\Strengthen.ini（不存在时自动生成一份带中文说明的默认配置，默认值都是占位）。
    /// 入口：NPC 页面 [@STRENGTHEN]、脚本命令 OPENSTRENGTHEN、玩家命令 @强化（配置 PlayerCommand=true 时）。
    /// 强化等级存在 UserItem.StrengthenLevel（数据库 CustomVersion 1），加成按配置实时计算，改配置后老装备也跟着变。
    /// </summary>
    public static class StrengthenSystem
    {
        public const string NpcKey = "[@STRENGTHEN]";

        private static Envir Envir => Envir.Main;
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        public static string IniPath => Path.Combine(Settings.ConfigPath, "Strengthen.ini");

        //玩家用的配置（服务端专用，不发给客户端）
        public static byte AnnounceFrom = 7;
        public static string AnnounceFormat = "恭喜【{0}】把【{1}】强化到 +{2}！";

        private static int _version = 1;
        private static readonly ConditionalWeakTable<PlayerObject, StrongBox<int>> SentVersion = new ConditionalWeakTable<PlayerObject, StrongBox<int>>();

        #region 配置

        public static void Load()
        {
            try
            {
                if (!Directory.Exists(Settings.ConfigPath)) Directory.CreateDirectory(Settings.ConfigPath);
                if (!File.Exists(IniPath)) File.WriteAllText(IniPath, DefaultIni(), new UTF8Encoding(false));

                StrengthenTable table = Parse(ReadIni(IniPath));
                StrengthenTable.Current = table;
                _version++;

                StringBuilder allowed = new StringBuilder();
                for (int c = 0; c < StrengthenTable.CategoryCount; c++)
                {
                    if (!table.IsAllowed((StrengthenCategory)c)) continue;
                    if (allowed.Length > 0) allowed.Append('、');
                    allowed.Append(StrengthenTable.CategoryName((StrengthenCategory)c));
                }

                MessageQueue.Enqueue(string.Format("全部位强化：{0}，最高 +{1}，可强化：{2}。",
                    table.Enabled ? "已开启" : "已关闭", table.MaxLevel, allowed.Length > 0 ? allowed.ToString() : "无"));
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("全部位强化配置读取失败（Configs\\Strengthen.ini）：" + ex.Message);
            }
        }

        /// <summary>很简单的 ini：[节] 和 键=值，; # // 开头是注释，键不分大小写。</summary>
        private static Dictionary<string, Dictionary<string, string>> ReadIni(string path)
        {
            var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> current = null;

            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#") || line.StartsWith("//")) continue;

                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    string name = line.Substring(1, line.Length - 2).Trim();
                    if (!result.TryGetValue(name, out current))
                    {
                        current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        result[name] = current;
                    }
                    continue;
                }

                int eq = line.IndexOf('=');
                if (eq <= 0 || current == null) continue;
                current[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }

            return result;
        }

        private static string Get(Dictionary<string, Dictionary<string, string>> ini, string section, string key)
        {
            if (ini.TryGetValue(section, out var s) && s.TryGetValue(key, out string v)) return v;
            return null;
        }

        private static bool GetBool(Dictionary<string, Dictionary<string, string>> ini, string section, string key, bool def)
        {
            string v = Get(ini, section, key);
            if (v == null) return def;
            if (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "是" || v == "开") return true;
            if (v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v == "否" || v == "关") return false;
            return def;
        }

        private static long GetLong(Dictionary<string, Dictionary<string, string>> ini, string section, string key, long def, long min, long max)
        {
            string v = Get(ini, section, key);
            if (v == null || !long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out long result)) return def;
            return Math.Max(min, Math.Min(max, result));
        }

        private static StrengthenTable Parse(Dictionary<string, Dictionary<string, string>> ini)
        {
            const string main = "Strengthen";
            StrengthenTable t = new StrengthenTable();

            t.Enabled = GetBool(ini, main, "Enabled", true);
            t.MaxLevel = (byte)GetLong(ini, main, "MaxLevel", 15, 0, StrengthenTable.HardMaxLevel);
            t.PlayerCommand = GetBool(ini, main, "PlayerCommand", true);
            t.ShowLevelInName = GetBool(ini, main, "ShowLevelInName", true);
            t.NameFormat = Get(ini, main, "NameFormat") ?? "+{0}";
            if (t.NameFormat.Length == 0) t.NameFormat = "+{0}";
            t.ProtectItemName = Get(ini, main, "ProtectItem") ?? string.Empty;
            t.ProtectCount = (ushort)GetLong(ini, main, "ProtectCount", 1, 1, ushort.MaxValue);

            string allow = Get(ini, main, "AllowTypes") ?? "武器,衣服,头盔,项链,手镯,戒指,腰带,靴子";
            t.AllowedMask = 0;
            foreach (string part in allow.Split(new[] { ',', '，', ';', '；', ' ', '、' }, StringSplitOptions.RemoveEmptyEntries))
                if (TryParseCategory(part.Trim(), out StrengthenCategory cat))
                    t.AllowedMask |= (ushort)(1 << (int)cat);

            AnnounceFrom = (byte)GetLong(ini, main, "AnnounceFrom", 7, 0, 255);
            AnnounceFormat = Get(ini, main, "AnnounceFormat") ?? AnnounceFormat;

            //每一级的规则，没写的级沿用上一级
            t.Levels = new StrengthenLevelRule[t.MaxLevel + 1];
            t.Levels[0] = new StrengthenLevelRule();
            StrengthenLevelRule last = new StrengthenLevelRule { Rate = 100, Gold = 10000 };
            for (int i = 1; i <= t.MaxLevel; i++)
            {
                string sec = "Level" + i;
                StrengthenLevelRule r = new StrengthenLevelRule
                {
                    Rate = (byte)GetLong(ini, sec, "Rate", last.Rate, 0, 100),
                    Gold = (uint)GetLong(ini, sec, "Gold", last.Gold, 0, uint.MaxValue),
                    Credit = (uint)GetLong(ini, sec, "Credit", last.Credit, 0, uint.MaxValue),
                    ItemName = Get(ini, sec, "Item") ?? last.ItemName,
                    ItemCount = (ushort)GetLong(ini, sec, "ItemCount", last.ItemCount, 0, ushort.MaxValue),
                    Fail = (StrengthenFail)GetLong(ini, sec, "Fail", (long)last.Fail, 0, 3),
                    FailDrop = (byte)GetLong(ini, sec, "FailDrop", last.FailDrop, 1, 255),
                };
                r.Announce = GetBool(ini, sec, "Announce", AnnounceFrom > 0 && i >= AnnounceFrom);
                if (r.ItemName.Length > 0 && r.ItemCount == 0) r.ItemCount = 1;
                if (r.ItemName.Length == 0) r.ItemCount = 0;
                t.Levels[i] = r;
                last = r;
            }

            //每类装备每级加的属性
            t.PerLevel = new Stats[StrengthenTable.CategoryCount][];
            for (int c = 0; c < StrengthenTable.CategoryCount; c++)
            {
                string sec = ((StrengthenCategory)c).ToString();
                Stats per = ParseStats(Get(ini, sec, "PerLevel"));
                Stats[] row = new Stats[t.MaxLevel + 1];
                row[0] = new Stats();
                for (int i = 1; i <= t.MaxLevel; i++)
                {
                    string over = Get(ini, sec, "Level" + i);
                    row[i] = over != null ? ParseStats(over) : new Stats(per);
                }
                t.PerLevel[c] = row;
            }

            t.BuildCache();
            return t;
        }

        public static bool TryParseCategory(string text, out StrengthenCategory category)
        {
            switch ((text ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "武器": case "weapon": category = StrengthenCategory.Weapon; return true;
                case "衣服": case "盔甲": case "armour": case "armor": category = StrengthenCategory.Armour; return true;
                case "头盔": case "helmet": category = StrengthenCategory.Helmet; return true;
                case "项链": case "necklace": category = StrengthenCategory.Necklace; return true;
                case "手镯": case "bracelet": category = StrengthenCategory.Bracelet; return true;
                case "戒指": case "ring": category = StrengthenCategory.Ring; return true;
                case "腰带": case "belt": category = StrengthenCategory.Belt; return true;
                case "靴子": case "鞋子": case "boots": category = StrengthenCategory.Boots; return true;
                case "其他": case "other": category = StrengthenCategory.Other; return true;
                default: category = StrengthenCategory.Other; return false;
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
            { "吸血", new[] { Stat.HPDrainRatePercent } }, { "减伤", new[] { Stat.DamageReductionPercent } },
            { "生命百分比", new[] { Stat.HPRatePercent } }, { "魔力百分比", new[] { Stat.MPRatePercent } },
            { "魔法躲避", new[] { Stat.MagicResist } }, { "毒物躲避", new[] { Stat.PoisonResist } }, { "强度", new[] { Stat.Strong } },
        };

        /// <summary>
        /// 属性写法：逗号分开，每项 名称:数值。
        ///   中文简写：攻击:1（攻击上限+1）、攻击:1-2（下限+1 上限+2）、生命:50
        ///   也能写 Stat 名：MaxDC:1、HP:50、ExpRatePercent:5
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
                else
                    MessageQueue.Enqueue("强化配置里有不认识的属性名：" + key);
            }

            return stats;
        }

        #endregion

        #region 发给客户端

        /// <summary>每次 PlayerObject.Process 调一次：规则表没发过或者重载过就发一次。</summary>
        public static void Process(PlayerObject player)
        {
            if (player == null || player.Node == null) return;

            StrongBox<int> box = SentVersion.GetOrCreateValue(player);
            if (box.Value == _version) return;
            box.Value = _version;

            player.Enqueue(new S.StrengthenInfo { Open = false, Table = StrengthenTable.Current });
            player.RefreshStats();
        }

        public static void OpenDialog(PlayerObject player)
        {
            if (player == null) return;

            StrengthenTable t = StrengthenTable.Current;
            if (!t.Enabled)
            {
                player.ReceiveChat("强化功能没有开启。", ChatType.System);
                return;
            }

            SentVersion.GetOrCreateValue(player).Value = _version;
            player.Enqueue(new S.StrengthenInfo { Open = true, Table = t });
        }

        #endregion

        #region 强化

        private static bool IsAtStrengthenNPC(PlayerObject player)
        {
            return !player.Dead && player.NPCPage != null &&
                string.Equals(player.NPCPage.Key, NpcKey, StringComparison.OrdinalIgnoreCase) &&
                player.CurrentMap != null && player.CurrentMap.NPCs.Any(npc => npc.ObjectID == player.NPCObjectID &&
                    Functions.InRange(npc.CurrentLocation, player.CurrentLocation, Globals.DataRange));
        }

        private static void Result(PlayerObject player, ulong uniqueID, StrengthenResultType type, byte level, string message, ChatType chatType = ChatType.Hint)
        {
            player.ReceiveChat(message, chatType);
            player.Enqueue(new S.StrengthenResult { UniqueID = uniqueID, Result = type, Level = level, Message = message });
        }

        /// <summary>材料匹配：内部名（去掉空格）或中文显示名都行。</summary>
        public static bool NameMatches(ItemInfo info, string name)
        {
            if (info == null || string.IsNullOrWhiteSpace(name)) return false;
            name = name.Trim();
            return string.Equals(info.Name.Replace(" ", ""), name.Replace(" ", ""), StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(info.FriendlyName, name, StringComparison.OrdinalIgnoreCase);
        }

        private static int CountItems(PlayerObject player, string name, UserItem except, ItemInfo template = null)
        {
            int count = 0;
            foreach (UserItem item in player.Info.Inventory)
            {
                if (item == null || item == except ||
                    (template != null ? item.Info != template : !NameMatches(item.Info, name))) continue;
                count += item.Count;
            }
            return count;
        }

        internal static bool TryConsumeMaterials(PlayerObject player, string name, int count, UserItem except)
        {
            if (string.IsNullOrWhiteSpace(name) || CountItems(player, name, except) < count)
                return false;

            TakeItems(player, name, count, except);
            return true;
        }

        internal static bool TryConsumeMaterials(PlayerObject player, ItemInfo template, int count, UserItem except)
        {
            if (template == null || count <= 0 || CountItems(player, null, except, template) < count)
                return false;
            TakeItems(player, null, count, except, template);
            return true;
        }

        private static void TakeItems(PlayerObject player, string name, int count, UserItem except, ItemInfo template = null)
        {
            UserItem[] inv = player.Info.Inventory;
            for (int i = 0; i < inv.Length && count > 0; i++)
            {
                UserItem item = inv[i];
                if (item == null || item == except ||
                    (template != null ? item.Info != template : !NameMatches(item.Info, name))) continue;

                if (item.Count > count)
                {
                    player.Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = (ushort)count });
                    item.Count -= (ushort)count;
                    player.Report?.ItemChanged(item, (uint)count, 1);
                    count = 0;
                    break;
                }

                player.Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
                player.Report?.ItemChanged(item, item.Count, 1);
                count -= item.Count;
                inv[i] = null;
            }
        }

        private static string ItemLabel(string name)
        {
            foreach (ItemInfo info in Envir.ItemInfoList)
                if (NameMatches(info, name)) return info.FriendlyName;
            return name;
        }

        private static (HumanObject Owner, UserItem[] Items, int Index, bool Worn)? FindStrengthenTarget(PlayerObject player, ulong uniqueID)
        {
            int index = Array.FindIndex(player.Info.Inventory, item => item?.UniqueID == uniqueID);
            if (index >= 0) return (player, player.Info.Inventory, index, false);

            index = Array.FindIndex(player.Info.Equipment, item => item?.UniqueID == uniqueID);
            if (index >= 0) return (player, player.Info.Equipment, index, true);

            if (!player.HeroSpawned || player.Hero is not { Dead: false } hero) return null;

            index = Array.FindIndex(hero.Info.Inventory, item => item?.UniqueID == uniqueID);
            if (index >= 0) return (hero, hero.Info.Inventory, index, false);

            index = Array.FindIndex(hero.Info.Equipment, item => item?.UniqueID == uniqueID);
            if (index >= 0) return (hero, hero.Info.Equipment, index, true);

            return null;
        }

        public static void Strengthen(PlayerObject player, ulong uniqueID, bool useProtect)
        {
            if (player == null || player.Dead) return;

            StrengthenTable t = StrengthenTable.Current;
            if (!t.Enabled)
            {
                Result(player, uniqueID, StrengthenResultType.Error, 0, "强化功能没有开启。", ChatType.System);
                return;
            }

            if (!t.PlayerCommand && !player.IsGM && !IsAtStrengthenNPC(player))
            {
                Result(player, uniqueID, StrengthenResultType.Error, 0, "请到强化 NPC 那里强化。", ChatType.System);
                return;
            }

            var target = FindStrengthenTarget(player, uniqueID);
            if (target == null)
            {
                Result(player, uniqueID, StrengthenResultType.Error, 0, "找不到这件装备，请从人物或已召出的英雄身上重新选择。", ChatType.System);
                return;
            }

            var (owner, items, index, worn) = target.Value;
            UserItem item = items[index];

            void RefreshAfterChange()
            {
                if (worn || owner != player) owner.RefreshStats();
                player.RefreshBagWeight();
            }

            if (!StrengthenTable.TryGetCategory(item.Info.Type, out StrengthenCategory category) || !t.IsAllowed(category))
            {
                Result(player, uniqueID, StrengthenResultType.Error, item.StrengthenLevel, string.Format("{0} 不能强化。", item.FriendlyName), ChatType.System);
                return;
            }

            if (item.Info.Bind.HasFlag(BindMode.DontUpgrade) ||
                (item.RentalInformation != null && item.RentalInformation.BindingFlags.HasFlag(BindMode.DontUpgrade)))
            {
                Result(player, uniqueID, StrengthenResultType.Error, item.StrengthenLevel, string.Format("{0} 不能强化（禁止升级）。", item.FriendlyName), ChatType.System);
                return;
            }

            if (item.StrengthenLevel >= t.MaxLevel)
            {
                Result(player, uniqueID, StrengthenResultType.Error, item.StrengthenLevel, string.Format("{0} 已经强化到最高 +{1}。", item.FriendlyName, t.MaxLevel), ChatType.System);
                return;
            }

            int next = item.StrengthenLevel + 1;
            StrengthenLevelRule rule = t.GetRule(next);
            if (rule == null) return;

            int EtSlot() => worn ? index : category switch
            {
                StrengthenCategory.Weapon => (int)EquipmentSlot.Weapon,
                StrengthenCategory.Armour => (int)EquipmentSlot.Armour,
                StrengthenCategory.Helmet => (int)EquipmentSlot.Helmet,
                StrengthenCategory.Necklace => (int)EquipmentSlot.Necklace,
                StrengthenCategory.Bracelet => (int)EquipmentSlot.BraceletL,
                StrengthenCategory.Ring => (int)EquipmentSlot.RingL,
                StrengthenCategory.Belt => (int)EquipmentSlot.Belt,
                StrengthenCategory.Boots => (int)EquipmentSlot.Boots,
                _ => -1,
            };

            if (owner == player)
            {
                string material = rule.ItemCount == 0 ? string.Empty : rule.ItemName;
                if (!ScriptTriggers.BeforeEtUpgrade(player, item, EtSlot(), material) ||
                    player.Dead || items[index] != item || item.StrengthenLevel + 1 != next)
                {
                    Result(player, uniqueID, StrengthenResultType.Error, item.StrengthenLevel, "本次强化已取消。", ChatType.System);
                    return;
                }
            }

            void NotifyEt(int previous, StrengthenResultType result)
            {
                if (owner == player) ScriptTriggers.OnEtUpgrade(player, item, EtSlot(), previous, result);
            }

            //检查消耗
            if (player.Account.Gold < rule.Gold)
            {
                Result(player, uniqueID, StrengthenResultType.Error, item.StrengthenLevel, string.Format("金币不够，强化到 +{0} 需要 {1} 金币。", next, rule.Gold), ChatType.System);
                return;
            }
            if (player.Account.Credit < rule.Credit)
            {
                Result(player, uniqueID, StrengthenResultType.Error, item.StrengthenLevel, string.Format("元宝不够，强化到 +{0} 需要 {1} 元宝。", next, rule.Credit), ChatType.System);
                return;
            }
            if (rule.ItemCount > 0 && CountItems(player, rule.ItemName, item) < rule.ItemCount)
            {
                Result(player, uniqueID, StrengthenResultType.Error, item.StrengthenLevel, string.Format("材料不够，强化到 +{0} 需要 {1} x{2}。", next, ItemLabel(rule.ItemName), rule.ItemCount), ChatType.System);
                return;
            }

            bool protect = useProtect && t.ProtectItemName.Length > 0;
            //保护符和本级材料配成同一种物品时，两份要一起够才行
            int protectNeed = t.ProtectCount;
            if (protect && rule.ItemCount > 0 && Envir.ItemInfoList.Any(info => NameMatches(info, rule.ItemName) && NameMatches(info, t.ProtectItemName)))
                protectNeed += rule.ItemCount;
            if (protect && CountItems(player, t.ProtectItemName, item) < protectNeed)
            {
                Result(player, uniqueID, StrengthenResultType.Error, item.StrengthenLevel, string.Format("背包里没有足够的 {0}（需要 {1} 个），可以取消勾选“使用保护符”。", ItemLabel(t.ProtectItemName), protectNeed), ChatType.System);
                return;
            }

            //扣消耗
            if (rule.Gold > 0)
            {
                player.Account.Gold -= rule.Gold;
                player.Enqueue(new S.LoseGold { Gold = rule.Gold });
            }
            if (rule.Credit > 0)
            {
                player.Account.Credit -= rule.Credit;
                player.Enqueue(new S.LoseCredit { Credit = rule.Credit });
            }
            if (rule.ItemCount > 0) TakeItems(player, rule.ItemName, rule.ItemCount, item);

            string oldName = item.FriendlyName;
            byte oldLevel = item.StrengthenLevel;
            bool success = Envir.Random.Next(100) < rule.Rate;

            if (success)
            {
                item.StrengthenLevel = (byte)next;
                player.Enqueue(new S.RefreshItem { Item = item });
                RefreshAfterChange();

                string desc = StrengthenTable.Describe(t.GetLevelStats(category, next));
                Result(player, uniqueID, StrengthenResultType.Success, item.StrengthenLevel,
                    string.Format("强化成功！{0} → +{1}{2}", oldName, next, desc.Length > 0 ? "（本级 " + desc + "）" : string.Empty));

                if (rule.Announce)
                {
                    string text;
                    try { text = string.Format(AnnounceFormat, player.Name, item.Info.FriendlyName, next); }
                    catch (FormatException) { text = string.Format("恭喜【{0}】把【{1}】强化到 +{2}！", player.Name, item.Info.FriendlyName, next); }
                    Envir.Broadcast(new S.Chat { Message = text, Type = ChatType.Announcement });
                }

                MessageQueue.Enqueue(string.Format("[强化] {0} {1}({2}) +{3} → +{4} 成功", player.Name, item.Info.Name, item.UniqueID, oldLevel, next));
                NotifyEt(oldLevel, StrengthenResultType.Success);
                return;
            }

            //失败
            StrengthenFail fail = rule.Fail;
            if (fail == StrengthenFail.Drop && oldLevel == 0) fail = StrengthenFail.Keep;
            if (fail == StrengthenFail.Reset && oldLevel == 0) fail = StrengthenFail.Keep;

            if (fail != StrengthenFail.Keep && protect)
            {
                TakeItems(player, t.ProtectItemName, t.ProtectCount, item);
                player.RefreshBagWeight();
                Result(player, uniqueID, StrengthenResultType.Protected, oldLevel,
                    string.Format("强化失败，{0} 保住了 {1}（本来会{2}）。", ItemLabel(t.ProtectItemName), oldName, StrengthenTable.FailName(rule.Fail, rule.FailDrop)));
                MessageQueue.Enqueue(string.Format("[强化] {0} {1}({2}) +{3} 失败，保护符抵消", player.Name, item.Info.Name, item.UniqueID, oldLevel));
                NotifyEt(oldLevel, StrengthenResultType.Protected);
                return;
            }

            switch (fail)
            {
                case StrengthenFail.Keep:
                    player.RefreshBagWeight();
                    Result(player, uniqueID, StrengthenResultType.FailKeep, oldLevel, string.Format("强化失败，{0} 等级不变。", oldName));
                    break;

                case StrengthenFail.Drop:
                case StrengthenFail.Reset:
                    item.StrengthenLevel = fail == StrengthenFail.Reset ? (byte)0 : (byte)Math.Max(0, oldLevel - rule.FailDrop);
                    player.Enqueue(new S.RefreshItem { Item = item });
                    RefreshAfterChange();
                    Result(player, uniqueID, fail == StrengthenFail.Reset ? StrengthenResultType.FailReset : StrengthenResultType.FailDrop, item.StrengthenLevel,
                        string.Format("强化失败，{0} 掉到 +{1}。", oldName, item.StrengthenLevel), ChatType.System);
                    break;

                case StrengthenFail.Break:
                    player.Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
                    player.Report?.ItemDeleted(item, item.Count, "强化破碎");
                    items[index] = null;
                    RefreshAfterChange();
                    Result(player, uniqueID, StrengthenResultType.FailBreak, 0, string.Format("强化失败，{0} 碎掉了！", oldName), ChatType.System);
                    break;
            }

            MessageQueue.Enqueue(string.Format("[强化] {0} {1}({2}) +{3} 失败：{4}", player.Name, item.Info.Name, item.UniqueID, oldLevel, StrengthenTable.FailName(fail, rule.FailDrop)));
            NotifyEt(oldLevel, fail switch
            {
                StrengthenFail.Drop => StrengthenResultType.FailDrop,
                StrengthenFail.Reset => StrengthenResultType.FailReset,
                StrengthenFail.Break => StrengthenResultType.FailBreak,
                _ => StrengthenResultType.FailKeep,
            });
        }

        #endregion

        #region 脚本 / GM 用

        /// <summary>装备位置：数字（0 武器 1 衣服 2 头盔 3 火把 4 项链 5 左手镯 6 右手镯 7 左戒指 8 右戒指 9 护身符 10 腰带 11 靴子 12 宝石 13 坐骑）或中文名。</summary>
        public static int ParseSlot(string text)
        {
            text = (text ?? string.Empty).Trim();
            if (int.TryParse(text, out int n)) return n >= 0 && n < BagSlotTable.TotalSlots ? n : -1; //14 以后是扩展装备位（claude/extra-equip），24 以后是背包专属格（claude/bag-side-slots）

            int bagSlot = BagSlotTable.Current.FindSlot(text); //背包专属格的名字，如 灵符、专属1（claude/bag-side-slots）
            if (bagSlot >= 0 && !IsBaseSlotName(text) && ExtraEquipTable.Current.FindSlot(text) < 0) return bagSlot;

            int extra = ExtraEquipTable.Current.FindSlot(text); //扩展装备位的名字，如 斗笠、扩展1
            if (extra >= 0 && !IsBaseSlotName(text)) return extra;

            switch (text)
            {
                case "武器": return (int)EquipmentSlot.Weapon;
                case "衣服": case "盔甲": return (int)EquipmentSlot.Armour;
                case "头盔": return (int)EquipmentSlot.Helmet;
                case "火把": case "照明物": return (int)EquipmentSlot.Torch;
                case "项链": return (int)EquipmentSlot.Necklace;
                case "左手镯": case "手镯": return (int)EquipmentSlot.BraceletL;
                case "右手镯": return (int)EquipmentSlot.BraceletR;
                case "左戒指": case "戒指": return (int)EquipmentSlot.RingL;
                case "右戒指": return (int)EquipmentSlot.RingR;
                case "护身符": return (int)EquipmentSlot.Amulet;
                case "腰带": return (int)EquipmentSlot.Belt;
                case "靴子": case "鞋子": return (int)EquipmentSlot.Boots;
                case "宝石": return (int)EquipmentSlot.Stone;
                case "坐骑": return (int)EquipmentSlot.Mount;
                default: return -1;
            }
        }

        private static bool IsBaseSlotName(string text)
        {
            switch (text)
            {
                case "武器": case "衣服": case "盔甲": case "头盔": case "火把": case "照明物": case "项链":
                case "左手镯": case "手镯": case "右手镯": case "左戒指": case "戒指": case "右戒指":
                case "护身符": case "腰带": case "靴子": case "鞋子": case "宝石": case "坐骑":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>身上某个位置装备的强化等级，没穿返回 -1。</summary>
        public static int GetEquippedLevel(PlayerObject player, string slotText)
        {
            int slot = ParseSlot(slotText);
            if (slot < 0 || slot >= player.Info.Equipment.Length) return -1;
            UserItem item = player.Info.Equipment[slot];
            return item == null ? -1 : item.StrengthenLevel;
        }

        /// <summary>直接设置身上某个位置装备的强化等级（脚本 SETSTRENGTHEN、GM @设强化 用）。</summary>
        public static bool SetEquippedLevel(PlayerObject player, string slotText, int level)
        {
            int slot = ParseSlot(slotText);
            if (slot < 0 || slot >= player.Info.Equipment.Length) return false;
            UserItem item = player.Info.Equipment[slot];
            if (item == null) return false;

            item.StrengthenLevel = (byte)Math.Max(0, Math.Min(Math.Max((int)StrengthenTable.Current.MaxLevel, 0), level));
            player.Enqueue(new S.RefreshItem { Item = item });
            player.RefreshStats();
            return true;
        }

        /// <summary>玩家 / GM 命令。处理了返回 true。</summary>
        public static bool ProcessCommand(PlayerObject player, string[] parts)
        {
            switch (parts[0].ToUpper())
            {
                case "强化":
                case "STRENGTHEN":
                    if (!StrengthenTable.Current.PlayerCommand && !player.IsGM)
                    {
                        player.ReceiveChat("请找强化 NPC 强化装备。", ChatType.System);
                        return true;
                    }
                    OpenDialog(player);
                    return true;

                case "设强化":
                case "SETSTRENGTHEN":
                    if (!player.IsGM) return false;
                    if (parts.Length < 3 || !int.TryParse(parts[2], out int level))
                    {
                        player.ReceiveChat("用法：@设强化 装备位置 等级（位置：武器 衣服 头盔 项链 左手镯 右手镯 左戒指 右戒指 腰带 靴子，扩展装备位名字如 斗笠，或 0-23）", ChatType.System);
                        return true;
                    }
                    player.ReceiveChat(SetEquippedLevel(player, parts[1], level) ? "已设置。" : "这个位置没有装备。", ChatType.System);
                    return true;

                case "重载强化":
                case "RELOADSTRENGTHEN":
                    if (!player.IsGM) return false;
                    Load();
                    player.ReceiveChat("强化配置已重载，在线玩家会自动收到新规则。", ChatType.System);
                    return true;
            }

            return false;
        }

        #endregion

        #region 默认配置

        private static string DefaultIni()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("; ==========================================================");
            sb.AppendLine("; 全部位强化配置（Configs\\Strengthen.ini）");
            sb.AppendLine("; 下面的数值都是占位，按自己服调整。改完在游戏里用 GM 命令 @重载强化 生效，不用重启。");
            sb.AppendLine("; 注释写在单独一行，用 ; 开头。");
            sb.AppendLine("; ==========================================================");
            sb.AppendLine();
            sb.AppendLine("[Strengthen]");
            sb.AppendLine("; 总开关");
            sb.AppendLine("Enabled=true");
            sb.AppendLine("; 最高强化等级（1-250）");
            sb.AppendLine("MaxLevel=15");
            sb.AppendLine("; 可以强化的部位，逗号分开：武器,衣服,头盔,项链,手镯,戒指,腰带,靴子,其他（其他 = 护身符/宝石/火把/坐骑，以及扩展装备位的斗笠/面巾/盾牌/魂珠/血石/勋章）");
            sb.AppendLine("AllowTypes=武器,衣服,头盔,项链,手镯,戒指,腰带,靴子");
            sb.AppendLine("; true = 玩家在任何地方输入 @强化 都能打开强化界面；false = 只能找 NPC（页面 [@STRENGTHEN]）");
            sb.AppendLine("PlayerCommand=true");
            sb.AppendLine("; 物品名后面显示强化等级，NameFormat 里 {0} 是等级，例：+{0} 显示成 屠龙 +5");
            sb.AppendLine("ShowLevelInName=true");
            sb.AppendLine("NameFormat=+{0}");
            sb.AppendLine("; 强化到这一级及以上成功时全服公告，0 = 不公告（单独某一级可以在 [LevelN] 里写 Announce=true/false）");
            sb.AppendLine("AnnounceFrom=7");
            sb.AppendLine("; 公告内容：{0} 角色名  {1} 装备名  {2} 强化后的等级");
            sb.AppendLine("AnnounceFormat=恭喜【{0}】把【{1}】强化到 +{2}！");
            sb.AppendLine("; 保护符：物品名（内部名或中文名），空 = 不用。玩家在强化界面勾“使用保护符”后，");
            sb.AppendLine(";         失败时如果本来会掉级/归零/碎，就扣保护符，装备保持原样。失败本来就不掉级时不扣。");
            sb.AppendLine("ProtectItem=");
            sb.AppendLine("ProtectCount=1");
            sb.AppendLine();
            sb.AppendLine("; ----------------------------------------------------------");
            sb.AppendLine("; 每一级的规则。[Level1] 是从 +0 强化到 +1，[Level2] 是 +1 到 +2，依此类推。");
            sb.AppendLine("; 没写的键沿用上一级。");
            sb.AppendLine(";   Rate      成功率（0-100）");
            sb.AppendLine(";   Gold      金币");
            sb.AppendLine(";   Credit    元宝（账号元宝/点券）");
            sb.AppendLine(";   Item      材料名（内部名或中文名，空 = 不要材料），ItemCount 材料数量");
            sb.AppendLine(";   Fail      失败结果：0 等级不变  1 掉级  2 归零  3 装备破碎（消失）");
            sb.AppendLine(";   FailDrop  Fail=1 时掉几级");
            sb.AppendLine("; ----------------------------------------------------------");

            int[] rates = { 0, 100, 100, 95, 90, 80, 70, 60, 50, 40, 30, 25, 20, 15, 10, 5 };
            uint[] gold = { 0, 10000, 20000, 30000, 40000, 50000, 60000, 80000, 100000, 120000, 150000, 200000, 250000, 300000, 400000, 500000 };
            int[] fail = { 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 3, 3, 3 };
            for (int i = 1; i <= 15; i++)
            {
                sb.AppendLine();
                sb.AppendLine("[Level" + i + "]");
                sb.AppendLine("Rate=" + rates[i]);
                sb.AppendLine("Gold=" + gold[i]);
                sb.AppendLine("Credit=0");
                sb.AppendLine("Item=");
                sb.AppendLine("ItemCount=0");
                sb.AppendLine("Fail=" + fail[i]);
                sb.AppendLine("FailDrop=1");
            }

            sb.AppendLine();
            sb.AppendLine("; ----------------------------------------------------------");
            sb.AppendLine("; 每类装备每升一级加的属性。");
            sb.AppendLine(";   PerLevel  每一级都加这些");
            sb.AppendLine(";   LevelN    单独指定第 N 级加什么（写了就代替 PerLevel 这一级的值）");
            sb.AppendLine("; 写法：攻击:1 = 攻击上限+1；攻击:1-2 = 下限+1 上限+2；也能写 魔法 道术 防御 魔御 生命 魔力 准确 敏捷 攻速 幸运");
            sb.AppendLine(";       暴击 暴伤 吸血 减伤 经验 爆率，或者直接写属性名如 MaxDC:1、HP:50。");
            sb.AppendLine("; 加成按当前配置实时计算：改了这里，已经强化过的装备也会跟着变。");
            sb.AppendLine("; ----------------------------------------------------------");
            sb.AppendLine();
            sb.AppendLine("[Weapon]");
            sb.AppendLine("; 武器");
            sb.AppendLine("PerLevel=攻击:1,魔法:1,道术:1");
            sb.AppendLine("Level10=攻击:2,魔法:2,道术:2");
            sb.AppendLine("Level15=攻击:3,魔法:3,道术:3");
            sb.AppendLine();
            sb.AppendLine("[Armour]");
            sb.AppendLine("; 衣服");
            sb.AppendLine("PerLevel=防御:1,魔御:1");
            sb.AppendLine("Level10=防御:2,魔御:2,生命:50");
            sb.AppendLine("Level15=防御:3,魔御:3,生命:100");
            sb.AppendLine();
            sb.AppendLine("[Helmet]");
            sb.AppendLine("; 头盔");
            sb.AppendLine("PerLevel=防御:1");
            sb.AppendLine();
            sb.AppendLine("[Necklace]");
            sb.AppendLine("; 项链");
            sb.AppendLine("PerLevel=攻击:1,魔法:1,道术:1");
            sb.AppendLine();
            sb.AppendLine("[Bracelet]");
            sb.AppendLine("; 手镯（左右各算一件）");
            sb.AppendLine("PerLevel=防御:1,魔御:1");
            sb.AppendLine();
            sb.AppendLine("[Ring]");
            sb.AppendLine("; 戒指（左右各算一件）");
            sb.AppendLine("PerLevel=攻击:1,魔法:1,道术:1");
            sb.AppendLine();
            sb.AppendLine("[Belt]");
            sb.AppendLine("; 腰带");
            sb.AppendLine("PerLevel=生命:20");
            sb.AppendLine();
            sb.AppendLine("[Boots]");
            sb.AppendLine("; 靴子");
            sb.AppendLine("PerLevel=生命:20");
            sb.AppendLine();
            sb.AppendLine("[Other]");
            sb.AppendLine("; 其他（护身符、宝石、火把、坐骑）。默认 AllowTypes 里没开，要用先把“其他”加进 AllowTypes");
            sb.AppendLine("PerLevel=生命:10");
            return sb.ToString();
        }

        #endregion
    }
}
