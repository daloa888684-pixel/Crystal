using System.Drawing;
using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    /// <summary>
    /// BOSS 公告：BOSS 刷新全服公告、刷新前倒计时提醒、BOSS 被谁击杀的全服公告，以及 @BOSS 查询刷新时间。
    /// 配置：Configs\BossNotice.ini（开关、倒计时、显示地图坐标、公告格式和颜色）
    ///       Configs\BossList.txt（哪些怪算 BOSS，一行一个怪物名，可写 怪物名=公告里显示的名字）
    /// </summary>
    public static class BossNotice
    {
        private static Envir Envir => Envir.Main;
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        public static bool Enabled = true;
        public static bool SpawnNotice = true;
        public static bool KillNotice = true;
        public static bool ShowMap = true;
        public static bool ShowCoords = true;
        public static int StartupQuiet = 120;           //开服后多少秒内不发刷新公告（开服时所有 BOSS 一起刷）
        public static int AutoMinLevel = 0;             //怪物等级 >= 这个值自动算 BOSS，0 = 不用
        public static int QueryMaxLines = 30;
        public static bool QueryShowCoords = true;
        public static List<int> CountdownMinutes = new List<int> { 5, 1 };
        public static ChatType SpawnChatType = ChatType.Announcement;
        public static ChatType CountdownChatType = ChatType.System2;
        public static ChatType KillChatType = ChatType.Announcement;
        public static string SpawnFormat = "【BOSS】{boss} 已在 {where} 刷新，勇士们快去挑战！";
        public static string CountdownFormat = "【BOSS】{boss} 将在 {minutes} 分钟后于 {where} 刷新！";
        public static string KillFormat = "【BOSS】{boss} 被 {killer} 击杀于 {where}！";
        public static string HiddenPlace = "神秘之地";

        private static readonly Dictionary<string, string> BossNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int, bool> BossCache = new Dictionary<int, bool>();

        private class CountdownState
        {
            public long Target;
            public HashSet<int> Done = new HashSet<int>();
        }

        private static List<MapRespawn> _bossRespawns = new List<MapRespawn>();
        private static readonly Dictionary<MapRespawn, CountdownState> _countdown = new Dictionary<MapRespawn, CountdownState>();
        private static long _nextCheck, _nextRebuild, _firstProcessTime;

        private static string ConfigFile => Path.Combine(Settings.ConfigPath, "BossNotice.ini");
        private static string ListFile => Path.Combine(Settings.ConfigPath, "BossList.txt");

        #region 配置
        public static void LoadConfig()
        {
            if (!File.Exists(ConfigFile))
                WriteDefaultConfig();

            InIReader reader = new InIReader(ConfigFile);

            Enabled = reader.ReadBoolean("General", "Enabled", true);
            SpawnNotice = reader.ReadBoolean("General", "SpawnNotice", true);
            KillNotice = reader.ReadBoolean("General", "KillNotice", true);
            ShowMap = reader.ReadBoolean("General", "ShowMap", true);
            ShowCoords = reader.ReadBoolean("General", "ShowCoords", true);
            StartupQuiet = Math.Max(0, reader.ReadInt32("General", "StartupQuiet", 120));
            AutoMinLevel = Math.Max(0, reader.ReadInt32("General", "AutoMinLevel", 0));

            CountdownMinutes = new List<int>();
            foreach (string part in reader.ReadString("General", "Countdown", "5,1").Split(new[] { ',', '，', ';' }, StringSplitOptions.RemoveEmptyEntries))
                if (int.TryParse(part.Trim(), out int minute) && minute > 0 && !CountdownMinutes.Contains(minute))
                    CountdownMinutes.Add(minute);
            CountdownMinutes.Sort((a, b) => b.CompareTo(a));

            QueryMaxLines = Math.Max(1, reader.ReadInt32("Query", "MaxLines", 30));
            QueryShowCoords = reader.ReadBoolean("Query", "ShowCoords", true);

            SpawnChatType = ParseChatType(reader.ReadString("Format", "SpawnColour", "Announcement"), ChatType.Announcement);
            CountdownChatType = ParseChatType(reader.ReadString("Format", "CountdownColour", "System2"), ChatType.System2);
            KillChatType = ParseChatType(reader.ReadString("Format", "KillColour", "Announcement"), ChatType.Announcement);
            SpawnFormat = reader.ReadString("Format", "Spawn", SpawnFormat);
            CountdownFormat = reader.ReadString("Format", "Countdown", CountdownFormat);
            KillFormat = reader.ReadString("Format", "Kill", KillFormat);
            HiddenPlace = reader.ReadString("Format", "HiddenPlace", HiddenPlace);

            LoadBossList();
            // 首次启动时设置先于怪物库读取，等库加载完成再按编号核对。运行中重载则在此同步刷新。
            if (Envir.MonsterInfoList.Count > 0) BossPlay.Load(Envir);

            BossCache.Clear();
            _nextRebuild = 0;

            MessageQueue.Enqueue($"BOSS 公告：{(Enabled ? "开启" : "关闭")}，名单 {BossNames.Count} 个{(AutoMinLevel > 0 ? $"，等级 >= {AutoMinLevel} 的怪也算" : string.Empty)}。");
        }

        private static void WriteDefaultConfig()
        {
            File.WriteAllLines(ConfigFile, new[]
            {
                "; BOSS 公告配置（改完重启服务端生效）。哪些怪算 BOSS 写在 BossList.txt。",
                "; Enabled=总开关  SpawnNotice=刷新公告  KillNotice=击杀公告",
                "; ShowMap=公告里显示地图名  ShowCoords=公告里显示坐标（关掉就只说地图，关掉 ShowMap 就显示 HiddenPlace）",
                "; Countdown=刷新前几分钟提醒，逗号分隔，比如 10,5,1；留空或 0 = 不提醒",
                "; StartupQuiet=开服后多少秒内不发刷新公告（开服时所有 BOSS 会一起刷）",
                "; AutoMinLevel=怪物等级大于等于这个值也自动算 BOSS，0 = 只按名单",
                "; [Query] @BOSS 查询：MaxLines=最多显示几行  ShowCoords=是否显示坐标",
                "; [Format] 公告文字，可用 {boss}=BOSS名 {map}=地图名 {x},{y}=坐标 {where}=地图+坐标 {killer}=击杀者 {minutes}=分钟数",
                ";          文字里不要写等号。颜色可选：Announcement(屏幕上方滚动+蓝色) System(红) System2(暗红) Hint(绿) Shout(黄) Shout2(绿底) Shout3(紫底)",
                "[General]",
                "Enabled=True",
                "SpawnNotice=True",
                "KillNotice=True",
                "ShowMap=True",
                "ShowCoords=True",
                "Countdown=5,1",
                "StartupQuiet=120",
                "AutoMinLevel=0",
                "",
                "[Query]",
                "MaxLines=30",
                "ShowCoords=True",
                "",
                "[Format]",
                "Spawn=【BOSS】{boss} 已在 {where} 刷新，勇士们快去挑战！",
                "Countdown=【BOSS】{boss} 将在 {minutes} 分钟后于 {where} 刷新！",
                "Kill=【BOSS】{boss} 被 {killer} 击杀于 {where}！",
                "HiddenPlace=神秘之地",
                "SpawnColour=Announcement",
                "CountdownColour=System2",
                "KillColour=Announcement",
            });
        }

        private static void LoadBossList()
        {
            BossNames.Clear();

            if (!File.Exists(ListFile))
            {
                File.WriteAllLines(ListFile, new[]
                {
                    "# BOSS 名单：一行一个怪物名（英文内部名或中文显示名都可以），# 开头是注释。改完重启服务端生效。",
                    "# 想让公告里显示别的名字就写 怪物名=公告名。",
                    "# 例子：",
                    "# 沃玛教主",
                    "# 祖玛教主",
                    "# 赤月恶魔=【赤月】赤月恶魔",
                    "# ZumaKing",
                });
                return;
            }

            foreach (string raw in File.ReadAllLines(ListFile))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;

                string name = line, alias = string.Empty;
                int idx = line.IndexOf('=');
                if (idx > 0)
                {
                    name = line.Substring(0, idx).Trim();
                    alias = line.Substring(idx + 1).Trim();
                }

                if (name.Length > 0) BossNames[name] = alias;
            }
        }

        private static ChatType ParseChatType(string value, ChatType fallback)
        {
            if (!string.IsNullOrWhiteSpace(value) && Enum.TryParse(value.Trim(), true, out ChatType type)) return type;
            return fallback;
        }
        #endregion

        #region 判断 / 文字
        public static bool IsBoss(MonsterInfo info)
        {
            if (!Enabled) return false;
            return InList(info);
        }

        /// <summary>在不在 BOSS 名单里（不看公告总开关）。BOSS 倒计时（BossTimer.cs）也用这份名单。</summary>
        public static bool InList(MonsterInfo info)
        {
            if (info == null) return false;
            if (BossCache.TryGetValue(info.Index, out bool cached)) return cached;

            bool boss = Listed(info, out _) ||
                        (AutoMinLevel > 0 && info.Level >= AutoMinLevel);

            BossCache[info.Index] = boss;
            return boss;
        }

        // 名单上的名字正好是某只怪的内部名时，只认那一只。不是内部名，才按去掉编号的显示名比。
        private static bool Listed(MonsterInfo info, out string alias)
        {
            if (BossNames.TryGetValue(info.Name, out alias)) return true;
            if (ByDisplayName(info.GameName, out alias)) return true;
            return info.LegacyGameName is { } old && ByDisplayName(old, out alias);

            static bool ByDisplayName(string shown, out string value) =>
                BossNames.TryGetValue(shown, out value) &&
                !Envir.MonsterInfoList.Exists(other => string.Equals(other.Name, shown, StringComparison.OrdinalIgnoreCase));
        }

        public static string BossName(MonsterInfo info)
        {
            if (Listed(info, out string alias) && !string.IsNullOrEmpty(alias))
                return alias;
            return info.GameName;
        }

        private static string Where(Map map, Point location, bool showCoords)
        {
            if (!ShowMap || map == null) return HiddenPlace;
            string title = map.Info.GameTitle;
            return showCoords ? $"{title}({location.X},{location.Y})" : title;
        }

        private static string Format(string format, string boss, Map map, Point location, string killer = "", int minutes = 0)
        {
            return format
                .Replace("{boss}", boss)
                .Replace("{map}", ShowMap && map != null ? map.Info.GameTitle : HiddenPlace)
                .Replace("{x}", location.X.ToString())
                .Replace("{y}", location.Y.ToString())
                .Replace("{where}", Where(map, location, ShowCoords))
                .Replace("{killer}", killer)
                .Replace("{minutes}", minutes.ToString());
        }

        private static void Broadcast(string message, ChatType type)
        {
            Envir.Broadcast(new S.Chat { Message = message, Type = type });
        }
        #endregion

        #region 事件入口
        //MapRespawn.Spawn 成功后调用
        public static void OnSpawned(MonsterObject monster, MapRespawn respawn)
        {
            if (!Enabled || !SpawnNotice || monster?.Info == null) return;
            if (respawn?.Map != null && respawn.Map.DungeonInstance) return; //副本里的怪不算世界 BOSS（合并 #18 副本）
            if (!IsBoss(monster.Info)) return;

            _countdown.Remove(respawn);

            //开服时所有 BOSS 一起刷，不刷屏
            if (_firstProcessTime == 0 || Envir.Time < _firstProcessTime + StartupQuiet * Settings.Second) return;

            Broadcast(Format(SpawnFormat, BossName(monster.Info), monster.CurrentMap, monster.CurrentLocation), SpawnChatType);
        }

        //MonsterObject.Die 调用
        public static void OnDied(MonsterObject monster)
        {
            if (!Enabled || !KillNotice || monster?.Info == null || monster.Master != null) return;
            if (monster.CurrentMap != null && monster.CurrentMap.DungeonInstance) return; //副本里的怪不算世界 BOSS（合并 #18 副本）
            string notice = BossPlay.For(monster.Info)?.KillNotice;
            if (notice == "关" || notice == null && !IsBoss(monster.Info)) return;

            string killer = KillerName(monster.EXPOwner) ?? KillerName(monster.LastHitter);
            if (killer == null) return; //没人打死（比如被 GM 清掉、自然消失），不公告

            string format = notice is null or "开" ? KillFormat : notice;
            if (notice != null && (!ShowMap || !ShowCoords))
                format = format.Replace("{x}", HiddenPlace).Replace("{y}", HiddenPlace);
            Broadcast(Format(format, BossName(monster.Info), monster.CurrentMap, monster.CurrentLocation, killer), KillChatType);
        }

        private static string KillerName(MapObject ob)
        {
            switch (ob)
            {
                case PlayerObject player:
                    return player.Name;
                case HeroObject hero:
                    return hero.Owner != null ? hero.Owner.Name : hero.Name;
                case MonsterObject pet when pet.Master is PlayerObject master:
                    return master.Name;
                default:
                    return null;
            }
        }

        //Envir.Process 每帧调用，内部每秒检查一次倒计时
        public static void Process()
        {
            if (_firstProcessTime == 0) _firstProcessTime = Envir.Time;
            if (!Enabled || Envir.Time < _nextCheck) return;
            _nextCheck = Envir.Time + Settings.Second;

            if (Envir.Time >= _nextRebuild)
            {
                _nextRebuild = Envir.Time + Settings.Minute;
                RebuildList();
            }

            if (CountdownMinutes.Count == 0) return;

            for (int i = 0; i < _bossRespawns.Count; i++)
            {
                MapRespawn respawn = _bossRespawns[i];

                if (IsAlive(respawn))
                {
                    _countdown.Remove(respawn);
                    continue;
                }

                long next = NextSpawnTime(respawn);
                if (next <= 0) continue;

                long remain = next - Envir.Time;
                if (remain <= 0) continue;

                if (!_countdown.TryGetValue(respawn, out CountdownState state) || state.Target != next)
                {
                    state = new CountdownState { Target = next };
                    _countdown[respawn] = state;
                }

                foreach (int minute in CountdownMinutes)
                {
                    if (state.Done.Contains(minute)) continue;

                    long point = minute * Settings.Minute;
                    if (remain > point) continue;

                    state.Done.Add(minute);
                    //BOSS 死的时候离刷新已经不到这个时间了，就不报这一档（只在刚到点的 30 秒内报）
                    if (remain < point - 30 * Settings.Second) continue;

                    Broadcast(Format(CountdownFormat, BossName(respawn.Monster), respawn.Map, respawn.Info.Location, minutes: minute), CountdownChatType);
                }
            }
        }

        private static void RebuildList()
        {
            List<MapRespawn> list = new List<MapRespawn>();

            foreach (Map map in Envir.MapList)
            {
                if (map.DungeonInstance) continue; //副本复制出来的地图不进 BOSS 列表（合并 #18 副本）
                foreach (MapRespawn respawn in map.Respawns)
                    if (respawn.Monster != null && IsBoss(respawn.Monster))
                        list.Add(respawn);
            }

            _bossRespawns = list;

            foreach (MapRespawn old in _countdown.Keys.Where(x => !list.Contains(x)).ToList())
                _countdown.Remove(old);
        }

        private static bool IsAlive(MapRespawn respawn)
        {
            return respawn.Count >= respawn.Info.Count * Envir.SpawnMultiplier;
        }

        //下次刷新的时间点（Envir.Time 毫秒），算不出来返回 0
        public static long NextSpawnTime(MapRespawn respawn)
        {
            if (respawn.Info.RespawnTicks == 0)
                return respawn.RespawnTime;

            RespawnTimer timer = Envir.RespawnTick;
            if (timer.CurrentTickcounter >= respawn.NextSpawnTick) return Envir.Time;

            ulong ticks = respawn.NextSpawnTick - timer.CurrentTickcounter;
            return timer.LastTick + (long)ticks * timer.CurrentDelay;
        }
        #endregion

        #region @BOSS 查询
        public static void ShowList(PlayerObject player)
        {
            if (!Enabled)
            {
                player.ReceiveChat(Text(ServerTextKeys.BossNoticeDisabled), ChatType.System);
                return;
            }

            if (_bossRespawns.Count == 0) RebuildList();

            if (_bossRespawns.Count == 0)
            {
                player.ReceiveChat(Text(ServerTextKeys.BossListEmpty), ChatType.System);
                return;
            }

            player.ReceiveChat(Text(ServerTextKeys.BossListHeader), ChatType.Hint);

            //同一张地图同一种 BOSS 只显示一行，按刷新时间先后排
            var rows = _bossRespawns
                .GroupBy(x => new { x.Map, x.Monster.Index })
                .Select(g =>
                {
                    MapRespawn first = g.First();
                    int alive = g.Sum(x => Math.Max(0, x.Count));
                    long next = alive > 0 ? 0 : g.Select(NextSpawnTime).Where(t => t > 0).DefaultIfEmpty(0).Min();
                    return new { first, alive, next };
                })
                .OrderBy(x => x.alive > 0 ? 0 : 1)
                .ThenBy(x => x.next)
                .ToList();

            int shown = 0;
            foreach (var row in rows)
            {
                if (shown >= QueryMaxLines)
                {
                    player.ReceiveChat(string.Format(Text(ServerTextKeys.BossListMore), rows.Count - shown), ChatType.Hint);
                    break;
                }

                string name = BossName(row.first.Monster);
                string where = Where(row.first.Map, row.first.Info.Location, QueryShowCoords && ShowCoords);
                string line;

                if (row.alive > 0)
                    line = string.Format(Text(ServerTextKeys.BossListAlive), name, where);
                else if (row.next > Envir.Time)
                {
                    long seconds = (row.next - Envir.Time + 999) / 1000;
                    line = string.Format(Text(ServerTextKeys.BossListRespawnIn), name, where, seconds / 60, seconds % 60);
                }
                else
                    line = string.Format(Text(ServerTextKeys.BossListSoon), name, where);

                player.ReceiveChat(line, ChatType.Hint);
                shown++;
            }
        }
        #endregion

        private static string Text(ServerTextKeys key)
        {
            return GameLanguage.ServerTextMap.GetLocalization(key);
        }
    }
}
