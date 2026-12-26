using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    /// <summary>
    /// 人物属性脚本读写 + 自定义 BUFF（feature: claude/player-attr-buff）。
    ///
    /// 一、人物属性（永久，按“来源”分开记）
    ///   脚本用 ADDHUMSTAT / SETHUMSTAT 来源 属性 数值 给人物加属性，来源是自己起的名字（比如 修炼、丹药、VIP），
    ///   方便以后按来源整块清掉（CLEARHUMSTAT 来源）。各来源合计后加进人物面板，参与战斗力计算。
    ///
    /// 二、自定义 BUFF（配置在 Configs\CustomBuffs.ini）
    ///   名称、图标、说明、时长、叠加方式、最大层数、死亡是否消失、下线是否保留、离线是否计时、加哪些属性。
    ///   和原版 BUFF 分开管理，不占原版 BuffType，可以配任意多个。
    ///
    /// 数据存在服务端目录 Server.MirPlayerAttr.json（和账号库同一时机保存），不改数据库格式。
    /// 引擎只提供能力，玩法写在脚本里：BUFF 加上/结束时会跑 [@_BuffAdd] / [@_BuffEnd] 页面。
    /// </summary>
    public static class PlayerAttrSystem
    {
        private static Envir Envir => Envir.Main;
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        public static string ConfigFile => Path.Combine(Settings.ConfigPath, "CustomBuffs.ini");
        public static readonly string FilePath = Path.Combine(".", "Server.MirPlayerAttr.json");

        /// <summary>BUFF 剩余时间“永久”时脚本读到的秒数。</summary>
        public const long InfiniteSeconds = 999999999;

        #region 配置

        public static bool Enabled = true;
        public static bool TriggerAdd = true;
        public static bool TriggerEnd = true;
        public static int MaxSourceCount = 200;

        public enum StackMode : byte { Reset, AddTime, Layer, None }

        public sealed class BuffDef
        {
            public int Id;
            public string Name = string.Empty;
            public int Icon;
            public string Desc = string.Empty;
            public int Seconds;             //0 = 永久
            public StackMode Stack = StackMode.Reset;
            public int MaxLayer = 1;
            public bool RemoveOnDeath;
            public bool KeepOnLogout = true;
            public bool OfflineTick;
            public bool ShowIcon = true;
            public Stats Stats = new Stats(); //一层的属性
        }

        public static Dictionary<int, BuffDef> Defs = new Dictionary<int, BuffDef>();

        private static readonly (string Name, Stat Min, Stat Max)[] RangeNames =
        {
            ("防御", Stat.MinAC, Stat.MaxAC), ("魔御", Stat.MinMAC, Stat.MaxMAC),
            ("攻击", Stat.MinDC, Stat.MaxDC), ("魔法", Stat.MinMC, Stat.MaxMC), ("道术", Stat.MinSC, Stat.MaxSC),
            ("AC", Stat.MinAC, Stat.MaxAC), ("MAC", Stat.MinMAC, Stat.MaxMAC),
            ("DC", Stat.MinDC, Stat.MaxDC), ("MC", Stat.MinMC, Stat.MaxMC), ("SC", Stat.MinSC, Stat.MaxSC),
        };

        /// <summary>防御/魔御/攻击/魔法/道术 这几个能写 下限-上限 的属性。</summary>
        public static bool TryGetRange(string name, out Stat min, out Stat max)
        {
            var range = RangeNames.FirstOrDefault(x => string.Equals(x.Name, (name ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase));
            min = range.Min;
            max = range.Max;
            return range.Name != null;
        }

        /// <summary>"5-10" 这种范围写法（负数写 -5--1）。</summary>
        public static bool TryParseRangeValue(string text, out int min, out int max)
        {
            min = max = 0;
            Match m = RangeRegex.Match(text ?? string.Empty);
            if (!m.Success) return false;
            return int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out min)
                && int.TryParse(m.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out max);
        }

        private static readonly Regex RangeRegex = new Regex(@"^\s*(-?\d+)\s*-\s*(-?\d+)\s*$", RegexOptions.Compiled);

        public static void Load()
        {
            try
            {
                if (!File.Exists(ConfigFile)) WriteDefaultConfig();

                var sections = ReadIni(ConfigFile);
                var defs = new Dictionary<int, BuffDef>();

                if (sections.TryGetValue("设置", out var set))
                {
                    Enabled = ReadBool(set, "开启", true);
                    TriggerAdd = ReadBool(set, "BUFF增加触发", true);
                    TriggerEnd = ReadBool(set, "BUFF结束触发", true);
                    MaxSourceCount = Math.Max(1, ReadInt(set, "来源上限", 200));
                }

                foreach (var pair in sections)
                {
                    if (!int.TryParse(pair.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id)) continue;
                    if (id <= 0)
                    {
                        MessageQueue.Enqueue(string.Format("CustomBuffs.ini：BUFF 编号要大于 0：[{0}]", pair.Key));
                        continue;
                    }

                    var s = pair.Value;
                    var def = new BuffDef
                    {
                        Id = id,
                        Name = ReadStr(s, "名称", "BUFF" + id),
                        Icon = ReadInt(s, "图标", 0),
                        Desc = ReadStr(s, "说明", string.Empty).Replace("\\n", "\n"),
                        Seconds = Math.Max(0, ReadInt(s, "时长", 0)),
                        Stack = ParseStack(ReadStr(s, "叠加", "重置")),
                        MaxLayer = Math.Max(1, ReadInt(s, "最大层数", 1)),
                        RemoveOnDeath = ReadBool(s, "死亡消失", false),
                        KeepOnLogout = ReadBool(s, "下线保留", true),
                        OfflineTick = ReadBool(s, "离线计时", false),
                        ShowIcon = ReadBool(s, "显示图标", true),
                        Stats = ParseStats(ReadStr(s, "属性", string.Empty), "CustomBuffs.ini [" + pair.Key + "]"),
                    };
                    if (def.Stack != StackMode.Layer) def.MaxLayer = Math.Max(1, def.MaxLayer);
                    defs[id] = def;
                }

                Defs = defs;
                MessageQueue.Enqueue(string.Format("自定义 BUFF 配置已加载：{0} 个{1}", Defs.Count, Enabled ? string.Empty : "（总开关关着）"));
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("读取 CustomBuffs.ini 失败：" + ex.Message);
            }
        }

        private static StackMode ParseStack(string text)
        {
            switch ((text ?? string.Empty).Trim())
            {
                case "累加时间": case "加时间": case "1": return StackMode.AddTime;
                case "叠层": case "叠加层数": case "2": return StackMode.Layer;
                case "不叠加": case "不可叠加": case "3": return StackMode.None;
                default: return StackMode.Reset;
            }
        }

        public static string StackName(StackMode mode)
        {
            switch (mode)
            {
                case StackMode.AddTime: return "累加时间";
                case StackMode.Layer: return "叠层";
                case StackMode.None: return "不叠加";
                default: return "重置";
            }
        }

        /// <summary>"防御:5-10,生命:100,倍攻:5" → Stats。范围写法只认 防御/魔御/攻击/魔法/道术。</summary>
        public static Stats ParseStats(string text, string where)
        {
            var stats = new Stats();
            if (string.IsNullOrWhiteSpace(text)) return stats;

            foreach (string raw in text.Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string item = raw.Trim();
                if (item.Length == 0) continue;

                int sep = item.IndexOfAny(new[] { ':', '：', '=' });
                if (sep <= 0)
                {
                    MessageQueue.Enqueue(string.Format("{0}：属性写法不对（要写 名字:数值）：{1}", where, item));
                    continue;
                }

                string name = item.Substring(0, sep).Trim();
                string value = item.Substring(sep + 1).Trim();

                Match m = RangeRegex.Match(value);
                if (m.Success)
                {
                    var range = RangeNames.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
                    if (range.Name == null)
                    {
                        MessageQueue.Enqueue(string.Format("{0}：{1} 不能写范围，只有 防御/魔御/攻击/魔法/道术 能写 下限-上限：{2}", where, name, item));
                        continue;
                    }
                    if (!TryParseRangeValue(value, out int low, out int high))
                    {
                        MessageQueue.Enqueue($"{where}：属性范围超出整数限制：{item}");
                        continue;
                    }
                    stats[range.Min] = ClampStat((long)stats[range.Min] + low);
                    stats[range.Max] = ClampStat((long)stats[range.Max] + high);
                    continue;
                }

                if (!NewStatInfo.TryParse(name, out Stat stat))
                {
                    MessageQueue.Enqueue(string.Format("{0}：不认识的属性名 {1}", where, name));
                    continue;
                }
                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                {
                    MessageQueue.Enqueue(string.Format("{0}：属性数值不是整数：{1}", where, item));
                    continue;
                }
                stats[stat] = ClampStat((long)stats[stat] + v);
            }
            return stats;
        }

        private static Dictionary<string, Dictionary<string, string>> ReadIni(string path)
        {
            var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> current = null;

            foreach (string rawLine in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = rawLine.Trim();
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

                if (current == null) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                current[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return result;
        }

        private static string ReadStr(Dictionary<string, string> s, string key, string def) => s.TryGetValue(key, out string v) ? v : def;

        private static int ReadInt(Dictionary<string, string> s, string key, int def)
            => s.TryGetValue(key, out string v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int r) ? r : def;

        private static bool ReadBool(Dictionary<string, string> s, string key, bool def)
        {
            if (!s.TryGetValue(key, out string v)) return def;
            switch (v.Trim().ToLowerInvariant())
            {
                case "1": case "true": case "是": case "开": return true;
                case "0": case "false": case "否": case "关": return false;
                default: return def;
            }
        }

        private static void WriteDefaultConfig()
        {
            Directory.CreateDirectory(Settings.ConfigPath);
            File.WriteAllLines(ConfigFile, new[]
            {
                "; 自定义 BUFF 配置（雄哥引擎，claude/player-attr-buff）。改完在游戏里用 @重载BUFF 生效，不用重启。",
                "; 文件用 UTF-8 保存。分号开头是注释。",
                ";",
                "; [设置]",
                ";   开启=1                总开关，0 = 脚本命令不生效、属性不加",
                ";   BUFF增加触发=1        BUFF 加上时跑默认脚本里的 [@_BuffAdd] / [@_BuffAdd(名称)] / [@_BuffAdd(编号)]",
                ";   BUFF结束触发=1        BUFF 到期/被删/死亡消失时跑 [@_BuffEnd] / [@_BuffEnd(名称)] / [@_BuffEnd(编号)]（下线清掉的不触发）",
                ";   来源上限=200          每个角色最多多少个属性来源（ADDHUMSTAT 的来源名），防止脚本写错无限加",
                ";",
                "; [编号]  编号是正整数，脚本里用编号或名称都行",
                ";   名称=显示在 BUFF 栏的名字",
                ";   图标=BUFF 图标图号（BuffIcon 库；加 10000 用 Prguse2 库，加 20000 用 MagIcon 库），0 = 默认图标",
                ";   说明=鼠标放上去显示的说明，\\n 换行",
                ";   时长=秒数，0 = 永久（脚本加 BUFF 时也可以另给秒数）",
                ";   叠加=重置 / 累加时间 / 叠层 / 不叠加   （已经有这个 BUFF 时再加怎么处理）",
                ";       重置：时间重新算；累加时间：剩余时间加上新时长；叠层：层数加上去（时间重新算，属性按层数翻倍）；不叠加：已有就加不上",
                ";   最大层数=叠层时最多几层",
                ";   死亡消失=1 死了就没；0 死了还在",
                ";   下线保留=1 下线还在；0 下线就清掉",
                ";   离线计时=1 下线也照样走时间；0 下线时间暂停，上线接着算",
                ";   显示图标=1 在 BUFF 栏显示；0 不显示（属性照样加）",
                ";   属性=名字:数值，多个用逗号隔开。防御/魔御/攻击/魔法/道术 可以写 下限-上限，比如 攻击:5-10。",
                ";       其它属性名和 GETSTAT 一样：生命 魔力 准确 敏捷 攻速 幸运 暴击 吸血 经验 爆率 倍攻 切割 反伤 破防 对人增伤……",
                ";",
                "[设置]",
                "开启=1",
                "BUFF增加触发=1",
                "BUFF结束触发=1",
                "来源上限=200",
                "",
                "; 下面是示例，可以改也可以删",
                "[1]",
                "名称=内功护体",
                "图标=0",
                "说明=防御提升，生命上限提升",
                "时长=3600",
                "叠加=累加时间",
                "最大层数=1",
                "死亡消失=0",
                "下线保留=1",
                "离线计时=0",
                "显示图标=1",
                "属性=防御:5-10,生命:100",
                "",
                "[2]",
                "名称=狂暴之力",
                "图标=0",
                "说明=每层攻击+2-5、倍攻+5%，最多 5 层，死亡消失",
                "时长=600",
                "叠加=叠层",
                "最大层数=5",
                "死亡消失=1",
                "下线保留=1",
                "离线计时=0",
                "显示图标=1",
                "属性=攻击:2-5,倍攻:5",
                "",
                "[3]",
                "名称=双倍经验",
                "图标=0",
                "说明=打怪经验加 100%，下线也计时",
                "时长=7200",
                "叠加=累加时间",
                "最大层数=1",
                "死亡消失=0",
                "下线保留=1",
                "离线计时=1",
                "显示图标=1",
                "属性=经验:100",
            }, new UTF8Encoding(false));
        }

        #endregion

        #region 存档

        public sealed class BuffRec
        {
            public int Id { get; set; }
            public int Layers { get; set; } = 1;
            public bool Infinite { get; set; }
            public long ExpireUtcTicks { get; set; }   //没暂停时的到期时间（UTC）
            public bool Paused { get; set; }           //下线暂停中
            public long PausedMs { get; set; }         //暂停时剩余毫秒
            public Dictionary<string, int> Extra { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); //SETCUSTOMBUFFSTAT 单独改的属性（不乘层数）
        }

        public sealed class PlayerRec
        {
            public Dictionary<string, Dictionary<string, int>> Sources { get; set; } = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
            public List<BuffRec> Buffs { get; set; } = new List<BuffRec>();

            [System.Text.Json.Serialization.JsonIgnore]
            public bool IsEmpty => Sources.Count == 0 && Buffs.Count == 0;

            public void Normalize()
            {
                var src = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
                if (Sources != null)
                    foreach (var pair in Sources)
                        if (pair.Value != null) src[pair.Key] = new Dictionary<string, int>(pair.Value, StringComparer.OrdinalIgnoreCase);
                Sources = src;

                Buffs ??= new List<BuffRec>();
                Buffs.RemoveAll(x => x == null);
                foreach (BuffRec b in Buffs)
                {
                    b.Extra = new Dictionary<string, int>(b.Extra ?? new Dictionary<string, int>(), StringComparer.OrdinalIgnoreCase);
                    if (b.Layers < 1) b.Layers = 1;
                }
            }
        }

        public sealed class DataFile
        {
            public int Version { get; set; } = 1;
            public Dictionary<int, PlayerRec> Players { get; set; } = new Dictionary<int, PlayerRec>();
        }

        private static DataFile _data = new DataFile();
        private static readonly object Lock = new object();

        public static void LoadData()
        {
            lock (Lock)
            {
                try
                {
                    if (!File.Exists(FilePath))
                    {
                        _data = new DataFile();
                        return;
                    }

                    _data = JsonSerializer.Deserialize<DataFile>(File.ReadAllText(FilePath, Encoding.UTF8)) ?? new DataFile();
                    _data.Players ??= new Dictionary<int, PlayerRec>();
                    foreach (var rec in _data.Players.Values) rec?.Normalize();
                }
                catch (Exception ex)
                {
                    MessageQueue.Enqueue("读取 Server.MirPlayerAttr.json 失败（人物属性/自定义BUFF）：" + ex.Message);
                    try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
                    _data = new DataFile();
                }
            }
        }

        public static void SaveData()
        {
            string json;
            lock (Lock)
            {
                var file = new DataFile
                {
                    Version = _data.Version,
                    Players = _data.Players.Where(x => x.Value != null && !x.Value.IsEmpty).ToDictionary(x => x.Key, x => x.Value)
                };
                json = JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            }

            try
            {
                string tmp = FilePath + "n";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Copy(FilePath, FilePath + ".bak", true);
                File.Move(tmp, FilePath, true);
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("保存 Server.MirPlayerAttr.json 失败：" + ex.Message);
            }
        }

        /// <summary>取角色记录；create = false 且没有记录时返回 null。调用方要持有 Lock。</summary>
        private static PlayerRec Rec(PlayerObject player, bool create)
        {
            if (player?.Info == null) return null;
            if (_data.Players.TryGetValue(player.Info.Index, out PlayerRec rec) && rec != null) return rec;
            if (!create) return null;
            rec = new PlayerRec();
            _data.Players[player.Info.Index] = rec;
            return rec;
        }

        #endregion

        #region 计算

        private static long NowTicks => DateTime.UtcNow.Ticks;

        private static long RemainMs(BuffRec b, long now)
        {
            if (b.Infinite) return -1;
            if (b.Paused) return Math.Max(0, b.PausedMs);
            return Math.Max(0, (b.ExpireUtcTicks - now) / TimeSpan.TicksPerMillisecond);
        }

        private static int ClampStat(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);

        private static Stats Combine(IEnumerable<Dictionary<string, int>> sources, Stats perLayer = null, int layers = 1)
        {
            // 全部来源相加后再截到协议范围，避免正负来源的先后顺序改变结果。
            var sums = new Dictionary<Stat, long>();
            if (perLayer != null)
                foreach (var pair in perLayer.Values)
                    sums[pair.Key] = (long)pair.Value * Math.Max(1, layers);

            foreach (var src in sources)
                foreach (var pair in src)
                    if (Enum.TryParse(pair.Key, true, out Stat stat))
                        sums[stat] = sums.GetValueOrDefault(stat) + pair.Value;

            var result = new Stats();
            foreach (var pair in sums) result[pair.Key] = ClampStat(pair.Value);
            return result;
        }

        private static Stats BuffStats(BuffRec b, BuffDef def) =>
            Combine(new[] { b.Extra }, def?.Stats, b.Layers);

        // 隐藏加成随人物属性发送，显式图标由各自的 BUFF 发送。两端按同一顺序相加。
        private static Stats Collect(PlayerRec rec, S.PlayerAttrState packet)
        {
            Stats total = Combine(rec.Sources.Values);
            long now = NowTicks;
            foreach (BuffRec b in rec.Buffs)
            {
                if (!Defs.TryGetValue(b.Id, out BuffDef def)) continue;
                if (!def.ShowIcon)
                    total.AddCapped(BuffStats(b, def));
                else if (packet != null)
                    packet.Buffs.Add(new CustomBuffState
                    {
                        Id = b.Id, Layers = b.Layers, RemainMs = RemainMs(b, now), Stats = BuffStats(b, def)
                    });
            }
            if (packet == null)
                foreach (BuffRec b in rec.Buffs)
                    if (Defs.TryGetValue(b.Id, out BuffDef def) && def.ShowIcon)
                        total.AddCapped(BuffStats(b, def));
            return total;
        }

        /// <summary>HumanObject.RefreshStats 调用，汇总人物来源与全部自定义 BUFF。</summary>
        public static Stats GetTotalStats(PlayerObject player)
        {
            if (!Enabled) return new Stats();
            lock (Lock)
            {
                PlayerRec rec = Rec(player, false);
                return rec == null ? new Stats() : Collect(rec, null);
            }
        }

        /// <summary>发给客户端，图标属性不重复计入 AttrStats。</summary>
        public static void SendState(PlayerObject player)
        {
            if (player?.Info == null) return;
            var packet = new S.PlayerAttrState();
            if (Enabled)
            {
                lock (Lock)
                {
                    PlayerRec rec = Rec(player, false);
                    if (rec != null) packet.AttrStats = Collect(rec, packet);
                }
            }
            packet.AttrStats.AddCapped(player.GomAbilityTotal()); //CHANGEHUMABILITY（claude/gom-old-commands）
            player.Enqueue(packet);
        }

        public static void SendDefs(PlayerObject player)
        {
            if (player == null) return;
            var packet = new S.CustomBuffDefs();
            foreach (BuffDef def in Defs.Values.OrderBy(x => x.Id))
                packet.Defs.Add(new CustomBuffDef { Id = def.Id, Name = def.Name, Icon = def.Icon, Desc = def.Desc, MaxLayer = def.MaxLayer });
            player.Enqueue(packet);
        }

        private static void Changed(PlayerObject player)
        {
            if (player == null || player.Node == null) return; //下线的不刷
            player.RefreshStats();
            SendState(player);
        }

        #endregion

        #region 上下线 / 每秒 / 死亡（PlayerObject 调用）

        public static void OnLogin(PlayerObject player)
        {
            if (player?.Info == null) return;

            long now = NowTicks;
            lock (Lock)
            {
                PlayerRec rec = Rec(player, false);
                if (rec != null)
                {
                    //上次没正常下线（宕机）留下的“下线不保留”BUFF 清掉；暂停的接着走
                    rec.Buffs.RemoveAll(b => Defs.TryGetValue(b.Id, out BuffDef def) && !def.KeepOnLogout);
                    foreach (BuffRec b in rec.Buffs)
                    {
                        if (!b.Paused) continue;
                        b.Paused = false;
                        b.ExpireUtcTicks = ExpiryTicks(now, b.PausedMs);
                        b.PausedMs = 0;
                    }
                }
            }

            SendDefs(player);
            player.RefreshStats();
            SendState(player);
        }

        public static void OnLogout(PlayerObject player)
        {
            if (player?.Info == null) return;

            long now = NowTicks;
            lock (Lock)
            {
                PlayerRec rec = Rec(player, false);
                if (rec == null) return;

                rec.Buffs.RemoveAll(b => Defs.TryGetValue(b.Id, out BuffDef def) && !def.KeepOnLogout);
                foreach (BuffRec b in rec.Buffs)
                {
                    if (b.Infinite || b.Paused) continue;
                    if (Defs.TryGetValue(b.Id, out BuffDef def) && def.OfflineTick) continue;
                    b.PausedMs = RemainMs(b, now);
                    b.Paused = true;
                }
            }
        }

        /// <summary>PlayerObject.Process 每帧调用，自己限速到每秒一次。</summary>
        public static void Process(PlayerObject player)
        {
            player?.ExpireGomAbilities(); //CHANGEHUMABILITY 到期（claude/gom-old-commands）
            if (!Enabled || player?.Info == null || Envir.Time < player.PlayerAttrNextCheck) return;
            player.PlayerAttrNextCheck = Envir.Time + Settings.Second;

            List<BuffRec> ended = null;
            long now = NowTicks;
            lock (Lock)
            {
                PlayerRec rec = Rec(player, false);
                if (rec == null || rec.Buffs.Count == 0) return;

                for (int i = rec.Buffs.Count - 1; i >= 0; i--)
                {
                    BuffRec b = rec.Buffs[i];
                    if (b.Infinite || b.Paused || b.ExpireUtcTicks > now) continue;
                    rec.Buffs.RemoveAt(i);
                    (ended ??= new List<BuffRec>()).Add(b);
                }
            }

            if (ended == null) return;
            Changed(player);
            foreach (BuffRec b in ended) FireEnd(player, b, "到期");
        }

        public static void OnDeath(PlayerObject player)
        {
            if (!Enabled || player?.Info == null) return;

            List<BuffRec> ended = null;
            lock (Lock)
            {
                PlayerRec rec = Rec(player, false);
                if (rec == null) return;

                for (int i = rec.Buffs.Count - 1; i >= 0; i--)
                {
                    BuffRec b = rec.Buffs[i];
                    if (!Defs.TryGetValue(b.Id, out BuffDef def) || !def.RemoveOnDeath) continue;
                    rec.Buffs.RemoveAt(i);
                    (ended ??= new List<BuffRec>()).Add(b);
                }
            }

            if (ended == null) return;
            Changed(player);
            foreach (BuffRec b in ended) FireEnd(player, b, "死亡");
        }

        private static void FireAdd(PlayerObject player, BuffDef def, int layers, bool isNew)
        {
            if (!TriggerAdd || def == null) return;
            ScriptTriggers.OnCustom(player, "BuffAdd", new Dictionary<string, string>
            {
                ["BUFFID"] = def.Id.ToString(CultureInfo.InvariantCulture),
                ["BUFFNAME"] = def.Name,
                ["BUFFLAYER"] = layers.ToString(CultureInfo.InvariantCulture),
                ["BUFFNEW"] = isNew ? "1" : "0",
            }, def.Name, def.Id.ToString(CultureInfo.InvariantCulture));
        }

        private static void FireEnd(PlayerObject player, BuffRec b, string reason)
        {
            if (!TriggerEnd) return;
            Defs.TryGetValue(b.Id, out BuffDef def);
            string name = def?.Name ?? ("BUFF" + b.Id);
            ScriptTriggers.OnCustom(player, "BuffEnd", new Dictionary<string, string>
            {
                ["BUFFID"] = b.Id.ToString(CultureInfo.InvariantCulture),
                ["BUFFNAME"] = name,
                ["BUFFLAYER"] = b.Layers.ToString(CultureInfo.InvariantCulture),
                ["BUFFREASON"] = reason,
            }, name, b.Id.ToString(CultureInfo.InvariantCulture));
        }

        #endregion

        #region BUFF 操作（脚本、GM 命令调用）

        /// <summary>按编号或名称找配置。</summary>
        public static BuffDef FindDef(string idOrName)
        {
            if (string.IsNullOrWhiteSpace(idOrName)) return null;
            idOrName = idOrName.Trim();
            if (int.TryParse(idOrName, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
                return Defs.TryGetValue(id, out BuffDef d) ? d : null;
            return Defs.Values.FirstOrDefault(x => string.Equals(x.Name, idOrName, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>加 BUFF。seconds：0 = 用配置时长，-1 = 永久，其它 = 秒数。返回错误信息，成功返回 null。</summary>
        public static string AddBuff(PlayerObject player, string idOrName, int seconds, int layers)
        {
            if (!Enabled) return "自定义 BUFF 总开关关着";
            if (player?.Info == null) return "没有玩家";

            BuffDef def = FindDef(idOrName);
            if (def == null) return "CustomBuffs.ini 里没有这个 BUFF：" + idOrName;

            if (seconds < -1) return "时长只接受 -1、0 或正整数秒";
            if (layers <= 0) return "层数必须是正整数";
            bool infinite = seconds == -1 || (seconds == 0 && def.Seconds <= 0);
            long durationMs = infinite ? 0 : (long)(seconds > 0 ? seconds : def.Seconds) * 1000;
            long now = NowTicks;
            bool isNew;
            int finalLayers;

            lock (Lock)
            {
                PlayerRec rec = Rec(player, true);
                BuffRec b = rec.Buffs.FirstOrDefault(x => x.Id == def.Id);
                isNew = b == null;

                if (isNew)
                {
                    b = new BuffRec { Id = def.Id, Layers = Math.Min(def.MaxLayer, layers) };
                    SetDuration(b, infinite, durationMs, now);
                    rec.Buffs.Add(b);
                }
                else
                {
                    switch (def.Stack)
                    {
                        case StackMode.None:
                            return "已经有这个 BUFF 了（配置是不叠加）";

                        case StackMode.AddTime:
                            b.Layers = Math.Min(def.MaxLayer, Math.Max(b.Layers, layers));
                            if (infinite || b.Infinite) SetDuration(b, true, 0, now);
                            else SetDuration(b, false, RemainMs(b, now) + durationMs, now);
                            break;

                        case StackMode.Layer:
                            b.Layers = (int)Math.Min(def.MaxLayer, (long)b.Layers + layers);
                            SetDuration(b, infinite, durationMs, now);
                            break;

                        default:
                            b.Layers = Math.Min(def.MaxLayer, Math.Max(b.Layers, layers));
                            SetDuration(b, infinite, durationMs, now);
                            break;
                    }
                }
                finalLayers = b.Layers;
            }

            Changed(player);
            FireAdd(player, def, finalLayers, isNew);
            return null;
        }

        private static long ExpiryTicks(long now, long ms) =>
            now + Math.Clamp(ms, 0, (DateTime.MaxValue.Ticks - now) / TimeSpan.TicksPerMillisecond) * TimeSpan.TicksPerMillisecond;

        private static void SetDuration(BuffRec b, bool infinite, long ms, long now)
        {
            b.Infinite = infinite;
            b.Paused = false;
            b.PausedMs = 0;
            b.ExpireUtcTicks = infinite ? 0 : ExpiryTicks(now, ms);
        }

        /// <summary>删 BUFF（"ALL"/"全部" = 全删）。返回删掉几个。</summary>
        public static int RemoveBuff(PlayerObject player, string idOrName, string reason = "删除")
        {
            if (player?.Info == null) return 0;
            bool all = string.Equals(idOrName, "ALL", StringComparison.OrdinalIgnoreCase) || idOrName == "全部";

            int id = 0;
            if (!all)
            {
                BuffDef def = FindDef(idOrName);
                if (def != null) id = def.Id;
                else if (!int.TryParse(idOrName, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return 0; //配置里删掉的也能按编号清
            }

            List<BuffRec> removed;
            lock (Lock)
            {
                PlayerRec rec = Rec(player, false);
                if (rec == null) return 0;
                removed = rec.Buffs.Where(b => all || b.Id == id).ToList();
                rec.Buffs.RemoveAll(b => all || b.Id == id);
            }

            if (removed.Count == 0) return 0;
            Changed(player);
            foreach (BuffRec b in removed) FireEnd(player, b, reason);
            return removed.Count;
        }

        /// <summary>减层数，减到 0 就删掉。返回剩余层数（-1 = 本来就没有）。</summary>
        public static int RemoveLayers(PlayerObject player, string idOrName, int count)
        {
            BuffDef def = FindDef(idOrName);
            if (def == null || player?.Info == null) return -1;

            BuffRec ended = null;
            int left;
            lock (Lock)
            {
                PlayerRec rec = Rec(player, false);
                BuffRec b = rec?.Buffs.FirstOrDefault(x => x.Id == def.Id);
                if (b == null) return -1;

                if (count <= 0) return b.Layers;
                b.Layers -= count;
                left = Math.Max(0, b.Layers);
                if (b.Layers <= 0)
                {
                    rec.Buffs.Remove(b);
                    b.Layers = 0;
                    ended = b;
                }
            }

            Changed(player);
            if (ended != null) FireEnd(player, ended, "删除");
            return left;
        }

        /// <summary>单独改这个人身上这个 BUFF 的某项属性（不乘层数；写 0 去掉）。</summary>
        public static bool SetBuffExtra(PlayerObject player, string idOrName, Stat stat, int value)
        {
            BuffDef def = FindDef(idOrName);
            if (def == null || player?.Info == null) return false;

            lock (Lock)
            {
                BuffRec b = Rec(player, false)?.Buffs.FirstOrDefault(x => x.Id == def.Id);
                if (b == null) return false;
                if (value == 0) b.Extra.Remove(stat.ToString());
                else b.Extra[stat.ToString()] = value;
            }
            Changed(player);
            return true;
        }

        public static bool HasBuff(PlayerObject player, string idOrName)
        {
            BuffDef def = FindDef(idOrName);
            if (def == null) return false;
            lock (Lock) return Rec(player, false)?.Buffs.Any(x => x.Id == def.Id) == true;
        }

        /// <summary>层数，没有返回 0。</summary>
        public static int GetLayers(PlayerObject player, string idOrName)
        {
            BuffDef def = FindDef(idOrName);
            if (def == null) return 0;
            lock (Lock) return Rec(player, false)?.Buffs.FirstOrDefault(x => x.Id == def.Id)?.Layers ?? 0;
        }

        /// <summary>剩余秒数：没有 = 0，永久 = 999999999。</summary>
        public static long GetRemainSeconds(PlayerObject player, string idOrName)
        {
            BuffDef def = FindDef(idOrName);
            if (def == null) return 0;
            long now = NowTicks;
            lock (Lock)
            {
                BuffRec b = Rec(player, false)?.Buffs.FirstOrDefault(x => x.Id == def.Id);
                if (b == null) return 0;
                if (b.Infinite) return InfiniteSeconds;
                return (RemainMs(b, now) + 999) / 1000;
            }
        }

        #endregion

        #region 人物属性来源

        public static string NormalizeSource(string source)
        {
            source = (source ?? string.Empty).Trim();
            return source.Length == 0 ? "默认" : source;
        }

        private static bool IsAllSource(string source) => source == "*" || source == "全部" || string.Equals(source, "ALL", StringComparison.OrdinalIgnoreCase);

        /// <summary>加/设人物属性。返回错误信息，成功返回 null。</summary>
        public static string ChangeSource(PlayerObject player, string source, Stat stat, int value, bool add)
        {
            if (!Enabled) return "自定义 BUFF 总开关关着";
            if (player?.Info == null) return "没有玩家";
            source = NormalizeSource(source);
            if (IsAllSource(source)) return "来源名不能用 * / 全部 / ALL";

            lock (Lock)
            {
                PlayerRec rec = Rec(player, true);
                if (!rec.Sources.TryGetValue(source, out var dict))
                {
                    if (rec.Sources.Count >= MaxSourceCount) return "来源太多了（CustomBuffs.ini 来源上限=" + MaxSourceCount + "）";
                    dict = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    rec.Sources[source] = dict;
                }

                string key = stat.ToString();
                dict.TryGetValue(key, out int old);
                long result = add ? (long)old + value : value;
                result = Math.Max(int.MinValue, Math.Min(int.MaxValue, result));
                if (result == 0) dict.Remove(key);
                else dict[key] = (int)result;
                if (dict.Count == 0) rec.Sources.Remove(source);
            }

            Changed(player);
            return null;
        }

        /// <summary>清来源。stat 为 null 时整个来源清掉；来源写 * 表示所有来源。</summary>
        public static int ClearSource(PlayerObject player, string source, Stat? stat)
        {
            if (player?.Info == null) return 0;
            source = NormalizeSource(source);
            int count = 0;

            lock (Lock)
            {
                PlayerRec rec = Rec(player, false);
                if (rec == null) return 0;

                foreach (string name in rec.Sources.Keys.ToList())
                {
                    if (!IsAllSource(source) && !string.Equals(name, source, StringComparison.OrdinalIgnoreCase)) continue;
                    var dict = rec.Sources[name];
                    if (stat == null)
                    {
                        count += dict.Count;
                        rec.Sources.Remove(name);
                        continue;
                    }
                    if (dict.Remove(stat.Value.ToString())) count++;
                    if (dict.Count == 0) rec.Sources.Remove(name);
                }
            }

            if (count > 0) Changed(player);
            return count;
        }

        /// <summary>读某来源某属性；来源写 * 读所有来源合计。</summary>
        public static int GetSource(PlayerObject player, string source, Stat stat)
        {
            source = NormalizeSource(source);
            long total = 0;
            lock (Lock)
            {
                PlayerRec rec = Rec(player, false);
                if (rec == null) return 0;
                foreach (var pair in rec.Sources)
                {
                    if (!IsAllSource(source) && !string.Equals(pair.Key, source, StringComparison.OrdinalIgnoreCase)) continue;
                    if (pair.Value.TryGetValue(stat.ToString(), out int v)) total += v;
                }
            }
            return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, total));
        }

        #endregion

        #region 文本变量

        private static readonly Regex TokenRegex = new Regex(@"<\$([A-Za-z]+)(?:\(([^()<>]*)\))?>", RegexOptions.Compiled);

        /// <summary>
        /// &lt;$STAT(属性)&gt; 人物合计属性；&lt;$HUMSTAT(来源,属性)&gt; 脚本加的某来源属性；
        /// &lt;$BUFFTIME(编号)&gt; 剩余秒数；&lt;$BUFFLAYER(编号)&gt; 层数；&lt;$BUFFNAMEOF(编号)&gt; BUFF 名；
        /// &lt;$AC&gt; &lt;$MAC&gt; &lt;$DC&gt; &lt;$MC&gt; &lt;$SC&gt; = 下限-上限；&lt;$MINAC&gt; &lt;$MAXAC&gt; 等单项。
        /// </summary>
        public static string ReplaceTokens(PlayerObject player, string text)
        {
            if (player == null || string.IsNullOrEmpty(text) || text.IndexOf("<$", StringComparison.Ordinal) < 0) return text;

            return TokenRegex.Replace(text, m =>
            {
                string name = m.Groups[1].Value.ToUpperInvariant();
                string arg = m.Groups[2].Success ? m.Groups[2].Value.Trim() : null;
                Stat stat;

                switch (name)
                {
                    case "STAT":
                        if (arg != null && NewStatInfo.TryParse(arg, out stat)) return player.Stats[stat].ToString(CultureInfo.InvariantCulture);
                        break;
                    case "HUMSTAT":
                        if (arg != null)
                        {
                            int comma = arg.IndexOfAny(new[] { ',', '，' });
                            if (comma > 0 && NewStatInfo.TryParse(arg.Substring(comma + 1), out stat))
                                return GetSource(player, arg.Substring(0, comma), stat).ToString(CultureInfo.InvariantCulture);
                        }
                        break;
                    case "BUFFTIME":
                        if (arg != null) return GetRemainSeconds(player, arg).ToString(CultureInfo.InvariantCulture);
                        break;
                    case "BUFFLAYER":
                        if (arg != null) return GetLayers(player, arg).ToString(CultureInfo.InvariantCulture);
                        break;
                    case "BUFFNAMEOF":
                        if (arg != null) return FindDef(arg)?.Name ?? string.Empty;
                        break;
                    case "AC": if (arg == null) return Range(player, Stat.MinAC, Stat.MaxAC); break;
                    case "MAC": if (arg == null) return Range(player, Stat.MinMAC, Stat.MaxMAC); break;
                    case "DC": if (arg == null) return Range(player, Stat.MinDC, Stat.MaxDC); break;
                    case "MC": if (arg == null) return Range(player, Stat.MinMC, Stat.MaxMC); break;
                    case "SC": if (arg == null) return Range(player, Stat.MinSC, Stat.MaxSC); break;
                    case "MINAC": case "MAXAC": case "MINMAC": case "MAXMAC": case "MINDC": case "MAXDC":
                    case "MINMC": case "MAXMC": case "MINSC": case "MAXSC":
                        if (arg == null && Enum.TryParse(name, true, out stat)) return player.Stats[stat].ToString(CultureInfo.InvariantCulture);
                        break;
                }
                return m.Value;
            });
        }

        private static string Range(PlayerObject player, Stat min, Stat max)
            => player.Stats[min].ToString(CultureInfo.InvariantCulture) + "-" + player.Stats[max].ToString(CultureInfo.InvariantCulture);

        #endregion

        #region GM 命令

        public static bool ProcessCommand(PlayerObject player, string[] parts)
        {
            if (player == null || parts == null || parts.Length == 0) return false;

            switch (parts[0].ToUpperInvariant())
            {
                case "人物属性":
                case "PLAYERATTR":
                    {
                        if (!player.IsGM) return false;
                        PlayerObject target = parts.Length >= 2 ? Envir.GetPlayer(parts[1]) : player;
                        if (target == null)
                        {
                            player.ReceiveChat("找不到在线角色：" + parts[1], ChatType.System);
                            return true;
                        }
                        foreach (string line in Describe(target)) player.ReceiveChat(line, ChatType.Hint);
                        return true;
                    }

                case "加BUFF":
                case "ADDCUSTOMBUFF":
                    {
                        if (!player.IsGM) return false;
                        if (parts.Length < 2)
                        {
                            player.ReceiveChat("用法：@加BUFF 编号或名称 [秒数(0=配置,-1=永久)] [层数]", ChatType.System);
                            return true;
                        }
                        int sec = 0, layer = 1;
                        if ((parts.Length >= 3 && !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out sec)) ||
                            (parts.Length >= 4 && !int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out layer)))
                        {
                            player.ReceiveChat("秒数和层数须为有效整数。", ChatType.System);
                            return true;
                        }
                        string err = AddBuff(player, parts[1], sec, layer);
                        player.ReceiveChat(err ?? string.Format("已加 BUFF {0}，剩余 {1} 秒，{2} 层。", parts[1], GetRemainSeconds(player, parts[1]), GetLayers(player, parts[1])), err == null ? ChatType.Hint : ChatType.System);
                        return true;
                    }

                case "删BUFF":
                case "DELCUSTOMBUFF":
                    {
                        if (!player.IsGM) return false;
                        if (parts.Length < 2)
                        {
                            player.ReceiveChat("用法：@删BUFF 编号或名称（写 ALL 全删）", ChatType.System);
                            return true;
                        }
                        player.ReceiveChat(string.Format("删掉 {0} 个自定义 BUFF。", RemoveBuff(player, parts[1])), ChatType.Hint);
                        return true;
                    }

                case "重载BUFF":
                case "RELOADCUSTOMBUFF":
                    {
                        if (!player.IsGM) return false;
                        Load();
                        foreach (PlayerObject p in Envir.Players.ToList())
                        {
                            if (p?.Info == null || p.Node == null) continue;
                            SendDefs(p);
                            p.RefreshStats();
                            SendState(p);
                        }
                        player.ReceiveChat(string.Format("自定义 BUFF 配置已重载，共 {0} 个。在线玩家的属性已刷新。", Defs.Count), ChatType.Hint);
                        return true;
                    }
            }
            return false;
        }

        public static List<string> Describe(PlayerObject player)
        {
            var lines = new List<string>();
            long now = NowTicks;
            lock (Lock)
            {
                PlayerRec rec = Rec(player, false);
                lines.Add(string.Format("【{0}】脚本属性来源 {1} 个，自定义 BUFF {2} 个", player.Name, rec?.Sources.Count ?? 0, rec?.Buffs.Count ?? 0));
                if (rec == null) return lines;

                foreach (var src in rec.Sources)
                    lines.Add("来源 " + src.Key + "：" + StatsText(Combine(new[] { src.Value })));

                foreach (BuffRec b in rec.Buffs)
                {
                    Defs.TryGetValue(b.Id, out BuffDef def);
                    long ms = RemainMs(b, now);
                    lines.Add(string.Format("BUFF {0} {1}：{2} 层，{3}{4}，{5}", b.Id, def?.Name ?? "（配置里没有，不生效）", b.Layers,
                        ms < 0 ? "永久" : "剩余 " + ((ms + 999) / 1000) + " 秒", b.Paused ? "（暂停）" : string.Empty, StatsText(BuffStats(b, def))));
                }
            }
            return lines;
        }

        private static readonly Dictionary<Stat, string> OldStatNames = new Dictionary<Stat, string>
        {
            [Stat.MinAC] = "防御下限", [Stat.MaxAC] = "防御上限", [Stat.MinMAC] = "魔御下限", [Stat.MaxMAC] = "魔御上限",
            [Stat.MinDC] = "攻击下限", [Stat.MaxDC] = "攻击上限", [Stat.MinMC] = "魔法下限", [Stat.MaxMC] = "魔法上限",
            [Stat.MinSC] = "道术下限", [Stat.MaxSC] = "道术上限", [Stat.Accuracy] = "准确", [Stat.Agility] = "敏捷",
            [Stat.HP] = "生命", [Stat.MP] = "魔力", [Stat.AttackSpeed] = "攻速", [Stat.Luck] = "幸运",
            [Stat.Reflect] = "反弹", [Stat.Strong] = "强度", [Stat.Holy] = "神圣", [Stat.MagicResist] = "魔法躲避",
            [Stat.PoisonResist] = "毒物躲避", [Stat.HealthRecovery] = "生命恢复", [Stat.SpellRecovery] = "魔法恢复",
            [Stat.CriticalRate] = "暴击", [Stat.CriticalDamage] = "暴伤", [Stat.HPDrainRatePercent] = "吸血%",
            [Stat.DamageReductionPercent] = "减伤%", [Stat.ExpRatePercent] = "经验%", [Stat.ItemDropRatePercent] = "爆率%",
            [Stat.GoldDropRatePercent] = "金币%", [Stat.HPRatePercent] = "生命%", [Stat.MPRatePercent] = "魔力%", [Stat.AttackBonus] = "攻击加成",
        };

        public static string StatName(Stat stat)
            => NewStatInfo.GetName(stat) ?? (OldStatNames.TryGetValue(stat, out string name) ? name : stat.ToString());

        public static string StatsText(Stats stats)
        {
            var parts = new List<string>();
            foreach (var pair in stats.Values)
            {
                if (pair.Value == 0) continue;
                parts.Add(StatName(pair.Key) + (pair.Value >= 0 ? "+" : "") + pair.Value);
            }
            return parts.Count == 0 ? "无属性" : string.Join(" ", parts);
        }

        #endregion
    }
}
