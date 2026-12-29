using System.Globalization;
using System.Text;
using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    /// <summary>
    /// 新属性（claude/new-stats）：倍攻、倍攻几率、切割、反伤、固定减伤、对人/对怪/BOSS 增伤、对人/对怪减伤、破防。
    /// 配置：Configs\NewStats.ini（不存在时自动生成带中文说明的默认配置）。GM 命令 @重载属性 生效。
    ///
    /// 伤害流程（在 HumanObject / MonsterObject 的 Attacked 里调用）：
    ///   1. 算出防御后 → 破防：防御 × (1 - 破防%)
    ///   2. 防御挡住全部伤害时，有切割照样打（可关）
    ///   3. 净伤害 = 伤害 - 防御
    ///      净伤害 × (1 + 倍攻% + 对人或对怪增伤% + BOSS增伤%) × (1 - 目标的对人或对怪减伤%)
    ///      + 切割 - 目标的固定减伤（最少剩 MinDamage）
    ///   4. 扣血后 → 目标有反伤：最终伤害 × 反伤% 直接扣攻击者的血
    /// 原有的暴击、吸血、百分比减伤、反弹几率照旧在原来的位置算。
    /// </summary>
    public static class NewStatSystem
    {
        private static Envir Envir => Envir.Main;
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        public static string IniPath => Path.Combine(Settings.ConfigPath, "NewStats.ini");

        #region 配置项

        public static bool Enabled = true;
        public static bool Debug = false;
        public static int MinDamage = 1;

        public static int DoubleAttackMode = 0;      //0=常驻 1=几率
        public static int DoubleAttackDefaultRate = 0;
        public static int DoubleAttackMax = 500;
        public static int DoubleAttackRateMax = 100;
        public static bool DoubleAttackMagic = true;

        public static int CutMax = 0;
        public static int CutPvPPercent = 100;
        public static bool CutMagic = true;
        public static bool CutIgnoreBlock = true;

        public static int ReflectMax = 50;
        public static int ReflectMaxDamage = 0;
        public static bool ReflectPvP = true;
        public static bool ReflectPvE = true;

        public static int FixedReduceMax = 0;
        public static int PvPReduceMax = 80;
        public static int PvEReduceMax = 80;

        public static int PvPDamageMax = 0;
        public static int PvEDamageMax = 0;
        public static int BossDamageMax = 0;

        public static int IgnoreDefenceMax = 100;

        //[物品属性] / [怪物属性]：名字 → 属性
        private static readonly List<KeyValuePair<string, Stats>> ItemRules = new List<KeyValuePair<string, Stats>>();
        private static readonly List<KeyValuePair<string, Stats>> MonsterRules = new List<KeyValuePair<string, Stats>>();

        #endregion

        #region 读配置

        public static void Load()
        {
            try
            {
                if (!Directory.Exists(Settings.ConfigPath)) Directory.CreateDirectory(Settings.ConfigPath);
                if (!File.Exists(IniPath)) File.WriteAllText(IniPath, DefaultIni(), new UTF8Encoding(false));

                var ini = ReadIni(IniPath);

                Enabled = GetBool(ini, "总开关", "Enabled", true);
                Debug = GetBool(ini, "总开关", "Debug", false);
                MinDamage = GetInt(ini, "总开关", "MinDamage", 1, 0, 1000000);

                DoubleAttackMode = GetInt(ini, "倍攻", "Mode", 0, 0, 1);
                DoubleAttackDefaultRate = GetInt(ini, "倍攻", "DefaultRate", 0, 0, 100);
                DoubleAttackMax = GetInt(ini, "倍攻", "MaxPercent", 500, 0, 100000);
                DoubleAttackRateMax = GetInt(ini, "倍攻", "MaxRate", 100, 0, 100);
                DoubleAttackMagic = GetBool(ini, "倍攻", "AffectMagic", true);

                CutMax = GetInt(ini, "切割", "MaxValue", 0, 0, int.MaxValue);
                CutPvPPercent = GetInt(ini, "切割", "PvPPercent", 100, 0, 10000);
                CutMagic = GetBool(ini, "切割", "AffectMagic", true);
                CutIgnoreBlock = GetBool(ini, "切割", "IgnoreBlock", true);

                ReflectMax = GetInt(ini, "反伤", "MaxPercent", 50, 0, 1000);
                ReflectMaxDamage = GetInt(ini, "反伤", "MaxDamage", 0, 0, int.MaxValue);
                ReflectPvP = GetBool(ini, "反伤", "PvP", true);
                ReflectPvE = GetBool(ini, "反伤", "PvE", true);

                FixedReduceMax = GetInt(ini, "减伤", "FixedMax", 0, 0, int.MaxValue);
                PvPReduceMax = GetInt(ini, "减伤", "PvPMaxPercent", 80, 0, 100);
                PvEReduceMax = GetInt(ini, "减伤", "PvEMaxPercent", 80, 0, 100);

                PvPDamageMax = GetInt(ini, "增伤", "PvPMaxPercent", 0, 0, 100000);
                PvEDamageMax = GetInt(ini, "增伤", "PvEMaxPercent", 0, 0, 100000);
                BossDamageMax = GetInt(ini, "增伤", "BossMaxPercent", 0, 0, 100000);

                IgnoreDefenceMax = GetInt(ini, "破防", "MaxPercent", 100, 0, 100);
                EquipmentCaptions.Load(key => Get(ini, "DisplayNames", key));

                ItemRules.Clear();
                MonsterRules.Clear();
                LoadRules(ini, "物品属性", ItemRules);
                LoadRules(ini, "怪物属性", MonsterRules);

                MessageQueue.Enqueue(string.Format("新属性：{0}，倍攻{1}，物品规则 {2} 条，怪物规则 {3} 条。",
                    Enabled ? "已开启" : "已关闭", DoubleAttackMode == 0 ? "常驻" : "按几率", ItemRules.Count, MonsterRules.Count));
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("新属性配置读取失败（Configs\\NewStats.ini）：" + ex.Message);
            }
        }

        private static void LoadRules(Dictionary<string, Dictionary<string, string>> ini, string section, List<KeyValuePair<string, Stats>> list)
        {
            if (!ini.TryGetValue(section, out var sec)) return;
            foreach (var pair in sec)
            {
                Stats stats = ParseStats(pair.Value, section + " " + pair.Key);
                list.Add(new KeyValuePair<string, Stats>(pair.Key, stats));
            }
        }

        /// <summary>"倍攻:10,切割:20" → Stats。名字用中文名、别名或 Stat 英文名都行。</summary>
        public static Stats ParseStats(string text, string where = null)
        {
            Stats stats = new Stats();
            if (string.IsNullOrWhiteSpace(text)) return stats;

            foreach (string part in text.Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] kv = part.Split(new[] { ':', '：', '=' }, 2);
                if (kv.Length != 2) continue;

                if (!NewStatInfo.TryParse(kv[0], out Stat stat))
                {
                    MessageQueue.Enqueue(string.Format("新属性配置：不认识的属性名 {0}（{1}）", kv[0].Trim(), where));
                    continue;
                }
                if (!int.TryParse(kv[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                {
                    MessageQueue.Enqueue(string.Format("新属性配置：{0} 的数值 {1} 不是整数（{2}）", kv[0].Trim(), kv[1].Trim(), where));
                    continue;
                }
                stats.Values[stat] = value; //写 0 表示清掉，也要留着这一项
            }

            return stats;
        }

        /// <summary>
        /// 把 [物品属性] [怪物属性] 写进数据库的物品/怪物资料（覆盖写法：配置写多少就是多少，写 0 清掉）。
        /// 启动读完数据库后调一次，@重载属性 时再调。返回改动的物品资料，用来通知在线玩家。
        /// </summary>
        public static List<ItemInfo> ApplyDatabaseStats(bool items = true, bool monsters = true)
        {
            List<ItemInfo> changedItems = new List<ItemInfo>();
            if (Envir == null) return changedItems;

            foreach (var rule in items ? ItemRules : Enumerable.Empty<KeyValuePair<string, Stats>>())
            {
                List<ItemInfo> found = Envir.ItemInfoList.Where(x => NameMatches(rule.Key, x.Index, x.Name, x.FriendlyName)).ToList();
                if (found.Count == 0)
                {
                    MessageQueue.Enqueue("新属性配置 [物品属性]：找不到物品 " + rule.Key);
                    continue;
                }
                foreach (ItemInfo info in found)
                {
                    if (SetStats(info.Stats, rule.Value) && !changedItems.Contains(info)) changedItems.Add(info);
                }
            }

            foreach (var rule in monsters ? MonsterRules : Enumerable.Empty<KeyValuePair<string, Stats>>())
            {
                List<MonsterInfo> found = Envir.MonsterInfoList.Where(x => NameMatches(rule.Key, x.Index, x.Name, x.GameName) ||
                    x.LegacyGameName is { } old && NameMatches(rule.Key, x.Index, x.Name, old)).ToList();
                if (found.Count == 0 && GmDatabaseNameAliases.Monster(Envir, rule.Key) is { } alias) found.Add(alias);
                if (found.Count == 0)
                {
                    MessageQueue.Enqueue("新属性配置 [怪物属性]：找不到怪物 " + rule.Key);
                    continue;
                }
                foreach (MonsterInfo info in found)
                {
                    info.Stats ??= new Stats();
                    SetStats(info.Stats, rule.Value);
                }
            }

            return changedItems;
        }

        private static bool NameMatches(string key, int index, string name, string displayName)
        {
            key = key.Trim();
            if (key.StartsWith("#") && int.TryParse(key.Substring(1), out int id)) return id == index;
            return string.Equals(key, name, StringComparison.OrdinalIgnoreCase) || string.Equals(key, displayName, StringComparison.Ordinal);
        }

        private static bool SetStats(Stats target, Stats rule)
        {
            bool changed = false;
            foreach (var pair in rule.Values)
            {
                if (target[pair.Key] == pair.Value) continue;
                target[pair.Key] = pair.Value;
                changed = true;
            }
            return changed;
        }

        /// <summary>@重载属性：重读配置、重新套用物品/怪物属性、在线玩家刷新。</summary>
        public static void Reload()
        {
            var previousNames = EquipmentCaptions.Current;
            Load();
            List<ItemInfo> changed = ApplyDatabaseStats();

            foreach (PlayerObject player in Envir.Players.ToList())
            {
                if (player == null || player.Node == null) continue;
                foreach (ItemInfo info in changed) player.Enqueue(new S.NewItemInfo { Info = info });
                player.RefreshStats();
                EquipmentCaptions.Current.Refresh(player, previousNames);
            }
        }

        #endregion

        #region 伤害计算

        private static bool IsMagic(DefenceType type) => type == DefenceType.MAC || type == DefenceType.MACAgility;

        private static bool IsPlayerSide(MapObject ob) => ob != null && (ob.Race == ObjectType.Player || ob.Race == ObjectType.Hero);

        private static bool IsBoss(MapObject ob)
        {
            if (ob is not MonsterObject mon || mon.Info == null) return false;
            return mon.Info.IsBoss || BossNotice.IsBoss(mon.Info);
        }

        private static int Cap(int value, int max) => max > 0 ? Math.Min(value, max) : value;

        /// <summary>破防：目标防御减掉攻击者破防%。</summary>
        public static int AdjustArmour(MapObject attacker, int armour)
        {
            if (!Enabled || attacker?.Stats == null || armour <= 0) return armour;
            // ET 4 是概率跳过本次防御，保留原有的按比例破防。
            int chance = attacker.Stats[Stat.EtIgnoreDefenceChance];
            if (chance >= 100 || (chance > 0 && Envir.Random.Next(100) < chance)) return 0;
            int pct = Math.Min(Math.Max(0, attacker.Stats[Stat.IgnoreDefencePercent]), IgnoreDefenceMax);
            if (pct <= 0) return armour;
            return armour - (int)((long)armour * pct / 100);
        }

        /// <summary>这一下的切割值（已按配置封顶、打人折算）。</summary>
        public static int GetCut(MapObject attacker, MapObject target, DefenceType type)
        {
            if (!Enabled || attacker?.Stats == null) return 0;
            int cut = attacker.Stats[Stat.CutDamage];
            if (cut <= 0) return 0;
            if (IsMagic(type) && !CutMagic) return 0;
            cut = Cap(cut, CutMax);
            if (IsPlayerSide(target)) cut = (int)((long)cut * CutPvPPercent / 100);
            return cut;
        }

        /// <summary>防御有没有把这一下全挡住（有切割且配置允许时不算挡住）。</summary>
        public static bool Blocked(int damage, int armour, int cut)
        {
            if (armour < damage) return false;
            return !(Enabled && cut > 0 && CutIgnoreBlock);
        }

        /// <summary>
        /// 算完新属性后的伤害（返回值和原代码一样当“攻击力”用：净伤害 = 返回值 - armour）。
        /// </summary>
        public static int ApplyDamage(MapObject attacker, MapObject target, int damage, int armour, int cut, DefenceType type)
        {
            if (!Enabled || attacker?.Stats == null || target?.Stats == null) return damage;

            bool magic = IsMagic(type);
            bool pvpTarget = IsPlayerSide(target);
            bool pvpAttacker = IsPlayerSide(attacker);

            long net = Math.Max(0, damage - armour);
            long before = net;

            //倍攻
            int bonus = 0;
            bool doubleHit = false;
            int da = attacker.Stats[Stat.DoubleAttackPercent];
            if (da > 0 && (!magic || DoubleAttackMagic))
            {
                if (DoubleAttackMode == 0) doubleHit = true;
                else
                {
                    int rate = attacker.Stats[Stat.DoubleAttackRatePercent];
                    if (rate <= 0) rate = DoubleAttackDefaultRate;
                    rate = Math.Min(rate, DoubleAttackRateMax);
                    doubleHit = rate > 0 && Envir.Random.Next(100) < rate;
                }
                if (doubleHit) bonus += Cap(da, DoubleAttackMax);
            }

            //增伤
            if (pvpTarget) bonus += Cap(Math.Max(0, attacker.Stats[Stat.PvPDamagePercent]), PvPDamageMax);
            else bonus += Cap(Math.Max(0, attacker.Stats[Stat.PvEDamagePercent]), PvEDamageMax);
            if (IsBoss(target)) bonus += Cap(Math.Max(0, attacker.Stats[Stat.BossDamagePercent]), BossDamageMax);

            net = net * (100 + bonus) / 100;

            //目标的对人/对怪减伤
            int reduce = pvpAttacker
                ? Math.Min(Math.Max(0, target.Stats[Stat.PvPReducePercent]), PvPReduceMax)
                : Math.Min(Math.Max(0, target.Stats[Stat.PvEReducePercent]), PvEReduceMax);
            net = net * (100 - reduce) / 100;

            // ET 抗性只抵扣额外增伤，不能拿剩余抗性抵消原始伤害。
            int boost = attacker.Stats[Stat.EtDamageBoost];
            if (boost > 0)
            {
                int extra = Math.Max(0, boost - Math.Clamp(target.Stats[Stat.EtDamageResistance], 0, 1000));
                if (extra > 0)
                    net = Math.Clamp(net, 0, int.MaxValue) * (100L + extra) / 100;
            }
            int absorb = target.Stats[magic ? Stat.EtMagicAbsorb : Stat.EtPhysicalAbsorb];
            if (absorb > 0) net = net * (100 - Math.Min(100, absorb)) / 100;

            //切割（无视防御）
            net += Math.Max(0, cut);

            //固定减伤
            int fixedReduce = Cap(Math.Max(0, target.Stats[Stat.DamageReduceValue]), FixedReduceMax);
            if (fixedReduce > 0 && net > 0) net = Math.Max(Math.Min(MinDamage, net), net - fixedReduce);

            net = Math.Max(0, Math.Min(net, (long)int.MaxValue - Math.Max(0, armour)));

            if (Debug && attacker is PlayerObject dbg)
            {
                dbg.ReceiveChat(string.Format("[新属性] 原伤害{0} 防御{1} 净{2} → 倍攻{3} 增伤合计{4}% 目标减伤{5}% 切割{6} 固定减伤{7} → 最终{8}",
                    damage, armour, before, doubleHit ? "触发" : "未触发", bonus, reduce, cut, fixedReduce, net), ChatType.System);
            }

            return (int)(Math.Max(0, armour) + net);
        }

        internal static bool TryGetSpecialMonsterHitDamage(MapObject attacker, MonsterObject target, int damage, int armour,
            DefenceType type, out int finalDamage)
        {
            armour = AdjustArmour(attacker, armour);
            int cut = GetCut(attacker, target, type);
            finalDamage = 0;
            if (Blocked(damage, armour, cut)) return false;

            finalDamage = ApplyDamage(attacker, target, damage, armour, cut, type) - armour;
            return finalDamage > 0;
        }

        internal static bool AllowsFixedMonsterHit(MapObject attacker, MonsterObject target, int damage, int armour, DefenceType type)
        {
            return !Blocked(damage, AdjustArmour(attacker, armour), GetCut(attacker, target, type));
        }

        // 致命在原生或 ET 暴击之后独立计算。防御仅抵消额外伤害，不抵扣原净伤害。
        internal static int ApplyFatal(MapObject attacker, MapObject target, int armour, int damage)
        {
            if (!Enabled || damage <= armour) return damage;
            int chance = attacker.Stats[Stat.EtFatalChance];
            if (chance <= 0 || (chance < 100 && Envir.Random.Next(100) >= chance)) return damage;
            int boost = Math.Clamp(attacker.Stats[Stat.EtFatalBonus], 0, 1000);
            int guard = Math.Clamp(target.Stats[Stat.EtFatalDefence], 0, 100);
            long extra = ((long)damage - armour) * EquipmentElementRules.Current.FatalPower
                * (100 + boost) * (100 - guard) / 1_000_000L;
            return (int)Math.Min(int.MaxValue, damage + extra);
        }

        internal static bool TryCritical(MapObject attacker, MapObject target, int armour, ref int damage)
        {
            // 同一次命中最多触发一次暴击。保留原生判定、公式和出手顺序。
            if (Envir.Random.Next(100) < (attacker.Stats[Stat.CriticalRate] * Settings.CriticalRateWeight))
            {
                damage = (int)Math.Clamp(damage + Math.Floor(damage * (((double)attacker.Stats[Stat.CriticalDamage] / (double)Settings.CriticalDamageWeight) * 10)), 0D, int.MaxValue);
                return true;
            }
            if (!Enabled || damage <= armour) return false;
            long chance = (long)attacker.Stats[Stat.EtCriticalChance] - Math.Max(0, target.Stats[Stat.EtCriticalResistance]);
            if (chance <= 0 || (chance < 100 && Envir.Random.Next(100) >= chance)) return false;
            int power = EquipmentElementRules.Current.CriticalPower;
            if (attacker is PlayerObject player) power = player.LegacyElementPower(Stat.EtCriticalChance, power);
            long net = ((long)damage - armour) * power / 100;
            damage = (int)Math.Min(int.MaxValue, armour + net);
            return true;
        }

        /// <summary>扣血后调用：目标有反伤时，把最终伤害的一部分直接扣到攻击者身上（不再触发攻击者的反伤，不会来回弹）。</summary>
        public static void AfterHit(MapObject target, MapObject attacker, int finalDamage)
        {
            if (!Enabled || finalDamage <= 0 || target?.Stats == null || attacker == null || attacker == target || attacker.Dead) return;

            int pct = Math.Max(0, target.Stats[Stat.ReflectDamagePercent]);
            int chance = target.Stats[Stat.EtReflectChance];
            if (pct == 0 && chance <= 0) return;
            bool fromPlayer = IsPlayerSide(attacker);
            if (fromPlayer && !ReflectPvP) return;
            if (!fromPlayer && !ReflectPvE) return;

            if (chance >= 100 || (chance > 0 && Envir.Random.Next(100) < chance))
            {
                int power = EquipmentElementRules.Current.ReflectPower;
                if (target is PlayerObject owner) power = owner.LegacyElementPower(Stat.EtReflectChance, power);
                pct = Math.Max(pct, power);
            }
            pct = Math.Min(pct, ReflectMax);
            int dmg = (int)Math.Min(int.MaxValue, (long)finalDamage * pct / 100);
            dmg = Cap(dmg, ReflectMaxDamage);
            if (dmg <= 0) return;

            if (attacker is HumanObject human)
            {
                human.LastHitter = target;
                human.LastHitTime = Envir.Time + 10000;
                human.BroadcastDamageIndicator(DamageType.Hit, -dmg);
                human.ChangeHP(-dmg);
            }
            else if (attacker is MonsterObject monster)
            {
                if ((monster.EXPOwner == null || monster.EXPOwner.Dead) && target is PlayerObject owner) monster.EXPOwner = owner;
                monster.BroadcastDamageIndicator(DamageType.Hit, -dmg);
                monster.ChangeHP(-dmg);
            }
            else return;

            if (Debug && target is PlayerObject dbg)
                dbg.ReceiveChat(string.Format("[新属性] 反伤 {0}% → 反给 {1} {2} 点", pct, attacker.Name, dmg), ChatType.System);
        }

        #endregion

        #region 属性 buff

        /// <summary>
        /// 给人物加/改一项新属性 buff（同一个 buff 里可以放多种属性；value=0 去掉这一项）。
        /// seconds&gt;0：时间重置为这么多秒；seconds=0：原来有 buff 就沿用剩余时间，没有就给长期（约 24 天在线时间）。
        /// </summary>
        public static void SetBuffStat(HumanObject player, Stat stat, int value, int seconds)
        {
            Stats stats = new Stats();
            bool hasOld = player.HasBuff(BuffType.NewStat, out Buff old) && !old.FlagForRemoval;

            if (hasOld) stats.Add(old.Stats);
            stats[stat] = value;

            if (stats.Values.Count == 0)
            {
                if (hasOld) player.RemoveBuff(BuffType.NewStat);
                return;
            }

            int duration = seconds > 0 ? (int)Math.Min(int.MaxValue, (long)seconds * Settings.Second)
                         : hasOld ? (int)Math.Max(1, Math.Min(int.MaxValue, old.ExpireTime))
                         : int.MaxValue;

            if (old != null) old.FlagForRemoval = false; //刚被删掉还没清走的旧 buff，直接复用
            player.AddBuff(BuffType.NewStat, player, duration, stats);
        }

        public static void ClearBuff(HumanObject player)
        {
            player.RemoveBuff(BuffType.NewStat);
        }

        #endregion

        #region GM / 玩家命令

        /// <summary>
        /// @新属性 [角色名]      看自己（GM 可看别人）的新属性合计
        /// @设属性 位置 属性 数值  GM：改身上装备的附加属性（测试用）
        /// @属性buff 属性 数值 秒  GM：给自己加属性 buff（秒=0 长期，数值=0 去掉）
        /// @重载属性             GM：重读 Configs\NewStats.ini
        /// </summary>
        public static bool ProcessCommand(PlayerObject player, string[] parts)
        {
            switch (parts[0].ToUpper())
            {
                case "新属性":
                case "NEWSTATS":
                    {
                        PlayerObject who = player;
                        if (parts.Length >= 2 && player.IsGM)
                        {
                            who = Envir.GetPlayer(parts[1]);
                            if (who == null)
                            {
                                player.ReceiveChat("找不到在线角色 " + parts[1], ChatType.System);
                                return true;
                            }
                        }
                        player.ReceiveChat(string.Format("{0} 的新属性：{1}", who.Name, Describe(who.Stats, true)), ChatType.System);
                        return true;
                    }

                case "设属性":
                case "SETITEMSTAT":
                    {
                        if (!player.IsGM) return false;
                        if (parts.Length < 4 || !NewStatInfo.TryParse(parts[2], out Stat stat) || !int.TryParse(parts[3], out int value))
                        {
                            player.ReceiveChat("用法：@设属性 装备位置 属性名 数值（例：@设属性 武器 倍攻 20）", ChatType.System);
                            return true;
                        }
                        player.ReceiveChat(SetEquippedStat(player, parts[1], stat, value, false) ? "已设置。" : "这个位置没有装备。", ChatType.System);
                        return true;
                    }

                case "属性BUFF":
                case "STATBUFF":
                    {
                        if (!player.IsGM) return false;
                        int seconds = 0;
                        if (parts.Length < 3 || !NewStatInfo.TryParse(parts[1], out Stat stat) || !int.TryParse(parts[2], out int value) ||
                            (parts.Length >= 4 && !int.TryParse(parts[3], out seconds)))
                        {
                            player.ReceiveChat("用法：@属性buff 属性名 数值 [秒数]（秒数 0 或不写 = 长期，数值 0 = 去掉）", ChatType.System);
                            return true;
                        }
                        SetBuffStat(player, stat, value, seconds);
                        player.ReceiveChat("已设置属性 buff。", ChatType.System);
                        return true;
                    }

                case "重载属性":
                case "RELOADNEWSTATS":
                    if (!player.IsGM) return false;
                    Reload();
                    player.ReceiveChat("新属性配置已重载。", ChatType.System);
                    return true;
            }

            return false;
        }

        /// <summary>只列新属性（all=false 时只列有值的）。</summary>
        public static string Describe(Stats stats, bool onlyNonZero)
        {
            StringBuilder sb = new StringBuilder();
            foreach (var e in NewStatInfo.All)
            {
                int v = stats[e.Stat];
                if (onlyNonZero && v == 0) continue;
                if (sb.Length > 0) sb.Append('，');
                sb.Append(NewStatInfo.Format(e.Stat, v));
            }
            return sb.Length == 0 ? "无" : sb.ToString();
        }

        #endregion

        #region 装备附加属性读写（脚本、GM 命令共用）

        public static UserItem GetEquipped(PlayerObject player, string slotText)
        {
            if (ItemBoxSystem.IsBoxSlot(slotText)) return ItemBoxSystem.GetItem(player, slotText, out _); //位置写 -1 / OK框 = 物品框里那件（claude/item-attr）
            int slot = StrengthenSystem.ParseSlot(slotText);
            if (slot < 0 || slot >= player.Info.Equipment.Length) return null;
            return player.Info.Equipment[slot];
        }

        /// <summary>装备的附加属性值（UserItem.AddedStats，不含数据库基础属性）。没穿返回 null。</summary>
        public static int? GetEquippedStat(PlayerObject player, string slotText, Stat stat)
        {
            UserItem item = GetEquipped(player, slotText);
            return item?.AddedStats[stat];
        }

        /// <summary>改装备附加属性。add=true 时在原值上加。</summary>
        public static bool SetEquippedStat(PlayerObject player, string slotText, Stat stat, int value, bool add)
        {
            UserItem item = GetEquipped(player, slotText);
            if (item == null) return false;

            item.AddedStats[stat] = add ? item.AddedStats[stat] + value : value;
            player.Enqueue(new S.RefreshItem { Item = item });
            player.RefreshStats();
            return true;
        }

        /// <summary>清装备附加属性：stat=null 清全部附加属性。</summary>
        public static bool ClearEquippedStat(PlayerObject player, string slotText, Stat? stat)
        {
            UserItem item = GetEquipped(player, slotText);
            if (item == null) return false;

            if (stat.HasValue) item.AddedStats[stat.Value] = 0;
            else item.AddedStats.Clear();

            player.Enqueue(new S.RefreshItem { Item = item });
            player.RefreshStats();
            return true;
        }

        #endregion

        #region ini

        private static Dictionary<string, Dictionary<string, string>> ReadIni(string path)
        {
            var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> current = null;
            bool isObjectSection = false;

            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("//")) continue;

                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    string name = line.Substring(1, line.Length - 2).Trim();
                    isObjectSection = name is "物品属性" or "怪物属性";
                    if (!result.TryGetValue(name, out current))
                    {
                        current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        result[name] = current;
                    }
                    continue;
                }

                int eq = line.IndexOf('=');
                if (eq <= 0 || current == null) continue;
                string key = line.Substring(0, eq).Trim();
                if (key.StartsWith("#") && (!isObjectSection ||
                    !int.TryParse(key.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out _))) continue;

                string value = line.Substring(eq + 1);
                int comment = value.IndexOf(';');
                if (comment >= 0) value = value.Substring(0, comment);
                current[key] = value.Trim();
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
            return string.IsNullOrWhiteSpace(v) ? def : ConfigReport.Bad(IniPath, section, key, ConfigReport.Switch, def);
        }

        private static int GetInt(Dictionary<string, Dictionary<string, string>> ini, string section, string key, int def, int min, int max)
        {
            string v = Get(ini, section, key);
            if (string.IsNullOrWhiteSpace(v)) return def;
            if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result))
                return ConfigReport.Bad(IniPath, section, key, ConfigReport.Integer, def);
            return Math.Max(min, Math.Min(max, result));
        }

        private static string DefaultIni()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("; ==========================================================");
            sb.AppendLine("; 新属性配置（Configs\\NewStats.ini）");
            sb.AppendLine("; 改完在游戏里用 GM 命令 @重载属性 生效，不用重启。");
            sb.AppendLine("; 行尾 ; 后面是说明。百分比都写整数，10 就是 10%。上限写 0 = 不封顶。");
            sb.AppendLine(";");
            sb.AppendLine("; 新属性一共 11 个（脚本、配置里写中文名或英文名都行）：");
            sb.AppendLine(";   倍攻 DoubleAttackPercent        伤害 +X%（按下面 [倍攻] Mode 常驻或按几率）");
            sb.AppendLine(";   倍攻几率 DoubleAttackRatePercent 几率模式下每次攻击 X% 触发倍攻");
            sb.AppendLine(";   切割 CutDamage                  无视防御的固定附加伤害");
            sb.AppendLine(";   反伤 ReflectDamagePercent       受到伤害的 X% 直接反给攻击者");
            sb.AppendLine(";   固定减伤 DamageReduceValue      每次受到的伤害减 X");
            sb.AppendLine(";   对人增伤 / 对怪增伤 / BOSS增伤  打玩家/英雄、打怪、打 BOSS 时伤害 +X%");
            sb.AppendLine(";   对人减伤 / 对怪减伤             受到玩家/英雄、怪物的伤害 -X%");
            sb.AppendLine(";   破防 IgnoreDefencePercent       无视目标 X% 的防御（物理防御和魔御都算）");
            sb.AppendLine("; 引擎原来就有、这里没重复做的：吸血、百分比减伤、反弹几率、暴击、经验加成、爆率加成、金币加成。");
            sb.AppendLine(";");
            sb.AppendLine("; 伤害顺序：防御 ×(1-破防%) → 净伤害=伤害-防御 → ×(1+倍攻%+增伤%) → ×(1-目标减伤%) → +切割 → -目标固定减伤 → 扣血 → 目标反伤");
            sb.AppendLine("; ==========================================================");
            sb.AppendLine();
            sb.AppendLine("[总开关]");
            sb.AppendLine("Enabled=true      ; false = 新属性全部不生效（装备上的数值还在）");
            sb.AppendLine("Debug=false       ; true = 每次攻击在攻击者聊天框显示计算过程（测试用，正式开服关掉）");
            sb.AppendLine("MinDamage=1       ; 固定减伤减完后最少还剩多少伤害");
            sb.AppendLine();
            sb.AppendLine("[倍攻]");
            sb.AppendLine("Mode=0            ; 0 = 常驻：每次攻击都 +倍攻%；1 = 几率：按倍攻几率触发");
            sb.AppendLine("DefaultRate=0     ; 几率模式下，身上没有倍攻几率时用的默认几率%");
            sb.AppendLine("MaxPercent=500    ; 倍攻最多算到多少%");
            sb.AppendLine("MaxRate=100       ; 倍攻几率最多算到多少%");
            sb.AppendLine("AffectMagic=true  ; 魔法/道术伤害也吃倍攻");
            sb.AppendLine();
            sb.AppendLine("[切割]");
            sb.AppendLine("MaxValue=0        ; 切割最多算多少点，0 = 不封顶");
            sb.AppendLine("PvPPercent=100    ; 打玩家/英雄时切割按百分之几算（比如 50 = 打人切割减半）");
            sb.AppendLine("AffectMagic=true  ; 魔法/道术也带切割");
            sb.AppendLine("IgnoreBlock=true  ; 防御把伤害全挡住时，切割照样打出来");
            sb.AppendLine();
            sb.AppendLine("[反伤]");
            sb.AppendLine("MaxPercent=50     ; 反伤最多算到多少%");
            sb.AppendLine("MaxDamage=0       ; 每次最多反多少点，0 = 不限");
            sb.AppendLine("PvP=true          ; 被玩家/英雄打时反伤");
            sb.AppendLine("PvE=true          ; 被怪物打时反伤");
            sb.AppendLine();
            sb.AppendLine("[减伤]");
            sb.AppendLine("FixedMax=0        ; 固定减伤最多算多少点，0 = 不封顶");
            sb.AppendLine("PvPMaxPercent=80  ; 对人减伤最多算到多少%");
            sb.AppendLine("PvEMaxPercent=80  ; 对怪减伤最多算到多少%");
            sb.AppendLine();
            sb.AppendLine("[增伤]");
            sb.AppendLine("PvPMaxPercent=0   ; 对人增伤上限%，0 = 不封顶");
            sb.AppendLine("PvEMaxPercent=0   ; 对怪增伤上限%");
            sb.AppendLine("BossMaxPercent=0  ; BOSS 增伤上限%（BOSS = 怪物资料勾了 IsBoss，或 BOSS 公告配置里算 BOSS 的怪）");
            sb.AppendLine();
            sb.AppendLine("[破防]");
            sb.AppendLine("MaxPercent=100    ; 破防最多算到多少%");
            sb.AppendLine();
            sb.AppendLine("[物品属性]");
            sb.AppendLine("; 给数据库里的物品加新属性（覆盖写法：写多少就是多少，写 0 清掉）。");
            sb.AppendLine("; 左边写物品内部名（英文）、中文显示名，或 #物品编号。同名的物品都会改。");
            sb.AppendLine("; 物品名=属性:数值,属性:数值");
            sb.AppendLine("; 例：");
            sb.AppendLine("; 裁决之杖=倍攻:10,切割:20");
            sb.AppendLine("; #1234=反伤:5,固定减伤:10");
            sb.AppendLine();
            sb.AppendLine("[怪物属性]");
            sb.AppendLine("; 给怪物加新属性，写法同上。改完新刷出来的怪才生效。");
            sb.AppendLine("; 例：");
            sb.AppendLine("; 沃玛教主=切割:30,反伤:10,对人减伤:20");
            return sb.ToString();
        }

        #endregion
    }
}
