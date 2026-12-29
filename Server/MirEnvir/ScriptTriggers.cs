using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir
{
    /// <summary>
    /// 脚本触发点：杀怪、捡物品、穿装备、脱装备、下线、普通攻击、施法。
    /// 页面写在默认 NPC 脚本（Envir\NPCs\00Default.txt）里，比如 [@_KillMob] 和 [@_KillMob(鸡)]。
    /// 先执行通用页面，再执行带名字的页面；没写这个页面就什么也不做。
    /// 触发页面没有 #SAY 文字时不弹窗、也不打断玩家正在看的 NPC 对话。
    /// 除下线外都排队到下一帧执行（不在打怪/捡东西的代码中间跑脚本）。开关在 Configs\ScriptVars.ini 的 [Triggers]。
    /// </summary>
    public static partial class ScriptTriggers
    {
        private static Envir Envir => Envir.Main;

        public static bool KillMob = true, PickUp = true, Equip = true, Unequip = true, Logout = true, Attack = false, Magic = false;

        /// <summary>一帧最多处理多少个排队的触发，防止刷屏卡服。</summary>
        public static int MaxPerTick = 2000;

        private const string ArgKey = "ScriptTriggerArgs";

        private class Pending
        {
            public PlayerObject Player;
            public string[] Keys;
            public NPCScript RouteScript;
            public Dictionary<string, string> Args;
            public bool Done;
        }

        private static List<Pending> _queue = new List<Pending>();
        private static List<Pending> _working = new List<Pending>();
        private static readonly object _queueLock = new object();

        private static NPCScript _cachedScript;
        private static List<NPCPage> _cachedPages;
        private static HashSet<string> _pageKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void LoadConfig(InIReader reader)
        {
            KillMob = reader.ReadBoolean("Triggers", "KillMob", true);
            PickUp = reader.ReadBoolean("Triggers", "PickUp", true);
            Equip = reader.ReadBoolean("Triggers", "Equip", true);
            Unequip = reader.ReadBoolean("Triggers", "Unequip", true);
            Logout = reader.ReadBoolean("Triggers", "Logout", true);
            Attack = reader.ReadBoolean("Triggers", "Attack", false);
            Magic = reader.ReadBoolean("Triggers", "Magic", false);
        }

        #region 页面查找

        private static bool HasPage(string key)
        {
            NPCScript script = Envir?.DefaultNPC;
            if (script == null) return false;

            if (!ReferenceEquals(script, _cachedScript) || !ReferenceEquals(script.NPCPages, _cachedPages))
            {
                //脚本重载后 NPCPages 会换成新列表，这里跟着重建
                _cachedScript = script;
                _cachedPages = script.NPCPages;
                _pageKeys = new HashSet<string>(script.NPCPages.Select(x => x.Key), StringComparer.OrdinalIgnoreCase);
                RebuildTriggerNames(); //拦截触发点（claude/script-triggers）：记下哪些触发写了页面
            }

            return _pageKeys.Contains(key);
        }

        /// <summary>按顺序挑出脚本里真的写了的页面：通用页面在前，带名字的在后，重名去掉。</summary>
        private static string[] FindKeys(string trigger, params string[] names)
        {
            List<string> keys = null;

            string generic = "[@_" + trigger + "]";
            if (HasPage(generic)) (keys ??= new List<string>()).Add(generic);

            foreach (string name in names)
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                string key = "[@_" + trigger + "(" + name + ")]";
                if (keys != null && keys.Contains(key, StringComparer.OrdinalIgnoreCase)) continue;
                if (HasPage(key)) (keys ??= new List<string>()).Add(key);
            }

            return keys?.ToArray();
        }

        #endregion

        #region 触发入口（游戏代码里各一行调用）

        public static void OnMonsterKilled(MonsterObject monster)
        {
            if (monster?.Info == null || monster.Master != null) return;

            MapObject owner = monster.EXPOwner;
            if (owner is HeroObject hero) owner = hero.Owner;
            if (owner is not PlayerObject player || player.Node == null) return;
            GomScriptValues.RememberMonster(player, monster);
            if (!KillMob) return;

            string code = monster.Info.Name;
            string display = monster.Info.GameName;
            string[] keys = FindKeys("KillMob", code, display, monster.Info.LegacyGameName);
            if (player.GroupMembers?.Count > 1 && GomKeys("GroupKillMon", "GroupKillMon") is { } groupKeys)
                keys = keys == null ? groupKeys : keys.Concat(groupKeys).ToArray();
            if (keys == null) return;

            Enqueue(player, keys, new Dictionary<string, string>
            {
                ["MONNAME"] = display,
                ["MONCODE"] = code,
                ["MONID"] = monster.ObjectID.ToString(),
                ["MONLEVEL"] = monster.Level.ToString(),
                ["MONMAP"] = monster.CurrentMap?.Info?.FileName ?? string.Empty,
                ["MONX"] = monster.CurrentLocation.X.ToString(),
                ["MONY"] = monster.CurrentLocation.Y.ToString(),
                ["KILLBYSLAVE"] = monster.ClassicGomStriker is MonsterObject ? "1" : "0", //CHECKKILLSLAVE（claude/gom-cmd3-combat）
            });
        }

        internal static void OnMonsterItemDropped(MonsterObject monster, UserItem item)
        {
            if (!KillMob || monster.Master != null || !HasTrigger("MonsterDrop")) return;

            MapObject owner = monster.EXPOwner;
            if (owner is HeroObject hero) owner = hero.Owner;
            if (owner is not PlayerObject player || player.Node == null) return;

            string[] keys = FindKeys("MonsterDrop", item.Info.Name, item.Info.FriendlyName);
            if (keys == null) return;

            var args = ItemArgs(item, -1);
            args["MONNAME"] = monster.Info.GameName;
            args["MONCODE"] = monster.Info.Name;
            args["MONMAP"] = monster.CurrentMap?.Info?.FileName ?? string.Empty;
            Enqueue(player, keys, args);
        }

        public static void OnPickUp(PlayerObject player, UserItem item, System.Drawing.Point? location = null, bool scripted = false)
        {
            if (!PickUp || player == null || item?.Info == null) return;

            var keys = FindKeys("PickUp", item.Info.Name, item.Info.FriendlyName)?.ToList() ?? new List<string>();
            int nativeCount = keys.Count;
            if (location.HasValue)
            {
                string itemPage = $"[@PickUpItem{item.Info.Index}]";
                foreach (string page in new[] { "[@PickUpItem0]", "[@PickUpItemEx]", itemPage })
                    if (!keys.Contains(page, StringComparer.OrdinalIgnoreCase) && HasPage(page)) keys.Add(page);
                if (scripted && HasPage("[@AutoPickUpItem]")) keys.Add("[@AutoPickUpItem]");
            }
            if (keys.Count == 0) return;

            var args = ItemArgs(item, -1);
            if (keys.Count > nativeCount)
                AddEtPickupArgs(args, item, location.Value);
            Enqueue(player, keys.ToArray(), args);
        }

        public static void OnEquip(PlayerObject player, UserItem item, int slot)
        {
            if (!Equip || player == null || item?.Info == null) return;

            QueueEtWearAfter(player, item, slot, takingOn: true);
        }

        public static void OnUnequip(PlayerObject player, UserItem item, int slot)
        {
            if (!Unequip || player == null || item?.Info == null) return;

            QueueEtWearAfter(player, item, slot, takingOn: false);
        }

        /// <summary>下线：立即执行（人马上就没了），页面里只适合改变量、记日志、给邮件之类。</summary>
        public static void OnLogout(PlayerObject player)
        {
            if (!Logout || player == null) return;

            string[] keys = FindKeys("Logout");
            if (keys == null) return;

            Run(new Pending { Player = player, Keys = keys, Args = new Dictionary<string, string>() });
        }

        public static void OnAttack(PlayerObject player, Spell spell)
        {
            if (!Attack || player == null) return;

            string[] keys = FindKeys("Attack");
            if (keys == null) return;

            Enqueue(player, keys, new Dictionary<string, string>
            {
                ["MAGICCODE"] = spell.ToString(),
            });
        }

        public static void OnMagic(PlayerObject player, UserMagic magic)
        {
            if (!Magic || player == null || magic?.Info == null) return;

            string code = magic.Spell.ToString();
            string display = DisplayNames.Magic(magic.Info.Name);
            string[] keys = FindKeys("Magic", code, magic.Info.Name, display);
            if (keys == null) return;

            Enqueue(player, keys, new Dictionary<string, string>
            {
                ["MAGICNAME"] = display,
                ["MAGICCODE"] = code,
                ["MAGICLEVEL"] = magic.Level.ToString(),
            });
        }

        private static Dictionary<string, string> ItemArgs(UserItem item, int slot)
        {
            var args = new Dictionary<string, string>
            {
                ["ITEMNAME"] = item.Info.FriendlyName,
                ["ITEMCODE"] = item.Info.Name,
                ["ITEMCOUNT"] = item.Count.ToString(),
                ["CURITEMNAME"] = item.Info.Name,
                ["CURITEMDURA"] = item.CurrentDura.ToString(),
                ["CURITEMMAKEINDEX"] = item.UniqueID.ToString(),
            };

            if (slot >= 0)
            {
                args["EQUIPPOS"] = slot.ToString();
                args["EQUIPPOSNAME"] = SlotName(slot);
            }

            return args;
        }

        private static string SlotName(int slot)
        {
            switch ((EquipmentSlot)slot)
            {
                case EquipmentSlot.Weapon: return "武器";
                case EquipmentSlot.Armour: return "衣服";
                case EquipmentSlot.Helmet: return "头盔";
                case EquipmentSlot.Torch: return "火把";
                case EquipmentSlot.Necklace: return "项链";
                case EquipmentSlot.BraceletL: return "左手镯";
                case EquipmentSlot.BraceletR: return "右手镯";
                case EquipmentSlot.RingL: return "左戒指";
                case EquipmentSlot.RingR: return "右戒指";
                case EquipmentSlot.Amulet: return "护身符";
                case EquipmentSlot.Belt: return "腰带";
                case EquipmentSlot.Boots: return "靴子";
                case EquipmentSlot.Stone: return "宝石";
                case EquipmentSlot.Mount: return "坐骑";
            }
            return slot.ToString();
        }

        /// <summary>
        /// 给别的功能用的通用触发入口（claude/player-attr-buff 的 BuffAdd / BuffEnd 用）：
        /// 页面 [@_触发名] 和 [@_触发名(名字)]，参数放 args，排队到下一帧执行。
        /// </summary>
        public static void OnCustom(PlayerObject player, string trigger, Dictionary<string, string> args, params string[] names)
        {
            if (player == null || player.Node == null || string.IsNullOrEmpty(trigger)) return;

            string[] keys = FindKeys(trigger, names);
            if (keys == null) return;

            Enqueue(player, keys, args ?? new Dictionary<string, string>());
        }

        #endregion

        #region 执行

        private static void Enqueue(PlayerObject player, string[] keys, Dictionary<string, string> args)
        {
            lock (_queueLock) _queue.Add(new Pending { Player = player, Keys = keys, Args = args }); //怪物线程里也会进来
        }

        /// <summary>Envir.Process 每帧调用一次。</summary>
        public static void Process()
        {
            GomTextFiles.EnsureConfig();
            if (_queue.Count == 0) return;

            //交换队列：执行过程中新产生的触发留到下一帧
            List<Pending> list;
            lock (_queueLock)
            {
                list = _queue;
                _queue = _working;
                _working = list;
            }

            int count = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (count++ >= MaxPerTick)
                {
                    //这一帧做不完的放回队列头部
                    lock (_queueLock) _queue.InsertRange(0, list.GetRange(i, list.Count - i));
                    break;
                }
                Run(list[i]);
            }

            list.Clear();
        }

        private static void Run(Pending pending)
        {
            if (pending.Done) return; //下线前已经提前跑过
            pending.Done = true;
            PlayerObject player = pending.Player;
            if (player == null || player.Node == null || player.Info == null) return; //已经下线
            if (TooLate(player, pending.Args)) return; //攻击、挨打触发：人已经死了（claude/gom-cmd3-combat）

            NPCScript script = pending.RouteScript ?? Envir?.DefaultNPC;
            if (script == null) return;

            //触发参数放在玩家身上，<$MONNAME> 之类的写法从这里取；嵌套时保存旧的
            player.NPCData.TryGetValue(ArgKey, out object old);
            player.NPCData[ArgKey] = pending.Args;

            try
            {
                foreach (string key in pending.Keys)
                {
                    if (player.Node == null) break;
                    if (pending.RouteScript == null) script.CallTrigger(player, key);
                    else script.CallEtRoutedPage(player, key);
                }
            }
            catch (Exception ex)
            {
                MessageQueue.Instance.Enqueue("脚本触发执行出错 " + string.Join(",", pending.Keys) + "：" + ex);
            }
            finally
            {
                if (old != null) player.NPCData[ArgKey] = old;
                else player.NPCData.Remove(ArgKey);
            }
        }

        public static bool TryGetArg(PlayerObject player, string name, out string value)
        {
            value = null;
            if (player?.NPCData == null) return false;
            if (!player.NPCData.TryGetValue(ArgKey, out object obj) || obj is not Dictionary<string, string> args) return false;
            if (name == "TRIGGERNAME")
            {
                if (args.TryGetValue("TRIGGERNAME", out value)) return true; //拦截触发点自己给的名字（claude/script-triggers）
                if (args.TryGetValue("MONNAME", out value) || args.TryGetValue("ITEMNAME", out value) || args.TryGetValue("MAGICNAME", out value) || args.TryGetValue("BUFFNAME", out value)) return true;
                value = string.Empty;
                return true;
            }
            return args.TryGetValue(name, out value);
        }

        #endregion
    }
}
