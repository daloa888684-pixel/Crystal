using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Server.MirNetwork;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    /// <summary>
    /// 战斗力系统（claude/combat-power）。
    /// 战斗力 = 基础值 + 每个属性 × 权重（+ 等级 × 权重 + 转生次数 × 权重），四舍五入取整。
    /// 属性用的是人物身上最终的属性（装备、强化、套装、技能、BUFF、行会BUFF、转生称号都已经加在里面）。
    /// 配置：Configs\CombatPower.ini（不存在时自动生成带中文说明的默认配置，数值都是占位）。
    /// GM：@重载战力  @战力 [角色名]。脚本：CHECKCOMBATPOWER / CHECKHEROCOMBATPOWER、&lt;$COMBATPOWER&gt; / &lt;$HEROCOMBATPOWER&gt;。
    /// 以后加了新属性（倍攻、切割……），只要在 Stat 枚举里加上，再在 ini 的 [Weights] 里写一行 英文名=权重 就会算进去。
    /// </summary>
    public static class CombatPowerSystem
    {
        public const byte KindSelf = 0, KindHero = 1, KindInspect = 2;

        private static MessageQueue MessageQueue => MessageQueue.Instance;
        private static Envir Envir => Envir.Main;

        public static string IniPath => Path.Combine(Settings.ConfigPath, "CombatPower.ini");

        public static bool Enabled = true;
        public static bool ShowInCharacter = true;
        public static bool ShowInInspect = true;
        public static bool PlayerCommand = true;
        public static double BaseValue = 0;
        public static double LevelWeight = 0;
        public static double RebirthWeight = 0;

        /// <summary>通用权重。</summary>
        private static Dictionary<Stat, double> _weights = new Dictionary<Stat, double>();
        /// <summary>职业单独的权重（只放和通用不一样的）。</summary>
        private static readonly Dictionary<MirClass, Dictionary<Stat, double>> _classWeights = new Dictionary<MirClass, Dictionary<Stat, double>>();

        private static int _version = 1;

        private sealed class PowerState
        {
            public long Value;
            public bool Calculated;
            public long SentValue = long.MinValue;
            public int SentVersion;
        }

        private static readonly ConditionalWeakTable<HumanObject, PowerState> States = new ConditionalWeakTable<HumanObject, PowerState>();

        #region 中文名

        /// <summary>ini 里可以写中文名，也可以直接写 Stat 的英文名。</summary>
        private static readonly Dictionary<string, Stat> ChineseNames = new Dictionary<string, Stat>(StringComparer.OrdinalIgnoreCase)
        {
            { "防御下限", Stat.MinAC }, { "防御上限", Stat.MaxAC },
            { "魔防下限", Stat.MinMAC }, { "魔防上限", Stat.MaxMAC },
            { "攻击下限", Stat.MinDC }, { "攻击上限", Stat.MaxDC },
            { "魔法下限", Stat.MinMC }, { "魔法上限", Stat.MaxMC },
            { "道术下限", Stat.MinSC }, { "道术上限", Stat.MaxSC },
            { "准确", Stat.Accuracy }, { "敏捷", Stat.Agility },
            { "生命", Stat.HP }, { "魔法值", Stat.MP },
            { "攻击速度", Stat.AttackSpeed }, { "攻速", Stat.AttackSpeed },
            { "幸运", Stat.Luck },
            { "反弹", Stat.Reflect }, { "强度", Stat.Strong }, { "神圣", Stat.Holy },
            { "冰冻", Stat.Freezing }, { "毒攻", Stat.PoisonAttack },
            { "魔法躲避", Stat.MagicResist }, { "毒物躲避", Stat.PoisonResist },
            { "生命恢复", Stat.HealthRecovery }, { "魔法恢复", Stat.SpellRecovery }, { "中毒恢复", Stat.PoisonRecovery },
            { "暴击率", Stat.CriticalRate }, { "暴击伤害", Stat.CriticalDamage },
            { "吸血", Stat.HPDrainRatePercent }, { "伤害减免", Stat.DamageReductionPercent },
            { "攻击加成", Stat.AttackBonus },
            //新属性（claude/new-stats）
            { "倍攻", Stat.DoubleAttackPercent }, { "倍攻几率", Stat.DoubleAttackRatePercent },
            { "切割", Stat.CutDamage }, { "反伤", Stat.ReflectDamagePercent },
            { "固定减伤", Stat.DamageReduceValue },
            { "对人增伤", Stat.PvPDamagePercent }, { "对怪增伤", Stat.PvEDamagePercent }, { "BOSS增伤", Stat.BossDamagePercent },
            { "对人减伤", Stat.PvPReducePercent }, { "对怪减伤", Stat.PvEReducePercent },
            { "破防", Stat.IgnoreDefencePercent },
        };

        private static readonly Dictionary<string, MirClass> ClassSections = new Dictionary<string, MirClass>(StringComparer.OrdinalIgnoreCase)
        {
            { "Warrior", MirClass.Warrior }, { "战士", MirClass.Warrior },
            { "Wizard", MirClass.Wizard }, { "法师", MirClass.Wizard },
            { "Taoist", MirClass.Taoist }, { "道士", MirClass.Taoist },
            { "Assassin", MirClass.Assassin }, { "刺客", MirClass.Assassin },
            { "Archer", MirClass.Archer }, { "弓箭手", MirClass.Archer },
        };

        public static bool TryParseStat(string key, out Stat stat)
        {
            if (ChineseNames.TryGetValue(key, out stat)) return true;
            if (Enum.TryParse(key, true, out stat) && Enum.IsDefined(typeof(Stat), stat) && stat != Stat.Unknown) return true;
            stat = Stat.Unknown;
            return false;
        }

        public static string StatName(Stat stat)
        {
            foreach (var pair in ChineseNames)
                if (pair.Value == stat) return pair.Key;
            return stat.ToString();
        }

        #endregion

        #region 配置

        public static void Load()
        {
            try
            {
                if (!Directory.Exists(Settings.ConfigPath)) Directory.CreateDirectory(Settings.ConfigPath);
                if (!File.Exists(IniPath)) File.WriteAllText(IniPath, DefaultIni(), new UTF8Encoding(false));

                var ini = ReadIni(IniPath);
                const string main = "CombatPower";

                Enabled = GetBool(ini, main, "Enabled", true);
                ShowInCharacter = GetBool(ini, main, "ShowInCharacter", true);
                ShowInInspect = GetBool(ini, main, "ShowInInspect", true);
                PlayerCommand = GetBool(ini, main, "PlayerCommand", true);
                BaseValue = GetDouble(ini, main, "Base", 0);
                LevelWeight = GetDouble(ini, main, "Level", 0);
                RebirthWeight = GetDouble(ini, main, "Rebirth", 0);

                List<string> unknown = new List<string>();

                Dictionary<Stat, double> weights = new Dictionary<Stat, double>();
                if (ini.TryGetValue("Weights", out var w))
                    ParseWeights(w, weights, unknown);

                _classWeights.Clear();
                foreach (var section in ini)
                {
                    if (!ClassSections.TryGetValue(section.Key, out MirClass cls)) continue;
                    if (!_classWeights.TryGetValue(cls, out var cw))
                    {
                        cw = new Dictionary<Stat, double>();
                        _classWeights[cls] = cw;
                    }
                    ParseWeights(section.Value, cw, unknown);
                }

                _weights = weights;
                _version++;

                //已经在线的人按新权重重算
                if (Envir != null)
                {
                    foreach (PlayerObject player in Envir.Players.ToList())
                    {
                        Recalculate(player);
                        if (player.Hero != null) Recalculate(player.Hero);
                    }
                }

                MessageQueue.Enqueue(string.Format("战斗力：{0}，读取了 {1} 个属性权重，{2} 个职业单独设置。",
                    Enabled ? "已开启" : "已关闭", _weights.Count, _classWeights.Count));
                if (unknown.Count > 0)
                    MessageQueue.Enqueue("战斗力配置里认不出的属性名（已忽略）：" + string.Join("、", unknown));
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("战斗力配置读取失败（Configs\\CombatPower.ini）：" + ex.Message);
            }
        }

        private static void ParseWeights(Dictionary<string, string> section, Dictionary<Stat, double> target, List<string> unknown)
        {
            foreach (var pair in section)
            {
                if (!TryParseStat(pair.Key, out Stat stat))
                {
                    unknown.Add(pair.Key);
                    continue;
                }
                if (!double.TryParse(pair.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                {
                    unknown.Add(pair.Key + "=" + pair.Value);
                    continue;
                }
                target[stat] = value;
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

                string value = line.Substring(eq + 1).Trim();
                int comment = value.IndexOf(';');
                if (comment >= 0) value = value.Substring(0, comment).Trim(); //允许行尾注释：攻击上限=5 ; 说明

                current[line.Substring(0, eq).Trim()] = value;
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

        private static double GetDouble(Dictionary<string, Dictionary<string, string>> ini, string section, string key, double def)
        {
            string v = Get(ini, section, key);
            if (string.IsNullOrWhiteSpace(v)) return def;
            if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double result))
                return ConfigReport.Bad(IniPath, section, key, ConfigReport.Number, def);
            return result;
        }

        #endregion

        #region 计算

        private static double WeightOf(MirClass cls, Stat stat)
        {
            if (_classWeights.TryGetValue(cls, out var cw) && cw.TryGetValue(stat, out double v)) return v;
            return _weights.TryGetValue(stat, out double g) ? g : 0;
        }

        private static IEnumerable<Stat> WeightedStats(MirClass cls)
        {
            HashSet<Stat> all = new HashSet<Stat>(_weights.Keys);
            if (_classWeights.TryGetValue(cls, out var cw)) all.UnionWith(cw.Keys);
            return all;
        }

        private static int RebirthOf(HumanObject human)
        {
            return human is PlayerObject player ? player.RebirthLevel : 0;
        }

        /// <summary>按当前属性算战斗力（不存）。</summary>
        public static long Calculate(HumanObject human)
        {
            if (human == null || human.Stats == null) return 0;

            double total = BaseValue + human.Level * LevelWeight + RebirthOf(human) * RebirthWeight;

            foreach (Stat stat in WeightedStats(human.Class))
                total += human.Stats[stat] * WeightOf(human.Class, stat);

            if (double.IsNaN(total) || total <= 0) return 0;
            if (total >= long.MaxValue) return long.MaxValue;
            return (long)Math.Round(total, MidpointRounding.AwayFromZero);
        }

        /// <summary>每项属性贡献多少战斗力，GM 查看明细用（从大到小）。</summary>
        public static List<KeyValuePair<string, long>> Breakdown(HumanObject human)
        {
            var list = new List<KeyValuePair<string, long>>();
            if (human == null) return list;

            foreach (Stat stat in WeightedStats(human.Class))
            {
                long v = (long)Math.Round(human.Stats[stat] * WeightOf(human.Class, stat), MidpointRounding.AwayFromZero);
                if (v != 0) list.Add(new KeyValuePair<string, long>(string.Format("{0}{1}", StatName(stat), human.Stats[stat]), v));
            }
            if (LevelWeight != 0) list.Add(new KeyValuePair<string, long>("等级" + human.Level, (long)Math.Round(human.Level * LevelWeight)));
            int rebirth = RebirthOf(human);
            if (RebirthWeight != 0 && rebirth > 0) list.Add(new KeyValuePair<string, long>("转生" + rebirth, (long)Math.Round(rebirth * RebirthWeight)));
            if (BaseValue != 0) list.Add(new KeyValuePair<string, long>("基础", (long)Math.Round(BaseValue)));

            list.Sort((a, b) => b.Value.CompareTo(a.Value));
            return list;
        }

        /// <summary>HumanObject.RefreshStats 最后调用：属性变了就重算（穿脱装备、升级、强化、BUFF 都会走 RefreshStats）。</summary>
        public static void OnStatsRefreshed(HumanObject human)
        {
            if (human == null) return;
            Recalculate(human);
        }

        private static void Recalculate(HumanObject human)
        {
            PowerState state = States.GetOrCreateValue(human);
            state.Value = Calculate(human);
            state.Calculated = true;
        }

        /// <summary>取战斗力（脚本、命令、查看装备都用这个）。功能关闭时返回 0。</summary>
        public static long Get(HumanObject human)
        {
            if (human == null || !Enabled) return 0;
            PowerState state = States.GetOrCreateValue(human);
            if (!state.Calculated) Recalculate(human);
            return state.Value;
        }

        #endregion

        #region 发给客户端

        /// <summary>每次 PlayerObject.Process 调一次：自己或英雄的战斗力变了、或者重载了配置，就发一次。</summary>
        public static void Process(PlayerObject player)
        {
            if (player == null || player.Node == null) return;

            SendIfChanged(player, player, KindSelf);

            HeroObject hero = player.Hero;
            if (hero != null && hero.Node != null)
                SendIfChanged(player, hero, KindHero);
        }

        private static void SendIfChanged(PlayerObject receiver, HumanObject human, byte kind)
        {
            PowerState state = States.GetOrCreateValue(human);
            if (!state.Calculated) Recalculate(human);

            long value = Enabled ? state.Value : 0;
            if (state.SentVersion == _version && state.SentValue == value) return;

            state.SentVersion = _version;
            state.SentValue = value;

            receiver.Enqueue(new S.CombatPowerInfo
            {
                Kind = kind,
                Value = value,
                Show = Enabled && ShowInCharacter,
                Name = human.Name ?? string.Empty
            });
        }

        /// <summary>查看别人装备时，紧跟在 PlayerInspect 后面发。人不在线就不显示。</summary>
        public static void SendInspect(MirConnection con, HumanObject target)
        {
            if (con == null) return;

            bool show = Enabled && ShowInInspect && target != null;
            con.Enqueue(new S.CombatPowerInfo
            {
                Kind = KindInspect,
                Value = show ? Get(target) : 0,
                Show = show,
                Name = target?.Name ?? string.Empty
            });
        }

        #endregion

        #region 命令

        /// <summary>玩家 / GM 命令。处理了返回 true。</summary>
        public static bool ProcessCommand(PlayerObject player, string[] parts)
        {
            switch (parts[0].ToUpper())
            {
                case "战力":
                case "战斗力":
                case "COMBATPOWER":
                    {
                        if (parts.Length >= 2 && player.IsGM)
                        {
                            PlayerObject target = Envir.GetPlayer(parts[1]);
                            if (target == null)
                            {
                                player.ReceiveChat(string.Format("找不到在线玩家 {0}。", parts[1]), ChatType.System);
                                return true;
                            }
                            ShowPower(player, target, true);
                            if (target.Hero != null) ShowPower(player, target.Hero, false);
                            return true;
                        }

                        if (!PlayerCommand && !player.IsGM) return false;

                        ShowPower(player, player, player.IsGM);
                        if (player.Hero != null) ShowPower(player, player.Hero, false);
                        return true;
                    }

                case "重载战力":
                case "RELOADCOMBATPOWER":
                    if (!player.IsGM) return false;
                    Load();
                    player.ReceiveChat("战斗力配置已重载，在线玩家的战斗力已按新权重重算。", ChatType.System);
                    return true;
            }

            return false;
        }

        private static void ShowPower(PlayerObject viewer, HumanObject human, bool detail)
        {
            if (!Enabled)
            {
                viewer.ReceiveChat("战斗力功能没有开启。", ChatType.System);
                return;
            }

            viewer.ReceiveChat(string.Format("【{0}】战斗力：{1}", human.Name, Get(human)), ChatType.System);

            if (!detail) return;

            var parts = Breakdown(human);
            StringBuilder sb = new StringBuilder("明细：");
            int count = 0;
            foreach (var pair in parts)
            {
                if (count > 0) sb.Append("，");
                sb.AppendFormat("{0}→{1}", pair.Key, pair.Value);
                count++;
                if (count >= 12) { sb.Append("……"); break; }
            }
            if (count == 0) sb.Append("没有算分的属性");
            viewer.ReceiveChat(sb.ToString(), ChatType.Hint);
        }

        #endregion

        #region 默认配置

        private static string DefaultIni()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("; ==========================================================");
            sb.AppendLine("; 战斗力配置（Configs\\CombatPower.ini）");
            sb.AppendLine("; 战斗力 = 基础值 + 等级×Level + 转生次数×Rebirth + 每个属性×它的权重，四舍五入取整。");
            sb.AppendLine("; 属性是人物身上的最终属性：装备、强化、套装、技能、BUFF、行会BUFF、转生称号的加成都已经算在里面。");
            sb.AppendLine("; 下面的数值都是占位，按自己服调整。改完在游戏里用 GM 命令 @重载战力 生效，不用重启。");
            sb.AppendLine("; 权重可以是小数（比如 0.5），写 0 或者删掉那一行就是不算这个属性。");
            sb.AppendLine("; 属性名可以写中文（见下面），也可以写引擎里的英文名（比如 MaxDC）。");
            sb.AppendLine("; 以后再加别的属性，在 [Weights] 里加一行 英文名=权重 就会算进去。");
            sb.AppendLine("; ==========================================================");
            sb.AppendLine();
            sb.AppendLine("[CombatPower]");
            sb.AppendLine("; 总开关。关掉后界面不显示，脚本里战斗力都按 0 算");
            sb.AppendLine("Enabled=true");
            sb.AppendLine("; 角色面板（自己和英雄）显示战斗力");
            sb.AppendLine("ShowInCharacter=true");
            sb.AppendLine("; 查看别人装备时显示对方战斗力（对方要在线）");
            sb.AppendLine("ShowInInspect=true");
            sb.AppendLine("; 普通玩家能不能用 @战力 看自己的战斗力（GM 总是能用，GM 还能 @战力 角色名 看别人和明细）");
            sb.AppendLine("PlayerCommand=true");
            sb.AppendLine("; 基础值，每个人都有");
            sb.AppendLine("Base=0");
            sb.AppendLine("; 每级加多少（生命等属性本来就随等级涨，这里默认不重复加）");
            sb.AppendLine("Level=0");
            sb.AppendLine("; 每转加多少");
            sb.AppendLine("Rebirth=0");
            sb.AppendLine();
            sb.AppendLine("[Weights]");
            sb.AppendLine("; ---- 攻击类（下限 × 权重 + 上限 × 权重）----");
            sb.AppendLine("攻击下限=3");
            sb.AppendLine("攻击上限=5");
            sb.AppendLine("魔法下限=3");
            sb.AppendLine("魔法上限=5");
            sb.AppendLine("道术下限=3");
            sb.AppendLine("道术上限=5");
            sb.AppendLine("; ---- 防御类 ----");
            sb.AppendLine("防御下限=2");
            sb.AppendLine("防御上限=3");
            sb.AppendLine("魔防下限=2");
            sb.AppendLine("魔防上限=3");
            sb.AppendLine("; ---- 生命魔法 ----");
            sb.AppendLine("生命=0.5");
            sb.AppendLine("魔法值=0.2");
            sb.AppendLine("; ---- 其他 ----");
            sb.AppendLine("准确=10");
            sb.AppendLine("敏捷=10");
            sb.AppendLine("攻击速度=20");
            sb.AppendLine("幸运=50");
            sb.AppendLine("暴击率=20");
            sb.AppendLine("暴击伤害=10");
            sb.AppendLine("反弹=10");
            sb.AppendLine("神圣=10");
            sb.AppendLine("冰冻=10");
            sb.AppendLine("毒攻=10");
            sb.AppendLine("强度=5");
            sb.AppendLine("魔法躲避=5");
            sb.AppendLine("毒物躲避=5");
            sb.AppendLine("生命恢复=3");
            sb.AppendLine("魔法恢复=2");
            sb.AppendLine("中毒恢复=2");
            sb.AppendLine("吸血=15");
            sb.AppendLine("伤害减免=20");
            sb.AppendLine("; ---- 新属性（NewStats.ini）：带 % 的按每 1% 算，切割和固定减伤按每 1 点算 ----");
            sb.AppendLine("倍攻=3");
            sb.AppendLine("倍攻几率=2");
            sb.AppendLine("切割=1.5");
            sb.AppendLine("反伤=3");
            sb.AppendLine("固定减伤=1.5");
            sb.AppendLine("对人增伤=2");
            sb.AppendLine("对怪增伤=2");
            sb.AppendLine("BOSS增伤=1");
            sb.AppendLine("对人减伤=2");
            sb.AppendLine("对怪减伤=2");
            sb.AppendLine("破防=2");
            sb.AppendLine();
            sb.AppendLine("; ---- 职业单独设置：只写和 [Weights] 不一样的行，没写的沿用 [Weights] ----");
            sb.AppendLine("; 默认只算本职业的主攻击，别的职业的攻击属性按 0 算。节名可以写中文职业名或英文名。");
            sb.AppendLine("[战士]");
            sb.AppendLine("魔法下限=0");
            sb.AppendLine("魔法上限=0");
            sb.AppendLine("道术下限=0");
            sb.AppendLine("道术上限=0");
            sb.AppendLine();
            sb.AppendLine("[法师]");
            sb.AppendLine("攻击下限=0");
            sb.AppendLine("攻击上限=0");
            sb.AppendLine("道术下限=0");
            sb.AppendLine("道术上限=0");
            sb.AppendLine();
            sb.AppendLine("[道士]");
            sb.AppendLine("攻击下限=0");
            sb.AppendLine("攻击上限=0");
            sb.AppendLine("魔法下限=0");
            sb.AppendLine("魔法上限=0");
            sb.AppendLine();
            sb.AppendLine("[刺客]");
            sb.AppendLine("魔法下限=0");
            sb.AppendLine("魔法上限=0");
            sb.AppendLine("道术下限=0");
            sb.AppendLine("道术上限=0");
            sb.AppendLine();
            sb.AppendLine("[弓箭手]");
            sb.AppendLine("魔法下限=0");
            sb.AppendLine("魔法上限=0");
            sb.AppendLine("道术下限=0");
            sb.AppendLine("道术上限=0");
            return sb.ToString();
        }

        #endregion
    }
}
