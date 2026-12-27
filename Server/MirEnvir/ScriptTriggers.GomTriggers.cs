using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir
{
    /// <summary>
    /// 新 GOM 常用触发点（claude/gom-file-triggers）。页面两种写法都认：我们自己的 [@_名字]，和 GOM 原名（不带下划线）。
    ///
    ///   [@_Startup]           / [@Startup]           开服后跑一次，没有玩家（写在 00Robot.txt 或 00Default.txt）
    ///   [@_KillPlay]          / [@KillPlay]          杀死玩家（英雄、宝宝杀的算主人），排到下一帧跑
    ///   [@_GetExp]            / [@GetExp]            获得经验时，当场跑；CHANGEGETEXP 改这次的经验，CANCELTRIGGER = 这次不给
    ///   [@_Revival]           / [@Revival]           复活（原地复活、回城复活、脚本复活都算），排到下一帧跑
    ///   [@_PlayReconnection]  / [@PlayReconnection]  小退（回选人界面），当场跑
    ///   [@_PlayOffLine]       / [@PlayOffLine]       大退（关游戏、掉线、被踢），当场跑
    ///   [@_DropItemBefore]    / [@HumDropBagItem]    往地上丢背包物品前，当场跑；StopItemDrop / CANCELTRIGGER = 不让丢
    ///   [@_HeroDropItemBefore]/ [@HeroDropBagItem]   英雄背包丢物品前，同上（H.StopItemDrop 也认）
    ///
    /// 原来的 [@_Logout] 不变：小退大退都跑，先跑 [@_Logout] 再跑小退/大退页面。
    /// 小退前能不能退由 PR #26 的 [@SoftClose] / DIABLESOFTCLOSE 管，这里的小退页面是已经确定要退了才跑。
    /// 开关在 Configs\GomTriggers.ini 的 [Triggers]。
    /// </summary>
    public static partial class ScriptTriggers
    {
        /// <summary>00Default.txt / 00Robot.txt 里要额外认的 GOM 原名页面（NPCScript.GomTriggers.cs 用）。</summary>
        public static readonly string[] GomTriggerPageNames =
        {
            "Startup", "KillPlay", "GetExp", "Revival", "PlayReconnection", "PlayOffLine", "HumDropBagItem", "HeroDropBagItem",
            "ItemBagButtonClick1", "ItemBagButtonClick2", "ItemBagButtonClick3", "ItemBagButtonClick4", "ItemBagButtonClick5",
            "ItemEquipButtonClick1", "ItemEquipButtonClick2", "ItemEquipButtonClick3", "ItemEquipButtonClick4", "ItemEquipButtonClick5",
            "GroupKillMon", "ET进入安全区", "ET离开安全区", "ET购买商品物品", "ETGIVE",
            "ET死亡前触发", "ETPLAYDIE", "PLAYDIE",
            "ItemUpgrade", "ET装备升级成功", "ET装备升级失败", "ET装备升级破碎",
            "BeginTeleport", "ET传送控制", "PlayLevelUp",
        };

        internal static bool IsEtSetEventPage(string name)
        {
            if (name.Equals("GroupItem0", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("GroupItem1", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("GroupItem2", StringComparison.OrdinalIgnoreCase)) return true;
            const string on = "GroupItemOn", off = "GroupItemOff";
            int prefix = name.StartsWith(on, StringComparison.OrdinalIgnoreCase) ? on.Length :
                name.StartsWith(off, StringComparison.OrdinalIgnoreCase) ? off.Length : 0;
            return prefix > 0 && ushort.TryParse(name.AsSpan(prefix), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out _);
        }

        internal static void OnEtSetChanged(PlayerObject player, ItemSet set, bool active)
        {
            int id = EquipmentSetRules.TriggerId(set);
            var keys = new List<string>(2);
            if (active)
            {
                var aliases = EquipmentSetRules.LegacyAliases;
                for (int i = 0; i < aliases.Count; i++)
                {
                    string alias = $"[@GroupItem{i}]";
                    if (aliases[i] == set && HasPage(alias))
                        keys.Add(alias);
                }
            }

            string key = $"[@GroupItem{(active ? "On" : "Off")}{id}]";
            if (!CustomEquipmentSets.Contains(id) && HasPage(key)) keys.Add(key); //编号撞了，以自定义套装为准
            if (keys.Count == 0) return;

            Enqueue(player, keys.ToArray(), new Dictionary<string, string>
            {
                ["SETID"] = id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["SETNAME"] = set.ToString(),
                ["TRIGGERNAME"] = set.ToString(),
            });
        }

        internal static void OnEtSafeZoneChanged(PlayerObject player)
        {
            string key = player.InSafeZone ? "[@ET进入安全区]" : "[@ET离开安全区]";
            if (!HasPage(key)) return;

            Enqueue(player, [key], new Dictionary<string, string>
            {
                ["TRIGGERMAP"] = player.CurrentMap?.Info?.FileName ?? string.Empty,
                ["TRIGGERX"] = player.CurrentLocation.X.ToString(),
                ["TRIGGERY"] = player.CurrentLocation.Y.ToString(),
            });
        }

        private static readonly HashSet<int> _inGetExp = new HashSet<int>();

        /// <summary>GOM 原名页面写了没有（只看默认脚本 00Default.txt）。</summary>
        private static bool HasGomPage(string gomName) => !string.IsNullOrEmpty(gomName) && HasPage("[@" + gomName + "]");

        /// <summary>这个触发有没有任何页面：[@_名字]、[@_名字(…)] 或 GOM 原名。</summary>
        private static bool HasGomTrigger(string trigger, string gomName) => HasTrigger(trigger) || HasGomPage(gomName);

        /// <summary>挑出写了的页面：GOM 原名在前，然后 [@_名字]，最后 [@_名字(名字)]。</summary>
        private static string[] GomKeys(string trigger, string gomName, params string[] names)
        {
            var keys = new List<string>();
            if (HasGomPage(gomName)) keys.Add("[@" + gomName + "]");
            string[] ours = FindKeys(trigger, names);
            if (ours != null) keys.AddRange(ours);
            return keys.Count == 0 ? null : keys.ToArray();
        }

        #region 开服 [@Startup]

        private static bool _startupDone;

        /// <summary>Envir 开服（网络起来之后）调用一次。没有玩家，页面里只能用不需要人物的命令（全服变量、文本读写、公告、刷怪等）。</summary>
        public static void RunStartup()
        {
            if (_startupDone) return;
            _startupDone = true;

            GomTextFiles.EnsureConfig();
            if (!GomTextFiles.StartupOn) return;

            foreach (NPCScript script in new[] { Envir?.RobotNPC, Envir?.DefaultNPC })
            {
                if (script == null) continue;
                foreach (string key in new[] { "[@_Startup]", "[@Startup]" })
                {
                    if (!script.NPCPages.Any(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase))) continue;
                    try
                    {
                        script.Call(key);
                        MessageQueue.Instance.Enqueue("开服触发 " + key + " 已执行（" + script.FileName + "）");
                    }
                    catch (Exception ex)
                    {
                        MessageQueue.Instance.Enqueue("开服触发 " + key + " 执行出错（" + script.FileName + "）：" + ex);
                    }
                }
            }
        }

        #endregion

        #region 杀人 [@KillPlay]

        /// <summary>玩家死亡时调用（PlayerObject.Die）。killer = 最后打他的一方。</summary>
        public static void OnKillPlayer(PlayerObject victim, MapObject killer)
        {
            GomTextFiles.EnsureConfig();
            if (!GomTextFiles.KillPlayOn || victim == null || killer == null) return;

            PlayerObject player = null;
            string how = "自己";
            if (killer is PlayerObject p) player = p;
            else if (killer is HeroObject hero) { player = hero.Owner as PlayerObject; how = "英雄"; }
            else if (killer is MonsterObject mon && mon.Master is PlayerObject master) { player = master; how = "宝宝"; }

            if (player == null || player == victim || player.Node == null) return;
            if (!HasGomTrigger("KillPlay", "KillPlay")) return;

            string[] keys = GomKeys("KillPlay", "KillPlay", victim.Name);
            if (keys == null) return;

            Enqueue(player, keys, new Dictionary<string, string>
            {
                ["TRIGGERNAME"] = victim.Name,
                ["KILLEDNAME"] = victim.Name,
                ["KILLEDLEVEL"] = victim.Level.ToString(),
                ["KILLEDMAP"] = victim.CurrentMap?.Info?.FileName ?? string.Empty,
                ["KILLEDX"] = victim.CurrentLocation.X.ToString(),
                ["KILLEDY"] = victim.CurrentLocation.Y.ToString(),
                ["KILLEDRED"] = PKRules.IsRed(victim.PKPoints) ? "1" : "0",
                ["KILLTYPE"] = how,
                [CurrentTargetKey] = victim.ObjectID.ToString(), //<$C.USERNAME> 等（claude/gom-cmd3-combat）
            });
        }

        #endregion

        #region 得经验 [@GetExp]

        /// <summary>
        /// PlayerObject.GainExp 加经验前调用（已算完夫妻、师徒、经验加成）。返回这次真正给的经验，0 = 不给。
        /// 页面里再给经验（GIVEEXP 之类）不会再进这个页面。
        /// </summary>
        public static uint BeforeGetExp(PlayerObject player, uint amount)
        {
            if (amount == 0 || player?.Info == null) return amount;
            GomTextFiles.EnsureConfig();
            if (!GomTextFiles.GetExpOn || !HasGomTrigger("GetExp", "GetExp")) return amount;

            int id = player.Info.Index;
            if (_inGetExp.Contains(id)) return amount;

            string[] keys = GomKeys("GetExp", "GetExp");
            if (keys == null) return amount;

            var args = new Dictionary<string, string>
            {
                ["GETEXP"] = amount.ToString(),
                ["ORIGINEXP"] = amount.ToString(),
                ["CUREXP"] = player.Experience.ToString(),
                ["CURMAXEXP"] = player.MaxExperience.ToString(),
            };

            _inGetExp.Add(id);
            bool ok;
            try
            {
                ok = RunIntercept(player, keys, args);
            }
            finally
            {
                _inGetExp.Remove(id);
            }

            if (!ok) return 0;
            if (!args.TryGetValue("GETEXP", out string s) || !long.TryParse(s, out long value)) return amount;
            if (value <= 0) return 0;
            return value > uint.MaxValue ? uint.MaxValue : (uint)value;
        }

        /// <summary>当前是不是在 [@GetExp] 页面里（CHANGEGETEXP 只在这里有效）。</summary>
        public static bool TryGetExpArgs(PlayerObject player, out Dictionary<string, string> args)
        {
            if (TryGetInterceptArgs(player, out args) && args.ContainsKey("GETEXP")) return true;
            args = null;
            return false;
        }

        #endregion

        internal static void OnEtPlayerLevelUp(PlayerObject player, ushort previousLevel, ushort newLevel)
        {
            const string page = "[@PlayLevelUp]";
            if (newLevel <= previousLevel || !HasPage(page)) return;
            Enqueue(player, [page], new Dictionary<string, string>
            {
                ["OLDLEVEL"] = previousLevel.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["NEWLEVEL"] = newLevel.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["LEVELGAIN"] = (newLevel - previousLevel).ToString(System.Globalization.CultureInfo.InvariantCulture),
            });
        }

        #region 复活 [@Revival]

        public static void OnRevival(PlayerObject player, string type)
        {
            if (player == null || player.Node == null) return;
            GomTextFiles.EnsureConfig();
            if (!GomTextFiles.RevivalOn || !HasGomTrigger("Revival", "Revival")) return;

            string[] keys = GomKeys("Revival", "Revival");
            if (keys == null) return;

            Enqueue(player, keys, new Dictionary<string, string>
            {
                ["REVIVETYPE"] = type ?? string.Empty,
                ["REVIVEMAP"] = player.CurrentMap?.Info?.FileName ?? string.Empty,
                ["REVIVEX"] = player.CurrentLocation.X.ToString(),
                ["REVIVEY"] = player.CurrentLocation.Y.ToString(),
            });
        }

        #endregion

        #region 小退 / 大退

        /// <summary>PlayerObject.StopGame 调用，紧跟 [@_Logout] 后面，当场跑。reason 23 = 客户端点小退（回选人界面）。</summary>
        public static void OnStopGameGom(PlayerObject player, byte reason)
        {
            if (player == null || player.Node == null) return;
            GomTextFiles.EnsureConfig();

            bool soft = reason == 23;
            string trigger = soft ? "PlayReconnection" : "PlayOffLine";
            if (soft ? !GomTextFiles.PlayReconnectionOn : !GomTextFiles.PlayOffLineOn) return;
            if (!HasGomTrigger(trigger, trigger)) return;

            string[] keys = GomKeys(trigger, trigger);
            if (keys == null) return;

            Run(new Pending
            {
                Player = player,
                Keys = keys,
                Args = new Dictionary<string, string> { ["LOGOUTTYPE"] = soft ? "小退" : "大退", ["LOGOUTREASON"] = reason.ToString() },
            });
        }

        #endregion

        #region 丢物品前 [@HumDropBagItem]

        /// <summary>
        /// PlayerObject.DropItem 往地上丢背包物品前调用（已过地图禁丢、绑定禁丢的检查）。返回 false = 脚本不让丢。
        /// 调用方要在返回 true 后重新确认物品还在原来的格子里（页面里可能把它收走了）。
        /// </summary>
        public static bool BeforeDropBagItem(PlayerObject player, UserItem item, int count, bool heroItem)
        {
            if (player == null || item?.Info == null) return true;
            GomTextFiles.EnsureConfig();
            if (!GomTextFiles.DropItemBeforeOn) return true;

            string trigger = heroItem ? "HeroDropItemBefore" : "DropItemBefore";
            string gom = heroItem ? "HeroDropBagItem" : "HumDropBagItem";
            const string throwAlias = "ItemThrowFromBagBefore";
            string[] keys = HasGomTrigger(trigger, gom) ? GomKeys(trigger, gom, item.Info.Name, item.Info.FriendlyName) : null;
            bool legacyThrow = keys == null && !heroItem && HasGomTrigger(throwAlias, throwAlias);
            if (legacyThrow) keys = GomKeys(throwAlias, throwAlias, item.Info.Name, item.Info.FriendlyName);
            if (keys == null) return true;

            var args = ItemArgs(item, -1);
            args["TRIGGERNAME"] = item.Info.FriendlyName;
            args["DROPCOUNT"] = count.ToString();
            args["CURITEMNAME"] = item.Info.Name;             //GOM：当前物品数据库名
            args["G_CURITEMNAME"] = item.Info.FriendlyName;   //GOM：当前物品显示名
            args["CURITEMMAKEINDEX"] = item.UniqueID.ToString(); //GOM：物品唯一序列号
            args["DROPFROM"] = heroItem ? "英雄" : "人物";
            if (legacyThrow)
            {
                args["CURRTEMNAME"] = item.Info.Name;
                args["G_CURRTEMNAME"] = item.Info.FriendlyName;
                args["CURRTEMINDEX"] = item.Info.Index.ToString(System.Globalization.CultureInfo.InvariantCulture);
                args["CURRTEMDURA"] = item.CurrentDura.ToString(System.Globalization.CultureInfo.InvariantCulture);
                args["CURRTEMDURAMAX"] = item.MaxDura.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            return RunIntercept(player, keys, args);
        }

        private static readonly Regex GomArgRegex = new Regex(@"<\$(H\.)?(G_CURITEMNAME|G_CURRTEMNAME|CURITEMNAME|CURITEMMAKEINDEX|DLGITEM\.NAME|DLGITEM\.STDMODE)>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// GOM 写法的几个带下划线、带 H. 的参数（&lt;$G_CurItemName&gt; &lt;$H.CurItemName&gt; 等），
        /// 通用的参数替换认不出下划线和点，这里单独换。NPCSegment.ReplaceValue 调用。
        /// </summary>
        public static string ReplaceGomArgs(PlayerObject player, string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf("<$", StringComparison.Ordinal) < 0 || player == null) return text;
            return GomArgRegex.Replace(text, m => TryGetArg(player, m.Groups[2].Value.ToUpperInvariant(), out string v) ? v : m.Value);
        }

        #endregion
    }
}
