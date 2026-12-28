using System.Diagnostics;
using System.Drawing;
using System.Text;
using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir
{
    /// <summary>
    /// 拦截触发点（claude/script-triggers）：在事情发生“之前”马上执行脚本，脚本可以改结果或拦下来。
    ///   [@_AttackDamage]   玩家打人/打怪，对方掉血前（脚本可改这次掉血量，或拦截）
    ///   [@_StruckDamage]   玩家被人/怪/宝宝打，自己掉血前（同上）
    ///   [@_BeginMagic]     玩家施法前（已过冷却和蓝量检查、还没扣蓝），可拦截
    ///   [@_DieDrop]        玩家死亡、开始掉东西前（每次死亡一次），拦截 = 这次什么都不掉
    ///   [@_DieDropItem]    某件东西已经判定要掉、真正掉出去前（每件一次），拦截 = 这件不掉
    ///   [@_TakeOnBefore]   穿装备前，拦截 = 穿不上
    ///   [@_TakeOffBefore]  脱装备前（包括换装时被换下的那件），拦截 = 脱不下
    /// 带名字的写法：[@_AttackDamage(怪名或“玩家”)]、[@_StruckDamage(怪名或“玩家”)]、[@_BeginMagic(技能名)]、
    ///   [@_DieDropItem(物品名)]、[@_TakeOnBefore(物品名)]、[@_TakeOffBefore(物品名)]。通用页面先执行，带名字的后执行。
    /// 和 PR #10 的触发点不同：这些是立即执行（不排到下一帧），所以能改结果。
    /// 脚本里没写对应页面时什么都不做：只查一次缓存好的集合，不拼字符串、不分配内存。
    /// 开关在 Configs\InterceptTriggers.ini。脚本命令见 NPCSegment.Intercept.cs。
    /// </summary>
    public static partial class ScriptTriggers
    {
        public static string InterceptConfigFile => Path.Combine(Settings.ConfigPath, "InterceptTriggers.ini");

        public static bool AttackDamageOn = true, StruckDamageOn = true, BeginMagicOn = true,
            DieDropOn = true, DieDropItemOn = true, TakeOnBeforeOn = true, TakeOffBeforeOn = true;

        /// <summary>拦截页面里又引发拦截页面（比如掉血页面里让人掉血）最多嵌套几层，超过直接跳过。</summary>
        public static int MaxInterceptDepth = 3;

        /// <summary>一个拦截页面执行超过这么多毫秒就在控制台提示（同一页面 60 秒最多提示一次）。0 = 不提示。</summary>
        public static int SlowWarnMs = 20;

        /// <summary>放在触发参数里的标记：有它说明当前是在拦截页面里，脚本可以用拦截命令。</summary>
        public const string InterceptMark = "__INTERCEPT";
        public const string CancelMark = "__CANCEL";

        private static HashSet<string> _triggerNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        [ThreadStatic] private static int _interceptDepth; // 怪物多线程时各算各的，不会漏减
        private static readonly Dictionary<string, long> _slowWarned = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        #region 配置

        public static void LoadInterceptConfig()
        {
            try
            {
                if (!File.Exists(InterceptConfigFile)) WriteDefaultInterceptConfig();

                var reader = new InIReader(InterceptConfigFile);
                AttackDamageOn = reader.ReadBoolean("Triggers", "AttackDamage", true);
                StruckDamageOn = reader.ReadBoolean("Triggers", "StruckDamage", true);
                BeginMagicOn = reader.ReadBoolean("Triggers", "BeginMagic", true);
                DieDropOn = reader.ReadBoolean("Triggers", "DieDrop", true);
                DieDropItemOn = reader.ReadBoolean("Triggers", "DieDropItem", true);
                TakeOnBeforeOn = reader.ReadBoolean("Triggers", "TakeOnBefore", true);
                TakeOffBeforeOn = reader.ReadBoolean("Triggers", "TakeOffBefore", true);
                MaxInterceptDepth = Math.Max(1, reader.ReadInt32("Limits", "MaxDepth", 3));
                SlowWarnMs = Math.Max(0, reader.ReadInt32("Limits", "SlowWarnMs", 20));
            }
            catch (Exception ex)
            {
                MessageQueue.Instance.Enqueue("读取 InterceptTriggers.ini 失败：" + ex.Message);
            }
        }

        private static void WriteDefaultInterceptConfig()
        {
            Directory.CreateDirectory(Settings.ConfigPath);
            File.WriteAllLines(InterceptConfigFile, new[]
            {
                "; 拦截触发点配置（改完重启服务端生效）。说明见 脚本拦截触发点说明.md",
                "; 页面写在 Envir\\NPCs\\00Default.txt 里；脚本里没写这个页面时不占性能，开关一般不用动。",
                "; [Triggers] True=开 False=关",
                ";   AttackDamage=玩家打别人掉血前  StruckDamage=玩家被打掉血前",
                ";   BeginMagic=施法前  DieDrop=死亡掉东西前(每次死亡一次)  DieDropItem=每件东西掉出前",
                ";   TakeOnBefore=穿装备前  TakeOffBefore=脱装备前",
                "; [Limits] MaxDepth=拦截页面里再引发拦截页面最多几层  SlowWarnMs=页面执行超过多少毫秒在控制台提示(0=不提示)",
                "[Triggers]",
                "AttackDamage=True",
                "StruckDamage=True",
                "BeginMagic=True",
                "DieDrop=True",
                "DieDropItem=True",
                "TakeOnBefore=True",
                "TakeOffBefore=True",
                "[Limits]",
                "MaxDepth=3",
                "SlowWarnMs=20",
            }, new UTF8Encoding(false));
        }

        #endregion

        #region 页面缓存

        /// <summary>HasPage 重建页面缓存时调用：记下所有写了页面的触发名（[@_AttackDamage(鸡)] 记成 AttackDamage）。</summary>
        private static void RebuildTriggerNames()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in _pageKeys)
            {
                if (key == null || !key.StartsWith("[@_", StringComparison.Ordinal)) continue;
                int end = key.IndexOfAny(new[] { '(', ']' }, 3);
                if (end > 3) names.Add(key.Substring(3, end - 3));
            }
            _triggerNames = names;
        }

        /// <summary>脚本里有没有写这个触发的任何页面（通用的或带名字的）。每次调用只做两次引用比较和一次集合查找。</summary>
        private static bool HasTrigger(string trigger)
        {
            NPCScript script = Envir?.DefaultNPC;
            if (script == null) return false;
            if (!ReferenceEquals(script, _cachedScript) || !ReferenceEquals(script.NPCPages, _cachedPages)) HasPage(string.Empty); //重建缓存
            return _triggerNames.Contains(trigger);
        }

        #endregion

        #region 执行

        /// <summary>立即执行拦截页面。返回 false = 脚本拦截了。args 里的值会被脚本命令改掉（比如 DAMAGE）。</summary>
        private static bool RunIntercept(PlayerObject player, string[] keys, Dictionary<string, string> args)
        {
            if (keys == null || player == null) return true;
            if (_interceptDepth >= MaxInterceptDepth) return true;

            args[InterceptMark] = "1";
            _interceptDepth++;
            long start = SlowWarnMs > 0 ? Stopwatch.GetTimestamp() : 0;

            try
            {
                Run(new Pending { Player = player, Keys = keys, Args = args });
            }
            finally
            {
                _interceptDepth--;
            }

            if (SlowWarnMs > 0)
            {
                double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                if (ms >= SlowWarnMs)
                {
                    string page = string.Join(",", keys);
                    long now = Envir?.Time ?? 0;
                    if (!_slowWarned.TryGetValue(page, out long last) || now - last > 60000 || now < last)
                    {
                        _slowWarned[page] = now;
                        MessageQueue.Instance.Enqueue(string.Format("拦截触发页面 {0} 执行用了 {1:0.0} 毫秒，页面里别写重活（{2}）", page, ms, player.Name));
                    }
                }
            }

            return !args.ContainsKey(CancelMark);
        }

        /// <summary>当前是不是在拦截页面里（拦截命令只在这里有效）。</summary>
        public static bool TryGetInterceptArgs(PlayerObject player, out Dictionary<string, string> args)
        {
            args = null;
            if (player?.NPCData == null) return false;
            if (!player.NPCData.TryGetValue(ArgKey, out object obj) || obj is not Dictionary<string, string> dict) return false;
            if (!dict.ContainsKey(InterceptMark)) return false;
            args = dict;
            return true;
        }

        #endregion

        #region 伤害

        /// <summary>
        /// 掉血前调用。hit = 这次实际要掉的血（已算完防御、新属性、暴击）。返回脚本改过的掉血量，&lt;=0 表示这次不掉血。
        /// attacker：打人的一方（英雄打人时传英雄本身）；target：被打的一方。
        /// </summary>
        public static int BeforeDamage(MapObject attacker, MapObject target, int hit, DefenceType type)
        {
            if (hit <= 0 || attacker == null || target == null) return hit;

            //没写页面时最快返回
            bool attack = AttackDamageOn && attacker is PlayerObject && HasTrigger("AttackDamage");
            bool struck = StruckDamageOn && target is PlayerObject && HasTrigger("StruckDamage");
            if (!attack && !struck) return hit;

            if (attack)
            {
                var attackPlayer = (PlayerObject)attacker;
                if (attackPlayer.Node != null)
                {
                    string[] keys = FindKeys("AttackDamage", ObjectNames(target));
                    if (keys != null)
                    {
                        var args = DamageArgs(hit, type);
                        AddObjectArgs(args, "TARGET", target);
                        WithCurrentTarget(args, target); //<$C.USERNAME> 等（claude/gom-cmd3-combat）
                        args["TARGETOBJECTID"] = target.ObjectID.ToString();
                        args["TARGETISMONSTER"] = target is MonsterObject ? "1" : "0";
                        args["TRIGGERNAME"] = args["TARGETNAME"];
                        if (!RunIntercept(attackPlayer, keys, args)) return 0;
                        hit = ReadDamage(args, hit);
                        if (hit <= 0) return 0;
                    }
                }
            }

            if (struck)
            {
                var struckPlayer = (PlayerObject)target;
                if (struckPlayer.Node != null && !struckPlayer.Dead)
                {
                    string[] keys = FindKeys("StruckDamage", ObjectNames(attacker));
                    if (keys != null)
                    {
                        var args = DamageArgs(hit, type);
                        AddObjectArgs(args, "ATTACKER", attacker);
                        WithCurrentTarget(args, attacker); //<$C.USERNAME> 等（claude/gom-cmd3-combat）
                        args["TRIGGERNAME"] = args["ATTACKERNAME"];
                        if (!RunIntercept(struckPlayer, keys, args)) return 0;
                        hit = ReadDamage(args, hit);
                    }
                }
            }

            return hit;
        }

        /// <summary>
        /// 给 Attacked 用：damage - armour 是这次要掉的血，脚本改了就改 damage。
        /// 返回 true = 脚本让这次不掉血（显示“没打中”，调用处直接 return 0）。
        /// </summary>
        public static bool InterceptDamage(MapObject attacker, MapObject target, ref int damage, int armour, DefenceType type)
        {
            int hit = damage - armour;
            if (hit <= 0) return false;

            int changed = BeforeDamage(attacker, target, hit, type);
            if (changed > 0 && attacker is PlayerObject dealer)
                changed = dealer.ClassicGomOutgoing(target, dealer.GomAdjustOutgoingHit(target, changed)); //CHANGEDAMAGE 带秒数的（claude/gom-cmd4-combat）
            if (changed > 0 && target is PlayerObject recipient)
                changed = recipient.ClassicGomIncoming(attacker, recipient.GomAdjustIncomingHit(attacker, changed)); //吸收、防秒杀（claude/gom-cmd4-combat）
            if (changed > 0 && PlayerObject.GomTrackHits && attacker is PlayerObject player)
                player.GomRecordHit(target, Envir.Main.Time);
            if (changed == hit) return false;

            if (changed <= 0)
            {
                target.BroadcastDamageIndicator(DamageType.Miss);
                return true;
            }

            damage = (int)Math.Min(int.MaxValue, (long)armour + changed);
            return false;
        }

        private static Dictionary<string, string> DamageArgs(int hit, DefenceType type)
        {
            return new Dictionary<string, string>
            {
                ["DAMAGE"] = hit.ToString(),
                ["ORIGINDAMAGE"] = hit.ToString(),
                ["DAMAGETYPE"] = DefenceName(type),
            };
        }

        private static int ReadDamage(Dictionary<string, string> args, int old)
        {
            if (args.TryGetValue("DAMAGE", out string s) && long.TryParse(s, out long v))
                return (int)Math.Max(0, Math.Min(int.MaxValue, v));
            return old;
        }

        public static string DefenceName(DefenceType type)
        {
            switch (type)
            {
                case DefenceType.ACAgility: return "物理";
                case DefenceType.AC: return "物理必中";
                case DefenceType.MACAgility: return "魔法";
                case DefenceType.MAC: return "魔法必中";
                case DefenceType.Agility: return "无视防御";
                case DefenceType.Repulsion: return "推开";
                case DefenceType.None: return "真实";
            }
            return type.ToString();
        }

        /// <summary>玩家 / 英雄 / 宝宝 / 怪物</summary>
        public static string ObjectTypeName(MapObject ob)
        {
            switch (ob)
            {
                case PlayerObject: return "玩家";
                case HeroObject: return "英雄";
                case MonsterObject monster: return monster.Master != null ? "宝宝" : "怪物";
            }
            return ob?.Race.ToString() ?? string.Empty;
        }

        /// <summary>带名字页面能匹配的名字：怪物是内部名和中文名，再加类型词（玩家/英雄/宝宝/怪物）。</summary>
        private static string[] ObjectNames(MapObject ob)
        {
            if (ob is MonsterObject monster && monster.Info != null)
                return new[] { monster.Info.Name, monster.Info.GameName, monster.Info.LegacyGameName, ObjectTypeName(ob) };
            return new[] { ObjectTypeName(ob) };
        }

        private static void AddObjectArgs(Dictionary<string, string> args, string prefix, MapObject ob)
        {
            string name, code;
            if (ob is MonsterObject monster && monster.Info != null)
            {
                code = monster.Info.Name;
                name = monster.Info.GameName;
            }
            else
            {
                code = ob.Name ?? string.Empty;
                name = code;
            }

            args[prefix + "NAME"] = name ?? string.Empty;
            args[prefix + "CODE"] = code ?? string.Empty;
            args[prefix + "TYPE"] = ObjectTypeName(ob);
            args[prefix + "LEVEL"] = ob.Level.ToString();
            args[prefix + "HP"] = ob.Health.ToString();
            args[prefix + "MAXHP"] = ob.MaxHealth.ToString();
        }

        #endregion

        #region 施法

        /// <summary>施法前（冷却、蓝量都够，还没扣蓝）。返回 false = 脚本拦截，不放这个技能。</summary>
        public static bool BeforeMagic(PlayerObject player, UserMagic magic, int cost, uint targetID, Point location)
        {
            if (!BeforeClassicGomMagic(player, magic, targetID)) return false; //[@Magic技能号]（claude/gom-cmd3-combat）
            if (!BeginMagicOn || player == null || magic?.Info == null || !HasTrigger("BeginMagic")) return true;

            string code = magic.Spell.ToString();
            string display = DisplayNames.Magic(magic.Info.Name);
            string[] keys = FindKeys("BeginMagic", code, magic.Info.Name, display);
            if (keys == null) return true;

            MapObject target = targetID == 0 ? null : FindObject(player, targetID);

            var args = new Dictionary<string, string>
            {
                ["MAGICNAME"] = display,
                ["MAGICCODE"] = code,
                ["MAGICLEVEL"] = magic.Level.ToString(),
                ["MAGICCOST"] = cost.ToString(),
                ["MAGICX"] = location.X.ToString(),
                ["MAGICY"] = location.Y.ToString(),
                ["TRIGGERNAME"] = display,
            };

            if (target != null) AddObjectArgs(args, "TARGET", target);
            else
            {
                args["TARGETNAME"] = string.Empty;
                args["TARGETCODE"] = string.Empty;
                args["TARGETTYPE"] = string.Empty;
                args["TARGETLEVEL"] = "0";
                args["TARGETHP"] = "0";
                args["TARGETMAXHP"] = "0";
            }

            return RunIntercept(player, keys, args);
        }

        private static MapObject FindObject(PlayerObject player, uint objectID)
        {
            MapObject ob = Envir.GetObject(objectID);
            if (ob == null || ob.CurrentMap != player.CurrentMap || ob.Node == null) return null;
            return ob;
        }

        #endregion

        #region 死亡掉落

        /// <summary>死亡开始掉东西前，每次死亡执行一次。返回 false = 这次什么都不掉。</summary>
        public static bool BeforeDieDrop(PlayerObject player, MapObject killer, bool red)
        {
            if (!DieDropOn || player == null || !HasTrigger("DieDrop")) return true;

            string[] keys = FindKeys("DieDrop");
            if (keys == null) return true;

            var args = KillerArgs(player, killer, red);
            args["TRIGGERNAME"] = args["KILLERNAME"];
            return RunIntercept(player, keys, args);
        }

        /// <summary>
        /// 某件东西已经判定要掉、真正掉出去前。返回 false = 这件不掉（留在原地）。
        /// slot：装备格子（身上的）或背包格子；equipment：是不是身上的；count：这次要掉几个（叠加物品可能只掉一部分）。
        /// </summary>
        public static bool BeforeDieDropItem(PlayerObject player, UserItem item, int slot, bool equipment, int count)
        {
            if (!DieDropItemOn || player == null || item?.Info == null || !HasTrigger("DieDropItem")) return true;

            string[] keys = FindKeys("DieDropItem", item.Info.Name, item.Info.FriendlyName);
            if (keys == null) return true;

            var args = ItemArgs(item, equipment ? slot : -1);
            args["DROPFROM"] = equipment ? "身上" : "背包";
            args["DROPCOUNT"] = count.ToString();
            args["BAGPOS"] = equipment ? "-1" : slot.ToString();
            args["TRIGGERNAME"] = item.Info.FriendlyName;

            var killer = KillerArgs(player, player.LastHitter, PKRules.IsRedForDrop(player.PKPoints));
            foreach (var pair in killer) args[pair.Key] = pair.Value;

            return RunIntercept(player, keys, args);
        }

        private static Dictionary<string, string> KillerArgs(PlayerObject player, MapObject killer, bool red)
        {
            var args = new Dictionary<string, string>
            {
                ["KILLERNAME"] = string.Empty,
                ["KILLERCODE"] = string.Empty,
                ["KILLERTYPE"] = "无",
                ["KILLERLEVEL"] = "0",
                ["ISRED"] = red ? "1" : "0",
                ["DIEMAP"] = player.CurrentMap?.Info?.FileName ?? string.Empty,
                ["DIEX"] = player.CurrentLocation.X.ToString(),
                ["DIEY"] = player.CurrentLocation.Y.ToString(),
            };

            if (killer != null && killer.Node != null)
            {
                string name, code;
                if (killer is MonsterObject monster && monster.Info != null)
                {
                    code = monster.Info.Name;
                    name = monster.Info.GameName;
                }
                else code = name = killer.Name ?? string.Empty;

                args["KILLERNAME"] = name ?? string.Empty;
                args["KILLERCODE"] = code ?? string.Empty;
                args["KILLERTYPE"] = ObjectTypeName(killer);
                args["KILLERLEVEL"] = killer.Level.ToString();
            }

            return args;
        }

        #endregion

        #region 穿脱装备

        /// <summary>穿装备前（已通过职业、等级等检查）。返回 false = 不让穿。</summary>
        public static bool BeforeTakeOn(PlayerObject player, UserItem item, int slot)
        {
            if (!TakeOnBeforeOn || player == null || item?.Info == null) return true;

            string[] keys = FindKeys("TakeOnBefore", item.Info.Name, item.Info.FriendlyName);
            const string etPage = "[@ET穿戴前触发]";
            bool hasEtPage = HasPage(etPage);
            if (HasPage("[@BeginTakeOn]")) keys = [.. keys ?? [], "[@BeginTakeOn]"]; //老 GOM 的（claude/gom-cmd4-misc）
            if (keys == null && !hasEtPage) return true;
            if (hasEtPage) keys = keys == null ? [etPage] : [.. keys, etPage];

            var args = ItemArgs(item, slot);
            args["TRIGGERNAME"] = item.Info.FriendlyName;
            args["CLASSICWEAR"] = "1";
            if (hasEtPage)
            {
                args[EtWearCheckMark] = "1";
                args["ETITEMNAME"] = item.Info.FriendlyName;
            }
            return RunIntercept(player, keys, args) && !args.ContainsKey(EtWearBlockMark);
        }

        private static string[] TakeOffNames(ItemInfo item)
        {
            var names = new List<string> { item.Name, item.FriendlyName };
            foreach (string original in names.ToArray())
            {
                if (string.IsNullOrWhiteSpace(original)) continue;
                string name = original.Trim();
                char gender = item.RequiredGender switch
                {
                    RequiredGender.Male => '男',
                    RequiredGender.Female => '女',
                    _ => '\0',
                };
                if (name.Length >= 3 && (name[^3] is '(' or '（') &&
                    (name[^2] is '男' or '女') && (name[^1] is ')' or '）'))
                {
                    gender = name[^2];
                    name = name[..^3].TrimEnd();
                }

                if (gender == '\0' || name.Length == 0) continue;
                names.Add($"{name}({gender})");
                names.Add($"{name}（{gender}）");
                names.Add(name);
            }
            return names.ToArray();
        }

        /// <summary>脱装备前（包括换装时被换下来的那件）。返回 false = 不让脱。</summary>
        public static bool BeforeTakeOff(PlayerObject player, UserItem item, int slot)
        {
            if (!TakeOffBeforeOn || player == null || item?.Info == null) return true;

            string[] keys = FindKeys("TakeOffBefore", TakeOffNames(item.Info));
            const string etPage = "[@ET脱下前触发]";
            bool hasEtPage = HasPage(etPage);
            if (HasPage("[@BeginTakeOff]")) keys = [.. keys ?? [], "[@BeginTakeOff]"]; //老 GOM 的（claude/gom-cmd4-misc）
            if (keys == null && !hasEtPage) return true;
            if (hasEtPage) keys = keys == null ? [etPage] : [.. keys, etPage];

            var args = ItemArgs(item, slot);
            args["TRIGGERNAME"] = item.Info.FriendlyName;
            args["CLASSICWEAR"] = "0";
            args[EtTakeOffMark] = "1";
            if (hasEtPage)
            {
                args[EtWearCheckMark] = "1";
                args["ETITEMNAME"] = item.Info.FriendlyName;
            }
            return RunIntercept(player, keys, args) && !args.ContainsKey(EtWearBlockMark);
        }

        #endregion
    }
}
