using System.Runtime.CompilerServices;
using System.Text;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    /// <summary>
    /// 装备栏扩展（feature: claude/extra-equip）。
    /// 人物原有 14 个装备位后面再接最多 10 个扩展装备位（斗笠、面巾、盾牌、魂珠、血石、勋章……），
    /// 在人物面板点“扩展装备”按钮打开扩展页。穿上的装备和普通装备一样算属性、掉耐久、能强化（强化看 Strengthen.ini 的“其他”）。
    /// 配置：Configs\ExtraEquip.ini（不存在时自动生成一份带中文说明的默认配置）。
    /// GM 命令 @重载装备栏 不用重启就生效。
    /// </summary>
    public static class ExtraEquipConfig
    {
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        public static string IniPath => Path.Combine(Settings.ConfigPath, "ExtraEquip.ini");

        //服务端专用（不发给客户端）：每个扩展位死亡掉不掉
        private static bool[] _deathDrop = new bool[ExtraEquipTable.MaxSlots];

        private static int _version = 1;
        private sealed class SentState
        {
            public int Version;
            public S.ClientDisplayOptions Display;
            public GameFeature Disabled;
        }

        private static readonly ConditionalWeakTable<PlayerObject, SentState> Sent = new();

        #region 配置

        public static S.ItemTipOptions Tooltip { get; private set; }

        private static S.ItemTipOptions ReadTooltip(Dictionary<string, Dictionary<string, string>> ini)
        {
            bool Flag(string key, bool fallback) => GetBool(ini, "Tooltip", key, fallback);
            byte Number(string key, byte fallback, byte max = 255) =>
                string.IsNullOrWhiteSpace(Get(ini, "Tooltip", key)) ? fallback :
                byte.TryParse(Get(ini, "Tooltip", key), out byte n) && n <= max ? n :
                ConfigReport.Bad(IniPath, "Tooltip", key, $"需要填 0 到 {max} 的整数", fallback);
            if (!Flag("UseTooltip", false)) return null;
            return new S.ItemTipOptions(Number("Preset", 0, 2), Number("Layout", 0, 1), Number("Style", 0, 2),
                Number("Colour", 0), Number("Alpha", 204), Flag("Border", true), Flag("Separators", true),
                Flag("ShowAdded", true), Flag("FollowMouse", true), Flag("Progress", false),
                Flag("Requirements", true), Flag("Serial", false));
        }

        public static void Load()
        {
            try
            {
                if (!Directory.Exists(Settings.ConfigPath)) Directory.CreateDirectory(Settings.ConfigPath);
                if (!File.Exists(IniPath)) File.WriteAllText(IniPath, DefaultIni(), new UTF8Encoding(false));

                var ini = ReadSections(File.ReadLines(IniPath, Encoding.UTF8));
                ExtraEquipTable table = new ExtraEquipTable();
                bool[] deathDrop = new bool[ExtraEquipTable.MaxSlots];

                table.Enabled = GetBool(ini, "ExtraEquip", "Enabled", true);
                table.ButtonText = Get(ini, "ExtraEquip", "ButtonText") ?? table.ButtonText;
                table.Title = Get(ini, "ExtraEquip", "Title") ?? table.Title;

                List<string> bad = new List<string>();
                int open = 0;

                for (int i = 0; i < ExtraEquipTable.MaxSlots; i++)
                {
                    string section = "Slot" + (i + 1);
                    ExtraEquipSlot slot = table.Slots[i];

                    if (!ini.ContainsKey(section))
                    {
                        slot.Enabled = false;
                        continue;
                    }

                    slot.Name = Get(ini, section, "Name") ?? slot.Name;
                    slot.Enabled = GetBool(ini, section, "Enabled", true);
                    deathDrop[i] = GetBool(ini, section, "DeathDrop", false);

                    string types = Get(ini, section, "Types") ?? string.Empty;
                    foreach (string raw in types.Split(new[] { ',', '，', '|', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (ExtraEquipTable.TryParseType(raw, out ItemType type))
                        {
                            if (!slot.Types.Contains(type)) slot.Types.Add(type);
                        }
                        else
                            bad.Add(section + ":" + raw.Trim());
                    }

                    if (slot.Types.Count == 0) slot.Enabled = false;
                    if (slot.Enabled) open++;
                }

                Tooltip = ReadTooltip(ini);
                ExtraEquipTable.Current = table;
                _deathDrop = deathDrop;
                _version++;

                MessageQueue.Enqueue(string.Format("装备栏扩展：{0}，开放 {1} 个扩展位。", table.Enabled ? "已开启" : "已关闭", open));
                if (bad.Count > 0)
                    MessageQueue.Enqueue("装备栏扩展：这些物品类型不认识，已忽略：" + string.Join("、", bad));
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("装备栏扩展配置读取失败（Configs\\ExtraEquip.ini）：" + ex.Message);
            }
        }

        /// <summary>这个扩展位（身上装备数组下标）死亡时会不会掉。</summary>
        public static bool CanDeathDrop(int equipIndex)
        {
            if (!ExtraEquipTable.IsExtraIndex(equipIndex)) return true;
            bool[] drop = _deathDrop;
            int i = equipIndex - ExtraEquipTable.BaseSlots;
            return i < drop.Length && drop[i];
        }

        /// <summary>很简单的 ini：[节] 和 键=值，; # // 开头是注释，键不分大小写。</summary>
        public static Dictionary<string, Dictionary<string, string>> ReadSections(IEnumerable<string> lines)
        {
            var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> current = null;

            foreach (string raw in lines)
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

            SentState state = Sent.GetOrCreateValue(player);
            S.ClientDisplayOptions display = Settings.ClientDisplay;
            GameFeature disabled = Settings.DisabledFeatures;
            if (state.Version == _version && state.Display == display && state.Disabled == disabled) return;

            state.Version = _version;
            state.Display = display;
            state.Disabled = disabled;
            player.Enqueue(new S.ExtraEquipInfo
            {
                Table = ExtraEquipTable.Current, Display = display, Tooltip = Tooltip, Disabled = disabled
            });
        }

        #endregion

        #region 脚本和命令

        /// <summary>脚本里写的扩展位置 → 身上装备数组下标，找不到 -1。</summary>
        public static int ParseSlot(string text)
        {
            return ExtraEquipTable.Current.FindSlot(text);
        }

        /// <summary>扩展位置上穿的装备，没穿或位置不对返回 null。</summary>
        public static UserItem GetItem(PlayerObject player, string slotText)
        {
            if (player == null) return null;
            int slot = ParseSlot(slotText);
            if (slot < 0 || slot >= player.Info.Equipment.Length) return null;
            return player.Info.Equipment[slot];
        }

        /// <summary>扩展装备位上一共穿了几件。</summary>
        public static int CountWorn(PlayerObject player)
        {
            if (player == null) return 0;
            int count = 0;
            for (int i = ExtraEquipTable.BaseSlots; i < player.Info.Equipment.Length && i < ExtraEquipTable.TotalSlots; i++)
                if (player.Info.Equipment[i] != null) count++;
            return count;
        }

        /// <summary>物品名对不对得上：内部名、中文显示名都认，不分大小写。</summary>
        public static bool NameMatches(UserItem item, string name)
        {
            if (item == null || item.Info == null || string.IsNullOrWhiteSpace(name)) return false;
            name = name.Trim();
            return string.Equals(item.Info.Name, name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.Info.FriendlyName, name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.FriendlyName, name, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>玩家 / GM 命令。处理了返回 true。</summary>
        public static bool ProcessCommand(PlayerObject player, string[] parts)
        {
            if (player == null || parts == null || parts.Length == 0) return false;

            switch (parts[0].ToUpper())
            {
                case "重载装备栏":
                case "RELOADEXTRAEQUIP":
                    if (!player.IsGM) return false;
                    Load();
                    player.ReceiveChat("装备栏扩展配置已重载，在线玩家会自动收到新配置。", ChatType.System);
                    return true;
            }

            return false;
        }

        #endregion

        #region 默认配置

        public static string DefaultIni()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("; ==========================================================");
            sb.AppendLine("; 装备栏扩展配置（Configs\\ExtraEquip.ini）");
            sb.AppendLine("; 人物原有 14 个装备位后面，再加最多 10 个扩展装备位。人物面板点“扩展装备”按钮打开扩展页。");
            sb.AppendLine("; 改完在游戏里用 GM 命令 @重载装备栏 生效，不用重启。");
            sb.AppendLine("; 注释写在单独一行，用 ; 开头。");
            sb.AppendLine("; ==========================================================");
            sb.AppendLine();
            sb.AppendLine("; 装备信息显示（默认值待调）。总开关关闭沿用原版，预设 0 手动、1 盛大、2 GameOfMir。");
            sb.AppendLine("[Tooltip]");
            sb.AppendLine("Tuning=默认值待调");
            sb.AppendLine("UseTooltip=false");
            sb.AppendLine("Preset=0");
            sb.AppendLine("Layout=0");
            sb.AppendLine("Style=0");
            sb.AppendLine("Border=true");
            sb.AppendLine("Separators=true");
            sb.AppendLine("Colour=0");
            sb.AppendLine("Alpha=204");
            sb.AppendLine("ShowAdded=true");
            sb.AppendLine("FollowMouse=true");
            sb.AppendLine("Progress=false");
            sb.AppendLine("Requirements=true");
            sb.AppendLine("Serial=false");
            sb.AppendLine("");
            sb.AppendLine("[ExtraEquip]");
            sb.AppendLine("; 总开关。关掉后人物面板不显示扩展按钮，扩展位不能再穿东西；已经穿着的照样算属性，玩家也还能打开扩展页脱下来。");
            sb.AppendLine("Enabled=true");
            sb.AppendLine("; 人物面板上按钮的文字");
            sb.AppendLine("ButtonText=扩展装备");
            sb.AppendLine("; 扩展页的标题");
            sb.AppendLine("Title=扩展装备");
            sb.AppendLine();
            sb.AppendLine("; ----------------------------------------------------------");
            sb.AppendLine("; 每个扩展位一节：[Slot1] 到 [Slot10]，顺序就是扩展页上格子的顺序。没写的节 = 这个格子不开。");
            sb.AppendLine(";   Name       格子名字（扩展页上显示，脚本里也用这个名字找格子）");
            sb.AppendLine(";   Enabled    true 开 / false 关。关掉的格子不能再穿；已经穿着的照算属性，能脱下来。");
            sb.AppendLine(";   Types      允许放进来的物品类型，逗号分开。");
            sb.AppendLine(";              新类型：斗笠 面巾 盾牌 魂珠 血石 勋章 时装衣服 时装武器");
            sb.AppendLine(";              原有类型也能写：武器 衣服 头盔 项链 手镯 戒指 护身符 腰带 靴子 宝石 火把");
            sb.AppendLine(";              （例：Types=戒指 就是多一个戒指位）");
            sb.AppendLine(";   DeathDrop  死亡时这个格子的装备会不会按爆装规则掉落。true 会掉 / false 不掉（默认不掉）。");
            sb.AppendLine(";");
            sb.AppendLine("; 物品要放进扩展位，物品数据库里这件物品的类型（Type）要改成对应的新类型：");
            sb.AppendLine(";   斗笠=Hat  面巾=Veil  盾牌=Shield  魂珠=SoulOrb  血石=BloodStone  勋章=Medal  时装衣服=FashionArmour  时装武器=FashionWeapon");
            sb.AppendLine("; 属性照常在物品数据库里填，穿上就生效。");
            sb.AppendLine("; ----------------------------------------------------------");
            sb.AppendLine();
            string[][] slots =
            {
                new[] { "斗笠", "斗笠" },
                new[] { "面巾", "面巾" },
                new[] { "盾牌", "盾牌" },
                new[] { "魂珠", "魂珠" },
                new[] { "血石", "血石" },
                new[] { "勋章", "勋章" },
            };
            for (int i = 0; i < slots.Length; i++)
            {
                sb.AppendLine("[Slot" + (i + 1) + "]");
                sb.AppendLine("Name=" + slots[i][0]);
                sb.AppendLine("Enabled=true");
                sb.AppendLine("Types=" + slots[i][1]);
                sb.AppendLine("DeathDrop=false");
                sb.AppendLine();
            }
            sb.AppendLine("; 下面几个格子默认关着，要用就把 Enabled 改成 true，Name / Types 按自己需要改。");
            for (int i = slots.Length; i < ExtraEquipTable.MaxSlots; i++)
            {
                sb.AppendLine("[Slot" + (i + 1) + "]");
                sb.AppendLine("Name=扩展" + (i + 1));
                sb.AppendLine("Enabled=false");
                sb.AppendLine("Types=");
                sb.AppendLine("DeathDrop=false");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        #endregion
    }
}
