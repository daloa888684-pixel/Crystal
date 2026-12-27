using System.Globalization;
using System.Runtime.CompilerServices;
using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir
{
    public static partial class ScriptTriggers
    {
        internal static readonly string[] PersonPageNames =
        {
            "PkPointChanged", "DieDropBefore", "RevivalBefore", "UseItemBefore", "ItemIntoBag", "ItemExpired",
            "LeaveMap", "BlastHit", "StatsChanged", "AddBuff", "RefreshBuff", "DelBuff",
            "EnterCombat", "LeaveCombat", "ItemDamage", "OnHorse", "OffHorse", "OpenBigMap", "OpenGameShop", "GameShopBought",
            "EnterMap", "ET离开地图", "ET地图变更",
            "SendAbility",
            "AddBag",
            "OpenShop",
            "BuyShopItem",
            "BeforeEatItem",
            "ItemThrowFromBagBefore"
        };

        internal const string BeforeEatItemMark = "#BeforeEatItem";

        private static readonly Stat[] PersonStats = Enum.GetValues<Stat>();

        private sealed class PersonEvents
        {
            public bool ReviveTriggerRunning;
            public bool Mounted;
            public long CombatUntil;
            public long NextMapEvent, NextShopEvent;
            public int[] LastStats;
        }

        private static readonly ConditionalWeakTable<PlayerObject, PersonEvents> PersonState = new();

        private static string[] PersonKeys(string name, params string[] names) =>
            HasGomTrigger(name, name) ? GomKeys(name, name, names) : null;

        private static void PersonEvent(PlayerObject player, string name, Func<Dictionary<string, string>> args)
        {
            if (player?.Node == null) return;
            string[] keys = PersonKeys(name);
            if (keys != null) Enqueue(player, keys, args());
        }

        internal static void PersonPkChanged(PlayerObject player, PlayerObject victim, int before)
        {
            if (before == player.PKPoints) return;
            PersonEvent(player, "PkPointChanged", () => new()
            {
                ["OLDPKPOINT"] = before.ToString(CultureInfo.InvariantCulture),
                ["NEWPKPOINT"] = player.PKPoints.ToString(CultureInfo.InvariantCulture),
                ["TARGETNAME"] = victim.Name,
            });
        }

        internal static bool BeforePersonDieDrop(PlayerObject player, MapObject killer, bool red)
        {
            if (!BeforeDieDrop(player, killer, red)) return false;
            string[] keys = PersonKeys("DieDropBefore");
            return keys == null || RunIntercept(player, keys, KillerArgs(player, killer, red));
        }

        internal static void BeforePersonRevive(PlayerObject player, string kind)
        {
            if (player.Node == null) return;
            string[] keys = PersonKeys("RevivalBefore");
            if (keys == null) return;
            var state = PersonState.GetOrCreateValue(player);
            if (state.ReviveTriggerRunning) return;
            state.ReviveTriggerRunning = true;
            try
            {
                Run(new Pending { Player = player, Keys = keys, Args = new() { ["REVIVALTYPE"] = kind } });
            }
            finally { state.ReviveTriggerRunning = false; }
        }

        private static Dictionary<string, string> PersonItemArgs(UserItem item, int slot, string location)
        {
            var args = ItemArgs(item, location == "装备" ? slot : -1);
            args["ITEMSLOT"] = slot.ToString(CultureInfo.InvariantCulture);
            args["ITEMLOCATION"] = location;
            args["ITEMDURA"] = item.CurrentDura.ToString(CultureInfo.InvariantCulture);
            args["CURITEMNAME"] = item.Info.Name;
            args["G_CURITEMNAME"] = item.Info.FriendlyName;
            args["CURITEMMAKEINDEX"] = item.UniqueID.ToString(CultureInfo.InvariantCulture);
            return args;
        }

        internal static bool BeforePersonUseItem(PlayerObject player, UserItem item, int slot)
        {
            string[] keys = PersonKeys("UseItemBefore", item.Info.Name, item.Info.FriendlyName);
            if (keys != null)
            {
                var before = PersonItemArgs(item, slot, "背包");
                before[BeforeEatItemMark] = "1"; //STOP 在这一页也算拦下
                return RunIntercept(player, keys, before);
            }

            keys = PersonKeys("BeforeEatItem", item.Info.Name, item.Info.FriendlyName);
            if (keys == null) return true;

            var args = PersonItemArgs(item, slot, "背包");
            args[BeforeEatItemMark] = "1";
            args["PARAM1"] = item.Info.Index.ToString(CultureInfo.InvariantCulture);
            args["PARAM2"] = item.UniqueID.ToString(CultureInfo.InvariantCulture);
            args["PARAM3"] = item.Count.ToString(CultureInfo.InvariantCulture);
            return RunIntercept(player, keys, args);
        }

        internal static void PersonItemEvent(HumanObject actor, string name, UserItem item, int slot, string location, int count = 0)
        {
            if (actor is not PlayerObject player || player.Node == null || item?.Info == null) return;
            if (name == "ItemDamage") OnOldGomBroken(player, item, slot); //[@ItemDamage位置]（claude/gom-triggers-values）
            string[] keys = PersonKeys(name, item.Info.Name, item.Info.FriendlyName);
            if (keys == null && name == "ItemIntoBag")
                keys = PersonKeys("AddBag", item.Info.Name, item.Info.FriendlyName);
            if (keys == null) return;
            var args = PersonItemArgs(item, slot, location);
            if (count > 0) args["ITEMCOUNT"] = count.ToString(CultureInfo.InvariantCulture);
            if (name == "ItemIntoBag" && !JoinBagChain(player, item.Info.Index, args)) return;
            Enqueue(player, keys, args);
        }

        private const string BagChainKey = "#进包";
        private const int MaxBagChain = 8;

        /// <summary>进包触发页里又给了物品时接着记，同一种物品在一串里只触发一次，最多接 8 种。</summary>
        private static bool JoinBagChain(PlayerObject player, int item, Dictionary<string, string> args)
        {
            string chain = "|";
            if (player.NPCData.TryGetValue(ArgKey, out object running) && running is Dictionary<string, string> outer)
                chain = outer.GetValueOrDefault(BagChainKey, chain);
            if (chain.Contains($"|{item}|") || chain.Count(letter => letter == '|') > MaxBagChain) return false;
            args[BagChainKey] = chain + item + "|";
            return true;
        }

        internal static void PersonLeftMap(PlayerObject player, Map previous, System.Drawing.Point before)
        {
            if (previous == null || previous == player.CurrentMap || player.CurrentMap == null) return;
            DuelArena.End(player);
            Dictionary<string, string> MapArguments() => new()
            {
                ["OLDMAP"] = previous.Info.FileName,
                ["NEWMAP"] = player.CurrentMap.Info.FileName,
                ["OLDX"] = before.X.ToString(CultureInfo.InvariantCulture),
                ["OLDY"] = before.Y.ToString(CultureInfo.InvariantCulture),
            };

            PersonEvent(player, "LeaveMap", MapArguments);
            PersonEvent(player, "EnterMap", MapArguments);
            PersonEvent(player, "ET离开地图", MapArguments);
            PersonEvent(player, "ET地图变更", MapArguments);
        }

        internal static void PersonCritical(HumanObject actor, MapObject target, int damage)
        {
            var player = actor as PlayerObject ?? (actor as HeroObject)?.Owner;
            PersonEvent(player, "BlastHit", () => new()
            {
                ["TARGETNAME"] = target.Name,
                ["DAMAGE"] = damage.ToString(CultureInfo.InvariantCulture),
            });
        }

        internal static void PersonBuff(MapObject actor, string eventName, Buff buff)
        {
            if (actor is not PlayerObject player || player.Node == null) return;
            ClassicGomBuff(player, eventName, buff.Type); //[@BuffClose] 这几页（claude/gom-cmd5-small）
            string[] keys = PersonKeys(eventName, buff.Type.ToString());
            if (keys == null) return;
            Enqueue(player, keys, new()
            {
                ["BUFFNAME"] = buff.Type.ToString(),
                ["BUFFTIME"] = Math.Max(0, buff.ExpireTime).ToString(CultureInfo.InvariantCulture),
            });
        }

        internal static void PersonStatsRefreshed(HumanObject actor)
        {
            if (!GomTextFiles.PersonStatsOn || actor is not PlayerObject player || player.Node == null) return;
            string[] keys = PersonKeys("StatsChanged");
            keys ??= PersonKeys("SendAbility");
            if (keys == null) return;
            var state = PersonState.GetOrCreateValue(player);
            if (state.LastStats == null)
            {
                state.LastStats = PersonStats.Select(stat => player.Stats[stat]).ToArray();
                return;
            }

            var changes = new List<string>();
            for (int i = 0; i < PersonStats.Length; i++)
            {
                Stat stat = PersonStats[i];
                int current = player.Stats[stat];
                int previous = state.LastStats[i];
                if (current == previous) continue;
                changes.Add($"{stat}:{previous}:{current}");
                state.LastStats[i] = current;
            }
            if (changes.Count > 0)
                Enqueue(player, keys, new()
                {
                    ["STATCHANGES"] = string.Join("|", changes),
                    ["STATCHANGECOUNT"] = changes.Count.ToString(CultureInfo.InvariantCulture),
                });
        }

        internal static void PersonDamage(MapObject source, MapObject victim, int damage, DefenceType type)
        {
            if (damage > 0) OnClassicGomHit(source, victim, damage, type); //[@Attack] [@Struck] 等（claude/gom-cmd3-combat）
            if (!GomTextFiles.PersonCombatOn || damage <= 0 ||
                (!HasGomTrigger("EnterCombat", "EnterCombat") && !HasGomTrigger("LeaveCombat", "LeaveCombat"))) return;
            var attacker = source as PlayerObject ?? (source as HeroObject)?.Owner ??
                ((source as MonsterObject)?.Master as PlayerObject);
            var defender = victim as PlayerObject ?? (victim as HeroObject)?.Owner;
            TouchCombat(attacker, victim);
            if (defender != attacker) TouchCombat(defender, source);
        }

        private static void TouchCombat(PlayerObject player, MapObject opposite)
        {
            if (player?.Node == null) return;
            var state = PersonState.GetOrCreateValue(player);
            bool entered = state.CombatUntil == 0;
            state.CombatUntil = Envir.Time + GomTextFiles.PersonCombatSeconds * 1000L;
            if (entered) PersonEvent(player, "EnterCombat", () => new() { ["TARGETNAME"] = opposite?.Name ?? string.Empty });
        }

        internal static void CheckPersonCombat(PlayerObject player)
        {
            if (!PersonState.TryGetValue(player, out var state) || state.CombatUntil == 0) return;
            if (!GomTextFiles.PersonCombatOn || player.Dead || Envir.Time >= state.CombatUntil)
            {
                state.CombatUntil = 0;
                if (GomTextFiles.PersonCombatOn)
                    PersonEvent(player, "LeaveCombat", () => new() { ["COMBATSTATE"] = "0" });
            }
        }

        internal static void PersonMount(HumanObject actor)
        {
            if (actor is not PlayerObject player || player.Node == null || !HasGomTrigger("OnHorse", "OnHorse") && !HasGomTrigger("OffHorse", "OffHorse")) return;
            var state = PersonState.GetOrCreateValue(player);
            if (state.Mounted == actor.RidingMount) return;
            state.Mounted = actor.RidingMount;
            // GOM 上马跑 [@OnHorse]，下马跑 [@OffHorse]。没写 [@OffHorse] 时照旧，两样都跑 [@OnHorse]（claude/gom-cmd3-state）
            PersonEvent(player, !state.Mounted && HasGomTrigger("OffHorse", "OffHorse") ? "OffHorse" : "OnHorse", () => new() { ["MOUNTED"] = state.Mounted ? "1" : "0" });
        }

        internal static void PersonWindow(PlayerObject player, ScriptWindowKind kind)
        {
            if (player?.Node == null || player.Dead) return;
            string name = kind switch
            {
                ScriptWindowKind.BigMap when player.CurrentMap?.Info.BigMap > 0 => "OpenBigMap",
                ScriptWindowKind.GameShop => "OpenGameShop",
                _ => null,
            };
            if (name == null) return;
            string[] keys = PersonKeys(name);
            if (keys == null && kind == ScriptWindowKind.GameShop)
                keys = PersonKeys("OpenShop");
            if (keys == null) return;
            var state = PersonState.GetOrCreateValue(player);
            ref long nextAllowed = ref (kind == ScriptWindowKind.BigMap ? ref state.NextMapEvent : ref state.NextShopEvent);
            if (Envir.Time < nextAllowed) return;
            nextAllowed = Envir.Time + 400;
            Enqueue(player, keys, new());
        }

        internal static void PersonBought(PlayerObject player, GameShopItem product, int quantity, uint credit, uint gold)
        {
            if (player?.Node == null) return;

            const string etPage = "[@ET购买商品物品]";
            if (HasPage(etPage))
            {
                Enqueue(player, [etPage], new()
                {
                    ["S$ET购买商品名称"] = product.Info.FriendlyName,
                });
            }

            var keys = PersonKeys("GameShopBought");
            if (keys != null)
            {
                Enqueue(player, keys, new()
                {
                    ["ITEMNAME"] = product.Info.FriendlyName,
                    ["ITEMCODE"] = product.Info.Name,
                    ["ITEMCOUNT"] = ((long)quantity * product.Count).ToString(CultureInfo.InvariantCulture),
                    ["CREDITCOST"] = credit.ToString(CultureInfo.InvariantCulture),
                    ["GOLDCOST"] = gold.ToString(CultureInfo.InvariantCulture),
                });
                return;
            }

            keys = PersonKeys("BuyShopItem");
            if (keys != null)
            {
                Enqueue(player, keys, new()
                {
                    ["S0"] = product.Info.FriendlyName,
                    ["M0"] = (credit != 0 ? credit : gold).ToString(CultureInfo.InvariantCulture),
                });
            }
        }
    }
}
