using System.Globalization;
using System.Text;
using System.Text.Json;
using Server.MirNetwork;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    /// <summary>
    /// 管人命令 + 个人/地图倍率（claude/gom-admin-rates），命令写法照新 GOM，方便搬 GOM 脚本。
    ///
    /// 一、管人（脚本 #ACT）
    ///   KICK [名字]            踢下线（不写名字 = 当前玩家）
    ///   KICKALLPLAY            踢全服在线玩家
    ///   KICKOFFLINE            踢脱机挂机人物：雄哥引擎没有脱机挂机，命令能写但不做事
    ///   KILL 模式              0 死亡 / 1 死亡不掉物品 / 2 死亡并提示被 NPC 杀死 / 3 不掉物品 + 提示 NPC
    ///   REALIVE                原地复活，满血满蓝
    ///   LOGOUT                 强制小退（回到选人界面）
    ///   DIABLESOFTCLOSE        只在 [@SoftClose] 页面里有用：这次不让小退（GOM 原拼写，DISABLESOFTCLOSE 也认）
    ///   GOHOME [1]             回到回城点；写 1 = 强制（无视麻痹/冰冻和地图禁止回城）
    ///   踢人和小退不在脚本里当场做，排到下一帧（脚本还在跑的时候人不能没）。
    ///
    /// 二、倍率（倍数都按 GOM：除以 100 才是真倍数，200 = 2 倍，150 = 1.5 倍）
    ///   KILLMONEXPRATE 倍率 秒数 [1]      个人杀怪经验倍数；秒数 0 = 取消，-1 = 永久；第三个参数 1 = 同倍率时叠加时间
    ///   POWERRATE 倍率 秒数 [1]           个人攻击倍数（物理、魔法、道术都算，算防御之前乘）
    ///   KILLMONBURSTRATE 倍率 秒数 [1]    个人杀怪爆率倍数（只管物品，不管金币）；也认 GOM 说明书里那种 10 个参数的长写法
    ///   MAPKILLMONEXPRATE 地图 倍率 [秒数] 地图杀怪经验倍数；地图写 * = 所有地图；倍率 0 或 100 = 关；秒数是雄哥引擎加的，不写 = 一直有效
    ///   变量 &lt;$KILLMONEXPRATE&gt; &lt;$KILLMONEXPRATETIME&gt; &lt;$POWERRATE&gt; &lt;$POWERRATETIME&gt; &lt;$KILLMONBURSTRATE&gt;
    ///        &lt;$KILLMONBURSTRATETIME&gt; &lt;$MAPKILLMONEXPRATE&gt;（当前地图）&lt;$MAPKILLMONEXPRATE(地图)&gt;
    ///
    /// 和已有功能怎么叠（详细见 crystal/管人和倍率说明.md）：
    ///   杀怪经验 = 怪物经验 × 等级差衰减 × 服务器 ExpRate × 地图倍数/100 × 个人倍数/100，
    ///             之后在 GainExp 里再加 BUFF / 自定义BUFF / 物品的“经验%”（ExpRatePercent）。
    ///   攻击     = 攻击力 × 攻击倍数/100，然后再算防御、新属性（倍攻、增伤、减伤、切割）、拦截触发点改伤害。
    ///   爆率     = 物品掉落几率 × 爆率倍数/100，和 BUFF/自定义BUFF 的“物品掉率%”相乘。
    ///   每种倍率可以在 Configs\GomAdminRates.ini 里配一个自定义 BUFF 编号当图标，倍率开着时身上挂这个 BUFF。
    ///
    /// 数据：Server.MirGomRates.json（和账号库同一时机保存），不改数据库格式。
    /// </summary>
    public static class GomAdminRates
    {
        private static Envir Envir => Envir.Main;
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        public static string IniPath => Path.Combine(Settings.ConfigPath, "GomAdminRates.ini");
        public static readonly string FilePath = Path.Combine(".", "Server.MirGomRates.json");

        public const int Normal = 100;
        public const long InfiniteSeconds = 999999999;

        public enum RateKind { Exp = 0, Power = 1, Burst = 2 }

        #region 配置

        public static bool Enabled = true;
        public static bool OfflineTick = false;           //下线后倍率时间照走（默认不走，GOM 一样只在线扣）
        public static int MaxRate = 10000;                //最大 100 倍
        public static bool HeroFollowOwnerExp = true;     //英雄杀怪经验也吃主人的个人经验倍数
        public static bool GroupUseOwnRate = true;        //组队分经验时每人按自己的个人经验倍数（关 = 按杀怪的人）
        public static bool BurstAffectGold = false;       //爆率倍数也加金币
        public static bool SoftCloseTrigger = true;       //小退前跑 [@SoftClose]
        public static bool KillShowNPCName = true;        //KILL 2/3 提示 NPC 名字
        public static readonly int[] IconBuff = new int[3]; //倍率图标：自定义 BUFF 编号，0 = 不挂
        public static readonly string[] EndMessage = { "杀怪经验倍数时间到了。", "攻击倍数时间到了。", "杀怪爆率倍数时间到了。" };
        public static string KillMessage = "你被 {0} 杀死了。";
        public static string SoftCloseMessage = string.Empty; //禁止小退时给玩家的提示，空 = 不提示（脚本自己 SENDMSG）

        public static void Load()
        {
            try
            {
                if (!Directory.Exists(Settings.ConfigPath)) Directory.CreateDirectory(Settings.ConfigPath);
                if (!File.Exists(IniPath)) File.WriteAllText(IniPath, DefaultIni(), new UTF8Encoding(false));

                var ini = ReadIni(IniPath);
                Enabled = GetBool(ini, "Enabled", true);
                OfflineTick = GetBool(ini, "OfflineTick", false);
                MaxRate = Math.Clamp(GetInt(ini, "MaxRate", 10000), 100, 1000000);
                HeroFollowOwnerExp = GetBool(ini, "HeroFollowOwnerExp", true);
                GroupUseOwnRate = GetBool(ini, "GroupUseOwnRate", true);
                BurstAffectGold = GetBool(ini, "BurstAffectGold", false);
                SoftCloseTrigger = GetBool(ini, "SoftCloseTrigger", true);
                KillShowNPCName = GetBool(ini, "KillShowNPCName", true);
                IconBuff[0] = Math.Max(0, GetInt(ini, "ExpIconBuff", 0));
                IconBuff[1] = Math.Max(0, GetInt(ini, "PowerIconBuff", 0));
                IconBuff[2] = Math.Max(0, GetInt(ini, "BurstIconBuff", 0));
                EndMessage[0] = Get(ini, "ExpEndMessage", EndMessage[0]);
                EndMessage[1] = Get(ini, "PowerEndMessage", EndMessage[1]);
                EndMessage[2] = Get(ini, "BurstEndMessage", EndMessage[2]);
                KillMessage = Get(ini, "KillMessage", KillMessage);
                SoftCloseMessage = Get(ini, "SoftCloseMessage", SoftCloseMessage);
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("读取 GomAdminRates.ini 失败（管人和倍率）：" + ex.Message);
            }
        }

        private static Dictionary<string, string> ReadIni(string path)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#") || line.StartsWith("[")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                dict[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return dict;
        }

        private static string Get(Dictionary<string, string> ini, string key, string def) => ini.TryGetValue(key, out string v) ? v : def;
        private static int GetInt(Dictionary<string, string> ini, string key, int def) => ini.TryGetValue(key, out string v) && int.TryParse(v, out int n) ? n : def;
        private static bool GetBool(Dictionary<string, string> ini, string key, bool def)
        {
            if (!ini.TryGetValue(key, out string v)) return def;
            v = v.Trim();
            if (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
            if (v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
            return def;
        }

        public static string DefaultIni()
        {
            return string.Join("\r\n", new[]
            {
                "; 雄哥引擎 管人和倍率（claude/gom-admin-rates）",
                "; 改完在游戏里用 GM 命令 @重载倍率 生效。1 = 开，0 = 关。",
                "[GomAdminRates]",
                "; 总开关（关掉后倍率不生效，管人命令照常能用）",
                "Enabled=1",
                "; 下线后倍率时间是否照走。0 = 只在线时扣时间（GOM 一样），1 = 按真实时间走，下线也扣",
                "OfflineTick=0",
                "; 倍率最大值（10000 = 100 倍），脚本写超了按这个算",
                "MaxRate=10000",
                "; 英雄杀怪经验也乘主人的个人经验倍数",
                "HeroFollowOwnerExp=1",
                "; 组队分经验时，每人按自己的个人经验倍数算。0 = 全队按杀怪那个人的倍数",
                "GroupUseOwnRate=1",
                "; 爆率倍数是否也让金币多爆（默认只管物品）",
                "BurstAffectGold=0",
                "; 小退前跑 [@SoftClose] 页面（写在 Envir\\NPCs\\00Default.txt，页面里 DIABLESOFTCLOSE 可以不让小退）",
                "SoftCloseTrigger=1",
                "; 禁止小退时给玩家的提示，空 = 不提示（让脚本自己 SENDMSG）",
                "SoftCloseMessage=",
                "; KILL 2 / KILL 3 时给玩家的提示，{0} = NPC 名字",
                "KillShowNPCName=1",
                "KillMessage=你被 {0} 杀死了。",
                "; 倍率图标：填 CustomBuffs.ini 里的自定义 BUFF 编号，倍率开着时身上挂这个 BUFF（时间跟倍率一样），0 = 不挂",
                "; 建议这个 BUFF 不加属性、DeathRemove=0、KeepOnLogout=1、OfflineTick 和上面 OfflineTick 一样",
                "ExpIconBuff=0",
                "PowerIconBuff=0",
                "BurstIconBuff=0",
                "; 倍率到期给玩家的提示，空 = 不提示",
                "ExpEndMessage=杀怪经验倍数时间到了。",
                "PowerEndMessage=攻击倍数时间到了。",
                "BurstEndMessage=杀怪爆率倍数时间到了。",
                ""
            });
        }

        #endregion

        #region 数据

        public sealed class RateRec
        {
            public int Rate { get; set; } = Normal;
            public bool Infinite { get; set; }
            public long ExpireUtcTicks { get; set; }   //在线时（或离线照走时）用
            public bool Paused { get; set; }           //下线暂停
            public long PausedMs { get; set; }

            [System.Text.Json.Serialization.JsonIgnore]
            public bool Active => Rate != Normal && Rate > 0;
        }

        public sealed class PlayerRec
        {
            public RateRec[] Rates { get; set; } = { new RateRec(), new RateRec(), new RateRec() };

            [System.Text.Json.Serialization.JsonIgnore]
            public bool IsEmpty => Rates.All(r => r == null || !r.Active);

            public void Normalize()
            {
                if (Rates == null || Rates.Length != 3)
                {
                    var old = Rates ?? Array.Empty<RateRec>();
                    Rates = new RateRec[3];
                    for (int i = 0; i < 3; i++) Rates[i] = i < old.Length ? old[i] : null;
                }
                for (int i = 0; i < 3; i++) Rates[i] ??= new RateRec();
            }
        }

        public sealed class MapRec
        {
            public int Rate { get; set; } = Normal;
            public long ExpireUtcTicks { get; set; }   //0 = 一直有效
        }

        public sealed class DataFile
        {
            public int Version { get; set; } = 1;
            public Dictionary<int, PlayerRec> Players { get; set; } = new Dictionary<int, PlayerRec>();
            public MapRec AllMaps { get; set; }
            public Dictionary<string, MapRec> Maps { get; set; } = new Dictionary<string, MapRec>(StringComparer.OrdinalIgnoreCase);
        }

        private static DataFile _data = new DataFile();
        private static readonly object Lock = new object();

        private static long NowTicks => DateTime.UtcNow.Ticks;

        public static void LoadData()
        {
            lock (Lock)
            {
                try
                {
                    if (!File.Exists(FilePath)) { _data = new DataFile(); return; }
                    _data = JsonSerializer.Deserialize<DataFile>(File.ReadAllText(FilePath, Encoding.UTF8)) ?? new DataFile();
                    _data.Players ??= new Dictionary<int, PlayerRec>();
                    foreach (var rec in _data.Players.Values) rec?.Normalize();
                    _data.Maps = new Dictionary<string, MapRec>(_data.Maps ?? new Dictionary<string, MapRec>(), StringComparer.OrdinalIgnoreCase);
                }
                catch (Exception ex)
                {
                    MessageQueue.Enqueue("读取 Server.MirGomRates.json 失败（管人和倍率）：" + ex.Message);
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
                long now = NowTicks;
                var file = new DataFile
                {
                    Version = _data.Version,
                    Players = _data.Players.Where(x => x.Value != null && !x.Value.IsEmpty).ToDictionary(x => x.Key, x => x.Value),
                    AllMaps = _data.AllMaps != null && MapActive(_data.AllMaps, now) ? _data.AllMaps : null,
                    Maps = _data.Maps.Where(x => x.Value != null && MapActive(x.Value, now)).ToDictionary(x => x.Key, x => x.Value),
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
                MessageQueue.Enqueue("保存 Server.MirGomRates.json 失败：" + ex.Message);
            }
        }

        private static PlayerRec Rec(PlayerObject player, bool create)
        {
            if (player?.Info == null) return null;
            if (_data.Players.TryGetValue(player.Info.Index, out PlayerRec rec) && rec != null) return rec;
            if (!create) return null;
            rec = new PlayerRec();
            _data.Players[player.Info.Index] = rec;
            return rec;
        }

        private static long RemainMs(RateRec r, long now)
        {
            if (r.Infinite) return long.MaxValue;
            if (r.Paused) return Math.Max(0, r.PausedMs);
            return Math.Max(0, (r.ExpireUtcTicks - now) / TimeSpan.TicksPerMillisecond);
        }

        private static bool MapActive(MapRec m, long now) => m.Rate > 0 && m.Rate != Normal && (m.ExpireUtcTicks == 0 || m.ExpireUtcTicks > now);

        #endregion

        #region 倍率

        public static string KindName(RateKind kind) => kind switch { RateKind.Exp => "杀怪经验倍数", RateKind.Power => "攻击倍数", _ => "杀怪爆率倍数" };

        /// <summary>设个人倍率。seconds：0 = 取消，-1 = 永久；stack = 同倍率叠加时间。返回 null 表示成功，否则是错误说明。</summary>
        public static string SetRate(PlayerObject player, RateKind kind, int rate, long seconds, bool stack)
        {
            if (player?.Info == null) return "没有玩家";
            rate = Math.Clamp(rate, 0, MaxRate);
            bool clear = seconds == 0 || rate == Normal || rate <= 0;
            long now = NowTicks;
            long remain;

            lock (Lock)
            {
                PlayerRec rec = Rec(player, !clear);
                if (rec == null) return null;
                RateRec r = rec.Rates[(int)kind];

                if (clear)
                {
                    rec.Rates[(int)kind] = new RateRec();
                    remain = 0;
                }
                else
                {
                    bool keep = stack && r.Active && r.Rate == rate && !r.Infinite;
                    long baseMs = keep ? RemainMs(r, now) : 0;
                    var nr = new RateRec { Rate = rate, Infinite = seconds < 0 };
                    if (!nr.Infinite) nr.ExpireUtcTicks = now + (baseMs + seconds * 1000L) * TimeSpan.TicksPerMillisecond;
                    rec.Rates[(int)kind] = nr;
                    remain = nr.Infinite ? -1 : RemainMs(nr, now) / 1000;
                }
            }

            SyncIcon(player, kind, clear ? 0 : remain);
            return null;
        }

        public static int GetRate(PlayerObject player, RateKind kind)
        {
            if (player?.Info == null) return Normal;
            lock (Lock)
            {
                PlayerRec rec = Rec(player, false);
                if (rec == null) return Normal;
                RateRec r = rec.Rates[(int)kind];
                if (!r.Active) return Normal;
                if (!r.Infinite && !r.Paused && r.ExpireUtcTicks <= NowTicks) return Normal;
                return r.Rate;
            }
        }

        /// <summary>剩余秒数：没有 = 0，永久 = 999999999。</summary>
        public static long GetRemainSeconds(PlayerObject player, RateKind kind)
        {
            if (player?.Info == null) return 0;
            lock (Lock)
            {
                PlayerRec rec = Rec(player, false);
                if (rec == null) return 0;
                RateRec r = rec.Rates[(int)kind];
                if (!r.Active) return 0;
                if (r.Infinite) return InfiniteSeconds;
                return RemainMs(r, NowTicks) / 1000;
            }
        }

        private static void SyncIcon(PlayerObject player, RateKind kind, long remainSeconds)
        {
            int id = IconBuff[(int)kind];
            if (id <= 0 || player?.Info == null) return;
            try
            {
                if (remainSeconds == 0)
                {
                    PlayerAttrSystem.RemoveBuff(player, id.ToString(CultureInfo.InvariantCulture), "倍率结束");
                    return;
                }
                PlayerAttrSystem.RemoveBuff(player, id.ToString(CultureInfo.InvariantCulture), "倍率重设");
                int sec = remainSeconds < 0 ? -1 : (int)Math.Min(int.MaxValue, Math.Max(1, remainSeconds));
                string err = PlayerAttrSystem.AddBuff(player, id.ToString(CultureInfo.InvariantCulture), sec, 1);
                if (err != null && !err.StartsWith("已经有")) MessageQueue.Enqueue("倍率图标 BUFF " + id + "：" + err);
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("倍率图标 BUFF 出错：" + ex.Message);
            }
        }

        public static int GetMapRate(Map map)
        {
            if (map?.Info == null) return Normal;
            return GetMapRate(map.Info.FileName);
        }

        public static int GetMapRate(string fileName)
        {
            long now = NowTicks;
            lock (Lock)
            {
                if (!string.IsNullOrEmpty(fileName) && _data.Maps.TryGetValue(fileName, out MapRec m) && m != null)
                {
                    if (m.ExpireUtcTicks == 0 || m.ExpireUtcTicks > now) return m.Rate <= 0 ? Normal : m.Rate;
                }
                if (_data.AllMaps != null && MapActive(_data.AllMaps, now)) return _data.AllMaps.Rate;
                return Normal;
            }
        }

        /// <summary>MAPKILLMONEXPRATE。map = 地图文件名或地图名，* = 所有地图。</summary>
        public static string SetMapRate(string map, int rate, long seconds)
        {
            if (string.IsNullOrWhiteSpace(map)) return "没写地图";
            rate = Math.Clamp(rate, 0, MaxRate);
            if (rate == 0) rate = Normal;
            long expire = seconds > 0 ? NowTicks + seconds * TimeSpan.TicksPerSecond : 0;
            map = map.Trim();

            lock (Lock)
            {
                if (map == "*")
                {
                    _data.Maps.Clear();
                    _data.AllMaps = rate == Normal ? null : new MapRec { Rate = rate, ExpireUtcTicks = expire };
                    return null;
                }

                string fileName = ResolveMap(map);
                if (fileName == null) return "找不到地图：" + map;
                //关掉单张图时，如果“所有地图”开着，要记一条 100 盖住它
                if (rate == Normal && (_data.AllMaps == null || !MapActive(_data.AllMaps, NowTicks))) _data.Maps.Remove(fileName);
                else _data.Maps[fileName] = new MapRec { Rate = rate, ExpireUtcTicks = expire };
                return null;
            }
        }

        private static string ResolveMap(string text)
        {
            if (Envir?.MapList == null) return text;
            foreach (Map m in Envir.MapList)
                if (m?.Info != null && string.Equals(m.Info.FileName, text, StringComparison.OrdinalIgnoreCase)) return m.Info.FileName;
            foreach (Map m in Envir.MapList)
                if (m?.Info != null && string.Equals(m.Info.Title, text, StringComparison.OrdinalIgnoreCase)) return m.Info.FileName;
            return Envir.MapList.Count == 0 ? text : null;
        }

        private static long Mul(long value, int rate) => rate == Normal ? value : Math.Max(0, value * rate / Normal);

        /// <summary>PlayerObject.WinExp：地图倍数和个人倍数（杀怪经验，GainExp 之前）。</summary>
        public static int ApplyKillExp(PlayerObject killer, int exp)
        {
            if (!Enabled || killer == null || exp <= 0) return exp;
            long v = Mul(exp, GetMapRate(killer.CurrentMap));
            if (!GroupUseOwnRate || killer.GroupMembers == null) v = Mul(v, GetRate(killer, RateKind.Exp));
            return (int)Math.Min(int.MaxValue, v);
        }

        /// <summary>组队时每个队员自己那份再乘自己的个人倍数（GroupUseOwnRate=1）。</summary>
        public static uint ApplyMemberExp(PlayerObject killer, PlayerObject member, uint exp)
        {
            if (!Enabled || !GroupUseOwnRate || killer?.GroupMembers == null || member == null) return exp;
            return (uint)Math.Min(uint.MaxValue, Mul(exp, GetRate(member, RateKind.Exp)));
        }

        /// <summary>英雄那份：地图倍数 + （可选）主人个人倍数。</summary>
        public static int ApplyHeroExp(PlayerObject owner, int exp)
        {
            if (!Enabled || owner == null || exp <= 0) return exp;
            long v = Mul(exp, GetMapRate(owner.CurrentMap));
            if (HeroFollowOwnerExp) v = Mul(v, GetRate(owner, RateKind.Exp));
            return (int)Math.Min(int.MaxValue, v);
        }

        /// <summary>HumanObject / MonsterObject.Attacked：攻击者是玩家时乘攻击倍数（防御之前）。</summary>
        public static int ApplyPower(MapObject attacker, int damage)
        {
            if (!Enabled || damage <= 0 || attacker is not PlayerObject player) return damage;
            int rate = GetRate(player, RateKind.Power);
            if (rate == Normal) return damage;
            return (int)Math.Min(int.MaxValue, Mul(damage, rate));
        }

        private static PlayerObject OwnerPlayer(MapObject ob) => ob switch
        {
            PlayerObject p => p,
            HeroObject h => h.Owner,
            _ => null
        };

        /// <summary>
        /// MonsterObject.Drop：把爆率倍数折进“物品掉率%”。原公式 几率 × (1 - 掉率%/100)，
        /// 乘倍数后 = 几率 × (1 - 掉率%/100) × 100/倍数，所以新的掉率% = 100 - (100 - 掉率%) × 100 / 倍数。
        /// </summary>
        public static int ApplyBurst(MapObject owner, int itemDropPercent)
        {
            if (!Enabled) return itemDropPercent;
            PlayerObject player = OwnerPlayer(owner);
            if (player == null) return itemDropPercent;
            int rate = GetRate(player, RateKind.Burst);
            if (rate == Normal || rate <= 0) return itemDropPercent;
            int baseKeep = 100 - Math.Max(0, Math.Min(99, itemDropPercent)); //原来剩下的百分比
            double keep = baseKeep * (double)Normal / rate;
            return (int)Math.Round(100 - keep);
        }

        public static int ApplyBurstGold(MapObject owner, int goldPercent)
        {
            if (!Enabled || !BurstAffectGold) return goldPercent;
            PlayerObject player = OwnerPlayer(owner);
            if (player == null) return goldPercent;
            int rate = GetRate(player, RateKind.Burst);
            if (rate <= Normal) return goldPercent;
            return goldPercent + (rate - Normal);
        }

        #endregion

        #region 上下线、每秒检查

        public static void OnLogin(PlayerObject player)
        {
            if (player?.Info == null) return;
            long now = NowTicks;
            lock (Lock)
            {
                PlayerRec rec = Rec(player, false);
                if (rec == null) return;
                for (int i = 0; i < 3; i++)
                {
                    RateRec r = rec.Rates[i];
                    if (!r.Active || !r.Paused) continue;
                    r.Paused = false;
                    r.ExpireUtcTicks = now + Math.Max(0, r.PausedMs) * TimeSpan.TicksPerMillisecond;
                    r.PausedMs = 0;
                }
            }
        }

        public static void OnLogout(PlayerObject player)
        {
            if (player?.Info == null) return;
            _softCloseDisabled.Remove(player.Info.Index);
            if (OfflineTick) return;
            long now = NowTicks;
            lock (Lock)
            {
                PlayerRec rec = Rec(player, false);
                if (rec == null) return;
                foreach (RateRec r in rec.Rates)
                {
                    if (!r.Active || r.Infinite || r.Paused) continue;
                    r.PausedMs = RemainMs(r, now);
                    r.Paused = true;
                }
            }
        }

        private static readonly Dictionary<int, long> _nextCheck = new Dictionary<int, long>();

        /// <summary>PlayerObject.Process 每帧调用，自己限速到每秒一次：到期的倍率清掉并提示。</summary>
        public static void Process(PlayerObject player)
        {
            if (player?.Info == null) return;
            int key = player.Info.Index;
            if (_nextCheck.TryGetValue(key, out long next) && Envir.Time < next) return;
            _nextCheck[key] = Envir.Time + Settings.Second;

            List<RateKind> ended = null;
            long now = NowTicks;
            lock (Lock)
            {
                PlayerRec rec = Rec(player, false);
                if (rec == null) return;
                for (int i = 0; i < 3; i++)
                {
                    RateRec r = rec.Rates[i];
                    if (!r.Active || r.Infinite || r.Paused || r.ExpireUtcTicks > now) continue;
                    rec.Rates[i] = new RateRec();
                    (ended ??= new List<RateKind>()).Add((RateKind)i);
                }
            }

            if (ended == null) return;
            foreach (RateKind kind in ended)
            {
                SyncIcon(player, kind, 0);
                string msg = EndMessage[(int)kind];
                if (!string.IsNullOrWhiteSpace(msg)) player.ReceiveChat(msg, ChatType.Hint);
            }
        }

        #endregion

        #region 管人

        private enum PendingType { Kick, Logout }
        private static readonly List<(PendingType Type, PlayerObject Player)> _pending = new List<(PendingType, PlayerObject)>();

        /// <summary>Envir.Process 每帧调用：执行排队的踢人和小退。</summary>
        public static void ProcessPending()
        {
            if (_pending.Count == 0) return;
            var list = _pending.ToList();
            _pending.Clear();

            foreach (var (type, player) in list)
            {
                if (player?.Connection == null || player.Node == null) continue;
                try
                {
                    if (type == PendingType.Kick) player.Connection.SendDisconnect(4);
                    else ForceLogout(player);
                }
                catch (Exception ex)
                {
                    MessageQueue.Enqueue((type == PendingType.Kick ? "KICK" : "LOGOUT") + " 出错：" + ex.Message);
                }
            }
        }

        public static void Kick(PlayerObject player)
        {
            if (player == null) return;
            if (_pending.Any(x => x.Player == player && x.Type == PendingType.Kick)) return;
            _pending.Add((PendingType.Kick, player));
        }

        public static int KickAll()
        {
            int n = 0;
            foreach (PlayerObject p in Envir.Players.ToList())
            {
                Kick(p);
                n++;
            }
            return n;
        }

        public static void Logout(PlayerObject player)
        {
            if (player == null) return;
            if (_pending.Any(x => x.Player == player)) return;
            _pending.Add((PendingType.Logout, player));
        }

        /// <summary>强制小退：和客户端点小退一样，但不看战斗时间、不跑 [@SoftClose]。</summary>
        private static void ForceLogout(PlayerObject player)
        {
            var conn = player.Connection;
            if (conn == null || conn.Stage != GameStage.Game) return;
            player.LogTime = 0;
            _bypassSoftClose = true;
            try { conn.LogOut(); }
            finally { _bypassSoftClose = false; }
        }

        /// <summary>KILL 模式：0 死亡，1 不掉物品，2 提示 NPC 杀死，3 不掉物品 + 提示 NPC。</summary>
        public static void Kill(PlayerObject player, int mode, string npcName)
        {
            if (player == null || player.Dead || player.Node == null) return;
            bool noDrop = mode == 1 || mode == 3;
            bool showNpc = mode == 2 || mode == 3;

            player.LastHitter = null;
            if (noDrop) _noDropOnce.Add(player.Info.Index);
            try
            {
                player.Die();
            }
            finally
            {
                _noDropOnce.Remove(player.Info.Index);
            }

            if (showNpc && player.Dead && KillShowNPCName && !string.IsNullOrWhiteSpace(KillMessage))
                player.ReceiveChat(string.Format(KillMessage, string.IsNullOrWhiteSpace(npcName) ? "NPC" : npcName), ChatType.System);
        }

        private static readonly HashSet<int> _noDropOnce = new HashSet<int>();

        /// <summary>PlayerObject.Die：KILL 1 / KILL 3 这次死亡什么都不掉。</summary>
        public static bool SkipDeathDrop(PlayerObject player) => player?.Info != null && _noDropOnce.Contains(player.Info.Index);

        public static bool Realive(PlayerObject player)
        {
            if (player == null || !player.Dead || player.Node == null) return false;
            player.RefreshStats();
            player.Revive(player.Stats[Stat.HP], true);
            player.ChangeMP(player.Stats[Stat.MP] - player.MP);
            return true;
        }

        /// <summary>GOHOME [1]。返回 null = 成功。</summary>
        public static string GoHome(PlayerObject player, bool force)
        {
            if (player == null || player.Node == null) return "没有玩家";
            if (player.Dead) return "人已经死了";
            if (!force)
            {
                if (player.CurrentPoison.HasFlag(PoisonType.Paralysis) || player.CurrentPoison.HasFlag(PoisonType.LRParalysis) || player.CurrentPoison.HasFlag(PoisonType.Frozen))
                    return "麻痹或冰冻中";
                if (player.CurrentMap?.Info?.NoTownTeleport == true) return "这张地图禁止回城";
            }

            Map map = Envir.GetMap(player.BindMapIndex);
            if (map == null) return "回城地图不存在";
            if (!player.Teleport(map, player.BindLocation)) return "回城点走不过去";
            return null;
        }

        #endregion

        #region 禁止小退 [@SoftClose]

        private static readonly HashSet<int> _softCloseDisabled = new HashSet<int>();
        private static readonly HashSet<int> _inSoftClose = new HashSet<int>();
        private static bool _bypassSoftClose;

        /// <summary>DIABLESOFTCLOSE：只在 [@SoftClose] 页面里有用。</summary>
        public static bool DisableSoftClose(PlayerObject player)
        {
            if (player?.Info == null || !_inSoftClose.Contains(player.Info.Index)) return false;
            _softCloseDisabled.Add(player.Info.Index);
            return true;
        }

        /// <summary>MirConnection.LogOut：客户端点小退时先跑 [@SoftClose]，页面里写了 DIABLESOFTCLOSE 就不让小退。返回 false = 不让。</summary>
        public static bool AllowSoftClose(PlayerObject player)
        {
            if (_bypassSoftClose || !SoftCloseTrigger || player?.Info == null || player.Node == null) return true;
            NPCScript script = Envir?.DefaultNPC;
            if (script == null) return true;

            int key = player.Info.Index;
            _softCloseDisabled.Remove(key);
            _inSoftClose.Add(key);
            try
            {
                if (!script.CallTrigger(player, "[@SoftClose]")) script.CallTrigger(player, "[@_SoftClose]");
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("[@SoftClose] 执行出错：" + ex.Message);
            }
            finally
            {
                _inSoftClose.Remove(key);
            }

            if (!_softCloseDisabled.Remove(key)) return true;
            if (!string.IsNullOrWhiteSpace(SoftCloseMessage)) player.ReceiveChat(SoftCloseMessage, ChatType.System);
            return false;
        }

        #endregion

        #region 变量

        private static readonly string[] SimpleTokens =
        {
            "<$KILLMONEXPRATETIME>", "<$KILLMONEXPRATE>", "<$POWERRATETIME>", "<$POWERRATE>",
            "<$KILLMONBURSTRATETIME>", "<$KILLMONBURSTRATE>", "<$MAPKILLMONEXPRATE>"
        };

        public static string ReplaceTokens(PlayerObject player, string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf("<$", StringComparison.Ordinal) < 0) return text;
            if (text.IndexOf("RATE", StringComparison.OrdinalIgnoreCase) < 0) return text;

            foreach (string token in SimpleTokens)
            {
                int idx = text.IndexOf(token, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) continue;
                string value = token.ToUpperInvariant() switch
                {
                    "<$KILLMONEXPRATE>" => GetRate(player, RateKind.Exp).ToString(),
                    "<$KILLMONEXPRATETIME>" => GetRemainSeconds(player, RateKind.Exp).ToString(),
                    "<$POWERRATE>" => GetRate(player, RateKind.Power).ToString(),
                    "<$POWERRATETIME>" => GetRemainSeconds(player, RateKind.Power).ToString(),
                    "<$KILLMONBURSTRATE>" => GetRate(player, RateKind.Burst).ToString(),
                    "<$KILLMONBURSTRATETIME>" => GetRemainSeconds(player, RateKind.Burst).ToString(),
                    _ => GetMapRate(player?.CurrentMap).ToString(),
                };
                text = ReplaceAll(text, token, value);
            }

            //<$MAPKILLMONEXPRATE(地图)>
            const string head = "<$MAPKILLMONEXPRATE(";
            int start;
            while ((start = text.IndexOf(head, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                int end = text.IndexOf(")>", start + head.Length, StringComparison.Ordinal);
                if (end < 0) break;
                string map = text.Substring(start + head.Length, end - start - head.Length).Trim();
                string file = map == "*" ? null : ResolveMap(map);
                string value = (file == null && map != "*") ? Normal.ToString() : GetMapRate(file ?? string.Empty).ToString();
                text = text.Substring(0, start) + value + text.Substring(end + 2);
            }

            return text;
        }

        private static string ReplaceAll(string text, string token, string value)
        {
            int idx;
            while ((idx = text.IndexOf(token, StringComparison.OrdinalIgnoreCase)) >= 0)
                text = text.Substring(0, idx) + value + text.Substring(idx + token.Length);
            return text;
        }

        #endregion

        #region GM 命令

        /// <summary>@倍率 [角色名]：看个人倍率；GM @重载倍率；GM @设倍率 角色名 经验|攻击|爆率 倍率 秒数；GM @地图倍率 地图 倍率 [秒数]</summary>
        public static bool ProcessCommand(PlayerObject player, string[] parts)
        {
            if (parts == null || parts.Length == 0) return false;
            switch (parts[0])
            {
                case "倍率":
                    {
                        PlayerObject target = player;
                        if (parts.Length >= 2 && player.IsGM)
                        {
                            target = Envir.GetPlayer(parts[1]);
                            if (target == null) { player.ReceiveChat("找不到在线玩家：" + parts[1], ChatType.System); return true; }
                        }
                        foreach (string line in Describe(target)) player.ReceiveChat(line, ChatType.System);
                        return true;
                    }
                case "重载倍率":
                    if (!player.IsGM) return false;
                    Load();
                    player.ReceiveChat("已重载 Configs\\GomAdminRates.ini", ChatType.System);
                    return true;
                case "设倍率":
                    {
                        if (!player.IsGM) return false;
                        if (parts.Length < 5 || !TryParseKind(parts[2], out RateKind kind) || !int.TryParse(parts[3], out int rate) || !long.TryParse(parts[4], out long sec))
                        {
                            player.ReceiveChat("用法：@设倍率 角色名 经验|攻击|爆率 倍率(200=2倍) 秒数(0取消,-1永久)", ChatType.System);
                            return true;
                        }
                        PlayerObject target = Envir.GetPlayer(parts[1]);
                        if (target == null) { player.ReceiveChat("找不到在线玩家：" + parts[1], ChatType.System); return true; }
                        SetRate(target, kind, rate, sec, false);
                        player.ReceiveChat(string.Format("{0} 的{1}：{2}，剩余 {3} 秒", target.Name, KindName(kind), GetRate(target, kind), GetRemainSeconds(target, kind)), ChatType.System);
                        return true;
                    }
                case "地图倍率":
                    {
                        if (!player.IsGM) return false;
                        if (parts.Length < 3 || !int.TryParse(parts[2], out int rate))
                        {
                            player.ReceiveChat("用法：@地图倍率 地图(*=所有) 倍率(200=2倍,0关) [秒数]", ChatType.System);
                            return true;
                        }
                        long sec = parts.Length >= 4 && long.TryParse(parts[3], out long s) ? s : 0;
                        string err = SetMapRate(parts[1], rate, sec);
                        player.ReceiveChat(err ?? string.Format("地图 {0} 杀怪经验倍数设为 {1}", parts[1], rate), ChatType.System);
                        return true;
                    }
            }
            return false;
        }

        public static bool TryParseKind(string text, out RateKind kind)
        {
            switch ((text ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "经验": case "EXP": case "KILLMONEXPRATE": kind = RateKind.Exp; return true;
                case "攻击": case "POWER": case "POWERRATE": kind = RateKind.Power; return true;
                case "爆率": case "BURST": case "KILLMONBURSTRATE": kind = RateKind.Burst; return true;
            }
            kind = RateKind.Exp;
            return false;
        }

        public static List<string> Describe(PlayerObject player)
        {
            var list = new List<string> { "—— " + player.Name + " 的倍率 ——" };
            foreach (RateKind kind in new[] { RateKind.Exp, RateKind.Power, RateKind.Burst })
            {
                int rate = GetRate(player, kind);
                long sec = GetRemainSeconds(player, kind);
                list.Add(string.Format("{0}：{1}（{2} 倍）{3}", KindName(kind), rate, (rate / 100.0).ToString("0.##"),
                    rate == Normal ? string.Empty : (sec >= InfiniteSeconds ? "，永久" : "，剩余 " + sec + " 秒")));
            }
            int mapRate = GetMapRate(player.CurrentMap);
            list.Add(string.Format("当前地图 {0} 杀怪经验倍数：{1}（{2} 倍）", player.CurrentMap?.Info?.FileName, mapRate, (mapRate / 100.0).ToString("0.##")));
            return list;
        }

        #endregion
    }
}
