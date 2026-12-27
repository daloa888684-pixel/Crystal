using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Drawing;
using Server.MirObjects;

namespace Server.MirEnvir
{
    /// <summary>
    /// 红名 PK 规则（feature-pk-rules）。
    /// 配置：Configs\PKRules.ini（不存在时自动生成一份带中文说明的默认配置，默认值和改之前的引擎行为一样）。
    /// GM 命令：@重载PK / @RELOADPK 重载配置；@PK值 查看自己的 PK 值和状态（GM 可加角色名查别人）。
    /// 脚本：原有 CHECKPKPOINT / SETPKPOINT / REDUCEPKPOINT / INCREASEPKPOINT / &lt;$PKPOINT&gt; 照旧可用；
    ///       新增 CHECKPKSTATE 状态（RED/YELLOW/BROWN/WHITE 或 红名/黄名/灰名/白名）、&lt;$PKSTATE&gt;、PKTOJAIL。
    /// </summary>
    public static class PKRules
    {
        private static Envir Envir => Envir.Main;
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        public sealed record LevelPolicy(int MinimumLevel, bool ProtectNormal, int NormalLevel, int RedLevel,
            bool LimitRedGap, int RedGap, bool GainLevel, int GainLevels, bool LoseLevel, int LoseLevels,
            bool GainExperience, int GainExp, bool LoseExperience, int LoseExp)
        {
            public bool Protects => MinimumLevel > 0 || ProtectNormal && NormalLevel > 0 || RedLevel > 0 || LimitRedGap;
            public bool Settles => (GainLevel && GainLevels > 0) || (LoseLevel && LoseLevels > 0) ||
                (GainExperience && GainExp > 0) || (LoseExperience && LoseExp > 0);
            public bool Blocks(int attacker, int target, bool red)
            {
                if (attacker < MinimumLevel || target < MinimumLevel) return true;
                return red ? target <= RedLevel || LimitRedGap && attacker - target > RedGap
                    : ProtectNormal && target <= NormalLevel;
            }
        }

        public static LevelPolicy Levels { get; private set; } =
            new(0, false, 0, 0, false, 0, false, 0, false, 0, false, 0, false, 0);

        public static string IniPath => Path.Combine(Settings.ConfigPath, "PKRules.ini");

        #region 配置项（默认值 = 原来引擎写死的值）

        //[PK]
        public static int KillAddPoints = 100;       //杀一个白名/黄名玩家加多少 PK 值
        public static int YellowThreshold = 100;     //PK 值 >= 这个数显示黄名
        public static int RedThreshold = 200;        //PK 值 >= 这个数算红名
        public static int DecayIntervalSeconds = 0;  //多少秒减一次 PK 值；0 = 沿用 Setup.ini 的 [Game] PKDelay（默认 12）
        public static int DecayAmount = 1;           //每次减多少
        public static int JailDecayAmount = 0;       //在监狱地图里每次减多少；0 = 和 DecayAmount 一样
        public static int BrownSeconds = 60;         //主动打白名玩家后灰名（褐色名字）持续多少秒
        public static int WeaponCurseRate = 4;       //杀人后武器被诅咒（幸运 -1）的几率 1/N；0 = 不诅咒

        //[RedDeathDrop]
        public static int RedEquipDropRate = 10;           //红名死亡身上每件装备掉落几率 1/N；0 = 身上不掉
        public static bool RedEquipDropByPlayer = false;   //红名被玩家杀死时身上装备掉不掉（原来不掉，只有被怪杀才掉）
        public static int RedBagDropRate = 1;              //红名死亡背包每件物品掉落几率 1/N；1 = 全掉，0 = 不掉
        public static bool RedDropInSafeZone = true;       //红名在安全区死亡也按红名规则掉落

        //[DeathProtection]
        public static string DeathInsuranceItem = string.Empty;
        public static int DeathInsuranceLimit = 1;
        public static uint ExtraDeathGold;
        public static bool EnableDeathGold { get; private set; }
        public static bool ProtectBag { get; private set; }
        public static int MaxDropStacks { get; private set; }
        public static bool UseSlotDropRates { get; private set; }
        public static int RedSlotMultiplier { get; private set; } = 10;

        public static readonly (string Key, string Caption)[] SlotFields =
        [
            ("Armour","衣服"), ("Weapon","武器"), ("Medal","勋章"), ("Necklace","项链"),
            ("Helmet","头盔"), ("BraceletL","左手"), ("BraceletR","右手"), ("Hat","斗笠"),
            ("Stone","宝石"), ("RingL","左戒"), ("RingR","右戒"), ("Amulet","毒符"),
            ("Belt","腰带"), ("Boots","靴子"), ("Drum","军鼓"), ("Mount","马牌"),
            ("Shield","盾牌"), ("Torch","照明")
        ];
        private static Dictionary<string, int> _slotRates = new();

        public static int? SlotRate(int slot, ItemType type, bool red)
        {
            if (!UseSlotDropRates) return null;
            string key;
            if (slot >= 0 && slot < ExtraEquipTable.BaseSlots) key = ((EquipmentSlot)slot).ToString();
            else if (ExtraEquipTable.IsExtraIndex(slot))
            {
                if (ExtraEquipTable.Current.GetSlot(slot)?.Name == "军鼓") key = "Drum";
                else if (type is ItemType.Hat or ItemType.Shield or ItemType.Medal) key = type.ToString();
                else return null;
            }
            else return null;
            if (!_slotRates.TryGetValue(key, out int rate)) return null;
            if (ExtraEquipTable.IsExtraIndex(slot) && !ExtraEquipConfig.CanDeathDrop(slot)) return 0;
            return red ? Math.Min(100, rate * RedSlotMultiplier / 10) : rate;
        }

        //[Jail]
        public static string JailMap = string.Empty;  //空 = 沿用 Setup.ini 的 [PKTown]
        public static int JailX = -1, JailY = -1;
        public static bool ReviveToJail = true;       //红名回城复活/死亡下线再上线时去监狱
        public static bool JailOnTurnRed = false;     //变成红名的一瞬间直接送进监狱
        public static bool JailOnLogin = false;       //红名上线时直接送进监狱（不管死没死）

        //[Restrict]
        public static int RedSafeZone = 0;            //0 = 不限制；1 = 红名进安全区就送监狱（监狱地图里的安全区除外）
        public static bool RedCanTrade = true;        //红名能不能和别人交易
        public static bool RedCanEnterDungeon { get; private set; }
        public static bool RedCanUseNPC = true;       //红名能不能点 NPC
        public static bool RedNPCOnJailMap = true;    //上面关掉时，监狱地图里的 NPC 还能不能点（方便放赎罪 NPC）

        public static long BrownDuration => BrownSeconds * (long)Settings.Second;

        public static long DecayIntervalMs
        {
            get
            {
                int seconds = DecayIntervalSeconds > 0 ? DecayIntervalSeconds : Settings.PKDelay;
                return Math.Max(1, seconds) * (long)Settings.Second;
            }
        }

        public static string JailMapName => string.IsNullOrWhiteSpace(JailMap) ? Settings.PKTownMapName : JailMap;
        public static int JailPosX => JailX >= 0 ? JailX : Settings.PKTownPositionX;
        public static int JailPosY => JailY >= 0 ? JailY : Settings.PKTownPositionY;

        #endregion

        #region 判断

        public static bool IsRed(int points) => points >= RedThreshold;

        /// <summary>原引擎红名掉落用的是「大于」红名线，不是「大于等于」，这里保持一样。</summary>
        public static bool IsRedForDrop(int points) => points > RedThreshold;

        public static bool IsYellow(int points) => points >= YellowThreshold && points < RedThreshold;

        /// <summary>RED / YELLOW / BROWN / WHITE。灰名（褐色）优先于黄名、白名，红名优先于灰名，和名字颜色的规则一样。</summary>
        public static string StateOf(PlayerObject player)
        {
            if (IsRed(player.PKPoints)) return "RED";
            if (Envir.Time < player.BrownTime) return "BROWN";
            if (IsYellow(player.PKPoints)) return "YELLOW";
            return "WHITE";
        }

        public static string StateName(string state)
        {
            switch (state)
            {
                case "RED": return "红名";
                case "BROWN": return "灰名";
                case "YELLOW": return "黄名";
                default: return "白名";
            }
        }

        public static string NormalizeState(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            switch (text.Trim().ToUpperInvariant())
            {
                case "RED": case "红名": case "红": return "RED";
                case "BROWN": case "GREY": case "GRAY": case "灰名": case "灰": case "褐名": return "BROWN";
                case "YELLOW": case "黄名": case "黄": return "YELLOW";
                case "WHITE": case "白名": case "白": return "WHITE";
            }
            return string.Empty;
        }

        public static bool OnJailMap(MapObject ob)
        {
            return ob?.CurrentMap?.Info != null &&
                   string.Equals(ob.CurrentMap.Info.FileName, JailMapName, StringComparison.CurrentCultureIgnoreCase);
        }

        public static int DecayAmountFor(MapObject ob)
        {
            if (JailDecayAmount > 0 && ob.Race == ObjectType.Player && OnJailMap(ob)) return JailDecayAmount;
            return Math.Max(0, DecayAmount);
        }

        /// <summary>找监狱地图和坐标。找不到返回 false。</summary>
        public static bool GetJail(out Map map, out Point location)
        {
            map = Envir.GetMapByNameAndInstance(JailMapName, 1);
            location = new Point(JailPosX, JailPosY);
            return map != null && map.ValidPoint(location);
        }

        public static bool SendToJail(PlayerObject player, string reason = null)
        {
            if (player == null || player.Dead || player.Node == null) return false;
            if (!GetJail(out Map map, out Point location))
            {
                MessageQueue.Enqueue(string.Format("红名PK规则：监狱地图 {0} ({1},{2}) 不存在或坐标不能走，没把 {3} 送进监狱。", JailMapName, JailPosX, JailPosY, player.Name));
                return false;
            }

            if (!player.Teleport(map, location)) return false;
            if (!string.IsNullOrEmpty(reason)) player.ReceiveChat(reason, ChatType.System);
            return true;
        }

        public static bool CanTrade(PlayerObject player, PlayerObject partner)
        {
            if (RedCanTrade) return true;
            if (player.IsGM) return true;

            if (IsRed(player.PKPoints))
            {
                player.ReceiveChat("红名不能交易。", ChatType.System);
                return false;
            }
            if (partner != null && IsRed(partner.PKPoints))
            {
                player.ReceiveChat(string.Format("{0} 是红名，不能和他交易。", partner.Name), ChatType.System);
                return false;
            }
            return true;
        }

        public static bool CanEnterDungeon(PlayerObject player) => RedCanEnterDungeon || !IsRed(player.PKPoints);

        public static bool CanUseNPC(PlayerObject player, NPCObject npc)
        {
            if (RedCanUseNPC || player.IsGM || !IsRed(player.PKPoints)) return true;
            if (RedNPCOnJailMap && OnJailMap(npc)) return true;

            player.ReceiveChat("你是红名，NPC 不和你说话。", ChatType.System);
            return false;
        }

        #endregion

        #region 每秒检查（安全区 / 变红名送监狱）

        private class PlayerState
        {
            public bool WasRed;
            public bool Initialised;
            public long NextCheck;
        }

        private static readonly ConditionalWeakTable<PlayerObject, PlayerState> States = new ConditionalWeakTable<PlayerObject, PlayerState>();

        public static void Process(PlayerObject player)
        {
            if (player == null || player.Node == null) return;

            PlayerState state = States.GetOrCreateValue(player);
            if (Envir.Time < state.NextCheck) return;
            state.NextCheck = Envir.Time + 1000;

            bool red = IsRed(player.PKPoints);
            bool turnedRed = state.Initialised && red && !state.WasRed;
            state.WasRed = red;
            state.Initialised = true;

            if (!red || player.Dead || player.IsGM) return;

            if (turnedRed && JailOnTurnRed && !OnJailMap(player))
            {
                SendToJail(player, "你杀人太多变成了红名，被关进了监狱。");
                return;
            }

            if (RedSafeZone == 1 && player.InSafeZone && !OnJailMap(player))
                SendToJail(player, "红名不能进安全区，你被送进了监狱。");
        }

        /// <summary>上线时调用（PlayerObject 构造里，地图位置定好之后）。</summary>
        public static void OnLoginLocation(PlayerObject player, ref int mapIndex, ref Point location)
        {
            if (!JailOnLogin || player.IsGM || !IsRed(player.PKPoints)) return;
            if (!GetJail(out Map map, out Point jail)) return;

            mapIndex = map.Info.Index;
            location = jail;
        }

        #endregion

        #region 命令

        public static bool ProcessCommand(PlayerObject player, string[] parts)
        {
            switch (parts[0].ToUpper())
            {
                case "重载PK":
                case "RELOADPK":
                    if (!player.IsGM) return false;
                    Load();
                    player.ReceiveChat(string.Format("PK 规则已重载：杀一人 +{0}，黄名 {1}，红名 {2}，每 {3} 秒减 {4}，监狱 {5}({6},{7})。",
                        KillAddPoints, YellowThreshold, RedThreshold, DecayIntervalMs / Settings.Second, DecayAmount, JailMapName, JailPosX, JailPosY), ChatType.System);
                    return true;

                case "PK值":
                case "PKINFO":
                    {
                        PlayerObject target = player;
                        if (parts.Length > 1 && player.IsGM)
                        {
                            target = Envir.GetPlayer(parts[1]);
                            if (target == null)
                            {
                                player.ReceiveChat("找不到这个在线玩家。", ChatType.System);
                                return true;
                            }
                        }
                        player.ReceiveChat(string.Format("{0} 的 PK 值：{1}（{2}）。黄名线 {3}，红名线 {4}。",
                            target.Name, target.PKPoints, StateName(StateOf(target)), YellowThreshold, RedThreshold), ChatType.System);
                        return true;
                    }
            }

            return false;
        }

        #endregion

        #region 读配置

        public static void Load()
        {
            try
            {
                if (!Directory.Exists(Settings.ConfigPath)) Directory.CreateDirectory(Settings.ConfigPath);
                if (!File.Exists(IniPath)) File.WriteAllText(IniPath, DefaultIni(), new UTF8Encoding(false));

                var ini = ReadIni(IniPath);

                Levels = new LevelPolicy(
                    GetInt(ini, "LevelProtection", "MinimumLevel", 0, 0, 500),
                    GetBool(ini, "LevelProtection", "ProtectNormal", false),
                    GetInt(ini, "LevelProtection", "NormalLevel", 0, 0, 500),
                    GetInt(ini, "LevelProtection", "RedLevel", 0, 0, 500),
                    GetBool(ini, "LevelProtection", "LimitRedGap", false),
                    GetInt(ini, "LevelProtection", "RedGap", 0, 0, 500),
                    GetBool(ini, "LevelChange", "GainLevel", false),
                    GetInt(ini, "LevelChange", "GainLevels", 0, 0, 500),
                    GetBool(ini, "LevelChange", "LoseLevel", false),
                    GetInt(ini, "LevelChange", "LoseLevels", 0, 0, 500),
                    GetBool(ini, "LevelChange", "GainExperience", false),
                    GetInt(ini, "LevelChange", "GainExp", 0, 0, int.MaxValue),
                    GetBool(ini, "LevelChange", "LoseExperience", false),
                    GetInt(ini, "LevelChange", "LoseExp", 0, 0, int.MaxValue));
                KillAddPoints = GetInt(ini, "PK", "KillAddPoints", 100, 0, 1000000);
                YellowThreshold = GetInt(ini, "PK", "YellowThreshold", 100, 0, int.MaxValue);
                RedThreshold = GetInt(ini, "PK", "RedThreshold", 200, 1, int.MaxValue);
                if (YellowThreshold > RedThreshold) YellowThreshold = RedThreshold;
                DecayIntervalSeconds = GetInt(ini, "PK", "DecayIntervalSeconds", 0, 0, 86400);
                DecayAmount = GetInt(ini, "PK", "DecayAmount", 1, 0, 1000000);
                JailDecayAmount = GetInt(ini, "PK", "JailDecayAmount", 0, 0, 1000000);
                BrownSeconds = GetInt(ini, "PK", "BrownSeconds", 60, 0, 86400);
                WeaponCurseRate = GetInt(ini, "PK", "WeaponCurseRate", 4, 0, 1000000);

                RedEquipDropRate = GetInt(ini, "RedDeathDrop", "EquipDropRate", 10, 0, 1000000);
                RedEquipDropByPlayer = GetBool(ini, "RedDeathDrop", "EquipDropWhenKilledByPlayer", false);
                RedBagDropRate = GetInt(ini, "RedDeathDrop", "BagDropRate", 1, 0, 1000000);
                RedDropInSafeZone = GetBool(ini, "RedDeathDrop", "DropInSafeZone", true);
                DeathInsuranceItem = Get(ini, "DeathProtection", "InsuranceItem") ?? string.Empty;
                DeathInsuranceLimit = GetInt(ini, "DeathProtection", "InsuranceLimit", 1, 0, 1);
                ExtraDeathGold = uint.TryParse(Get(ini, "DeathProtection", "ExtraGold"), NumberStyles.None,
                    CultureInfo.InvariantCulture, out uint extraGold) ? extraGold : 0;
                EnableDeathGold = GetBool(ini, "DeathProtection", "DropGold", ExtraDeathGold != 0);
                ProtectBag = GetBool(ini, "DeathProtection", "ProtectBag", false);
                MaxDropStacks = GetInt(ini, "DeathProtection", "MaxDropStacks", 0, 0, 1000);
                RedSlotMultiplier = GetInt(ini, "DeathSlots", "RedMultiplier", 10, 0, 1000);
                var slots = new Dictionary<string, int>();
                foreach (var field in SlotFields)
                {
                    string raw = Get(ini, "DeathSlots", field.Key);
                    if (!string.IsNullOrWhiteSpace(raw) && int.TryParse(raw.Trim(), NumberStyles.None,
                            CultureInfo.InvariantCulture, out int rate) && rate is >= 0 and <= 100)
                        slots[field.Key] = rate;
                }
                _slotRates = slots;
                UseSlotDropRates = GetBool(ini, "DeathSlots", "Enabled", false);

                JailMap = Get(ini, "Jail", "Map") ?? string.Empty;
                JailX = GetInt(ini, "Jail", "X", -1, -1, 100000);
                JailY = GetInt(ini, "Jail", "Y", -1, -1, 100000);
                ReviveToJail = GetBool(ini, "Jail", "ReviveToJail", true);
                JailOnTurnRed = GetBool(ini, "Jail", "JailOnTurnRed", false);
                JailOnLogin = GetBool(ini, "Jail", "JailOnLogin", false);

                RedSafeZone = GetInt(ini, "Restrict", "RedSafeZone", 0, 0, 1);
                RedCanTrade = GetBool(ini, "Restrict", "RedCanTrade", true);
                RedCanEnterDungeon = GetBool(ini, "Restrict", "RedCanEnterDungeon", false);
                RedCanUseNPC = GetBool(ini, "Restrict", "RedCanUseNPC", true);
                RedNPCOnJailMap = GetBool(ini, "Restrict", "RedNPCOnJailMap", true);

                MessageQueue.Enqueue(string.Format("红名PK规则：杀一人 +{0}，黄名 {1}，红名 {2}，每 {3} 秒减 {4}，监狱 {5}({6},{7})。",
                    KillAddPoints, YellowThreshold, RedThreshold, DecayIntervalMs / Settings.Second, DecayAmount, JailMapName, JailPosX, JailPosY));
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("红名PK规则配置读取失败（Configs\\PKRules.ini），继续用上次的值：" + ex.Message);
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
            return string.IsNullOrWhiteSpace(v) ? def : ConfigReport.Bad(IniPath, section, key, ConfigReport.Switch, def);
        }

        private static int GetInt(Dictionary<string, Dictionary<string, string>> ini, string section, string key, int def, int min, int max)
        {
            string v = Get(ini, section, key);
            if (string.IsNullOrWhiteSpace(v)) return def;
            if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result))
                return ConfigReport.Bad(IniPath, section, key, ConfigReport.Integer, def);
            return Math.Max(min, Math.Min(max, result));
        }

        private static string DefaultIni()
        {
            return
@"; ================================================================
; 雄哥引擎 红名 PK 规则（Configs\PKRules.ini）
; 改完在游戏里用 GM 命令 @重载PK 立即生效，不用重启。
; 下面的默认值和改之前的引擎行为完全一样。
; 开关：1/0、true/false、是/否 都可以。几率写 N 表示 1/N。
; ================================================================

; 以下两节为默认值待调，旧区默认沿用原 PK 规则。等级 0 至 500。
[LevelProtection]
Tuning=默认值待调
MinimumLevel=0
ProtectNormal=False
NormalLevel=0
RedLevel=0
LimitRedGap=False
RedGap=0

[LevelChange]
GainLevel=False
GainLevels=0
LoseLevel=False
LoseLevels=0
GainExperience=False
GainExp=0
LoseExperience=False
LoseExp=0

[PK]
; 杀一个白名/黄名玩家加多少 PK 值（杀红名、灰名、行会战、战斗地图里杀人不加）
KillAddPoints=100
; PK 值大于等于多少显示黄名
YellowThreshold=100
; PK 值大于等于多少算红名（名字变红、卫兵打你、死亡按红名掉落）
RedThreshold=200
; 多少秒减一次 PK 值，0 = 沿用 Setup.ini 里 [Game] 的 PKDelay（默认 12 秒）
; 只有在线时才减
DecayIntervalSeconds=0
; 每次减多少
DecayAmount=1
; 在监狱地图里每次减多少，0 = 和 DecayAmount 一样（想让坐牢减得快就调大）
JailDecayAmount=0
; 先动手打白名玩家后灰名（褐色名字）持续多少秒
BrownSeconds=60
; 杀人后武器被诅咒（幸运 -1）的几率，4 = 1/4，0 = 不诅咒
WeaponCurseRate=4

[RedDeathDrop]
; 红名（PK 值大于红名线）死亡时身上每件装备的掉落几率，10 = 1/10，0 = 身上不掉
; 叠加类物品（比如药、符）按原规则掉一部分
EquipDropRate=10
; 红名被玩家杀死时身上装备掉不掉。原引擎是 0：被玩家杀不掉身上，被怪杀才掉
EquipDropWhenKilledByPlayer=0
; 红名死亡时背包每件物品的掉落几率，1 = 全掉（原引擎），3 = 1/3，0 = 不掉
BagDropRate=1
; 红名在安全区里死亡也按上面掉落（原引擎是 1）。设 0 时红名在安全区死亡不掉
DropInSafeZone=1

[DeathProtection]
; 保险物品名，留空时停用。单次死亡最多保护一件身上装备。
InsuranceItem=
InsuranceLimit=1
; 额外掉在地上的金币数量，0 = 沿用旧规则。
ExtraGold=0

[Jail]
; 监狱（红名村）地图文件名和坐标，留空 = 沿用 Setup.ini 里的 [PKTown]（默认 3 号地图 848,677）
Map=
X=
Y=
; 红名回城复活、死亡后下线再上线，出生在监狱（原引擎是 1）
ReviveToJail=1
; 变成红名的一瞬间直接送进监狱
JailOnTurnRed=0
; 红名上线（不管死没死）直接出现在监狱
JailOnLogin=0

[Restrict]
; 红名进安全区：0 = 不限制（原引擎），1 = 送进监狱（监狱地图里的安全区不算）
RedSafeZone=0
; 红名能不能交易（自己红名或对方红名都算）
RedCanTrade=1
; 红名能不能点 NPC（GM 不受限）
RedCanUseNPC=1
; 0 禁止红名进入副本，1 允许；组队按每位角色判断。
RedCanEnterDungeon=0
; 上面设 0 时，监狱地图里的 NPC 还能不能点（方便放赎罪/洗红 NPC）
RedNPCOnJailMap=1
";
        }

        #endregion
    }
}
