using System.Drawing;
using System.Runtime.CompilerServices;
using Server.MirEnvir;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

namespace Server
{
    /// <summary>
    /// 内挂服务端校验。规则在 Configs/AutoPlay.ini 的 [Maps] 和 [Enforce]。
    /// 1. 客户端报上来的挂机状态（C.AutoPlayState）：禁挂地图、超出最大半径时拒绝对应的攻击 / 技能包并强制停挂。
    /// 2. 自动喝药 / 自动卷轴走 C.AutoPlayUseItem：禁药地图直接拦下。
    /// 3. 行为检测（防改过的客户端不报状态）：禁挂地图长时间连续打怪、禁药地图在固定血量反复喝药，
    ///    默认只记日志，SuspectAction=1 时才拦截，避免误伤手动玩家。
    /// 不报挂机状态的手动操作只走第 3 条。
    /// </summary>
    public static class AutoPlayGuard
    {
        private sealed class State
        {
            //客户端报上来的
            public bool Hunting, Protect;
            public Point Center;
            public byte Radius;
            public int MapIndex = -1;
            public long CalledUntil; //脚本刚叫客户端开始挂机

            //行为检测
            public long StreakStart, LastCombat, NextStreakLog;
            public readonly Queue<int> PotionHP = new Queue<int>();
            public long BlockCombatUntil, BlockPotionUntil;

            //日志 / 提示限频
            public long NextLog, NextNotice;
        }

        private static readonly ConditionalWeakTable<PlayerObject, State> States = new ConditionalWeakTable<PlayerObject, State>();

        private static Envir Envir => Envir.Main;
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        private static State Get(PlayerObject player) => States.GetValue(player, _ => new State());

        #region 客户端报状态

        public static void ReceiveState(PlayerObject player, C.AutoPlayState p)
        {
            if (player == null || player.CurrentMap == null) return;
            State st = Get(player);

            st.Protect = p.Protect;
            st.Radius = Math.Min(p.Radius, AutoPlayConfig.MaxRadius);
            st.Center = p.Center;
            st.MapIndex = player.CurrentMap.Info.Index;

            if (!p.Hunting)
            {
                if (st.Hunting) ScriptTriggers.ClassicGomEvent(player, "StopAutoPlayGame"); //（claude/gom-cmd5-life）
                st.Hunting = false;
                return;
            }
            if (Settings.Closed(GameFeature.AutoPlay))
            {
                st.Hunting = false;
                ForceStop(player, st, GameFeatures.ClosedNotice, "内挂已关闭，拒绝开始挂机");
                return;
            }
            bool fresh = !st.Hunting;

            if (!AutoPlayConfig.ServerCheck)
            {
                st.Hunting = true;
                if (fresh) AskScript(player, st);
                return;
            }

            if (!AutoPlayConfig.AttackAllowed(player.CurrentMap))
            {
                st.Hunting = false;
                ForceStop(player, st, AutoPlayConfig.AttackDeniedMessage, "在禁挂地图开始挂机，已拒绝");
                return;
            }

            //中心点不能离人太远（客户端以当前位置为中心开挂）
            if (Functions.MaxDistance(p.Center, player.CurrentLocation) > AutoPlayConfig.MaxRadius + AutoPlayConfig.RadiusSlack)
            {
                st.Center = player.CurrentLocation;
                Log(player, st, $"报上来的挂机中心 {p.Center.X},{p.Center.Y} 离人物太远，改用当前位置");
            }

            if (p.Radius > AutoPlayConfig.MaxRadius)
                Log(player, st, $"报上来的挂机半径 {p.Radius} 超过服务端上限 {AutoPlayConfig.MaxRadius}，按上限算");

            st.Hunting = true;
            if (fresh) AskScript(player, st);
        }

        /// <summary>[@StartAutoPlayGame]：脚本里没跑到 STARTAUTOPLAYGAME 就停下来。脚本自己叫开始的不再问一遍（claude/gom-cmd5-life）。</summary>
        private static void AskScript(PlayerObject player, State st)
        {
            bool called = Envir.Time < st.CalledUntil;
            st.CalledUntil = 0;
            if (!called && !ScriptTriggers.AllowAutoPlay(player)) StopByScript(player);
        }

        internal static bool IsHunting(PlayerObject player) => States.TryGetValue(player, out State st) && st.Hunting;

        /// <summary>让客户端开始挂机。范围和打法用玩家在内挂窗口里设的。本地图不让挂返回 false。</summary>
        internal static bool StartByScript(PlayerObject player)
        {
            if (Settings.Closed(GameFeature.AutoPlay) || !AutoPlayConfig.AttackAllowed(player.CurrentMap)) return false;
            if (IsHunting(player)) return true;
            Get(player).CalledUntil = Envir.Time + 5000;
            var rules = AutoPlayConfig.CreateRules(player.CurrentMap);
            rules.Window = S.AutoPlayWindowRequest.Start;
            player.Enqueue(rules);
            return true;
        }

        internal static void StopByScript(PlayerObject player)
        {
            State st = Get(player);
            st.Hunting = false;
            st.CalledUntil = 0;
            player.Enqueue(new S.AutoPlayStop());
        }

        /// <summary>换地图时清掉挂机状态（客户端换图也会自己停挂）。</summary>
        public static void MapChanged(PlayerObject player)
        {
            if (player == null) return;
            if (!States.TryGetValue(player, out State st)) return;
            st.Hunting = false;
            st.StreakStart = 0;
            st.LastCombat = 0;
            st.PotionHP.Clear();
        }

        #endregion

        #region 攻击 / 技能

        /// <summary>
        /// 攻击、远程攻击、放技能前调用。返回 false 表示这个包被拒绝（已给客户端回位置包）。
        /// </summary>
        public static bool AllowCombat(PlayerObject player)
        {
            if (player == null || player.CurrentMap == null) return true;
            State st = Get(player);
            long now = Envir.Time;

            //行为检测拦截期
            if (now < st.BlockCombatUntil && !AutoPlayConfig.AttackAllowed(player.CurrentMap))
            {
                Reject(player);
                Notice(player, st, "检测到疑似挂机，暂时不能在本地图战斗");
                return false;
            }

            if (AutoPlayConfig.ServerCheck && st.Hunting)
            {
                if (st.MapIndex != player.CurrentMap.Info.Index)
                {
                    st.Hunting = false; //换了地图还报着挂机，当作已停
                }
                else if (!AutoPlayConfig.AttackAllowed(player.CurrentMap))
                {
                    st.Hunting = false;
                    Reject(player);
                    ForceStop(player, st, AutoPlayConfig.AttackDeniedMessage, "禁挂地图上的挂机攻击，已拒绝");
                    return false;
                }
                else if (Functions.MaxDistance(st.Center, player.CurrentLocation) > AutoPlayConfig.MaxRadius + AutoPlayConfig.RadiusSlack)
                {
                    st.Hunting = false;
                    Reject(player);
                    ForceStop(player, st, $"超出挂机范围（最多 {AutoPlayConfig.MaxRadius} 格），已停止挂机",
                        $"挂机越界：中心 {st.Center.X},{st.Center.Y}，当前位置 {player.CurrentLocation.X},{player.CurrentLocation.Y}");
                    return false;
                }
            }

            TrackStreak(player, st, now);
            return true;
        }

        private static void TrackStreak(PlayerObject player, State st, long now)
        {
            if (!AutoPlayConfig.SuspectCheck || AutoPlayConfig.AttackAllowed(player.CurrentMap)) return;
            if (st.Hunting) return; //报了挂机的已经在上面处理

            long gap = AutoPlayConfig.SuspectGapSeconds * Settings.Second;
            if (st.LastCombat == 0 || now - st.LastCombat > gap) st.StreakStart = now;
            st.LastCombat = now;

            long length = now - st.StreakStart;
            if (length < AutoPlayConfig.SuspectMinutes * Settings.Minute) return;
            if (now < st.NextStreakLog) return;
            st.NextStreakLog = now + 10 * Settings.Minute;

            Log(player, st, $"疑似挂机：禁挂地图上连续战斗 {length / Settings.Minute} 分钟", force: true);

            if (AutoPlayConfig.SuspectAction == 1)
            {
                st.BlockCombatUntil = now + AutoPlayConfig.SuspectBlockSeconds * Settings.Second;
                st.StreakStart = now;
                player.Enqueue(new S.AutoPlayStop { Reason = "检测到疑似挂机，暂时不能在本地图战斗" });
            }
        }

        #endregion

        #region 喝药

        /// <summary>内挂自动用物品（C.AutoPlayUseItem）。只允许药和卷轴，禁药地图拦下。</summary>
        public static void AutoUseItem(PlayerObject player, C.AutoPlayUseItem p)
        {
            if (player == null || player.CurrentMap == null) return;
            if (player.RefuseClosed(GameFeature.AutoPlay))
            {
                Fail(player, p.UniqueID);
                return;
            }
            State st = Get(player);

            UserItem item = null;
            for (int i = 0; i < player.Info.Inventory.Length; i++)
            {
                if (player.Info.Inventory[i]?.UniqueID != p.UniqueID) continue;
                item = player.Info.Inventory[i];
                break;
            }

            if (item?.Info == null || (item.Info.Type != ItemType.Potion && item.Info.Type != ItemType.Scroll))
            {
                Fail(player, p.UniqueID);
                if (item?.Info != null) Log(player, st, $"内挂试图自动使用非药品 / 卷轴物品 {item.Info.Name}，已拒绝");
                return;
            }

            if (AutoPlayConfig.ServerCheck && !AutoPlayConfig.PotionAllowed(player.CurrentMap))
            {
                Fail(player, p.UniqueID);
                Log(player, st, $"禁药地图自动使用 {item.Info.Name}，已拒绝");
                Notice(player, st, "本地图禁止自动喝药");
                player.Enqueue(AutoPlayConfig.CreateRules(player.CurrentMap)); //让客户端更新规则
                return;
            }

            player.UseItem(p.UniqueID);
        }

        /// <summary>手动用物品（C.UseItem，背包）前调用，做禁药地图的行为检测。返回 false 表示拦下。</summary>
        public static bool AllowManualUseItem(PlayerObject player, ulong uniqueID)
        {
            if (player == null || player.CurrentMap == null) return true;
            if (!AutoPlayConfig.SuspectCheck || AutoPlayConfig.PotionAllowed(player.CurrentMap)) return true;

            UserItem item = null;
            for (int i = 0; i < player.Info.Inventory.Length; i++)
            {
                if (player.Info.Inventory[i]?.UniqueID != uniqueID) continue;
                item = player.Info.Inventory[i];
                break;
            }
            if (item?.Info == null || item.Info.Type != ItemType.Potion) return true;

            State st = Get(player);
            long now = Envir.Time;

            if (now < st.BlockPotionUntil)
            {
                Fail(player, uniqueID);
                Notice(player, st, "检测到疑似自动喝药，暂时不能在本地图喝药");
                return false;
            }

            int maxHP = Math.Max(1, player.Stats[Stat.HP]);
            int hp = player.HP * 100 / maxHP;
            if (hp >= 95) return true; //满血附近喝药不算

            st.PotionHP.Enqueue(hp);
            while (st.PotionHP.Count > AutoPlayConfig.SuspectPotionCount) st.PotionHP.Dequeue();
            if (st.PotionHP.Count < AutoPlayConfig.SuspectPotionCount) return true;

            int min = st.PotionHP.Min(), max = st.PotionHP.Max();
            if (max - min > AutoPlayConfig.SuspectPotionSpread) return true;

            st.PotionHP.Clear();
            Log(player, st, $"疑似自动喝药：禁药地图连续 {AutoPlayConfig.SuspectPotionCount} 次在血量 {min}%~{max}% 喝药", force: true);

            if (AutoPlayConfig.SuspectAction == 1)
            {
                st.BlockPotionUntil = now + AutoPlayConfig.SuspectBlockSeconds * Settings.Second;
                Fail(player, uniqueID);
                Notice(player, st, "检测到疑似自动喝药，暂时不能在本地图喝药");
                return false;
            }
            return true;
        }

        #endregion

        #region 工具

        private static void ForceStop(PlayerObject player, State st, string reason, string log)
        {
            player.Enqueue(new S.AutoPlayStop { Reason = reason ?? string.Empty });
            player.Enqueue(AutoPlayConfig.CreateRules(player.CurrentMap));
            Log(player, st, log);
        }

        private static void Reject(PlayerObject player)
        {
            player.Enqueue(new S.UserLocation { Direction = player.Direction, Location = player.CurrentLocation });
        }

        private static void Fail(PlayerObject player, ulong uniqueID)
        {
            player.Enqueue(new S.UseItem { UniqueID = uniqueID, Grid = MirGridType.Inventory, Success = false });
        }

        private static void Notice(PlayerObject player, State st, string text)
        {
            if (Envir.Time < st.NextNotice) return;
            st.NextNotice = Envir.Time + 10 * Settings.Second;
            player.ReceiveChat("[内挂] " + text, ChatType.System);
        }

        private static void Log(PlayerObject player, State st, string text, bool force = false)
        {
            if (!AutoPlayConfig.LogViolations) return;
            if (!force && Envir.Time < st.NextLog) return;
            st.NextLog = Envir.Time + 5 * Settings.Second;

            string map = player.CurrentMap?.Info == null ? "?" : $"{player.CurrentMap.Info.Title}({player.CurrentMap.Info.FileName})";
            MessageQueue.Enqueue($"[内挂校验] {player.Name} @ {map} {player.CurrentLocation.X},{player.CurrentLocation.Y}：{text}");
        }

        #endregion
    }
}
