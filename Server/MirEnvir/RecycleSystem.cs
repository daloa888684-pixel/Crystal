using System.Text;
using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    /// <summary>
    /// 一键回收：玩家按品质、类型、等级勾选，一键把背包里符合条件的装备换成金币 / 元宝 / 经验。
    /// 服务端配置：Configs\RecycleSystem.ini（总开关、可回收类型、各品质默认回收价）
    ///            Configs\RecycleList.txt（单个物品的回收价，或者写 不回收）
    /// 玩家选项：Envir\RecyclePlayers\{角色编号}.ini
    /// 回收日志：Logs\Recycle\yyyy-MM-dd.log
    /// </summary>
    public static partial class RecycleSystem
    {
        private static Envir Envir => Envir.Main;
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        public class Reward
        {
            public int GoldRate;   //按物品价格的百分比给金币
            public uint Gold;      //固定金币
            public uint Credit;    //元宝
            public uint Exp;       //经验
        }

        //---- 服务端配置 ----
        public static bool Enabled = true;
        public static bool AutoAllowed = true;
        public static bool AllowAdded = true;         //是否允许回收极品（玩家还要自己勾选“回收极品”）
        public static bool SkipBound = true;          //绑定（灵魂绑定 / 不可出售）不回收
        public static bool SkipShopItem = true;       //商城买的物品不回收
        private static bool AllowStrengthened;
        private static bool AllowEquipped;
        private static bool AllowBagSlots;
        public static bool SkipSocketed = true;       //镶了宝石的不回收
        public static bool LogEnabled = true;
        public static int AutoDelay = 300;            //自动回收在拾取后多少毫秒执行（合并成一条提示）
        public static HashSet<ItemType> AllowedTypes = new HashSet<ItemType>();
        public static Reward[] GradeRewards = new Reward[RecycleOptions.GradeCount];
        public static Dictionary<string, Reward> ItemRewards = new Dictionary<string, Reward>(StringComparer.OrdinalIgnoreCase);
        public static HashSet<string> ItemBlocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static readonly ItemType[] DefaultTypes =
        {
            ItemType.Weapon, ItemType.Armour, ItemType.Helmet, ItemType.Necklace,
            ItemType.Bracelet, ItemType.Ring, ItemType.Belt, ItemType.Boots
        };

        //---- 玩家选项（按角色编号缓存）----
        private static readonly Dictionary<int, RecycleOptions> PlayerOptions = new Dictionary<int, RecycleOptions>();
        private static readonly Dictionary<int, long> AutoPending = new Dictionary<int, long>();
        private static readonly object LogLock = new object();

        private static string ConfigFile => Path.Combine(Settings.ConfigPath, "RecycleSystem.ini");
        private static string ListFile => Path.Combine(Settings.ConfigPath, "RecycleList.txt");
        private static string PlayerFolder => Path.Combine(Settings.EnvirPath, "RecyclePlayers");
        private static string LogFolder => Path.Combine(".", "Logs", "Recycle");

        #region 配置读取
        public static void LoadConfig()
        {
            if (!File.Exists(ConfigFile))
                WriteDefaultConfig();

            InIReader reader = new InIReader(ConfigFile);

            Enabled = reader.ReadBoolean("General", "Enabled", true);
            AutoAllowed = reader.ReadBoolean("General", "AutoAllowed", true);
            AllowAdded = reader.ReadBoolean("General", "AllowAdded", true);
            (AllowStrengthened, AllowEquipped, AllowBagSlots) = ReadProtectionOptions(reader);
            SkipBound = reader.ReadBoolean("General", "SkipBound", true);
            SkipShopItem = reader.ReadBoolean("General", "SkipShopItem", true);
            SkipSocketed = reader.ReadBoolean("General", "SkipSocketed", true);
            LogEnabled = reader.ReadBoolean("General", "Log", true);
            AutoDelay = Math.Max(0, Math.Min(5000, reader.ReadInt32("General", "AutoDelay", 300)));

            AllowedTypes.Clear();
            string types = reader.ReadString("General", "Types", string.Join(",", DefaultTypes));
            foreach (string part in types.Split(new[] { ',', '，', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (Enum.TryParse(part.Trim(), true, out ItemType type))
                    AllowedTypes.Add(type);
                else
                    MessageQueue.Enqueue($"RecycleSystem.ini: unknown ItemType '{part.Trim()}' in Types");
            }

            string[] gradeNames = Enum.GetNames(typeof(ItemGrade));
            for (int i = 0; i < GradeRewards.Length && i < gradeNames.Length; i++)
            {
                string section = "Grade_" + gradeNames[i];
                GradeRewards[i] = new Reward
                {
                    GoldRate = Math.Max(0, reader.ReadInt32(section, "GoldRate", 50)),
                    Gold = reader.ReadUInt32(section, "Gold", 0),
                    Credit = reader.ReadUInt32(section, "Credit", 0),
                    Exp = reader.ReadUInt32(section, "Exp", 0),
                };
            }

            LoadItemList();
            LoadEtPresets();

            MessageQueue.Enqueue($"一键回收：{(Enabled ? "开启" : "关闭")}，单独定价 {ItemRewards.Count} 件，禁止回收 {ItemBlocked.Count} 件。");
        }

        public static (bool Strengthened, bool Equipped, bool BagSlots) ReadProtectionOptions() =>
            ReadProtectionOptions(new InIReader(ConfigFile));

        private static (bool Strengthened, bool Equipped, bool BagSlots) ReadProtectionOptions(InIReader reader) =>
            (reader.ReadBoolean("General", "AllowStrengthened", false),
             reader.ReadBoolean("General", "AllowEquipped", false),
             reader.ReadBoolean("General", "AllowBagSlots", false));

        public static void SaveProtectionOptions(bool strengthened, bool equipped, bool bagSlots)
        {
            if (!File.Exists(ConfigFile))
                WriteDefaultConfig();

            var reader = new InIReader(ConfigFile);
            reader.Write("General", "AllowStrengthened", strengthened);
            reader.Write("General", "AllowEquipped", equipped);
            reader.Write("General", "AllowBagSlots", bagSlots);
        }

        private static void WriteDefaultConfig()
        {
            File.WriteAllLines(ConfigFile, new[]
            {
                "; 一键回收配置（改完重启服务端生效）",
                "; Enabled=总开关  AutoAllowed=是否允许玩家开自动回收",
                "; AllowAdded=是否允许回收极品（带附加属性/加星/多孔）装备，玩家还要在回收界面勾选“回收极品”",
                "; SkipBound=绑定物品（灵魂绑定、不可出售）不回收  SkipShopItem=商城物品不回收  SkipSocketed=镶了宝石的不回收",
                "; Types=可回收的物品类型，逗号分隔：Weapon,Armour,Helmet,Necklace,Bracelet,Ring,Belt,Boots",
                ";       需要回收其他类型可加 Stone,Amulet,Gem,Reins,Bells,Saddle,Ribbon,Mask 等（客户端“其他”勾选框）",
                "; AutoDelay=拾取后多少毫秒执行自动回收  Log=是否写回收日志 Logs\\Recycle",
                "; 各品质默认回收价：GoldRate=按物品价格的百分比给金币（出售给 NPC 是 50）  Gold=额外固定金币  Credit=元宝  Exp=经验",
                "; 品质：None=无品质 Common=普通 Rare=稀有 Legendary=传说 Mythical=神话 Heroic=英雄",
                "; 单个物品的回收价写在 RecycleList.txt，优先于这里的默认值。",
                "[General]",
                "Enabled=True",
                "AutoAllowed=True",
                "AllowAdded=True",
                "; 允许回收已强化装备、身上普通装备、专属格物品。后两项仅用于手动一键回收。",
                "AllowStrengthened=False",
                "AllowEquipped=False",
                "AllowBagSlots=False",
                "SkipBound=True",
                "SkipShopItem=True",
                "SkipSocketed=True",
                "Types=Weapon,Armour,Helmet,Necklace,Bracelet,Ring,Belt,Boots",
                "AutoDelay=300",
                "Log=True",
                "",
                "[Grade_None]", "GoldRate=50", "Gold=0", "Credit=0", "Exp=0", "",
                "[Grade_Common]", "GoldRate=50", "Gold=0", "Credit=0", "Exp=0", "",
                "[Grade_Rare]", "GoldRate=50", "Gold=0", "Credit=1", "Exp=0", "",
                "[Grade_Legendary]", "GoldRate=50", "Gold=0", "Credit=5", "Exp=0", "",
                "[Grade_Mythical]", "GoldRate=50", "Gold=0", "Credit=10", "Exp=0", "",
                "[Grade_Heroic]", "GoldRate=50", "Gold=0", "Credit=20", "Exp=0",
            });
        }

        private static void LoadItemList()
        {
            ItemRewards.Clear();
            ItemBlocked.Clear();

            if (!File.Exists(ListFile))
            {
                File.WriteAllLines(ListFile, new[]
                {
                    "# 单个物品的回收价，优先于 RecycleSystem.ini 里的品质默认值。改完重启服务端生效。",
                    "# 格式：物品名=金币,元宝,经验      （物品名写英文内部名或中文显示名都可以）",
                    "#       物品名=不回收             （这件物品永远不回收，也可以写 0 或 -1）",
                    "# 例子：",
                    "# 裁决之杖=20000,10,5000",
                    "# 屠龙=不回收",
                });
                return;
            }

            foreach (string raw in File.ReadAllLines(ListFile))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;

                int idx = line.LastIndexOf('=');
                if (idx <= 0) continue;

                string name = line.Substring(0, idx).Trim();
                string value = line.Substring(idx + 1).Trim();

                if (value == "不回收" || value == "0" || value == "-1" || value.Equals("no", StringComparison.OrdinalIgnoreCase))
                {
                    ItemBlocked.Add(name);
                    continue;
                }

                string[] parts = value.Split(new[] { ',', '，' });
                Reward reward = new Reward();
                if (parts.Length > 0) uint.TryParse(parts[0].Trim(), out reward.Gold);
                if (parts.Length > 1) uint.TryParse(parts[1].Trim(), out reward.Credit);
                if (parts.Length > 2) uint.TryParse(parts[2].Trim(), out reward.Exp);
                ItemRewards[name] = reward;
            }
        }
        #endregion

        #region 玩家选项
        public static RecycleOptions GetOptions(PlayerObject player)
        {
            int key = player.Info.Index;
            if (PlayerOptions.TryGetValue(key, out RecycleOptions options)) return options;

            options = new RecycleOptions();
            string file = Path.Combine(PlayerFolder, key + ".ini");
            if (File.Exists(file))
            {
                InIReader reader = new InIReader(file);
                options.GradeMask = reader.ReadByte("Recycle", "Grades", options.GradeMask, false);
                options.TypeMask = reader.ReadUInt16("Recycle", "Types", options.TypeMask, false);
                options.MinLevel = reader.ReadUInt16("Recycle", "MinLevel", options.MinLevel, false);
                options.MaxLevel = reader.ReadUInt16("Recycle", "MaxLevel", options.MaxLevel, false);
                options.IncludeAdded = reader.ReadBoolean("Recycle", "IncludeAdded", options.IncludeAdded, false);
                options.Auto = reader.ReadBoolean("Recycle", "Auto", options.Auto, false);
                ReadEtProfile(reader, key);
            }

            PlayerOptions[key] = options;
            return options;
        }

        private static bool SaveOptions(PlayerObject player, RecycleOptions options, EtProfile profile = null)
        {
            int key = player.Info.Index;
            profile ??= EtProfiles.GetValueOrDefault(key);
            string path = Path.Combine(PlayerFolder, key + ".ini");
            string pending = path + ".tmp";

            try
            {
                Directory.CreateDirectory(PlayerFolder);
                var lines = new List<string>
                {
                    "; " + player.Name,
                    "[Recycle]",
                    "Grades=" + options.GradeMask,
                    "Types=" + options.TypeMask,
                    "MinLevel=" + options.MinLevel,
                    "MaxLevel=" + options.MaxLevel,
                    "IncludeAdded=" + options.IncludeAdded,
                    "Auto=" + options.Auto
                };
                if (profile != null)
                    lines.AddRange(["[EtRecycle]", "Allowed=" + profile.Allowed, "Presets=" + string.Join(",", profile.Presets)]);
                File.WriteAllLines(pending, lines);
                File.Move(pending, path, overwrite: true);

                PlayerOptions[key] = options;
                if (profile != null) EtProfiles[key] = profile;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageQueue.Enqueue(ex);
                try { File.Delete(pending); }
                catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { MessageQueue.Enqueue(cleanup); }
                return false;
            }
        }

        private static byte AllowedGradeMask()
        {
            return (byte)((1 << RecycleOptions.GradeCount) - 1);
        }

        private static ushort AllowedTypeMask()
        {
            ushort mask = 0;
            foreach (ItemType type in AllowedTypes)
                mask |= (ushort)(1 << (int)RecycleOptions.GetCategory(type));
            return mask;
        }

        public static void SendInfo(PlayerObject player, bool open)
        {
            RecycleOptions options = GetOptions(player).Clone();
            bool autoAllowed = CanAutoRecycle(player);
            options.Auto &= autoAllowed;
            player.Enqueue(new S.RecycleInfo
            {
                Open = open,
                Enabled = Enabled,
                AutoAllowed = autoAllowed,
                AllowedGradeMask = AllowedGradeMask(),
                AllowedTypeMask = AllowedTypeMask(),
                Options = options,
            });
        }
        #endregion

        #region 命令 / 封包入口
        //@回收：打开回收界面
        public static void OpenDialog(PlayerObject player)
        {
            if (!Enabled)
            {
                player.ReceiveChat(Text(ServerTextKeys.RecycleDisabled), ChatType.System);
                return;
            }
            SendInfo(player, true);
        }

        //@一键回收：按已保存的选项立即回收
        public static void RecycleNow(PlayerObject player)
        {
            RecycleInventory(player, GetOptions(player), null, false);
        }

        //@自动回收：切换自动回收
        public static void ToggleAuto(PlayerObject player)
        {
            RecycleOptions options = GetOptions(player).Clone();

            if (!options.Auto && !CanAutoRecycle(player))
            {
                player.ReceiveChat(Text(ServerTextKeys.AutoRecycleNotAllowed), ChatType.System);
                return;
            }

            options.Auto = !options.Auto;
            if (!SaveOptions(player, options)) return;
            player.ReceiveChat(Text(options.Auto ? ServerTextKeys.AutoRecycleOn : ServerTextKeys.AutoRecycleOff), ChatType.Hint);
            SendInfo(player, false);
        }

        //客户端回收界面：保存选项，Execute 时立即回收
        public static void HandlePacket(PlayerObject player, RecycleOptions options, bool execute)
        {
            if (options == null) return;

            if (!Enabled)
            {
                player.ReceiveChat(Text(ServerTextKeys.RecycleDisabled), ChatType.System);
                return;
            }

            RecycleOptions old = GetOptions(player);
            RecycleOptions clean = options.Clone();
            clean.GradeMask &= AllowedGradeMask();
            clean.TypeMask &= AllowedTypeMask();
            if (clean.MaxLevel != 0 && clean.MaxLevel < clean.MinLevel) clean.MaxLevel = clean.MinLevel;
            if (!AutoAllowed) clean.Auto = false;
            else if (!CanAutoRecycle(player)) clean.Auto = old.Auto;
            if (!AllowAdded) clean.IncludeAdded = false;

            if (!SaveOptions(player, clean)) return;

            if (clean.Auto != old.Auto)
                player.ReceiveChat(Text(clean.Auto ? ServerTextKeys.AutoRecycleOn : ServerTextKeys.AutoRecycleOff), ChatType.Hint);

            if (execute)
                RecycleInventory(player, clean, null, false);
            else if (clean.Auto == old.Auto)
                player.ReceiveChat(Text(ServerTextKeys.RecycleSettingsSaved), ChatType.Hint);

            SendInfo(player, false);
        }

        //拾取后调用：开了自动回收就排队，稍后一次性回收（避免每捡一件刷一条提示）
        public static void OnPickedUp(PlayerObject player, UserItem item)
        {
            if (!Enabled || !AutoAllowed || item?.Info == null) return;
            if (!AllowedTypes.Contains(item.Info.Type)) return;

            RecycleOptions options = GetOptions(player);
            if (!options.Auto || !CanAutoRecycle(player)) return;

            if (!AutoPending.ContainsKey(player.Info.Index))
                AutoPending[player.Info.Index] = Envir.Time + AutoDelay;
        }

        //玩家每帧调用
        public static void Process(PlayerObject player)
        {
            if (AutoPending.Count == 0) return;
            if (!AutoPending.TryGetValue(player.Info.Index, out long time) || Envir.Time < time) return;

            AutoPending.Remove(player.Info.Index);

            RecycleOptions options = GetOptions(player);
            if (!options.Auto || player.Dead || !CanAutoRecycle(player)) return;

            ApplyAutoPresets(player, options);
        }

        #endregion

        #region 回收
        public static bool CanRecycle(PlayerObject player, UserItem item, RecycleOptions options)
        {
            if (item?.Info == null) return false;
            if (ItemInstanceStore.Blocks(item, ServerPackets.InstanceItemRestrictions.Recycle)) return false;
            if (item.StrengthenLevel > 0 && !AllowStrengthened) return false;

            ItemInfo info = item.Info;

            if (!AllowedTypes.Contains(info.Type)) return false;
            if (!options.HasCategory(RecycleOptions.GetCategory(info.Type))) return false;
            if (!options.HasGrade(info.Grade)) return false;

            if (ItemBlocked.Contains(info.Name) || ItemBlocked.Contains(info.FriendlyName)) return false;

            //等级：只看“需要等级”的物品，需要攻击/魔法/道术的按 0 级算
            int level = info.RequiredType == RequiredType.Level ? info.RequiredAmount : 0;
            if (level < options.MinLevel) return false;
            if (options.MaxLevel > 0 && level > options.MaxLevel) return false;

            //极品：附加属性、多孔、武器加星
            bool added = IsAddedRewardItem(item);
            if (added && (!AllowAdded || !options.IncludeAdded)) return false;

            if (SkipBound && (item.SoulBoundId != -1 || info.Bind.HasFlag(BindMode.DontSell) || ItemInstanceStore.HasMailRule(item, EtMailRule.Sell))) return false;
            if (item.RentalInformation != null) return false;
            if (item.SealedInfo != null) return false;
            if (item.WeddingRing != -1) return false;
            if (SkipShopItem && item.IsShopItem) return false;
            if (SkipSocketed && item.Slots.Any(x => x != null)) return false;

            return true;
        }

        public static Reward GetReward(UserItem item, out uint gold)
        {
            ItemInfo info = item.Info;

            if (!ItemRewards.TryGetValue(info.Name, out Reward reward) && !ItemRewards.TryGetValue(info.FriendlyName, out reward))
            {
                int grade = (int)info.Grade;
                reward = grade >= 0 && grade < GradeRewards.Length && GradeRewards[grade] != null ? GradeRewards[grade] : new Reward { GoldRate = 50 };
            }

            ulong total = reward.Gold + (ulong)item.Price() * (ulong)reward.GoldRate / 100UL;
            gold = (uint)Math.Min(total, uint.MaxValue);
            return reward;
        }

        private static IEnumerable<(UserItem[] Items, int Slot)> RecycleSlots(PlayerObject player, bool auto)
        {
            UserItem[] inventory = player.Info.Inventory;
            for (int slot = 0; slot < inventory.Length; slot++)
                yield return (inventory, slot);

            if (auto || (!AllowEquipped && !AllowBagSlots)) yield break;

            UserItem[] equipment = player.Info.Equipment;
            for (int slot = 0; slot < equipment.Length; slot++)
            {
                bool allowed = BagSlotTable.IsBagIndex(slot) ? AllowBagSlots : AllowEquipped;
                if (allowed) yield return (equipment, slot);
            }
        }

        public static void RecycleInventory(PlayerObject player, RecycleOptions options, ulong? onlyUniqueId, bool auto) =>
            RecycleInventory(player, options, onlyUniqueId, auto, null);

        private static void RecycleInventory(PlayerObject player, RecycleOptions options, ulong? onlyUniqueId,
            bool auto, HashSet<string> presetItems)
        {
            if (!Enabled)
            {
                if (!auto) player.ReceiveChat(Text(ServerTextKeys.RecycleDisabled), ChatType.System);
                return;
            }

            if (player.Dead) return;

            int count = 0;
            ulong gold = 0, credit = 0, exp = 0;
            bool goldFull = false;
            List<string> log = LogEnabled ? new List<string>() : null;

            bool equipmentChanged = false;
            foreach (var (items, slot) in RecycleSlots(player, auto))
            {
                UserItem item = items[slot];
                if (item?.Info == null) continue;
                if (onlyUniqueId.HasValue && item.UniqueID != onlyUniqueId.Value) continue;
                if (presetItems != null && !presetItems.Contains(item.Info.Name) && !presetItems.Contains(item.Info.FriendlyName)) continue;
                if (!CanRecycle(player, item, options)) continue;

                Reward reward = GetReward(item, out uint itemGold);
                ulong itemCount = Math.Max((ushort)1, item.Count);
                ulong addGold = itemGold * itemCount;
                ulong addCredit = reward.Credit * itemCount;
                ulong addExp = reward.Exp * itemCount;

                if ((ulong)player.Account.Gold + gold + addGold > uint.MaxValue ||
                    (ulong)player.Account.Credit + credit + addCredit > uint.MaxValue)
                {
                    goldFull = true;
                    continue;
                }

                items[slot] = null;
                equipmentChanged |= items == player.Info.Equipment;
                player.Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
                player.Report?.ItemChanged(item, item.Count, 1, auto ? "AutoRecycle" : "Recycle");

                gold += addGold;
                credit += addCredit;
                exp += addExp;
                count++;

                log?.Add($"{item.Info.Name}({item.Info.FriendlyName}) x{item.Count} uid={item.UniqueID} 金币={addGold} 元宝={addCredit} 经验={addExp}");
            }

            if (count == 0)
            {
                if (!auto)
                    player.ReceiveChat(Text(goldFull ? ServerTextKeys.RecycleGoldFull : ServerTextKeys.RecycleNothing), ChatType.System);
                return;
            }

            if (equipmentChanged) player.RefreshStats();
            player.RefreshBagWeight();

            if (gold > 0) { player.GainGold((uint)gold); player.Report?.GoldChanged((uint)gold, false, "Recycle"); }
            if (credit > 0) { player.GainCredit((uint)credit); player.Report?.CreditChanged((uint)credit, false, "Recycle"); }
            if (exp > 0) player.GainExp((uint)Math.Min(exp, uint.MaxValue));

            List<string> parts = new List<string>();
            if (gold > 0) parts.Add(string.Format(Text(ServerTextKeys.RecycleGold), gold));
            if (credit > 0) parts.Add(string.Format(Text(ServerTextKeys.RecycleCredit), credit));
            if (exp > 0) parts.Add(string.Format(Text(ServerTextKeys.RecycleExp), exp));
            if (parts.Count == 0) parts.Add("-");

            player.ReceiveChat(string.Format(Text(auto ? ServerTextKeys.AutoRecycleDone : ServerTextKeys.RecycleDone), count, string.Join("、", parts)), ChatType.Hint);
            if (goldFull) player.ReceiveChat(Text(ServerTextKeys.RecycleGoldFull), ChatType.System);

            if (log != null) WriteLog(player, auto, log, gold, credit, exp);
        }

        private static void WriteLog(PlayerObject player, bool auto, List<string> lines, ulong gold, ulong credit, ulong exp, int? scriptedCount = null)
        {
            try
            {
                lock (LogLock)
                {
                    Directory.CreateDirectory(LogFolder);
                    StringBuilder sb = new StringBuilder();
                    string head = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {player.Name}({player.Info.Index}) {(scriptedCount.HasValue ? "脚本回收" : auto ? "自动回收" : "一键回收")} {scriptedCount ?? lines.Count} 件 合计 金币={gold} 元宝={credit} 经验={exp}";
                    sb.AppendLine(head);
                    foreach (string line in lines) sb.AppendLine("    " + line);
                    File.AppendAllText(Path.Combine(LogFolder, DateTime.Now.ToString("yyyy-MM-dd") + ".log"), sb.ToString(), Encoding.UTF8);
                }
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue(ex);
            }
        }
        #endregion

        private static string Text(ServerTextKeys key)
        {
            return GameLanguage.ServerTextMap.GetLocalization(key);
        }
    }
}
