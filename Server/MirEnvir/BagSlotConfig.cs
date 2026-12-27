using System.Runtime.CompilerServices;
using System.Text;
using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    /// <summary>
    /// 背包侧边专属格（feature: claude/bag-side-slots）。
    /// 背包窗口旁边一排专属格，只能放配置里指定的物品，放进去像装备一样加属性（数据库属性、强化、附加属性都算，自动算进战斗力）。
    /// 认物品：每格一个「格子类型号」，物品数据库里类型选 专属物品（Exclusive）、Shape（外形）填同一个号就能放；
    ///         另外每格可以写物品名单，名单里的物品不看类型和 Shape 直接能放。
    /// 和普通装备不同：不算负重、不掉耐久、骑马也能放、不会被当成护身符/毒药消耗，死亡掉不掉逐格配置（默认不掉）。
    /// 配置：Configs\BagSlots.ini（不存在时自动生成一份带中文说明的默认配置）。GM 命令 @重载专属栏 不用重启就生效。
    /// </summary>
    public static class BagSlotConfig
    {
        private static MessageQueue MessageQueue => MessageQueue.Instance;
        private static Envir Envir => Envir.Main;

        public static string IniPath => Path.Combine(Settings.ConfigPath, "BagSlots.ini");

        //服务端专用（不发给客户端）：每格死亡掉不掉、配置里写的物品名单（还没换成物品编号的原文）
        private static bool[] _deathDrop = new bool[BagSlotTable.MaxSlots];
        private static List<string>[] _names = NewNameLists();
        //名单是按哪一份物品库换成编号的（物品库条数变了就重新换，GM 在编辑器里加了物品也能认）
        private static int _resolvedItemCount = -1;

        private static int _version = 1;
        private static readonly ConditionalWeakTable<PlayerObject, StrongBox<int>> SentVersion = new ConditionalWeakTable<PlayerObject, StrongBox<int>>();

        private static List<string>[] NewNameLists()
        {
            List<string>[] lists = new List<string>[BagSlotTable.MaxSlots];
            for (int i = 0; i < lists.Length; i++) lists[i] = new List<string>();
            return lists;
        }

        #region 配置

        public static void Load()
        {
            try
            {
                if (!Directory.Exists(Settings.ConfigPath)) Directory.CreateDirectory(Settings.ConfigPath);
                if (!File.Exists(IniPath)) File.WriteAllText(IniPath, DefaultIni(), new UTF8Encoding(false));

                var ini = ReadIni(IniPath);
                BagSlotTable table = new BagSlotTable();
                bool[] deathDrop = new bool[BagSlotTable.MaxSlots];
                List<string>[] names = NewNameLists();

                table.Enabled = GetBool(ini, "BagSlots", "Enabled", true);
                table.Title = Get(ini, "BagSlots", "Title") ?? table.Title;
                string side = (Get(ini, "BagSlots", "Side") ?? "右").Trim();
                table.RightSide = !(side == "左" || side.Equals("left", StringComparison.OrdinalIgnoreCase));
                if (byte.TryParse(Get(ini, "BagSlots", "Columns"), out byte cols)) table.Columns = (byte)Math.Max(1, Math.Min(4, (int)cols));
                else if (!string.IsNullOrWhiteSpace(Get(ini, "BagSlots", "Columns")))
                    ConfigReport.Bad(IniPath, "BagSlots", "Columns", "需要填 1 到 4 的整数", table.Columns);

                List<string> bad = new List<string>();
                int open = 0;

                for (int i = 0; i < BagSlotTable.MaxSlots; i++)
                {
                    string section = "Slot" + (i + 1);
                    BagSlot slot = table.Slots[i];

                    if (!ini.ContainsKey(section))
                    {
                        slot.Enabled = false;
                        continue;
                    }

                    slot.Name = Get(ini, section, "Name") ?? slot.Name;
                    slot.Enabled = GetBool(ini, section, "Enabled", true);
                    deathDrop[i] = GetBool(ini, section, "DeathDrop", false);

                    string shape = Get(ini, section, "Shape");
                    if (string.IsNullOrWhiteSpace(shape)) slot.Shape = -1;
                    else if (short.TryParse(shape.Trim(), out short s)) slot.Shape = s;
                    else { slot.Shape = -1; bad.Add(section + ":Shape=" + shape.Trim()); }

                    string types = Get(ini, section, "Types");
                    if (types == null) types = BagSlotTable.ExclusiveTypeName; //没写 Types = 只认 专属物品
                    foreach (string raw in SplitList(types))
                    {
                        if (BagSlotTable.TryParseType(raw, out ItemType type))
                        {
                            if (!slot.Types.Contains(type)) slot.Types.Add(type);
                        }
                        else
                            bad.Add(section + ":" + raw);
                    }

                    foreach (string raw in SplitList(Get(ini, section, "Items") ?? string.Empty))
                        if (!names[i].Contains(raw)) names[i].Add(raw);

                    slot.Bonus = ParseStats(Get(ini, section, "Bonus"), section, bad);

                    if (slot.Types.Count == 0 && names[i].Count == 0) slot.Enabled = false; //什么都不能放的格子等于关着
                    if (slot.Enabled) open++;
                }

                BagSlotTable.Current = table;
                _deathDrop = deathDrop;
                _names = names;
                _resolvedItemCount = -1;
                EnsureResolved();
                _version++;

                MessageQueue.Enqueue(string.Format("背包专属栏：{0}，开放 {1} 个专属格。", table.Enabled ? "已开启" : "已关闭", open));
                if (bad.Count > 0)
                    MessageQueue.Enqueue("背包专属栏：这些配置不认识，已忽略：" + string.Join("、", bad));
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("背包专属栏配置读取失败（Configs\\BagSlots.ini）：" + ex.Message);
            }
        }

        private static IEnumerable<string> SplitList(string text)
        {
            return (text ?? string.Empty).Split(new[] { ',', '，', '|', ';', '；' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim()).Where(x => x.Length > 0);
        }

        /// <summary>"攻击上限:5,生命:100" → Stats。属性名用中文名或 Stat 英文名都行（和新属性配置一样）。</summary>
        private static Stats ParseStats(string text, string section, List<string> bad)
        {
            Stats stats = new Stats();
            foreach (string part in SplitList(text))
            {
                string[] kv = part.Split(new[] { ':', '：', '=' }, 2);
                if (kv.Length != 2 || !NewStatInfo.TryParse(kv[0], out Stat stat) || !int.TryParse(kv[1].Trim(), out int value))
                {
                    bad.Add(section + ":Bonus " + part);
                    continue;
                }
                stats[stat] += value;
            }
            return stats;
        }

        /// <summary>
        /// 把配置里的物品名单换成物品编号（客户端按编号判断能不能放）。物品库条数变了就重新换。
        /// 启动时配置比数据库先读，所以第一次真正换是在开服后第一个玩家登录 / 第一次放物品时。
        /// </summary>
        public static void EnsureResolved()
        {
            if (Envir == null || Envir.ItemInfoList == null || Envir.ItemInfoList.Count == 0) return;
            if (_resolvedItemCount == Envir.ItemInfoList.Count) return;
            _resolvedItemCount = Envir.ItemInfoList.Count;

            List<string> missing = new List<string>();
            BagSlotTable table = BagSlotTable.Current;
            List<string>[] names = _names;

            for (int i = 0; i < table.Slots.Length && i < names.Length; i++)
            {
                BagSlot slot = table.Slots[i];
                slot.ItemIndexes.Clear();
                foreach (string name in names[i])
                {
                    bool found = false;
                    foreach (ItemInfo info in Envir.ItemInfoList)
                    {
                        if (!InfoNameMatches(info, name)) continue;
                        slot.ItemIndexes.Add(info.Index);
                        found = true;
                    }
                    if (!found) missing.Add("Slot" + (i + 1) + ":" + name);
                }
            }

            _version++; //在线玩家重新收一次（名单编号变了）
            if (missing.Count > 0)
                MessageQueue.Enqueue("背包专属栏：名单里这些物品在物品库里找不到：" + string.Join("、", missing));
        }

        private static bool InfoNameMatches(ItemInfo info, string name)
        {
            if (info == null || string.IsNullOrWhiteSpace(name)) return false;
            name = name.Trim();
            return string.Equals(info.Name, name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(info.Name.Replace(" ", ""), name.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)
                || string.Equals(info.FriendlyName, name, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>这个专属格（身上装备数组下标）死亡时会不会掉。不是专属格返回 true（交给原来的规则）。</summary>
        public static bool CanDeathDrop(int equipIndex)
        {
            if (!BagSlotTable.IsBagIndex(equipIndex)) return true;
            bool[] drop = _deathDrop;
            int i = equipIndex - BagSlotTable.BaseIndex;
            return i < drop.Length && drop[i];
        }

        /// <summary>服务端判断能不能放（先把名单换成编号）。</summary>
        public static bool CanPut(int equipIndex, ItemInfo info)
        {
            EnsureResolved();
            return BagSlotTable.Current.CanPut(equipIndex, info);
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
            if (string.IsNullOrWhiteSpace(v)) return def;
            v = v.Trim();
            if (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "是" || v == "开") return true;
            if (v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v == "否" || v == "关") return false;
            return string.IsNullOrWhiteSpace(v) ? def : ConfigReport.Bad(IniPath, section, key, ConfigReport.Switch, def);
        }

        #endregion

        #region 发给客户端

        /// <summary>每次 PlayerObject.Process 调一次：配置没发过或者重载过就发一次。</summary>
        public static void Process(PlayerObject player)
        {
            if (player == null || player.Node == null) return;

            EnsureResolved();

            StrongBox<int> box = SentVersion.GetOrCreateValue(player);
            if (box.Value == _version) return;
            box.Value = _version;

            player.Enqueue(new S.BagSlotInfo { Table = BagSlotTable.Current });
        }

        #endregion

        #region 脚本和命令

        /// <summary>脚本里写的专属格位置 → 身上装备数组下标，找不到 -1。认格子名字、专属1-专属12。</summary>
        public static int ParseSlot(string text)
        {
            return BagSlotTable.Current.FindSlot(text);
        }

        /// <summary>专属格里的物品，没有或位置不对返回 null。</summary>
        public static UserItem GetItem(PlayerObject player, string slotText)
        {
            if (player == null) return null;
            int slot = ParseSlot(slotText);
            if (slot < 0 || slot >= player.Info.Equipment.Length) return null;
            return player.Info.Equipment[slot];
        }

        /// <summary>专属格里一共放了几件。</summary>
        public static int CountUsed(PlayerObject player)
        {
            if (player == null) return 0;
            int count = 0;
            for (int i = BagSlotTable.BaseIndex; i < player.Info.Equipment.Length && i < BagSlotTable.TotalSlots; i++)
                if (player.Info.Equipment[i] != null) count++;
            return count;
        }

        /// <summary>
        /// 脚本直接往专属格里放一件新物品（GIVEBAGSLOT）：先进背包，再自动放进格子，客户端和手动放的一样刷新。
        /// 格子里原来有东西会换回背包。返回提示文字，成功返回 null。
        /// </summary>
        public static string Give(PlayerObject player, string slotText, string itemName)
        {
            if (player == null) return "没有玩家";
            ItemInfo info = Envir.GetItemInfo(itemName);
            if (info == null)
                info = Envir.ItemInfoList.FirstOrDefault(x => InfoNameMatches(x, itemName));
            if (info == null) return "物品库里没有 " + itemName;

            int slot;
            if (string.IsNullOrWhiteSpace(slotText) || slotText == "*" || slotText == "自动")
                slot = BagSlotTable.Current.FindSlotFor(info, player.Info.Equipment);
            else
                slot = ParseSlot(slotText);
            if (slot < 0 || slot >= player.Info.Equipment.Length) return "没有这个专属格：" + slotText;
            if (!CanPut(slot, info)) return info.FriendlyName + " 不能放进这个专属格（格子关着，或者类型/Shape/名单对不上）";

            UserItem item = Envir.CreateFreshItem(info);
            if (!player.CanGainItem(item)) return "背包满了";

            player.GainItem(item);
            player.EquipItem(MirGridType.Inventory, item.UniqueID, slot);

            return player.Info.Equipment[slot] == item ? null : "物品已进背包，但没能放进专属格（等级/职业/性别要求不够，或脚本拦了）";
        }

        /// <summary>脚本收走专属格里的物品（TAKEBAGSLOT），物品直接删除。格子是空的返回 false。</summary>
        public static bool Take(PlayerObject player, string slotText)
        {
            if (player == null) return false;
            int slot = ParseSlot(slotText);
            if (slot < 0 || slot >= player.Info.Equipment.Length) return false;
            UserItem item = player.Info.Equipment[slot];
            if (item == null) return false;

            player.Info.Equipment[slot] = null;
            player.Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
            player.RefreshStats();
            return true;
        }

        /// <summary>物品名对不对得上（内部名、中文名、带强化后缀的显示名都认）。</summary>
        public static bool NameMatches(UserItem item, string name)
        {
            if (item == null || item.Info == null || string.IsNullOrWhiteSpace(name)) return false;
            name = name.Trim();
            return InfoNameMatches(item.Info, name) || string.Equals(item.FriendlyName, name, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>脚本动作（ActionType.BagSlot）：param[0] = GIVE / TAKE，后面是位置和物品名。</summary>
        public static void Act(PlayerObject player, IList<string> param, string key)
        {
            if (player == null || param == null || param.Count < 2) return;
            switch (param[0])
            {
                case "GIVE":
                    {
                        string itemName = param.Count > 2 ? string.Join(" ", param.Skip(2)).Trim() : string.Empty;
                        string error = Give(player, param[1], itemName);
                        if (error != null)
                            MessageQueue.Enqueue(string.Format("背包专属格 GIVEBAGSLOT 没成功（{0}，脚本 {1}）：{2}", player.Name, key, error));
                    }
                    break;
                case "TAKE":
                    Take(player, param[1]);
                    break;
            }
        }

        /// <summary>
        /// 脚本里的取值：&lt;$BAGSLOT(位置)&gt; = 格子里物品的名字（空格子为空），&lt;$BAGSLOTCOUNT&gt; = 一共放了几件。
        /// </summary>
        public static string ReplaceTokens(PlayerObject player, string param)
        {
            if (player == null || string.IsNullOrEmpty(param) || param.IndexOf("<$BAGSLOT", StringComparison.OrdinalIgnoreCase) < 0) return param;

            param = System.Text.RegularExpressions.Regex.Replace(param, @"<\$BAGSLOTCOUNT>", m => CountUsed(player).ToString(), System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            param = System.Text.RegularExpressions.Regex.Replace(param, @"<\$BAGSLOT\(([^)]*)\)>", m =>
            {
                UserItem item = GetItem(player, m.Groups[1].Value);
                return item == null ? string.Empty : item.FriendlyName;
            }, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return param;
        }

        /// <summary>玩家 / GM 命令。处理了返回 true。</summary>
        public static bool ProcessCommand(PlayerObject player, string[] parts)
        {
            if (player == null || parts == null || parts.Length == 0) return false;

            switch (parts[0].ToUpper())
            {
                case "重载专属栏":
                case "RELOADBAGSLOTS":
                    if (!player.IsGM) return false;
                    Load();
                    player.ReceiveChat("背包专属栏配置已重载，在线玩家会自动收到新配置。", ChatType.System);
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
            sb.AppendLine("; 背包专属栏配置（Configs\\BagSlots.ini）");
            sb.AppendLine("; 背包窗口旁边一排专属格，只能放指定的物品，放进去像装备一样加属性。");
            sb.AppendLine("; 物品自己的属性（物品库里填的攻击、防御、生命……）、强化、附加属性都算，自动算进战斗力。");
            sb.AppendLine("; 专属格里的物品不算负重、不掉耐久、骑马也能放。");
            sb.AppendLine("; 改完在游戏里用 GM 命令 @重载专属栏 生效，不用重启。");
            sb.AppendLine("; 注释写在单独一行，用 ; 开头。");
            sb.AppendLine("; ==========================================================");
            sb.AppendLine();
            sb.AppendLine("[BagSlots]");
            sb.AppendLine("; 总开关。关掉后不能再往专属格放东西；已经放着的照样算属性，专属栏照样显示，方便玩家取下来。");
            sb.AppendLine("Enabled=true");
            sb.AppendLine("; 专属栏标题");
            sb.AppendLine("Title=专属栏");
            sb.AppendLine("; 专属栏贴在背包哪一边：右 / 左（屏幕放不下会自动换到另一边）");
            sb.AppendLine("Side=右");
            sb.AppendLine("; 每行几个格子（1-4）");
            sb.AppendLine("Columns=2");
            sb.AppendLine();
            sb.AppendLine("; ----------------------------------------------------------");
            sb.AppendLine("; 每个专属格一节：[Slot1] 到 [Slot12]，顺序就是专属栏上格子的顺序。没写的节 = 这个格子不开。");
            sb.AppendLine(";   Name       格子名字（专属栏上显示，脚本里也用这个名字找格子，也可以写 专属1-专属12）");
            sb.AppendLine(";   Enabled    true 开 / false 关。关掉的格子不能再放；已经放着的照算属性，能取下来。");
            sb.AppendLine(";   Shape      格子类型号。物品库里 Shape（外形）填这个号的物品才能放。不写 = 不看 Shape。");
            sb.AppendLine(";   Types      认 Shape 时只认这些物品类型，逗号分开。不写 = 只认 专属物品。");
            sb.AppendLine(";              专属物品 是这次新加的物品类型（物品库 Type 下拉框里叫 Exclusive），专门给专属格用，");
            sb.AppendLine(";              它的 Shape 没有别的用处，随便填号不会和别的功能冲突。");
            sb.AppendLine(";              也能写原有类型（例：Types=专属物品,镶嵌宝石），但原有类型的 Shape 有的有别的含义");
            sb.AppendLine(";              （比如药水、卷轴、护身符的 Shape 决定它是哪一种），一般不建议这样写，用 Items 名单更稳。");
            sb.AppendLine(";              类型也可以写英文名：Exclusive Gem Potion Scroll Quest ……");
            sb.AppendLine(";   Items      物品名单，逗号分开。名单里的物品不看类型和 Shape，直接能放。给个别特殊物品用。");
            sb.AppendLine(";              名字写物品库里的名字或中文显示名都行。名单为空、Types 也为空 = 这个格子什么都放不了（等于关着）。");
            sb.AppendLine(";   Bonus      格子里有物品时这个格子额外加的属性，例：Bonus=攻击上限:2,生命:50。不写 = 不额外加。");
            sb.AppendLine(";              属性名和新属性配置一样：攻击上限 防御上限 魔法上限 道术上限 生命 魔力 准确 敏捷 倍攻 切割 ……");
            sb.AppendLine(";   DeathDrop  死亡时这个格子的物品会不会按爆装规则掉落。true 会掉 / false 不掉（默认不掉）。");
            sb.AppendLine(";");
            sb.AppendLine("; 加一件专属物品的做法：物品库里新建物品，Type 选 Exclusive，Shape 填格子类型号（下面默认 1-6），");
            sb.AppendLine("; 属性照常填（和装备一样），再填好 Image 图标、Weight、等级/职业要求（要求照样生效）。");
            sb.AppendLine("; 物品的 Durability 建议填 0（专属格不掉耐久，填了也不会掉）。");
            sb.AppendLine("; ----------------------------------------------------------");
            sb.AppendLine();
            string[] names = { "灵符", "宝珠", "玉佩", "令牌", "卡片", "徽章" };
            for (int i = 0; i < names.Length; i++)
            {
                sb.AppendLine("[Slot" + (i + 1) + "]");
                sb.AppendLine("Name=" + names[i]);
                sb.AppendLine("Enabled=true");
                sb.AppendLine("Shape=" + (i + 1));
                sb.AppendLine("Types=专属物品");
                sb.AppendLine("Items=");
                sb.AppendLine("Bonus=");
                sb.AppendLine("DeathDrop=false");
                sb.AppendLine();
            }
            sb.AppendLine("; 下面几个格子默认关着，要用就把 Enabled 改成 true，Name / Shape / Items 按自己需要改。");
            for (int i = names.Length; i < BagSlotTable.MaxSlots; i++)
            {
                sb.AppendLine("[Slot" + (i + 1) + "]");
                sb.AppendLine("Name=专属" + (i + 1));
                sb.AppendLine("Enabled=false");
                sb.AppendLine("Shape=" + (i + 1));
                sb.AppendLine("Types=专属物品");
                sb.AppendLine("Items=");
                sb.AppendLine("Bonus=");
                sb.AppendLine("DeathDrop=false");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        #endregion
    }
}
