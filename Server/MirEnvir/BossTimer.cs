using System.Drawing;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    /// <summary>
    /// BOSS 刷新倒计时（feature: claude/boss-timer）。
    /// - 记录每个 BOSS 刷怪点最近一次死亡时间和击杀者，算出下次刷新还剩多久（刷新时间直接取原版刷怪计时，不另起计时）。
    /// - 玩家：@BOSS 打开 BOSS 时间界面（或在聊天框列出，看配置），界面里每秒倒数。
    /// - 脚本：#IF 里 CHKBOSSTIME / CHKBOSSALIVE，文字和变量里 &lt;$BOSSTIME(名字)&gt; 等标签，#ACT 里 OPENBOSSTIMER 打开界面。
    /// 哪些怪算 BOSS 沿用 BOSS 公告的 Configs\BossList.txt；刷新/击杀/提前几分钟的全服公告沿用 Configs\BossNotice.ini。
    /// 本功能自己的配置：Configs\BossTimer.ini。
    /// </summary>
    public static class BossTimer
    {
        private static Envir Envir => Envir.Main;
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        public static bool Enabled = true;
        public static string AtBossMode = "Window";   //Window / Chat / Both
        public static int MaxRows = 100;
        public static int RefreshCooldown = 2;         //秒，界面里点刷新的间隔
        public static bool ShowKiller = true;
        public static bool ShowKillTime = true;
        public static bool ScriptEnabled = true;
        public static string Title = "BOSS 刷新时间";

        private class DeathRecord
        {
            public DateTime Time;
            public string Killer = string.Empty;
        }

        private static readonly Dictionary<MapRespawn, DeathRecord> _deaths = new Dictionary<MapRespawn, DeathRecord>();
        private static List<MapRespawn> _respawns = new List<MapRespawn>();
        private static long _nextRebuild;
        private static readonly Dictionary<uint, long> _nextRequest = new Dictionary<uint, long>();

        private static string ConfigFile => Path.Combine(Settings.ConfigPath, "BossTimer.ini");

        #region 配置
        public static void LoadConfig()
        {
            try
            {
                if (!File.Exists(ConfigFile))
                    WriteDefaultConfig();

                InIReader reader = new InIReader(ConfigFile);

                Enabled = reader.ReadBoolean("General", "Enabled", true);
                AtBossMode = reader.ReadString("Query", "AtBossMode", "Window").Trim();
                if (AtBossMode.ToUpperInvariant() is not ("CHAT" or "WINDOW" or "BOTH"))
                {
                    reader.ReportInvalid("Query", "AtBossMode", "显示方式须为 Window、Chat 或 Both");
                    AtBossMode = "Window";
                }
                MaxRows = reader.ReadBoundedInt("Query", "MaxRows", 100, 1, 500);
                RefreshCooldown = reader.ReadBoundedInt("Query", "RefreshCooldown", 2, 0, int.MaxValue);
                ShowKiller = reader.ReadBoolean("Query", "ShowKiller", true);
                ShowKillTime = reader.ReadBoolean("Query", "ShowKillTime", true);
                Title = reader.ReadString("Query", "Title", "BOSS 刷新时间");
                ScriptEnabled = reader.ReadBoolean("Script", "Enabled", true);
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("BOSS 倒计时：读 BossTimer.ini 出错，用默认值。" + ex.Message);
            }

            _nextRebuild = 0;
            MessageQueue.Enqueue($"BOSS 倒计时：{(Enabled ? "开启" : "关闭")}，@BOSS 显示方式 {AtBossMode}。");
        }

        private static void WriteDefaultConfig()
        {
            File.WriteAllLines(ConfigFile, new[]
            {
                "; BOSS 刷新倒计时配置（改完重启服务端生效）。",
                "; 哪些怪算 BOSS：写在 BossList.txt（和 BOSS 公告共用一份名单）。",
                "; 刷新公告、击杀公告、提前几分钟公告：在 BossNotice.ini 里设置（Countdown=10,5,1 这种）。",
                ";",
                "; [General] Enabled=总开关（关掉后 @BOSS 回到原来的聊天框文字列表，脚本标签返回 -1）",
                "; [Query]   AtBossMode=玩家输入 @BOSS 时怎么显示：Window=打开界面  Chat=聊天框文字  Both=两样都要",
                ";           （@BOSS窗口 总是打开界面，@BOSS文字 总是聊天框文字）",
                ";           MaxRows=界面最多显示几行  RefreshCooldown=界面里点刷新的最短间隔（秒）",
                ";           ShowKiller=显示上次击杀者  ShowKillTime=显示上次击杀时间  Title=界面标题",
                ";           地图名和坐标是否显示，跟 BossNotice.ini 的 ShowMap / ShowCoords 和 [Query] ShowCoords 走。",
                "; [Script]  Enabled=NPC 脚本能不能用 CHKBOSSTIME / CHKBOSSALIVE / <$BOSSTIME(名字)> 等",
                "[General]",
                "Enabled=True",
                "",
                "[Query]",
                "AtBossMode=Window",
                "MaxRows=100",
                "RefreshCooldown=2",
                "ShowKiller=True",
                "ShowKillTime=True",
                "Title=BOSS 刷新时间",
                "",
                "[Script]",
                "Enabled=True",
            });
        }
        #endregion

        #region 记录
        //MonsterObject.Die 调用（在 BossNotice.OnDied 后面）
        public static void OnDied(MonsterObject monster)
        {
            if (!Enabled || monster?.Info == null || monster.Master != null || monster.Respawn == null) return;
            if (!BossNotice.InList(monster.Info)) return;
            if (monster.CurrentMap != null && monster.CurrentMap.DungeonInstance) return; //副本里的怪不记（合并 #18 副本）

            _deaths[monster.Respawn] = new DeathRecord
            {
                Time = Envir.Now,
                Killer = KillerName(monster.EXPOwner) ?? KillerName(monster.LastHitter) ?? string.Empty,
            };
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

        private static List<MapRespawn> Respawns()
        {
            if (Envir.Time < _nextRebuild && _respawns.Count > 0) return _respawns;
            _nextRebuild = Envir.Time + Settings.Minute;

            List<MapRespawn> list = new List<MapRespawn>();
            foreach (Map map in Envir.MapList)
            {
                if (map.DungeonInstance) continue; //副本复制出来的地图不进 BOSS 时间表（合并 #18 副本）
                foreach (MapRespawn respawn in map.Respawns)
                    if (respawn.Monster != null && BossNotice.InList(respawn.Monster))
                        list.Add(respawn);
            }

            _respawns = list;

            foreach (MapRespawn old in _deaths.Keys.Where(x => !list.Contains(x)).ToList())
                _deaths.Remove(old);

            return _respawns;
        }
        #endregion

        #region 一行 BOSS 的状态
        private class Row
        {
            public MapRespawn First;
            public string Name;
            public int Alive;
            public long RemainSeconds;   //活着 = 0；死了 = 还剩几秒（到点了还没刷出来算 1）
            public DeathRecord LastDeath;
        }

        //同一张地图同一种 BOSS 合成一行（和 @BOSS 文字列表一样）
        private static List<Row> BuildRows()
        {
            return Respawns()
                .GroupBy(x => new { x.Map, x.Monster.Index })
                .Select(g =>
                {
                    MapRespawn first = g.First();
                    int alive = g.Sum(x => Math.Max(0, x.Count));
                    long remain = 0;
                    if (alive == 0)
                    {
                        long next = g.Select(BossNotice.NextSpawnTime).Where(t => t > 0).DefaultIfEmpty(0).Min();
                        remain = next > Envir.Time ? (next - Envir.Time + 999) / 1000 : 1;
                    }
                    DeathRecord last = g.Select(x => _deaths.TryGetValue(x, out DeathRecord d) ? d : null)
                        .Where(d => d != null).OrderByDescending(d => d.Time).FirstOrDefault();
                    return new Row { First = first, Name = BossNotice.BossName(first.Monster), Alive = alive, RemainSeconds = remain, LastDeath = last };
                })
                .OrderBy(x => x.Alive > 0 ? 0 : 1)
                .ThenBy(x => x.RemainSeconds)
                .ToList();
        }

        private static bool NameMatches(MapRespawn respawn, string name)
        {
            MonsterInfo info = respawn.Monster;
            return string.Equals(info.Name, name, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(info.GameName, name, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(BossNotice.BossName(info), name, StringComparison.OrdinalIgnoreCase);
        }

        private static bool MapMatches(Map map, string mapName)
        {
            if (string.IsNullOrEmpty(mapName)) return true;
            return string.Equals(map.Info.FileName, mapName, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(map.Info.Title, mapName, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(map.Info.GameTitle, mapName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 某个 BOSS 还剩几秒刷新。名字可以写英文内部名、中文显示名或 BossList.txt 里的公告名；地图可选（地图文件名或地图名）。
        /// 活着返回 0；死了返回剩余秒数（到点还没刷出来算 1）；名单里没有这个 BOSS 或功能关了返回 -1。
        /// 同名 BOSS 在好几个地方：有一只活着就算 0，否则取最快刷新的那个。
        /// </summary>
        public static long RemainSeconds(string name, string mapName = null)
        {
            if (!Enabled || !ScriptEnabled || string.IsNullOrWhiteSpace(name)) return -1;

            bool found = false;
            long best = long.MaxValue;

            foreach (MapRespawn respawn in Respawns())
            {
                if (!NameMatches(respawn, name) || !MapMatches(respawn.Map, mapName)) continue;
                found = true;

                if (respawn.Count > 0) return 0;

                long next = BossNotice.NextSpawnTime(respawn);
                long remain = next > Envir.Time ? (next - Envir.Time + 999) / 1000 : 1;
                if (remain < best) best = remain;
            }

            return found ? best : -1;
        }

        private static DeathRecord LastDeath(string name, string mapName)
        {
            DeathRecord best = null;
            foreach (MapRespawn respawn in Respawns())
            {
                if (!NameMatches(respawn, name) || !MapMatches(respawn.Map, mapName)) continue;
                if (_deaths.TryGetValue(respawn, out DeathRecord d) && (best == null || d.Time > best.Time)) best = d;
            }
            return best;
        }

        public static string FormatRemain(long seconds)
        {
            if (seconds < 0) return "未知";
            if (seconds == 0) return "已刷新";
            if (seconds >= 3600) return $"{seconds / 3600}小时{seconds % 3600 / 60}分{seconds % 60}秒";
            if (seconds >= 60) return $"{seconds / 60}分{seconds % 60}秒";
            return $"{seconds}秒";
        }

        private static string Where(Row row)
        {
            if (!BossNotice.ShowMap) return BossNotice.HiddenPlace;
            string title = row.First.Map.Info.GameTitle;
            bool coords = BossNotice.ShowCoords && BossNotice.QueryShowCoords;
            return coords ? $"{title}({row.First.Info.Location.X},{row.First.Info.Location.Y})" : title;
        }
        #endregion

        #region 玩家查看
        //@BOSS / @BOSS刷新 / @BOSS时间
        public static void Query(PlayerObject player)
        {
            if (!Enabled)
            {
                BossNotice.ShowList(player); //功能关了就用回 BOSS 公告原来的文字列表
                return;
            }

            string mode = AtBossMode.ToUpperInvariant();
            if (mode == "CHAT" || mode == "BOTH") ShowChat(player);
            if (mode != "CHAT") OpenWindow(player);
        }

        //@BOSS文字：聊天框列表（带上次击杀）
        public static void ShowChat(PlayerObject player)
        {
            if (!Enabled)
            {
                BossNotice.ShowList(player);
                return;
            }

            List<Row> rows = BuildRows();
            if (rows.Count == 0)
            {
                player.ReceiveChat("BOSS 名单是空的（在 Configs\\BossList.txt 里加 BOSS）。", ChatType.System);
                return;
            }

            player.ReceiveChat($"---- {Title} ----", ChatType.Hint);
            int shown = 0;
            foreach (Row row in rows)
            {
                if (shown >= MaxRows)
                {
                    player.ReceiveChat($"……还有 {rows.Count - shown} 个没显示。", ChatType.Hint);
                    break;
                }

                string line = row.Alive > 0
                    ? $"{row.Name}  {Where(row)}  已刷新"
                    : $"{row.Name}  {Where(row)}  {FormatRemain(row.RemainSeconds)}后刷新";

                if (row.LastDeath != null)
                {
                    if (ShowKillTime) line += $"  上次死亡 {row.LastDeath.Time:MM-dd HH:mm}";
                    if (ShowKiller && row.LastDeath.Killer.Length > 0) line += $" 被 {row.LastDeath.Killer} 击杀";
                }

                player.ReceiveChat(line, ChatType.Hint);
                shown++;
            }
        }

        //@BOSS窗口 / NPC 的 OPENBOSSTIMER / 客户端界面里的刷新按钮
        public static void OpenWindow(PlayerObject player, bool open = true)
        {
            if (player == null) return;

            if (!Enabled)
            {
                player.ReceiveChat("BOSS 倒计时功能没开（Configs\\BossTimer.ini 的 Enabled）。", ChatType.System);
                return;
            }

            //界面里的刷新按钮限速（打开界面不限）
            if (!open && _nextRequest.TryGetValue(player.ObjectID, out long nextAllowed) && Envir.Time < nextAllowed) return;
            _nextRequest[player.ObjectID] = Envir.Time + RefreshCooldown * Settings.Second;
            if (_nextRequest.Count > 5000) _nextRequest.Clear();

            S.BossTimerList p = new S.BossTimerList { Open = open, Title = Title };

            foreach (Row row in BuildRows().Take(MaxRows))
            {
                p.Rows.Add(new BossTimerRow
                {
                    Name = row.Name,
                    Where = Where(row),
                    Alive = row.Alive,
                    RemainSeconds = (int)Math.Min(int.MaxValue, row.RemainSeconds),
                    LastDeath = row.LastDeath != null && ShowKillTime ? row.LastDeath.Time.ToString("MM-dd HH:mm") : string.Empty,
                    Killer = row.LastDeath != null && ShowKiller ? row.LastDeath.Killer : string.Empty,
                });
            }

            player.Enqueue(p);
        }
        #endregion

        #region 脚本
        //#IF 里：CHKBOSSTIME 名字 比较符 秒数 [地图]   CHKBOSSALIVE 名字 [地图]
        //参数：0 = 类型(TIME/ALIVE)，1 = 名字，2 = 比较符，3 = 秒数，4 = 地图
        public static bool Check(List<string> param)
        {
            if (param == null || param.Count < 2) return false;

            string map = param.Count >= 5 ? param[4] : null;
            long remain = RemainSeconds(param[1], string.IsNullOrEmpty(map) ? null : map);

            if (!Enabled || !ScriptEnabled) return false;
            if (remain < 0) return ScriptPoint.Reject($"首领名单或刷怪点找不到「{param[1]}」，地图「{map}」");
            if (param[0] == "ALIVE") return remain == 0;
            if (param.Count < 4 || !long.TryParse(param[3], out long value))
                return ScriptPoint.Reject("秒数必须是有效的 64 位整数，当前数值非法或越界");

            switch (param[2])
            {
                case "=": case "==": return remain == value;
                case "!=": case "<>": return remain != value;
                case ">": return remain > value;
                case "<": return remain < value;
                case ">=": return remain >= value;
                case "<=": return remain <= value;
                default:
                    return ScriptPoint.Reject($"无效的比较符「{param[2]}」，允许 =、==、!=、<>、>、<、>=、<=");
            }
        }

        private static readonly Regex TokenRegex = new Regex(@"<\$(BOSSTIME|BOSSTIMESTR|BOSSKILLER|BOSSDIETIME)\(([^)<>]*)\)>", RegexOptions.IgnoreCase);

        /// <summary>
        /// 文字标签：&lt;$BOSSTIME(名字)&gt; 剩余秒数（活着 0，没有这个 BOSS -1）
        /// &lt;$BOSSTIMESTR(名字)&gt; 读得懂的文字（“12分30秒” / “已刷新”）
        /// &lt;$BOSSKILLER(名字)&gt; 上次击杀者   &lt;$BOSSDIETIME(名字)&gt; 上次死亡时间（MM-dd HH:mm）
        /// 名字后面可以加逗号和地图：&lt;$BOSSTIME(沃玛教主,D022)&gt;
        /// </summary>
        public static string ReplaceTokens(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf("<$BOSS", StringComparison.OrdinalIgnoreCase) < 0) return text;

            return TokenRegex.Replace(text, m =>
            {
                string[] args = m.Groups[2].Value.Split(new[] { ',', '，' }, 2);
                string name = args[0].Trim();
                string map = args.Length > 1 ? args[1].Trim() : null;

                switch (m.Groups[1].Value.ToUpperInvariant())
                {
                    case "BOSSTIME":
                        return RemainSeconds(name, map).ToString();
                    case "BOSSTIMESTR":
                        return FormatRemain(RemainSeconds(name, map));
                    case "BOSSKILLER":
                        if (!Enabled || !ScriptEnabled) return string.Empty;
                        return LastDeath(name, map)?.Killer ?? string.Empty;
                    case "BOSSDIETIME":
                        if (!Enabled || !ScriptEnabled) return string.Empty;
                        DeathRecord d = LastDeath(name, map);
                        return d != null ? d.Time.ToString("MM-dd HH:mm") : string.Empty;
                }
                return m.Value;
            });
        }
        #endregion
    }
}
