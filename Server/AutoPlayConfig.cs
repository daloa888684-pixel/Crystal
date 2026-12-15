using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

namespace Server
{
    /// <summary>
    /// 内挂（自动打怪 / 自动喝药）服务端规则。配置文件 Configs/AutoPlay.ini。
    /// 内挂本身跑在客户端，服务端只决定哪些地图允许挂机，登录和换地图时把规则发给客户端。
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
        public static string DisabledMessage = "本地图禁止挂机";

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
                        "; 说明：内挂在客户端运行，这里的限制靠客户端遵守，改过的客户端可以绕开。",
                        "[General]",
                        "Enabled=True",
                        "AllowAttack=True",
                        "AllowPotion=True",
                        "MaxRadius=15",
                        "[Maps]",
                        "DisabledMaps=",
                        "NoPotionMaps=",
                        "DisabledMessage=本地图禁止挂机",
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

        public static S.AutoPlayRules CreateRules(Map map)
        {
            bool attack = Enabled && AllowAttack && !MapIn(DisabledMapSet, map);
            bool potion = Enabled && AllowPotion && !MapIn(NoPotionMapSet, map);

            string message = string.Empty;
            if (!attack) message = Enabled && AllowAttack ? DisabledMessage : "服务器已关闭内挂";

            return new S.AutoPlayRules
            {
                AllowAttack = attack,
                AllowPotion = potion,
                MaxRadius = MaxRadius,
                Message = message
            };
        }
    }
}
