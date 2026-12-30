using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

namespace Server
{
    /// <summary>
    /// 内挂（自动打怪 / 自动喝药）服务端规则。配置文件 Configs/AutoPlay.ini。
    /// 内挂本身跑在客户端，服务端决定哪些地图允许挂机，登录和换地图时把规则发给客户端，
    /// 并由 AutoPlayGuard 在服务端校验（禁挂地图、挂机范围、禁药地图、行为检测）。
    /// </summary>
    public static class AutoPlayConfig
    {
        private static MessageQueue MessageQueue
        {
            get { return MessageQueue.Instance; }
        }

        public static bool Enabled = true;            //总开关：false = 全服禁止内挂
        public static bool AllowAttack = true;        //允许自动打怪
        public static bool AllowPotion = true;        //允许自动喝药 / 低血保护
        public static byte MaxRadius = 15;            //范围挂机最大半径（格）
        public static string DisabledMaps = string.Empty;      //禁止自动打怪的地图，逗号分隔（地图文件名或地图名）
        public static string NoPotionMaps = string.Empty;      //连自动喝药也禁止的地图，逗号分隔
        private static string[] potionPresets = [];
        private static string clientPotionPresets;
        public static S.AutoPlayPanelOptions Panel { get; private set; }
        public static string DisabledMessage = "本地图禁止挂机";

        //服务端校验 [Enforce]
        public static bool ServerCheck = true;        //服务端校验客户端报上来的挂机状态和自动喝药
        public static byte RadiusSlack = 3;           //超出最大半径多少格才算越界（给走位留余量）
        public static bool LogViolations = true;      //违规写服务端日志
        //行为检测（防改过的客户端不报状态），只在禁挂 / 禁药地图上看
        public static bool SuspectCheck = true;
        public static int SuspectMinutes = 30;        //禁挂地图上连续打怪多少分钟算可疑
        public static int SuspectGapSeconds = 60;     //中间停手超过多少秒算断开，重新计时
        public static int SuspectPotionCount = 8;     //禁药地图上连续多少次在几乎相同的血量喝药算可疑
        public static int SuspectPotionSpread = 3;    //这几次喝药时的血量百分比最多相差几
        public static int SuspectAction = 0;          //0 只记录日志；1 记录并拦截（禁药图拦喝药、禁挂图暂停对怪攻击）
        public static int SuspectBlockSeconds = 60;   //拦截持续多少秒

        private static readonly HashSet<string> DisabledMapSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> NoPotionMapSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void Load()
        {
            string path = Path.Combine(Settings.ConfigPath, "AutoPlay.ini");
            bool isNew = !File.Exists(path);

            if (isNew)
            {
                try
                {
                    File.WriteAllLines(path, new[]
                    {
                        "; 内挂（自动打怪、自动喝药）服务端设置，改完重启服务端生效。",
                        "; Enabled=false 全服禁止内挂；AllowAttack=false 只禁自动打怪；AllowPotion=false 只禁自动喝药和保护。",
                        "; MaxRadius 范围挂机最大半径（格），玩家在内挂窗口设的半径超过这个值会被限制。",
                        "; DisabledMaps 禁止自动打怪的地图，逗号分隔，写地图文件名（如 0,3）或地图名（如 比奇省）都可以。",
                        "; NoPotionMaps 连自动喝药也禁止的地图，格式同上。",
                        "; 说明：内挂在客户端运行。客户端会把挂机状态报给服务端，服务端按 [Enforce] 校验。",
                        "[General]",
                        "Enabled=True",
                        "AllowAttack=True",
                        "AllowPotion=True",
                        "MaxRadius=15",
                        "[Maps]",
                        "DisabledMaps=",
                        "NoPotionMaps=",
                        "DisabledMessage=本地图禁止挂机",
                        "[Potion]",
                        "PresetNames=",
                        "; 服务端校验：ServerCheck=True 时，客户端报上来的挂机状态在禁挂地图或超出 MaxRadius+RadiusSlack 格会被拒绝并强制停挂；",
                        "; 自动喝药 / 自动卷轴在禁药地图直接被服务端拦下。手动操作不受影响。",
                        "; 行为检测（SuspectCheck）防改过的客户端不报状态：禁挂地图连续打怪 SuspectMinutes 分钟、",
                        "; 或禁药地图连续 SuspectPotionCount 次在几乎相同血量（相差不超过 SuspectPotionSpread%）喝药，算可疑。",
                        "; SuspectAction=0 只写日志（默认，不会误伤手动玩家）；=1 写日志并拦截 SuspectBlockSeconds 秒。",
                        "[Enforce]",
                        "ServerCheck=True",
                        "RadiusSlack=3",
                        "LogViolations=True",
                        "SuspectCheck=True",
                        "SuspectMinutes=30",
                        "SuspectGapSeconds=60",
                        "SuspectPotionCount=8",
                        "SuspectPotionSpread=3",
                        "SuspectAction=0",
                        "SuspectBlockSeconds=60",
                        "; 客户端设置 · 内挂控制（默认值待调）。不改变服务端的冷却、禁挂或禁药判定。",
                        "[Panel]",
                        "Tuning=默认值待调",
                        "AllowWindow=False",
                        "LockSettings=False",
                        "ClassicStyle=0",
                        "MoveMs=0",
                        "AttackMs=0",
                        "MagicMs=0",
                        "TabName=False",
                        "TopGreen=False",
                        "NoShift=False",
                    }, System.Text.Encoding.UTF8);
                }
                catch (Exception ex)
                {
                    MessageQueue.Enqueue($"AutoPlay.ini: 无法创建默认配置 {ex.Message}");
                }
            }

            InIReader reader = new InIReader(path);

            Enabled = reader.ReadBoolean("General", "Enabled", Enabled);
            AllowAttack = reader.ReadBoolean("General", "AllowAttack", AllowAttack);
            AllowPotion = reader.ReadBoolean("General", "AllowPotion", AllowPotion);
            MaxRadius = (byte)Math.Max(0, Math.Min(Globals.DataRange * 2, reader.ReadInt32("General", "MaxRadius", MaxRadius)));
            DisabledMaps = reader.ReadString("Maps", "DisabledMaps", DisabledMaps) ?? string.Empty;
            NoPotionMaps = reader.ReadString("Maps", "NoPotionMaps", NoPotionMaps) ?? string.Empty;
            DisabledMessage = reader.ReadString("Maps", "DisabledMessage", DisabledMessage) ?? string.Empty;
            string presetText = reader.ReadString("Potion", "PresetNames", string.Empty, false);
            if (!AutoPotionSelection.IsValidList(presetText))
                MessageQueue.Enqueue("AutoPlay.ini 的预设药品名称格式无效，沿用原自动选药。");
            potionPresets = AutoPotionSelection.Presets(presetText);
            clientPotionPresets = null;
            bool Flag(string key) => reader.ReadBoolean("Panel", key, false, false);
            int Delay(string key) => S.AutoPlayPanelOptions.Interval(reader.ReadInt32("Panel", key, 0, false));
            Panel = new S.AutoPlayPanelOptions(Flag("AllowWindow"), Flag("LockSettings"),
                reader.ReadInt32("Panel", "ClassicStyle", 0, false) == 1, Delay("MoveMs"), Delay("AttackMs"),
                Delay("MagicMs"), Flag("TabName"), Flag("TopGreen"), Flag("NoShift"));

            ServerCheck = reader.ReadBoolean("Enforce", "ServerCheck", ServerCheck);
            RadiusSlack = (byte)Math.Max(0, Math.Min(10, reader.ReadInt32("Enforce", "RadiusSlack", RadiusSlack)));
            LogViolations = reader.ReadBoolean("Enforce", "LogViolations", LogViolations);
            SuspectCheck = reader.ReadBoolean("Enforce", "SuspectCheck", SuspectCheck);
            SuspectMinutes = Math.Max(1, Math.Min(1440, reader.ReadInt32("Enforce", "SuspectMinutes", SuspectMinutes)));
            SuspectGapSeconds = Math.Max(5, Math.Min(3600, reader.ReadInt32("Enforce", "SuspectGapSeconds", SuspectGapSeconds)));
            SuspectPotionCount = Math.Max(3, Math.Min(50, reader.ReadInt32("Enforce", "SuspectPotionCount", SuspectPotionCount)));
            SuspectPotionSpread = Math.Max(0, Math.Min(20, reader.ReadInt32("Enforce", "SuspectPotionSpread", SuspectPotionSpread)));
            SuspectAction = Math.Max(0, Math.Min(1, reader.ReadInt32("Enforce", "SuspectAction", SuspectAction)));
            SuspectBlockSeconds = Math.Max(5, Math.Min(3600, reader.ReadInt32("Enforce", "SuspectBlockSeconds", SuspectBlockSeconds)));

            Fill(DisabledMapSet, DisabledMaps);
            Fill(NoPotionMapSet, NoPotionMaps);
        }

        private static void Fill(HashSet<string> set, string value)
        {
            set.Clear();
            foreach (string part in value.Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string name = part.Trim();
                if (name.Length > 0) set.Add(name);
            }
        }

        private static bool MapIn(HashSet<string> set, Map map)
        {
            if (set.Count == 0 || map?.Info == null) return false;

            return set.Contains(map.Info.FileName ?? string.Empty) ||
                   set.Contains(map.Info.Title ?? string.Empty) ||
                   set.Contains(map.Info.GameTitle ?? string.Empty);
        }

        /// <summary>这张地图允许自动打怪。</summary>
        public static bool AttackAllowed(Map map)
        {
            return Enabled && AllowAttack && !MapIn(DisabledMapSet, map);
        }

        /// <summary>这张地图允许自动喝药 / 保护。</summary>
        public static bool PotionAllowed(Map map)
        {
            return Enabled && AllowPotion && !MapIn(NoPotionMapSet, map);
        }

        public static string AttackDeniedMessage
        {
            get
            {
                if (Settings.Closed(GameFeature.AutoPlay)) return GameFeatures.ClosedNotice;
                return Enabled && AllowAttack ? DisabledMessage : "服务器已关闭内挂";
            }
        }

        private static string PresetClientName(string name)
        {
            var info = Envir.Main.GetItemInfo(name) ?? Envir.Main.ItemInfoList.FirstOrDefault(item =>
                string.Equals(item.FriendlyName, name, StringComparison.OrdinalIgnoreCase));
            return info?.Type == ItemType.Potion
                ? ItemInfo.ClientNameResolver?.Invoke(info) ?? info.FriendlyName : name;
        }

        public static S.AutoPlayRules CreateRules(Map map)
        {
            bool open = !Settings.Closed(GameFeature.AutoPlay);
            bool attack = open && AttackAllowed(map);
            bool potion = open && PotionAllowed(map);

            string message = string.Empty;
            if (!attack) message = AttackDeniedMessage;

            return new S.AutoPlayRules
            {
                AllowAttack = attack,
                AllowPotion = potion,
                MaxRadius = MaxRadius,
                Message = message,
                Panel = Panel,
                PotionPresets = clientPotionPresets ??= string.Join(',', potionPresets.Select(PresetClientName))
            };
        }
    }
}
