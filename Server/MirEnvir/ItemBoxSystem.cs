using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    /// <summary>
    /// 物品附加属性读写 + 物品框（OK 框）（feature: claude/item-attr）。
    /// 引擎只提供能力：打开一个放物品的框、读写一件物品的附加属性、随机属性；鉴定、洗练、升星这些玩法写在 NPC 脚本里。
    ///
    /// “位置”的写法（所有命令通用）：
    ///   -1 / OK框 / 物品框 / 框      = 物品框里放的那件（只在打开框的那个 NPC 对话里有效）
    ///   0-13 或 武器 衣服 头盔 ……    = 身上的装备（和强化、新属性命令一样）
    ///   14 以后 或 扩展装备位名字    = 扩展装备位（claude/extra-equip）
    /// “附加属性”就是 UserItem.AddedStats（极品属性），和数据库里的基础属性分开存，本来就随物品存盘，不用改数据库。
    ///
    /// 配置：Configs\ItemBox.ini（不存在时自动生成）。GM 命令 @重载物品框、@看附加 位置。
    /// 脚本命令写在 Server/MirObjects/NPC/NPCSegment.ItemBox.cs。
    /// </summary>
    public static partial class ItemBoxSystem
    {
        private static Envir Envir => Envir.Main;
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        public static string IniPath => Path.Combine(Settings.ConfigPath, "ItemBox.ini");

        #region 配置

        public static bool Enabled = true;
        public static string DefaultTitle = "物品框";
        public static string DefaultHint = "点背包里的物品拿起来，再点格子放进去。右键格子取回。";
        public static bool AllowBound = true;      //绑定物品能不能放
        public static bool AllowStack = false;     //叠加物品（药、材料）能不能放
        public static int MaxValue = 0;            //单项附加属性最大值，0 = 不限
        public static int MinValue = 0;            //单项附加属性最小值（默认不让变成负数）；写 -100 就是允许到 -100
        public static bool Log = true;             //改属性、收物品时在服务端控制台记一行

        public static void Load()
        {
            try
            {
                if (!Directory.Exists(Settings.ConfigPath)) Directory.CreateDirectory(Settings.ConfigPath);
                if (!File.Exists(IniPath)) File.WriteAllText(IniPath, DefaultIni(), new UTF8Encoding(false));

                LoadEtNecklaces();
                var ini = ReadIni(IniPath);

                Enabled = GetBool(ini, "物品框", "Enabled", true);
                DefaultTitle = Get(ini, "物品框", "Title") ?? "物品框";
                DefaultHint = Get(ini, "物品框", "Hint") ?? DefaultHint;
                AllowBound = GetBool(ini, "物品框", "AllowBound", true);
                AllowStack = GetBool(ini, "物品框", "AllowStack", false);

                MaxValue = GetInt(ini, "附加属性", "MaxValue", 0);
                MinValue = GetInt(ini, "附加属性", "MinValue", 0);
                Log = GetBool(ini, "附加属性", "Log", true);

                MessageQueue.Enqueue(string.Format("物品框：{0}，附加属性单项范围 {1} ~ {2}。",
                    Enabled ? "已开启" : "已关闭", MinValue, MaxValue > 0 ? MaxValue.ToString() : "不限"));
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("物品框配置读取失败（Configs\\ItemBox.ini）：" + ex.Message);
            }
        }

        private static string DefaultIni()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("; 物品附加属性读写 + 物品框（OK 框）配置（claude/item-attr）");
            sb.AppendLine("; 改完重启服务端，或者 GM 在游戏里输入 @重载物品框 生效。");
            sb.AppendLine("; 玩法（鉴定、洗练、升星……）写在 NPC 脚本里，命令说明见 物品附加属性与物品框说明.md。");
            sb.AppendLine();
            sb.AppendLine("[物品框]");
            sb.AppendLine("; 总开关。关了以后 OPENITEMBOX 不打开框，-1 位置的命令都不成立。");
            sb.AppendLine("Enabled=True");
            sb.AppendLine("; 框的默认标题和提示文字（OPENITEMBOX 没写时用）");
            sb.AppendLine("Title=物品框");
            sb.AppendLine("Hint=点背包里的物品拿起来，再点格子放进去。右键格子取回。");
            sb.AppendLine("; 绑定的物品能不能放进框（True 能 / False 不能）");
            sb.AppendLine("AllowBound=True");
            sb.AppendLine("; 能叠加、数量大于 1 的物品（药、材料）能不能放进框");
            sb.AppendLine("AllowStack=False");
            sb.AppendLine();
            sb.AppendLine("[附加属性]");
            sb.AppendLine("; 脚本改完以后，每一项附加属性最大不超过多少。0 = 不限。");
            sb.AppendLine("MaxValue=0");
            sb.AppendLine("; 每一项附加属性最小是多少。0 = 不会变成负数；写 -50 就允许负属性到 -50。");
            sb.AppendLine("MinValue=0");
            sb.AppendLine("; 脚本改附加属性、收走物品时，在服务端控制台记一行（方便查账）");
            sb.AppendLine("Log=True");
            return sb.ToString();
        }

        public static void Reload()
        {
            Load();
        }

        #endregion

        #region 框的状态

        private sealed class BoxState
        {
            public uint NPCObjectID;
            public int ScriptID;
            public string Page = string.Empty;
            public ulong[] Items = new ulong[1];
        }

        private static readonly ConditionalWeakTable<PlayerObject, BoxState> States = new ConditionalWeakTable<PlayerObject, BoxState>();

        private static BoxState GetState(PlayerObject player)
        {
            return player != null && States.TryGetValue(player, out BoxState s) ? s : null;
        }

        /// <summary>旧的位置别名指第一格，BOX1 至 BOX8 指定具体位置。</summary>
        public static bool IsBoxSlot(string text) => TryGetBoxSlot(text, out _);

        internal static bool TryGetBoxSlot(string text, out int slot)
        {
            slot = 0;
            string name = (text ?? string.Empty).Trim().ToUpperInvariant();
            if (name is "-1" or "OK框" or "物品框" or "框" or "OKBOX" or "BOX" or "ITEMBOX")
                return true;

            if (!name.StartsWith("BOX", StringComparison.Ordinal) ||
                !int.TryParse(name.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ||
                number < 1 || number > ItemBoxSlotLimits.MaxSlots)
                return false;

            slot = number - 1;
            return true;
        }

        /// <summary>框还开着：玩家正在和打开框的那个 NPC 说话，而且 NPC 在附近。</summary>
        private static bool StillAtNPC(PlayerObject player, BoxState state)
        {
            if (player == null || state == null || player.Dead || player.CurrentMap == null) return false;
            if (player.NPCObjectID != state.NPCObjectID) return false;

            //默认 NPC（00Default.txt 里的 @_ 命令、@_CustomCommand）不在地图上，不查距离
            if (Envir.DefaultNPC != null && state.NPCObjectID == Envir.DefaultNPC.LoadedObjectID) return true;

            foreach (NPCObject npc in player.CurrentMap.NPCs)
            {
                if (npc.ObjectID != state.NPCObjectID) continue;
                return Functions.InRange(npc.CurrentLocation, player.CurrentLocation, Globals.DataRange);
            }
            return false;
        }

        /// <summary>框里的物品（会核对它还在背包里、玩家还在这个 NPC 旁边）。没有返回 null。</summary>
        public static UserItem GetBoxItem(PlayerObject player, int slot = 0)
        {
            if (!Enabled) return null;

            BoxState state = GetState(player);
            if (state == null || (uint)slot >= (uint)state.Items.Length ||
                state.Items[slot] == 0 || !StillAtNPC(player, state))
                return null;

            UserItem item = FindInInventory(player, state.Items[slot], out _);
            if (!PlayerObject.CanUseAsMaterial(item) || PlayerObject.PastExpiry(item))
            {
                state.Items[slot] = 0;
                return null;
            }
            return item;
        }

        private static UserItem FindInInventory(PlayerObject player, ulong uniqueID, out int index)
        {
            UserItem[] inv = player.Info.Inventory;
            for (int i = 0; i < inv.Length; i++)
            {
                if (inv[i] != null && inv[i].UniqueID == uniqueID)
                {
                    index = i;
                    return inv[i];
                }
            }
            index = -1;
            return null;
        }

        /// <summary>按“位置”找物品：物品框或身上的装备。equipped = 是不是穿在身上（穿着的改完要刷新人物属性）。</summary>
        public static UserItem GetItem(PlayerObject player, string slotText, out bool equipped)
        {
            equipped = false;
            if (player == null) return null;

            if (TryGetBoxSlot(slotText, out int boxSlot))
            {
                //LINKGIVEITEM、LINKBAGITEM 之后 -1 是关联的那件（claude/gom-cmd3-triggers）
                if (boxSlot == 0 && ScriptTriggers.LinkedByScript(player, out bool linked) is var item && linked) return item;
                return GetBoxItem(player, boxSlot);
            }

            int slot = StrengthenSystem.ParseSlot(slotText);
            if (slot < 0 || slot >= player.Info.Equipment.Length) return null;

            equipped = player.Info.Equipment[slot] != null;
            return player.Info.Equipment[slot];
        }

        public static void Open(PlayerObject player, string page, string title, string hint) =>
            OpenBox(player, page, title, hint, 1);

        internal static bool IsExtended(PlayerObject player) => GetState(player)?.Items.Length > ItemBoxSlotLimits.LegacySlots;

        // 旧端读取超过六个编号会中断连接。先在脚本段执行前判断，这里也保护直接调用的入口。
        internal static bool CanOpenExtended(PlayerObject player)
        {
            if (player.Connection is { SupportsMultiItemBox: true, ScriptUiVersion: >= ClientPackets.ClientVersion.EightItemBoxVersion })
                return true;
            Close(player);
            player.ReceiveChat("此强化需要七格或八格物品框，请更新客户端后再试。未收取材料。", ChatType.System);
            return false;
        }

        public static void OpenMultiple(PlayerObject player, int slots, string title, string hint)
        {
            if (player == null || slots is < 2 or > ItemBoxSlotLimits.MaxSlots) return;
            if (slots > ItemBoxSlotLimits.LegacySlots && !CanOpenExtended(player)) return;
            if (player.Connection?.SupportsMultiItemBox != true)
            {
                player.ReceiveChat("此物品框需要支持多格的客户端。", ChatType.System);
                return;
            }

            OpenBox(player, string.Empty, title, hint, slots);
        }

        private static void OpenBox(PlayerObject player, string page, string title, string hint, int slots)
        {
            if (player == null) return;
            if (!Enabled)
            {
                player.ReceiveChat("物品框功能没有开启。", ChatType.System);
                return;
            }

            BoxState state = States.GetOrCreateValue(player);
            var items = new ulong[slots];
            if (state.NPCObjectID == player.NPCObjectID)
            {
                int keep = Math.Min(items.Length, state.Items.Length);
                for (int slot = 0; slot < keep; slot++)
                {
                    ulong id = state.Items[slot];
                    if (id != 0 && FindInInventory(player, id, out _) != null)
                        items[slot] = id;
                }
            }

            state.NPCObjectID = player.NPCObjectID;
            state.ScriptID = player.NPCScriptID;
            state.Page = NormalizePage(page);
            state.Items = items;
            player.NpcAwaitsReply = true;
            SendState(player, state, 1, title: string.IsNullOrWhiteSpace(title) ? DefaultTitle : title,
                hint: string.IsNullOrWhiteSpace(hint) ? DefaultHint : hint);
        }

        private static void SendState(PlayerObject player, BoxState state, byte mode, string message = "",
            string title = "", string hint = "")
        {
            if (state.Items.Length == 1)
            {
                player.Enqueue(new S.ItemBox { Mode = mode, Title = title, Hint = hint,
                    UniqueID = mode == 0 ? 0 : state.Items[0], Message = message });
                return;
            }

            player.Enqueue(new S.ItemBoxSlots { Mode = mode, Title = title, Hint = hint, Message = message,
                Items = mode == 0 ? Array.Empty<ulong>() : (ulong[])state.Items.Clone() });
        }

        /// <summary>"@鉴定" → "[@鉴定]"；空 = 不跑页面。</summary>
        public static string NormalizePage(string page)
        {
            page = (page ?? string.Empty).Trim();
            if (page.Length == 0) return string.Empty;
            if (!page.StartsWith("[")) page = "[" + page + "]";
            return page.ToUpper();
        }

        public static void Put(PlayerObject player, ulong uniqueID, bool close) =>
            PutSlot(player, 0, uniqueID, close);

        public static void PutSlot(PlayerObject player, int slot, ulong uniqueID, bool close)
        {
            BoxState state = GetState(player);
            if (state == null) return;
            if (close)
            {
                TagBoxes.Remove(player);
                States.Remove(player);
                return;
            }

            if (!Enabled || !StillAtNPC(player, state))
            {
                Close(player);
                return;
            }

            if ((uint)slot >= (uint)state.Items.Length) return;
            if (uniqueID == 0)
            {
                bool taken = state.Items[slot] != 0;
                ReturnItem(player, slot);
                if (taken) TagEvent(player, state, slot, put: false);
                return;
            }

            UserItem item = FindInInventory(player, uniqueID, out _);
            string refuse = null;
            string tag = item == null ? null : TagRefusal(player, state, slot, item); //对话标签 <ITEMBOX:…> 开的框（claude/gom-cmd4-bag）
            if (item == null) refuse = "只能放背包里的物品。";
            else if (PlayerObject.PastExpiry(item)) refuse = "已过期的物品不能作为材料。";
            else if (!PlayerObject.CanUseAsMaterial(item)) refuse = "租赁、婚戒、封印等物品不能作为材料。";
            else if (!string.IsNullOrEmpty(tag)) refuse = tag;
            else if (!AllowBound && item.SoulBoundId != -1) refuse = "绑定的物品不能放进来。";
            else if (tag == null && !AllowStack && item.Info.StackSize > 1) refuse = "这类物品不能放进来。";
            else if (state.Items[slot] != uniqueID && Array.IndexOf(state.Items, uniqueID) >= 0)
                refuse = "这件物品已在其他格。";

            if (refuse != null)
            {
                SendState(player, state, 2, refuse);
                return;
            }

            state.Items[slot] = uniqueID;
            SendState(player, state, 2);

            TagEvent(player, state, slot, put: true);

            // 单格脚本直接跑原页面。多格由 NPC 对话中的确认链接统一执行。
            if (state.Page.Length > 0)
                player.ActionList.Add(new DelayedAction(DelayedType.NPC, -1, state.NPCObjectID, state.ScriptID, state.Page));
        }

        public static void ReturnItem(PlayerObject player, int slot = 0)
        {
            BoxState state = GetState(player);
            if (state == null || (uint)slot >= (uint)state.Items.Length) return;

            state.Items[slot] = 0;
            SendState(player, state, 2);
        }

        public static void Close(PlayerObject player)
        {
            TagBoxes.Remove(player);
            BoxState state = GetState(player);
            if (state == null) return;
            States.Remove(player);
            SendState(player, state, 0);
        }

        public static bool TakeItem(PlayerObject player, string pageKey, int slot = 0)
        {
            UserItem item = GetBoxItem(player, slot);
            if (item == null) return false;

            FindInInventory(player, item.UniqueID, out int index);
            if (index < 0) return false;

            player.Info.Inventory[index] = null;
            player.Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
            player.Report?.ItemDeleted(item, item.Count, "物品框收走");
            player.RefreshBagWeight();
            ReturnItem(player, slot);

            if (Log)
                MessageQueue.Enqueue($"[物品框] {player.Name} 的 {item.Info.Name}({item.UniqueID}) 被脚本收走，位置 BOX{slot + 1}，页面 {pageKey}");
            return true;
        }

        #endregion

        #region 附加属性读写

        /// <summary>改一项附加属性。op：+ - = 。返回改完的值；位置没物品返回 null。</summary>
        public static int? Change(PlayerObject player, string slotText, Stat stat, string op, int value, string pageKey)
        {
            UserItem item = GetItem(player, slotText, out bool equipped);
            if (item == null) return null;

            int old = item.AddedStats[stat];
            long result;
            switch (op)
            {
                case "+": result = (long)old + value; break;
                case "-": result = (long)old - value; break;
                default: result = value; break;
            }

            int clamped = Clamp(result);
            item.AddedStats[stat] = clamped;
            Changed(player, item, equipped);

            if (Log)
                MessageQueue.Enqueue(string.Format("[附加属性] {0} {1}({2}) {3}：{4} → {5}，页面 {6}",
                    player.Name, item.Info.Name, item.UniqueID, StatName(stat), old, clamped, pageKey));
            return clamped;
        }

        /// <summary>清附加属性：stat = null 清全部。</summary>
        public static bool Clear(PlayerObject player, string slotText, Stat? stat, string pageKey)
        {
            UserItem item = GetItem(player, slotText, out bool equipped);
            if (item == null) return false;

            if (stat.HasValue) item.AddedStats[stat.Value] = 0;
            else item.AddedStats.Clear();
            Changed(player, item, equipped);

            if (Log)
                MessageQueue.Enqueue(string.Format("[附加属性] {0} {1}({2}) 清除 {3}，页面 {4}",
                    player.Name, item.Info.Name, item.UniqueID, stat.HasValue ? StatName(stat.Value) : "全部", pageKey));
            return true;
        }

        /// <summary>
        /// 随机附加属性：从 stats 里不重复地挑 count 项，每项加 min~max 之间的随机数。返回实际加了的描述（“攻击上限+3，倍攻+5%”）；没物品返回 null。
        /// </summary>
        public static string Random(PlayerObject player, string slotText, IList<Stat> stats, int count, int min, int max, string pageKey)
        {
            UserItem item = GetItem(player, slotText, out bool equipped);
            if (item == null) return null;
            if (stats.Count == 0 || count <= 0) return string.Empty;

            if (min > max) (min, max) = (max, min);

            List<Stat> pool = stats.Distinct().ToList();
            count = Math.Min(count, pool.Count);

            Stats added = new Stats();
            for (int i = 0; i < count; i++)
            {
                int pick = Envir.Random.Next(pool.Count);
                Stat stat = pool[pick];
                pool.RemoveAt(pick);

                int value = RollInclusive(min, max);
                int before = item.AddedStats[stat];
                int after = Clamp((long)before + value);
                item.AddedStats[stat] = after;
                if (after != before) added[stat] = (int)Math.Clamp((long)after - before, int.MinValue, int.MaxValue);
            }

            Changed(player, item, equipped);

            string text = Describe(added);
            if (Log)
                MessageQueue.Enqueue(string.Format("[附加属性] {0} {1}({2}) 随机加：{3}，页面 {4}", player.Name, item.Info.Name, item.UniqueID, text, pageKey));
            return text;
        }

        /// <summary>设置“已鉴定”标记（数据库里需要鉴定的物品，鉴定前客户端不显示附加属性）。</summary>
        public static bool SetIdentified(PlayerObject player, string slotText, bool identified)
        {
            UserItem item = GetItem(player, slotText, out bool equipped);
            if (item == null) return false;

            item.Identified = identified;
            Changed(player, item, equipped);
            return true;
        }

        internal static bool TransferAddedStat(PlayerObject player, int fromSlot, int toSlot, Stat stat)
        {
            if (fromSlot == toSlot) return false;
            UserItem source = GetBoxItem(player, fromSlot);
            UserItem target = GetBoxItem(player, toSlot);
            if (source?.Info == null || target?.Info == null || source.UniqueID == target.UniqueID ||
                source.Info.Type != target.Info.Type || !IsEquipment(source.Info.Type))
                return false;

            int value = source.AddedStats[stat];
            if (value <= 0 || target.AddedStats[stat] != 0 || Clamp(value) != value) return false;

            source.AddedStats[stat] = 0;
            target.AddedStats[stat] = value;
            Changed(player, source, equipped: false);
            Changed(player, target, equipped: false);
            if (Log)
                MessageQueue.Enqueue($"[附加属性] {player.Name} 将 {FormatStat(stat, value)} 从实例 {source.UniqueID} 转入 {target.UniqueID}。");
            return true;
        }

        // 上界需要包含 int.MaxValue。保留普通区间原有的随机来源与抽取方式。
        internal static int RollInclusive(int min, int max)
        {
            if (min > max) (min, max) = (max, min);
            return max == int.MaxValue
                ? (int)RandomProvider.GetThreadRandom().NextInt64(min, (long)max + 1)
                : Envir.Random.Next(min, max + 1);
        }

        private static int Clamp(long value)
        {
            if (MaxValue > 0 && value > MaxValue) value = MaxValue;
            if (value < MinValue) value = MinValue;
            return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, value));
        }

        private static void Changed(PlayerObject player, UserItem item, bool equipped)
        {
            player.Enqueue(new S.RefreshItem { Item = item });
            if (equipped) player.RefreshStats();
        }

        /// <summary>有几项附加属性（值不为 0 的）。没物品返回 -1。</summary>
        public static int Count(PlayerObject player, string slotText)
        {
            UserItem item = GetItem(player, slotText, out _);
            return item == null ? -1 : item.AddedStats.Values.Count(p => p.Value != 0);
        }

        #endregion

        #region 物品类型

        /// <summary>按类型名检查：武器 衣服 头盔 项链 手镯 戒指 护身符 腰带 靴子 宝石 火把 坐骑 首饰 防具 装备，或 ItemType 英文名。</summary>
        public static bool TypeMatches(ItemInfo info, string text)
        {
            if (info == null) return false;
            text = (text ?? string.Empty).Trim();

            switch (text)
            {
                case "武器": return info.Type == ItemType.Weapon;
                case "衣服": case "盔甲": return info.Type == ItemType.Armour;
                case "头盔": return info.Type == ItemType.Helmet;
                case "项链": return info.Type == ItemType.Necklace;
                case "手镯": return info.Type == ItemType.Bracelet;
                case "戒指": return info.Type == ItemType.Ring;
                case "护身符": return info.Type == ItemType.Amulet;
                case "腰带": return info.Type == ItemType.Belt;
                case "靴子": case "鞋子": return info.Type == ItemType.Boots;
                case "宝石": return info.Type == ItemType.Stone;
                case "火把": case "照明物": return info.Type == ItemType.Torch;
                case "坐骑": return info.Type == ItemType.Mount;
                case "首饰": return info.Type == ItemType.Necklace || info.Type == ItemType.Bracelet || info.Type == ItemType.Ring;
                case "防具": return info.Type == ItemType.Armour || info.Type == ItemType.Helmet || info.Type == ItemType.Belt || info.Type == ItemType.Boots;
                case "装备": return IsEquipment(info.Type);
                case "专属物品": return info.Type == ItemType.Exclusive;
            }

            //斗笠 面巾 盾牌 魂珠 血石 勋章（claude/extra-equip）
            if (ExtraEquipTable.TryParseType(text, out ItemType named)) return info.Type == named;
            return Enum.TryParse(text, true, out ItemType type) && info.Type == type;
        }

        public static bool IsEquipment(ItemType type)
        {
            switch (type)
            {
                case ItemType.Weapon: case ItemType.Armour: case ItemType.Helmet: case ItemType.Necklace:
                case ItemType.Bracelet: case ItemType.Ring: case ItemType.Amulet: case ItemType.Belt:
                case ItemType.Boots: case ItemType.Stone: case ItemType.Torch: case ItemType.Mount:
                case ItemType.Hat: case ItemType.Veil: case ItemType.Shield: case ItemType.SoulOrb:
                case ItemType.BloodStone: case ItemType.Medal: case ItemType.Exclusive:
                    return true;
            }
            return false;
        }

        public static string TypeName(ItemType type)
        {
            switch (type)
            {
                case ItemType.Weapon: return "武器";
                case ItemType.Armour: return "衣服";
                case ItemType.Helmet: return "头盔";
                case ItemType.Necklace: return "项链";
                case ItemType.Bracelet: return "手镯";
                case ItemType.Ring: return "戒指";
                case ItemType.Amulet: return "护身符";
                case ItemType.Belt: return "腰带";
                case ItemType.Boots: return "靴子";
                case ItemType.Stone: return "宝石";
                case ItemType.Torch: return "火把";
                case ItemType.Mount: return "坐骑";
                case ItemType.Exclusive: return "专属物品";
            }
            return ExtraEquipTable.TypeName(type) ?? type.ToString();
        }

        #endregion

        #region 属性显示名

        private static readonly Dictionary<Stat, string> Names = new Dictionary<Stat, string>
        {
            [Stat.MinAC] = "防御下限", [Stat.MaxAC] = "防御上限", [Stat.MinMAC] = "魔御下限", [Stat.MaxMAC] = "魔御上限",
            [Stat.MinDC] = "攻击下限", [Stat.MaxDC] = "攻击上限", [Stat.MinMC] = "魔法下限", [Stat.MaxMC] = "魔法上限",
            [Stat.MinSC] = "道术下限", [Stat.MaxSC] = "道术上限",
            [Stat.Accuracy] = "准确", [Stat.Agility] = "敏捷", [Stat.HP] = "生命", [Stat.MP] = "魔力",
            [Stat.AttackSpeed] = "攻速", [Stat.Luck] = "幸运", [Stat.BagWeight] = "背包负重", [Stat.HandWeight] = "腕力",
            [Stat.WearWeight] = "穿戴负重", [Stat.Reflect] = "反弹", [Stat.Strong] = "强度", [Stat.Holy] = "神圣",
            [Stat.Freezing] = "冰冻", [Stat.PoisonAttack] = "毒攻",
            [Stat.MagicResist] = "魔法躲避", [Stat.PoisonResist] = "毒物躲避", [Stat.HealthRecovery] = "生命恢复",
            [Stat.SpellRecovery] = "魔法恢复", [Stat.PoisonRecovery] = "中毒恢复", [Stat.CriticalRate] = "暴击", [Stat.CriticalDamage] = "暴伤",
            [Stat.MaxACRatePercent] = "防御加成", [Stat.MaxMACRatePercent] = "魔御加成", [Stat.MaxDCRatePercent] = "攻击加成",
            [Stat.MaxMCRatePercent] = "魔法加成", [Stat.MaxSCRatePercent] = "道术加成", [Stat.AttackSpeedRatePercent] = "攻速加成",
            [Stat.HPRatePercent] = "生命百分比", [Stat.MPRatePercent] = "魔力百分比", [Stat.HPDrainRatePercent] = "吸血",
            [Stat.ExpRatePercent] = "经验加成", [Stat.ItemDropRatePercent] = "爆率加成", [Stat.GoldDropRatePercent] = "金币加成",
            [Stat.DamageReductionPercent] = "减伤", [Stat.AttackBonus] = "攻击加值",
        };

        public static string StatName(Stat stat)
        {
            if (Names.TryGetValue(stat, out string name)) return name;
            return NewStatInfo.GetName(stat) ?? stat.ToString();
        }

        private static bool StatIsPercent(Stat stat)
        {
            return NewStatInfo.IsPercent(stat) || stat.ToString().EndsWith("Percent", StringComparison.Ordinal);
        }

        public static string FormatStat(Stat stat, int value)
        {
            return string.Format("{0}{1}{2}{3}", StatName(stat), value >= 0 ? "+" : "", value, StatIsPercent(stat) ? "%" : "");
        }

        /// <summary>"攻击上限+3，倍攻+5%"；没有 = "无"。</summary>
        public static string Describe(Stats stats)
        {
            if (stats == null) return "无";
            List<string> list = new List<string>();
            foreach (var pair in stats.Values)
                if (pair.Value != 0) list.Add(FormatStat(pair.Key, pair.Value));
            return list.Count == 0 ? "无" : string.Join("，", list);
        }

        #endregion

        #region 文字里的变量 <$OKITEMNAME> <$ITEMADDVALUE(位置,属性)> ...

        private static readonly Regex TokenRegex = new Regex(@"<\$([A-Za-z]+)(?:\(([^()<>]*)\))?>", RegexOptions.Compiled);

        /// <summary>NPCSegment.ReplaceValue 一开始调用。不认识的变量原样留着。</summary>
        public static string ReplaceTokens(PlayerObject player, string text)
        {
            if (player == null || string.IsNullOrEmpty(text) || text.IndexOf("<$", StringComparison.Ordinal) < 0) return text;

            return TokenRegex.Replace(text, m =>
            {
                string name = m.Groups[1].Value.ToUpperInvariant();
                string arg = m.Groups[2].Success ? m.Groups[2].Value.Trim() : null;

                switch (name)
                {
                    case "OKITEMNAME":
                        return GetBoxItem(player)?.FriendlyName ?? "无";
                    case "OKITEMCODE":
                        return GetBoxItem(player)?.Info.Name ?? "无";
                    case "OKITEMTYPE":
                        {
                            UserItem item = GetBoxItem(player);
                            return item == null ? "无" : TypeName(item.Info.Type);
                        }
                    case "OKITEMADDLIST":
                        {
                            UserItem item = GetBoxItem(player);
                            return item == null ? "无" : Describe(item.AddedStats);
                        }
                    case "OKITEMADDCOUNT":
                        return Count(player, "-1").ToString(CultureInfo.InvariantCulture);
                    case "ITEMADDLIST":
                        {
                            if (arg == null) break;
                            UserItem item = GetItem(player, arg, out _);
                            return item == null ? "无" : Describe(item.AddedStats);
                        }
                    case "ITEMADDCOUNT":
                        if (arg == null) break;
                        return Count(player, arg).ToString(CultureInfo.InvariantCulture);
                    case "ITEMADDVALUE":
                        {
                            if (arg == null) break;
                            string[] a = arg.Split(new[] { ',', '，' }, 2);
                            if (a.Length < 2 || !NewStatInfo.TryParse(a[1], out Stat stat)) break;
                            UserItem item = GetItem(player, a[0], out _);
                            return item == null ? "-1" : item.AddedStats[stat].ToString(CultureInfo.InvariantCulture);
                        }
                    case "LASTRANDOMADD":
                        return player.NPCData.TryGetValue("LASTRANDOMADD", out object last) && last != null ? last.ToString() : "无";
                    case "ITEMNAMEAT":
                        {
                            if (arg == null) break;
                            return GetItem(player, arg, out _)?.FriendlyName ?? "无";
                        }
                }
                return m.Value;
            });
        }

        #endregion

        #region GM 命令

        public static bool ProcessCommand(PlayerObject player, string[] parts)
        {
            if (parts.Length == 0) return false;

            switch (parts[0].ToUpperInvariant())
            {
                case "重载物品框":
                case "RELOADITEMBOX":
                    if (!player.IsGM) return false;
                    Reload();
                    player.ReceiveChat("物品框配置已重载。", ChatType.System);
                    return true;

                case "看附加":
                case "查附加":
                case "ITEMADD":
                    {
                        if (!player.IsGM) return false;
                        if (parts.Length < 2)
                        {
                            player.ReceiveChat("用法：@看附加 位置（武器、衣服……或 -1 看物品框）", ChatType.System);
                            return true;
                        }
                        UserItem item = GetItem(player, parts[1], out _);
                        player.ReceiveChat(item == null ? "这个位置没有物品。" : string.Format("{0}：{1}", item.FriendlyName, Describe(item.AddedStats)), ChatType.System);
                        return true;
                    }
            }
            return false;
        }

        #endregion

        #region ini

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

        private static int GetInt(Dictionary<string, Dictionary<string, string>> ini, string section, string key, int def)
        {
            string v = Get(ini, section, key);
            return v != null && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : def;
        }

        #endregion
    }
}
