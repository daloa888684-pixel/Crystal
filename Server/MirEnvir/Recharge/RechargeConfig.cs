namespace Server.MirEnvir.Recharge
{
    /// <summary>
    /// 通用充值接口配置，读取 Configs/Recharge.ini。缺的键会自动写入默认值。
    /// 默认关闭；密钥为空或太短时不会启动监听。
    /// </summary>
    public static class RechargeConfig
    {
        public const string PlaceholderSecret = "请改成你自己的长随机密钥";

        // [General]
        public static bool Enabled = false;
        public static string ListenPrefix = "http://127.0.0.1:5680/";
        public static string Path = "/recharge";
        public static string SecretKey = PlaceholderSecret;
        public static string AllowedIPs = "127.0.0.1";
        public static int TimestampWindowSeconds = 300;
        public static int ResponseTimeoutSeconds = 10;
        public static int SaveDelaySeconds = 10;

        // [Credit]
        public static uint Ratio = 100;              // 1 元 = 多少元宝
        public static decimal MinAmount = 1m;        // 元
        public static decimal MaxAmount = 50000m;    // 元
        public static bool NotifyPlayer = true;

        // [Bonus]
        public static int FirstBonusPercent = 0;
        public static uint FirstBonusFixed = 0;
        public static decimal FirstBonusMinAmount = 0m;
        public static string Tiers = string.Empty;   // 例：100:5,500:10,1000:15  （满多少元:加赠百分比）

        public static readonly List<KeyValuePair<decimal, int>> TierList = new List<KeyValuePair<decimal, int>>();
        public static readonly HashSet<string> AllowedIPSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static string FilePath => System.IO.Path.Combine(Settings.ConfigPath, "Recharge.ini");

        public static void Load()
        {
            InIReader reader = new InIReader(FilePath);

            Enabled = reader.ReadBoolean("General", "Enabled", Enabled);
            ListenPrefix = (reader.ReadString("General", "ListenPrefix", ListenPrefix) ?? ListenPrefix).Trim();
            if (!ListenPrefix.EndsWith("/")) ListenPrefix += "/";
            Path = (reader.ReadString("General", "Path", Path) ?? Path).Trim();
            if (!Path.StartsWith("/")) Path = "/" + Path;
            SecretKey = (reader.ReadString("General", "SecretKey", SecretKey) ?? string.Empty).Trim();
            AllowedIPs = reader.ReadString("General", "AllowedIPs", AllowedIPs) ?? string.Empty;
            TimestampWindowSeconds = Math.Max(0, reader.ReadInt32("General", "TimestampWindowSeconds", TimestampWindowSeconds));
            ResponseTimeoutSeconds = Math.Max(2, Math.Min(60, reader.ReadInt32("General", "ResponseTimeoutSeconds", ResponseTimeoutSeconds)));
            SaveDelaySeconds = Math.Max(1, Math.Min(600, reader.ReadInt32("General", "SaveDelaySeconds", SaveDelaySeconds)));

            Ratio = reader.ReadUInt32("Credit", "Ratio", Ratio);
            MinAmount = ReadDecimal(reader, "Credit", "MinAmount", MinAmount);
            MaxAmount = ReadDecimal(reader, "Credit", "MaxAmount", MaxAmount);
            NotifyPlayer = reader.ReadBoolean("Credit", "NotifyPlayer", NotifyPlayer);

            FirstBonusPercent = Math.Max(0, Math.Min(1000, reader.ReadInt32("Bonus", "FirstBonusPercent", FirstBonusPercent)));
            FirstBonusFixed = reader.ReadUInt32("Bonus", "FirstBonusFixed", FirstBonusFixed);
            FirstBonusMinAmount = ReadDecimal(reader, "Bonus", "FirstBonusMinAmount", FirstBonusMinAmount);
            Tiers = reader.ReadString("Bonus", "Tiers", Tiers) ?? string.Empty;

            TierList.Clear();
            foreach (string part in Tiers.Split(new[] { ',', '，', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] kv = part.Split(new[] { ':', '：' }, StringSplitOptions.RemoveEmptyEntries);
                if (kv.Length == 2 &&
                    decimal.TryParse(kv[0].Trim(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out decimal min) &&
                    int.TryParse(kv[1].Trim(), out int pct) && min >= 0 && pct >= 0 && pct <= 1000)
                    TierList.Add(new KeyValuePair<decimal, int>(min, pct));
                else
                    MessageQueue.Instance.Enqueue($"Recharge.ini: 无法识别的档位 '{part.Trim()}'（格式：满多少元:百分比，如 100:5）");
            }
            TierList.Sort((a, b) => a.Key.CompareTo(b.Key));

            AllowedIPSet.Clear();
            foreach (string ip in AllowedIPs.Split(new[] { ',', '，', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                AllowedIPSet.Add(ip.Trim());
        }

        /// <summary>密钥是否可用（非空、不是占位符、至少 16 个字符）。</summary>
        public static bool SecretUsable(out string reason)
        {
            if (string.IsNullOrEmpty(SecretKey) || SecretKey == PlaceholderSecret)
            {
                reason = "SecretKey 未设置";
                return false;
            }
            if (SecretKey.Length < 16)
            {
                reason = "SecretKey 太短（至少 16 个字符）";
                return false;
            }
            reason = null;
            return true;
        }

        private static decimal ReadDecimal(InIReader reader, string section, string key, decimal fallback)
        {
            string text = reader.ReadString(section, key, fallback.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return decimal.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out decimal value) && value >= 0
                ? value : fallback;
        }
    }
}
