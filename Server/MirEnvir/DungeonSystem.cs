using System.Drawing;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    /// <summary>
    /// 副本计时和结算（feature: claude/dungeon）。
    /// 配置：Configs\Dungeon.ini（不存在时自动生成一份带中文说明和示例的配置）。
    /// 引擎只提供能力：进副本、计时、统计击杀、判通关、算评分、到点传出。奖励写在脚本的结算页面里：
    ///   默认 NPC 脚本（Envir\NPCs\00Default.txt）里的 [@_副本结算] 和 [@_副本结算(副本名)]，
    ///   页面里用 &lt;$DUNGEONGRADE&gt; &lt;$DUNGEONTIME&gt; &lt;$DUNGEONKILLS&gt; &lt;$DUNGEONRESULT&gt; 等取结果。
    /// 独立副本：每次进入把模板地图复制一份（怪物、地面物品互不影响），人走完或时间到就把这份地图删掉。
    /// 每天次数存在服务端目录 Server.MirDungeon.json，不改数据库格式。
    /// </summary>
    public static class DungeonSystem
    {
        private static Envir Envir => Envir.Main;
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        public static string IniPath => Path.Combine(Settings.ConfigPath, "Dungeon.ini");
        public static readonly string CountFile = Path.Combine(".", "Server.MirDungeon.json");

        public const string ResultPage = "副本结算", StartPage = "副本开始";
        private const string ArgKey = "DungeonArgs";

        //[设置]
        public static bool Enabled = true;
        public static int MaxInstances = 50;
        public static int ResetHour = 0;
        public static bool LogoutToExit = true;
        public static bool ShowPanel = true;
        public static string TimeVar = string.Empty, GradeVar = string.Empty, KillVar = string.Empty, ResultVar = string.Empty;
        public static string ClearNotice = string.Empty;

        public static readonly List<DungeonInfo> Dungeons = new List<DungeonInfo>();
        public static readonly List<DungeonRun> Runs = new List<DungeonRun>();

        private static int _nextRunId = 1;
        private static long _nextProcess;

        #region 配置

        public static void Load()
        {
            try
            {
                if (!Directory.Exists(Settings.ConfigPath)) Directory.CreateDirectory(Settings.ConfigPath);
                if (!File.Exists(IniPath)) File.WriteAllText(IniPath, DefaultIni(), new UTF8Encoding(false));

                var ini = ReadIni(IniPath, out List<string> order);

                Dictionary<string, string> set = Section(ini, "设置");
                Enabled = Bool(set, "开启", true);
                MaxInstances = Math.Max(1, Int(set, "最大副本数", 50));
                ResetHour = Math.Clamp(Int(set, "每日重置时间", 0), 0, 23);
                LogoutToExit = Bool(set, "下线回出口", true);
                ShowPanel = Bool(set, "结算面板", true);
                TimeVar = Str(set, "用时变量", string.Empty);
                GradeVar = Str(set, "评分变量", string.Empty);
                KillVar = Str(set, "击杀变量", string.Empty);
                ResultVar = Str(set, "结果变量", string.Empty);
                ClearNotice = Str(set, "通关公告", string.Empty);

                Dungeons.Clear();
                foreach (var (name, info, error) in Definitions(ini, order))
                {
                    if (info == null)
                    {
                        MessageQueue.Enqueue(string.Format("副本配置 [{0}] 没有加载：{1}", name, error));
                        continue;
                    }
                    if (error != null) MessageQueue.Enqueue(string.Format("副本配置 [{0}]：{1}", name, error));
                    Dungeons.Add(info);
                }

                MessageQueue.Enqueue(string.Format("副本系统：{0}，共 {1} 个副本：{2}", Enabled ? "已开启" : "已关闭", Dungeons.Count,
                    string.Join("、", Dungeons.Select(x => x.Name))));
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("副本配置读取失败（Configs\\Dungeon.ini）：" + ex.Message);
            }
        }

        public static IReadOnlyList<(string Name, DungeonInfo Info, string Issue)> ReadConfiguredDungeons()
        {
            if (!File.Exists(IniPath)) return Array.Empty<(string, DungeonInfo, string)>();
            var data = ReadIni(IniPath, out var names);
            return Definitions(data, names).ToArray();
        }

        private static IEnumerable<(string Name, DungeonInfo Info, string Issue)> Definitions(
            Dictionary<string, Dictionary<string, string>> data, IEnumerable<string> names)
        {
            foreach (string name in names)
            {
                if (string.Equals(name, "设置", StringComparison.OrdinalIgnoreCase)) continue;
                DungeonInfo info = DungeonInfo.Parse(name, data[name], out string error);
                yield return (name, info, error);
            }
        }

        public static DungeonInfo Find(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            name = name.Trim();
            return Dungeons.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>很简单的 ini：[节] 和 键=值，; # // 开头是注释。节的先后顺序也返回。</summary>
        internal static Dictionary<string, Dictionary<string, string>> ReadIni(string path, out List<string> order)
        {
            var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            order = new List<string>();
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
                        order.Add(name);
                    }
                    continue;
                }

                if (current == null) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;

                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();
                //行尾注释
                int comment = value.IndexOf(" ;", StringComparison.Ordinal);
                if (comment >= 0) value = value.Substring(0, comment).Trim();
                current[key] = value;
            }

            return result;
        }

        private static Dictionary<string, string> Section(Dictionary<string, Dictionary<string, string>> ini, string name)
        {
            return ini.TryGetValue(name, out var sec) ? sec : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        internal static string Str(Dictionary<string, string> sec, string key, string def)
        {
            return sec.TryGetValue(key, out string v) ? v : def;
        }

        internal static int Int(Dictionary<string, string> sec, string key, int def)
        {
            return sec.TryGetValue(key, out string v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) ? i : def;
        }

        internal static bool Bool(Dictionary<string, string> sec, string key, bool def)
        {
            if (!sec.TryGetValue(key, out string v) || v.Length == 0) return def;
            switch (v.Trim().ToLowerInvariant())
            {
                case "1": case "true": case "是": case "开": case "yes": return true;
                case "0": case "false": case "否": case "关": case "no": return false;
            }
            return def;
        }

        private static string DefaultIni()
        {
            return string.Join("\r\n", new[]
            {
                "; ==================== 副本计时和结算（雄哥引擎） ====================",
                "; 改完在游戏里用 GM 命令 @重载副本 生效（正在进行的副本不受影响，下次进入才用新配置）。",
                "; 奖励不在这里配，写在默认 NPC 脚本 Envir\\NPCs\\00Default.txt 的结算页面里：",
                ";   [@_副本结算]          所有副本结算都会进这个页面",
                ";   [@_副本结算(副本名)]  只有这个副本结算才进（两个都写了就先通用、后专用）",
                ";   页面里可用：<$DUNGEONNAME> 副本名  <$DUNGEONRESULT> 通关/超时/失败",
                ";              <$DUNGEONGRADE> 评级  <$DUNGEONTIME> 用时秒数  <$DUNGEONTIMETEXT> 用时 分:秒",
                ";              <$DUNGEONKILLS> 击杀数  <$DUNGEONLIMIT> 时限秒数",
                ";   #IF 里可用 CHECKDUNGEONRESULT 通关 / CHECKDUNGEONGRADE S 判断（见 副本说明）。",
                ";   进入副本时还会调用 [@_副本开始] 和 [@_副本开始(副本名)]（没写就不调用）。",
                ";",
                "[设置]",
                "; 总开关",
                "开启=1",
                "; 同时最多开多少个独立副本（防止被刷爆内存）",
                "最大副本数=50",
                "; 每日次数几点重置（0~23，按服务器时间）",
                "每日重置时间=0",
                "; 在副本里下线：再上线时直接回到出口（1=是）",
                "下线回出口=1",
                "; 结算时弹结算面板（0=只在聊天框发文字）",
                "结算面板=1",
                "; 结算时顺便把结果写进持久变量（需要脚本变量功能，留空=不写）。例：用时变量=U90",
                "用时变量=",
                "评分变量=",
                "击杀变量=",
                "; 结果变量写入 1=通关 0=没通关",
                "结果变量=",
                "; 通关全服公告，留空=不公告。{0}=玩家名 {1}=副本名 {2}=评级 {3}=用时",
                "通关公告=",
                "",
                "; -------------------- 每个副本一节，节名就是副本名（不要有空格） --------------------",
                "; 地图=模板地图的文件名或地图名（独立副本会复制这张图，建议用一张专门的图，平时不让人进）",
                "; 入口=进入后的坐标 x,y（留空=随机落点）",
                "; 出口地图=结束后送去的地图（文件名或地图名）  出口=x,y",
                ";   出口地图留空=回玩家自己的回城点；只写地图不写坐标=那张图上随机位置",
                "; 时限=秒数（0=不限时）",
                "; 独立副本=1 每次进入复制一份地图；0 直接用原地图（大家一起打，击杀按各自算）",
                "; 刷怪=一次 只刷地图自带的怪一次，杀完不再刷；原样 按地图原来的刷新规则",
                "; 额外刷怪=怪物名,x,y,范围,数量 ;多组用 | 隔开（只在独立副本里刷，怪物名可写中文）",
                "; 复制NPC=1 把模板地图上的 NPC 也复制进副本（默认 0 不复制）",
                "; 最低等级 / 最高等级（0=不限）",
                "; 每日次数=每人每天能进几次（0=不限）",
                "; 组队=0 只能单人；1 可以组队（同地图、范围内的队友一起进）；2 必须组队",
                "; 最少人数（组队=2 时用）  最多人数（0=不限）  组队范围=队友离自己几格内才带进去（0=同地图就行）",
                "; 通关=全部            杀光副本里所有怪（只对独立副本有效）",
                ";      数量:50         总共杀够 50 只",
                ";      击杀:骷髅*20,骷髅精灵*1   指定怪各杀够多少（写 BOSS 名就是杀 BOSS 通关）",
                ";      脚本            只有脚本命令 DUNGEONCLEAR（完成副本）才算通关",
                "; 评分方式=用时 或 击杀",
                "; 评分=S:120,A:240,B:420  用时：用时 ≤120 秒 S，≤240 秒 A……；击杀：击杀 ≥ 数值 拿对应评级",
                "; 保底评级=通关了但哪条线都没达到时的评级（默认 C）   失败评级=超时/失败时的评级（默认 无）",
                "; 通关停留=通关后多少秒自动传出（给时间捡东西，默认 30）  失败停留=超时/失败后多少秒传出（默认 5）",
                "",
                "; 示例副本：底板自带的地图，测试用，可以照着改。",
                "[测试副本]",
                "地图=D001",
                "入口=",
                "出口地图=",
                "出口=",
                "时限=600",
                "独立副本=1",
                "刷怪=一次",
                "额外刷怪=",
                "复制NPC=0",
                "最低等级=1",
                "最高等级=0",
                "每日次数=3",
                "组队=1",
                "最少人数=1",
                "最多人数=5",
                "组队范围=10",
                "通关=数量:20",
                "评分方式=用时",
                "评分=S:120,A:240,B:420",
                "保底评级=C",
                "失败评级=无",
                "通关停留=30",
                "失败停留=5",
                "",
                "; 示例 BOSS 副本：杀掉沃玛教主就通关，按用时评级。",
                "[沃玛副本]",
                "地图=D024",
                "入口=",
                "出口地图=",
                "出口=",
                "时限=900",
                "独立副本=1",
                "刷怪=一次",
                "最低等级=1",
                "每日次数=2",
                "组队=1",
                "最多人数=5",
                "组队范围=10",
                "通关=击杀:沃玛教主*1",
                "评分方式=用时",
                "评分=S:180,A:300,B:600",
                "保底评级=C",
                "通关停留=60",
                "失败停留=5",
                "",
            }) + "\r\n";
        }

        #endregion

        #region 每日次数

        private class CountEntry
        {
            public string Day { get; set; } = string.Empty;
            public int Count { get; set; }
        }

        private static Dictionary<int, Dictionary<string, CountEntry>> _counts = new Dictionary<int, Dictionary<string, CountEntry>>();

        private static string DayKey()
        {
            return Envir.Now.AddHours(-ResetHour).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        // 仅在开服恢复完账号批次后读取。旧档可能没有次数文件。
        internal static void LoadCounts()
        {
            _counts.Clear();
            Interlocked.Exchange(ref _countsChanged, 0);
            string text = DurableStore.OptionalText(CountFile);
            if (text == null) return;
            try
            {
                var data = JsonSerializer.Deserialize<Dictionary<int, Dictionary<string, CountEntry>>>(text);
                if (data == null) return;
                _counts = data.ToDictionary(x => x.Key, x => new Dictionary<string, CountEntry>(x.Value ?? new Dictionary<string, CountEntry>(), StringComparer.OrdinalIgnoreCase));
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("副本次数文件读取失败（Server.MirDungeon.json）：" + ex.Message);
            }
        }

        private static int _countsChanged;

        /// <summary>有改动才取，和账号同一批提交。次数、门票和奖励断电以后要么都在，要么都回到上一次存盘。</summary>
        internal static DurableStore.Extra CaptureCounts(bool recovery = false)
        {
            int changed = recovery ? Volatile.Read(ref _countsChanged) : Interlocked.Exchange(ref _countsChanged, 0);
            if (changed == 0) return null;
            string day = DayKey();
            //只留今天的记录，文件不会越来越大
            var keep = new Dictionary<int, Dictionary<string, CountEntry>>();
            foreach (var pair in _counts)
            {
                var today = pair.Value.Where(x => x.Value.Day == day && x.Value.Count > 0).ToDictionary(x => x.Key, x => x.Value);
                if (today.Count > 0) keep[pair.Key] = today;
            }
            return new DurableStore.Extra(Path.GetFileName(CountFile), JsonSerializer.SerializeToUtf8Bytes(keep));
        }

        public static int TodayCount(PlayerObject player, string dungeon)
        {
            if (player?.Info == null) return 0;
            if (!_counts.TryGetValue(player.Info.Index, out var map)) return 0;
            if (!map.TryGetValue(dungeon, out var entry)) return 0;
            return entry.Day == DayKey() ? entry.Count : 0;
        }

        public static void SetTodayCount(PlayerObject player, string dungeon, int count)
        {
            if (player?.Info == null) return;
            if (!_counts.TryGetValue(player.Info.Index, out var map))
                _counts[player.Info.Index] = map = new Dictionary<string, CountEntry>(StringComparer.OrdinalIgnoreCase);
            map[dungeon] = new CountEntry { Day = DayKey(), Count = Math.Max(0, count) };
            Interlocked.Exchange(ref _countsChanged, 1);
        }

        public static int RemainCount(PlayerObject player, DungeonInfo info)
        {
            if (info.DailyLimit <= 0) return 9999;
            return Math.Max(0, info.DailyLimit - TodayCount(player, info.Name));
        }

        #endregion

        #region 查找

        public static DungeonRun GetRun(PlayerObject player)
        {
            if (player == null) return null;
            for (int i = 0; i < Runs.Count; i++)
                if (Runs[i].Members.Contains(player)) return Runs[i];
            return null;
        }

        /// <summary>召唤别人到这张图：独立副本只收已经进来的人，次数和条件不能绕过去。</summary>
        internal static bool CanBeRecalled(PlayerObject player, Map map)
        {
            if (player.IsGM) return true;
            for (int i = 0; i < Runs.Count; i++)
                if (Runs[i].OwnsMap && Runs[i].Map == map && !Runs[i].Members.Contains(player)) return false;
            return true;
        }

        private static PlayerObject OwnerPlayer(MapObject ob)
        {
            for (int depth = 0; ob != null && depth < 3; depth++)
            {
                switch (ob)
                {
                    case PlayerObject p: return p;
                    case HeroObject h: ob = h.Owner; break;
                    case MonsterObject m: ob = m.Master; break;
                    default: return null;
                }
            }
            return null;
        }

        // 旧角色可能记着临时图，或在副本模板的非出生点原地回城。只为这次回城找出口。
        internal static Map TownDestination(PlayerObject player, out Point location)
        {
            location = player.BindLocation;
            Map bind = Envir.GetMap(player.BindMapIndex);
            bool sameTemplate = bind != null && player.CurrentMap?.Info.Index == bind.Info.Index &&
                (player.CurrentMap.DungeonInstance || player.CurrentLocation == player.BindLocation) &&
                !Envir.StartPoints.Any(p => p.Info.Index == bind.Info.Index && p.Location == player.BindLocation) &&
                Dungeons.Any(d => d.Instance && FindMap(d.MapName) == bind);
            if (player.BindMapIndex >= 0 && bind?.DungeonInstance != true && !sameTemplate) return bind;

            if (WorldCoordinateRules.TryEmergency(player, out Map town, out location)) return town;
            if (MapParameters.FindExit(player, bind, out town, out location) && !town.DungeonInstance) return town;
            // 没有其他可用的出口时，仍允许回到原先能进的常驻地图。
            location = player.BindLocation;
            return bind?.DungeonInstance == false ? bind : null;
        }

        private static Map FindMap(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            name = name.Trim();
            //先按地图文件名（0、D001 这种），再按地图名，最后按地图编号
            Map map = Envir.GetMapByNameAndInstance(name) ?? Envir.GetMap(name);
            if (map == null && int.TryParse(name, out int index)) map = Envir.GetMap(index);
            return map;
        }

        #endregion

        #region 进入

        /// <summary>检查能不能进，不能进返回原因。组队时只检查发起人自己。</summary>
        public static string CheckEnter(PlayerObject player, DungeonInfo info)
        {
            if (!Enabled) return "副本系统没有开启。";
            if (info == null) return "没有这个副本。";
            if (player.Dead) return "死亡状态不能进入副本。";
            if (!PKRules.CanEnterDungeon(player)) return "红名不能进入副本。";
            if (GetRun(player) != null) return "你已经在副本里了。";
            if (info.MinLevel > 0 && player.Level < info.MinLevel) return string.Format("进入【{0}】需要等级 {1}。", info.Name, info.MinLevel);
            if (info.MaxLevel > 0 && player.Level > info.MaxLevel) return string.Format("【{0}】只能 {1} 级以下进入。", info.Name, info.MaxLevel);
            if (info.DailyLimit > 0 && TodayCount(player, info.Name) >= info.DailyLimit) return string.Format("【{0}】今天的次数已经用完（每天 {1} 次）。", info.Name, info.DailyLimit);
            if (info.GroupMode == 2)
            {
                int have = Candidates(player, info).Count;
                if (have < Math.Max(2, info.MinPlayers)) return string.Format("【{0}】必须组队进入，附近至少要有 {1} 名符合条件的队员（含自己）。", info.Name, Math.Max(2, info.MinPlayers));
            }
            if (info.Instance && Runs.Count(x => x.OwnsMap) >= MaxInstances) return "副本已满，请稍后再试。";
            if (FindMap(info.MapName) == null) return string.Format("【{0}】的地图 {1} 不存在，请联系管理员。", info.Name, info.MapName);
            return null;
        }

        private static string CheckMember(PlayerObject member, DungeonInfo info)
        {
            if (member.Dead) return "死亡状态";
            if (!PKRules.CanEnterDungeon(member)) return "红名不能进入副本";
            if (GetRun(member) != null) return "已经在副本里";
            if (info.MinLevel > 0 && member.Level < info.MinLevel) return "等级不够";
            if (info.MaxLevel > 0 && member.Level > info.MaxLevel) return "等级太高";
            if (info.DailyLimit > 0 && TodayCount(member, info.Name) >= info.DailyLimit) return "今天次数已用完";
            return null;
        }

        /// <summary>会被带进副本的人（第一个是发起人）。</summary>
        private static List<PlayerObject> Candidates(PlayerObject player, DungeonInfo info, List<string> skipped = null)
        {
            var list = new List<PlayerObject> { player };
            if (info.GroupMode == 0 || player.GroupMembers == null) return list;

            foreach (PlayerObject member in player.GroupMembers.ToList())
            {
                if (member == player || member == null || member.Node == null) continue;
                if (member.CurrentMap != player.CurrentMap) continue;
                if (info.GroupRange > 0 && !Functions.InRange(member.CurrentLocation, player.CurrentLocation, info.GroupRange)) continue;

                string why = CheckMember(member, info);
                if (why != null)
                {
                    skipped?.Add(member.Name + "（" + why + "）");
                    continue;
                }

                if (info.MaxPlayers > 0 && list.Count >= info.MaxPlayers)
                {
                    skipped?.Add(member.Name + "（人数已满）");
                    continue;
                }

                list.Add(member);
            }

            return list;
        }

        public static bool TryEnter(PlayerObject player, string name, bool quiet = false)
        {
            DungeonInfo info = Find(name);
            string why = CheckEnter(player, info);
            if (why != null)
            {
                if (!quiet) player.ReceiveChat(why, ChatType.System);
                return false;
            }

            var skipped = new List<string>();
            List<PlayerObject> members = Candidates(player, info, skipped);

            Map template = FindMap(info.MapName);
            Map map = template;
            bool owns = false;

            if (info.Instance)
            {
                map = CreateInstance(template, info);
                if (map == null)
                {
                    player.ReceiveChat("副本地图创建失败，请联系管理员。", ChatType.System);
                    return false;
                }
                owns = true;
            }

            var run = new DungeonRun
            {
                Id = _nextRunId++,
                Info = info,
                Map = map,
                OwnsMap = owns,
                StartTime = Envir.Time,
                EndTime = info.TimeLimit > 0 ? Envir.Time + (long)info.TimeLimit * Settings.Second : long.MaxValue,
            };
            Runs.Add(run);

            foreach (PlayerObject member in members)
            {
                Point point = EnterPoint(map, info, member);
                if (point.IsEmpty || !member.Teleport(map, point)) continue;

                run.Members.Add(member);
                run.EverEntered.Add(member.Info.Index);
                int previous = TodayCount(member, info.Name);
                SetTodayCount(member, info.Name, previous == int.MaxValue ? previous : previous + 1);

                if (info.DailyLimit > 0)
                    member.ReceiveChat(string.Format("进入【{0}】，今天还剩 {1} 次。", info.Name, RemainCount(member, info)), ChatType.Hint);
                else
                    member.ReceiveChat(string.Format("进入【{0}】。", info.Name), ChatType.Hint);
            }

            if (run.Members.Count == 0)
            {
                CloseRun(run);
                player.ReceiveChat("进入副本失败（落点不能走或地图不允许进入）。", ChatType.System);
                return false;
            }

            if (skipped.Count > 0)
                player.ReceiveChat("这些队员没有一起进入：" + string.Join("、", skipped), ChatType.System);

            foreach (PlayerObject member in run.Members.ToList())
            {
                SendTimer(run, member);
                CallPages(member, StartPage, info.Name, BuildArgs(run, member));
            }

            MessageQueue.Enqueue(string.Format("副本：{0} 进入【{1}】（第 {2} 号，{3}）", string.Join("、", run.Members.Select(x => x.Name)), info.Name, run.Id, owns ? "独立副本" : "原地图"));
            return true;
        }

        private static Point EnterPoint(Map map, DungeonInfo info, PlayerObject player)
        {
            if (!info.EnterPoint.IsEmpty && map.ValidPoint(info.EnterPoint))
            {
                //同一个点站好几个人也没关系，跟原版传送一样
                return info.EnterPoint;
            }

            if (map.WalkableCells == null || map.WalkableCells.Count == 0) return Point.Empty;
            for (int i = 0; i < 30; i++)
            {
                Point p = map.WalkableCells[Envir.Random.Next(map.WalkableCells.Count)];
                if (map.ValidPoint(p)) return p;
            }
            return Point.Empty;
        }

        private static Map CreateInstance(Map template, DungeonInfo info)
        {
            try
            {
                var map = new Map(template.Info)
                {
                    DungeonInstance = true,
                    DungeonCopyNPC = info.CopyNPC,
                    SpawnOnce = info.SpawnOnce,
                };

                if (!map.Load()) return null;

                Envir.MapList.Add(map);
                map.SpawnNow();

                foreach (DungeonSpawn spawn in info.ExtraSpawns)
                {
                    MonsterInfo mi = FindMonster(spawn.Monster);
                    if (mi == null)
                    {
                        MessageQueue.Enqueue(string.Format("副本【{0}】额外刷怪：找不到怪物 {1}", info.Name, spawn.Monster));
                        continue;
                    }

                    var spots = new SpawnSpots(map, spawn.Location, spawn.Spread);
                    for (int i = 0; i < spawn.Count; i++)
                    {
                        if (!spots.TryNext(avoidBlockers: false, out Point p))
                        {
                            MessageQueue.Enqueue($"副本【{info.Name}】额外刷怪：{spawn.Location.X},{spawn.Location.Y} 周围 {Math.Max(0, spawn.Spread)} 格没有能站的地方，{spawn.Monster} 一只也没刷出来");
                            break;
                        }
                        MonsterObject.GetMonster(mi)?.Spawn(map, p);
                    }
                }

                return map;
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("副本地图创建出错：" + ex);
                return null;
            }
        }

        private static MonsterInfo FindMonster(string name)
        {
            MonsterInfo mi = Envir.GetMonsterInfo(name);
            if (mi != null) return mi;
            return Envir.MonsterInfoList.FirstOrDefault(x => x.MatchesGameName(name));
        }

        #endregion

        #region 计时、击杀、结算

        /// <summary>Envir.Process 每帧调用。</summary>
        public static void Process()
        {
            RetireScripts();
            if (Runs.Count == 0) return;
            if (Envir.Time < _nextProcess) return;
            _nextProcess = Envir.Time + 500;

            for (int i = Runs.Count - 1; i >= 0; i--)
            {
                DungeonRun run = Runs[i];

                //离开了地图（回城、死亡回城、被传走、下线）的人不再算在副本里
                for (int m = run.Members.Count - 1; m >= 0; m--)
                {
                    PlayerObject member = run.Members[m];
                    if (member.Node != null && member.CurrentMap == run.Map) continue;

                    run.Members.RemoveAt(m);
                    if (member.Node != null) member.Enqueue(new S.DungeonTimer { Show = false });
                }

                if (run.State == DungeonState.Running)
                {
                    if (run.Members.Count == 0)
                    {
                        //人都走了：不结算，直接关
                        run.State = DungeonState.Finished;
                        run.Result = DungeonResultType.Abandon;
                        CloseRun(run);
                        continue;
                    }

                    if (Envir.Time >= run.EndTime)
                    {
                        Finish(run, DungeonResultType.Timeout);
                        continue;
                    }

                    //“全部”模式：怪物可能被别的方式弄没（GM 清怪、怪自己消失），隔一会儿也查一下
                    if (run.Info.Goal == DungeonGoal.All && Envir.Time >= run.NextAliveCheck)
                    {
                        run.NextAliveCheck = Envir.Time + 3000;
                        CheckGoal(run);
                    }
                    continue;
                }

                //已经结算：到点送走，人走完就关
                if (run.Members.Count == 0)
                {
                    CloseRun(run);
                    continue;
                }

                if (Envir.Time >= run.LeaveTime)
                {
                    foreach (PlayerObject member in run.Members.ToList()) SendToExit(member, run.Info);
                    CloseRun(run);
                }
            }
        }

        /// <summary>MonsterObject.Die 调用。</summary>
        public static void OnMonsterDied(MonsterObject monster)
        {
            if (Runs.Count == 0 || monster?.Info == null || monster.Master != null || monster.CurrentMap == null) return;

            DungeonRun run = null;
            for (int i = 0; i < Runs.Count; i++)
            {
                DungeonRun r = Runs[i];
                if (r.State != DungeonState.Running || r.Map != monster.CurrentMap) continue;

                if (r.OwnsMap) { run = r; break; }

                //原地图副本：谁打死的算谁的
                PlayerObject owner = OwnerPlayer(monster.EXPOwner) ?? OwnerPlayer(monster.LastHitter);
                if (owner != null && r.Members.Contains(owner)) { run = r; break; }
            }
            if (run == null) return;

            run.Kills++;
            AddKill(run, monster.Info.Name);
            string display = monster.Info.GameName;
            if (!string.Equals(display, monster.Info.Name, StringComparison.OrdinalIgnoreCase)) AddKill(run, display);
            if (monster.Info.LegacyGameName is { } old &&
                !string.Equals(old, display, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(old, monster.Info.Name, StringComparison.OrdinalIgnoreCase))
                AddKill(run, old);

            //这时怪物还没从地图怪物数里减掉，剩余怪物要少算这 1 只
            run.PendingDeaths = 1;
            try
            {
                if (!CheckGoal(run))
                    foreach (PlayerObject member in run.Members) SendTimer(run, member);
            }
            finally
            {
                run.PendingDeaths = 0;
            }
        }

        private static void AddKill(DungeonRun run, string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            run.KillsByName.TryGetValue(name, out int n);
            run.KillsByName[name] = n + 1;
        }

        /// <summary>副本里还活着的怪（不算玩家和英雄的宝宝）。</summary>
        public static int AliveMonsters(DungeonRun run)
        {
            Map map = run.Map;
            int pets = 0;

            foreach (PlayerObject p in map.Players)
                pets += p.Pets.Count(x => x != null && !x.Dead && x.CurrentMap == map);
            foreach (HeroObject h in map.Heroes)
                pets += h.Pets.Count(x => x != null && !x.Dead && x.CurrentMap == map);

            return Math.Max(0, map.MonsterCount - pets - run.PendingDeaths);
        }

        /// <summary>达成通关条件就结算，返回是否已结算。</summary>
        private static bool CheckGoal(DungeonRun run)
        {
            if (run.State != DungeonState.Running) return true;

            bool done = false;
            switch (run.Info.Goal)
            {
                case DungeonGoal.All:
                    done = run.OwnsMap && run.Kills > 0 && AliveMonsters(run) == 0;
                    break;
                case DungeonGoal.Count:
                    done = run.Kills >= run.Info.GoalCount;
                    break;
                case DungeonGoal.Kill:
                    done = run.Info.GoalKills.Count > 0 && run.Info.GoalKills.All(x => KillCount(run, x.Key) >= x.Value);
                    break;
            }

            if (!done) return false;
            Finish(run, DungeonResultType.Clear);
            return true;
        }

        private static int KillCount(DungeonRun run, string name)
        {
            run.KillsByName.TryGetValue(name, out int n);

            //配置里写的是中文名或英文名都认：找到怪物资料再按内部名数一次，取大的（同一只怪两种名字都记过，不会重复算）
            MonsterInfo mi = FindMonster(name);
            if (mi != null && run.KillsByName.TryGetValue(mi.Name, out int m) && m > n) n = m;
            return n;
        }

        public static string ProgressText(DungeonRun run)
        {
            switch (run.Info.Goal)
            {
                case DungeonGoal.All:
                    return run.OwnsMap ? string.Format("剩余怪物 {0}（已杀 {1}）", AliveMonsters(run), run.Kills) : string.Format("已杀 {0}", run.Kills);
                case DungeonGoal.Count:
                    return string.Format("击杀 {0}/{1}", Math.Min(run.Kills, run.Info.GoalCount), run.Info.GoalCount);
                case DungeonGoal.Kill:
                    return string.Join("  ", run.Info.GoalKills.Select(x => string.Format("{0} {1}/{2}", x.Key, Math.Min(KillCount(run, x.Key), x.Value), x.Value)));
                default:
                    return string.Format("已杀 {0}", run.Kills);
            }
        }

        public static void Finish(DungeonRun run, DungeonResultType result)
        {
            if (run.State != DungeonState.Running) return;

            run.State = DungeonState.Finished;
            run.Result = result;
            run.UsedSeconds = (int)Math.Max(0, (Math.Min(Envir.Time, run.EndTime) - run.StartTime) / Settings.Second);
            run.Grade = result == DungeonResultType.Clear ? run.Info.GradeFor(run.UsedSeconds, run.Kills) : run.Info.FailGrade;

            int stay = result == DungeonResultType.Clear ? run.Info.StayAfterClear : run.Info.StayAfterFail;
            run.LeaveTime = Envir.Time + (long)Math.Max(0, stay) * Settings.Second;

            if (result == DungeonResultType.Clear)
            {
                //通关了：剩下的怪不再刷新
                if (run.OwnsMap) run.Map.SpawnOnce = true;

                if (!string.IsNullOrWhiteSpace(ClearNotice))
                {
                    string text;
                    try
                    {
                        text = string.Format(ClearNotice, string.Join("、", run.Members.Select(x => x.Name)), run.Info.Name, run.Grade, TimeText(run.UsedSeconds));
                    }
                    catch (FormatException)
                    {
                        text = ClearNotice;
                    }
                    Envir.Broadcast(new S.Chat { Message = text, Type = ChatType.Announcement });
                }
            }

            MessageQueue.Enqueue(string.Format("副本：【{0}】第 {1} 号结束，{2}，评级 {3}，用时 {4} 秒，击杀 {5}", run.Info.Name, run.Id, ResultName(result), run.Grade, run.UsedSeconds, run.Kills));

            foreach (PlayerObject member in run.Members.ToList())
            {
                if (member.Node == null) continue;

                Dictionary<string, string> args = BuildArgs(run, member);
                member.NPCData["DungeonLast"] = args; //结算后在副本里点 NPC 也能取到结果
                WriteVars(member, run);

                member.Enqueue(new S.DungeonResult
                {
                    Name = run.Info.Name,
                    Result = (byte)result,
                    Grade = run.Grade,
                    UsedSeconds = run.UsedSeconds,
                    Kills = run.Kills,
                    StaySeconds = Math.Max(0, stay),
                    ShowPanel = ShowPanel,
                });

                if (!ShowPanel)
                {
                    member.ReceiveChat(string.Format("【{0}】{1}！评级：{2}  用时：{3}  击杀：{4}", run.Info.Name, ResultName(result), run.Grade, TimeText(run.UsedSeconds), run.Kills),
                        result == DungeonResultType.Clear ? ChatType.Hint : ChatType.System);
                }

                SendTimer(run, member);
                CallPages(member, ResultPage, run.Info.Name, args);
            }
        }

        private static void WriteVars(PlayerObject member, DungeonRun run)
        {
            if (!ScriptVars.Enabled) return;
            SetVar(member, TimeVar, run.UsedSeconds.ToString());
            SetVar(member, GradeVar, run.Grade);
            SetVar(member, KillVar, run.Kills.ToString());
            SetVar(member, ResultVar, run.Result == DungeonResultType.Clear ? "1" : "0");
        }

        private static void SetVar(PlayerObject player, string spec, string value)
        {
            if (string.IsNullOrWhiteSpace(spec)) return;
            if (!ScriptVars.TryParseVar(spec.Trim(), out var var)) return;
            if (var.IsString) ScriptVars.SetString(player, var, value);
            else if (long.TryParse(value, out long n)) ScriptVars.SetInt(player, var, n);
            else ScriptVars.SetString(player, var, value);
        }

        public static string ResultName(DungeonResultType result)
        {
            switch (result)
            {
                case DungeonResultType.Clear: return "通关";
                case DungeonResultType.Timeout: return "超时";
                case DungeonResultType.Abandon: return "放弃";
                default: return "失败";
            }
        }

        public static string TimeText(int seconds)
        {
            seconds = Math.Max(0, seconds);
            return seconds >= 3600
                ? string.Format("{0}:{1:00}:{2:00}", seconds / 3600, seconds / 60 % 60, seconds % 60)
                : string.Format("{0:00}:{1:00}", seconds / 60, seconds % 60);
        }

        private static Dictionary<string, string> BuildArgs(DungeonRun run, PlayerObject player)
        {
            int used = run.State == DungeonState.Running
                ? (int)((Envir.Time - run.StartTime) / Settings.Second)
                : run.UsedSeconds;

            return new Dictionary<string, string>
            {
                ["DUNGEONNAME"] = run.Info.Name,
                ["DUNGEONRESULT"] = run.State == DungeonState.Running ? "进行中" : ResultName(run.Result),
                ["DUNGEONGRADE"] = run.Grade ?? string.Empty,
                ["DUNGEONTIME"] = used.ToString(),
                ["DUNGEONTIMETEXT"] = TimeText(used),
                ["DUNGEONKILLS"] = run.Kills.ToString(),
                ["DUNGEONLIMIT"] = run.Info.TimeLimit.ToString(),
                ["DUNGEONPLAYERS"] = run.Members.Count.ToString(),
            };
        }

        /// <summary>调用默认 NPC 脚本里的 [@_页面] 和 [@_页面(副本名)]，参数放在玩家身上给 &lt;$DUNGEONxxx&gt; 用。</summary>
        private static void CallPages(PlayerObject player, string page, string dungeon, Dictionary<string, string> args)
        {
            NPCScript script = Envir.DefaultNPC;
            if (script == null || player?.Node == null) return;

            string[] keys = { "[@_" + page + "]", "[@_" + page + "(" + dungeon + ")]" };

            player.NPCData.TryGetValue(ArgKey, out object old);
            player.NPCData[ArgKey] = args;
            try
            {
                foreach (string key in keys)
                {
                    if (player.Node == null) break;
                    if (!script.NPCPages.Any(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase))) continue;
                    script.CallTrigger(player, key);
                }
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("副本脚本页面执行出错 " + page + "：" + ex);
            }
            finally
            {
                if (old != null) player.NPCData[ArgKey] = old;
                else player.NPCData.Remove(ArgKey);
            }
        }

        public static void SendTimer(DungeonRun run, PlayerObject player)
        {
            if (player?.Node == null) return;

            long end = run.State == DungeonState.Running ? run.EndTime : run.LeaveTime;
            int left = end == long.MaxValue ? -1 : (int)Math.Max(0, (end - Envir.Time + 999) / Settings.Second);

            string status = run.State == DungeonState.Running
                ? ProgressText(run)
                : string.Format("{0}  评级 {1}  {2}", ResultName(run.Result), run.Grade, left >= 0 ? "即将离开" : string.Empty);

            player.Enqueue(new S.DungeonTimer
            {
                Show = true,
                Name = run.Info.Name,
                SecondsLeft = left,
                Finished = run.State != DungeonState.Running,
                Status = status,
            });
        }

        #endregion

        #region 离开和关闭

        public static void SendToExit(PlayerObject player, DungeonInfo info)
        {
            if (player?.Node == null) return;

            Map exit = FindMap(info.ExitMapName);
            if (exit != null)
            {
                Point p = info.ExitPoint;
                if (p.IsEmpty || !exit.ValidPoint(p))
                    p = exit.WalkableCells != null && exit.WalkableCells.Count > 0 ? exit.WalkableCells[Envir.Random.Next(exit.WalkableCells.Count)] : Point.Empty;
                if (!p.IsEmpty && player.Teleport(exit, p)) return;
            }

            Map bind = TownDestination(player, out Point location);
            if (bind != null && !player.Teleport(bind, location))
                player.TeleportRandom(200, 0, bind);
        }

        public static void Leave(PlayerObject player)
        {
            DungeonRun run = GetRun(player);
            if (run == null)
            {
                player.ReceiveChat("你不在副本里。", ChatType.System);
                return;
            }
            run.Members.Remove(player);
            player.Enqueue(new S.DungeonTimer { Show = false });
            SendToExit(player, run.Info);
        }

        /// <summary>关掉一个副本。独立副本的地图整份删掉：怪物直接死（不掉东西、不给经验），地面物品、NPC、魔法效果清掉。</summary>
        public static void CloseRun(DungeonRun run)
        {
            Runs.Remove(run);
            run.State = DungeonState.Closed;

            foreach (PlayerObject member in run.Members.ToList())
                if (member.Node != null) member.Enqueue(new S.DungeonTimer { Show = false });
            run.Members.Clear();

            if (!run.OwnsMap) return;

            Map map = run.Map;
            try
            {
                //还有人（比如 GM 自己飞进来的）先送走
                foreach (PlayerObject p in map.Players.ToList())
                    if (p.Node != null) SendToExit(p, run.Info);

                ClearTransientMapObjects(map);
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("副本地图清理出错：" + ex.Message);
            }

            Envir.MapList.Remove(map);
        }

        // NPC 已经收走、但还有人等着它的延时页或定时器的脚本。等没人用了再删
        private static readonly List<NPCScript> _retiring = new List<NPCScript>();
        private static long _nextRetire;

        private static void RetireScript(int id)
        {
            if (!Envir.Scripts.TryGetValue(id, out NPCScript script)) return;
            if (Envir.Players.Any(player => player.WaitsForScript(id))) _retiring.Add(script);
            else Envir.Scripts.Remove(id);
        }

        private static void RetireScripts()
        {
            if (_retiring.Count == 0 || Envir.Time < _nextRetire) return;
            _nextRetire = Envir.Time + 5000;
            _retiring.RemoveAll(script =>
            {
                if (Envir.Scripts.GetValueOrDefault(script.ScriptID) != script) return true;
                if (Envir.Players.Any(player => player.WaitsForScript(script.ScriptID))) return false;
                Envir.Scripts.Remove(script.ScriptID);
                return true;
            });
        }

        internal static void ClearTransientMapObjects(Map map)
        {
            HashSet<HumanObject> notified = null;
            foreach (Cell cell in map.Cells)
            {
                if (cell == null || cell.Objects == null) continue;

                foreach (MapObject ob in cell.Objects.ToList())
                {
                    switch (ob)
                    {
                        case MonsterObject mob:
                            if (mob.Dead) break;
                            //人刚被送走、宝宝还没跟过去：先叫回主人身边，跟不过去的才清掉
                            if (mob.Master is HumanObject { Node: not null } master && master.CurrentMap != map)
                            {
                                if (master.CurrentMap?.Info.NoPets == true && !mob.IgnoresNoPetRestriction)
                                {
                                    // 这张地图即将撤销，按召唤结束收走，不进入战斗死亡和复活流程。
                                    master.Pets.Remove(mob);
                                    mob.Master = null;
                                    mob.Target = null;
                                    map.RemoveObject(mob);
                                    if (mob.Node != null)
                                    {
                                        Envir.MonsterCount--;
                                        map.MonsterCount--;
                                        mob.Despawn();
                                    }
                                    if ((notified ??= new HashSet<HumanObject>()).Add(master))
                                        master.ReceiveChat("这里不能带宝宝，已经收回。", ChatType.System);
                                    break;
                                }
                                mob.PetRecall();
                                if (mob.CurrentMap != map) break;
                            }
                            mob.EXPOwner = null;
                            mob.LastHitter = null;
                            mob.Die();
                            break;
                        case ItemObject:
                        case SpellObject:
                            if (ob.Node == null) break;
                            map.RemoveObject(ob);
                            ob.Despawn();
                            break;
                        case NPCObject npc:
                            map.RemoveObject(npc);
                            if (npc.Node != null) npc.Despawn();
                            Envir.NPCs.Remove(npc);
                            RetireScript(npc.ScriptID); // 复制出来的 NPC 各有一份脚本，跟着收走
                            break;
                    }
                }
            }
        }

        /// <summary>PlayerObject.StopGame 调用（玩家已经从地图上移除）：下线时在副本里，存档位置改成出口。</summary>
        public static void OnStopGame(PlayerObject player)
        {
            DungeonRun run = GetRun(player);
            if (run == null) return;

            run.Members.Remove(player);
            if (!LogoutToExit) return;

            (player.CurrentMapIndex, player.CurrentLocation) = SavedExit(player.Info, run.Info);
        }

        /// <summary>CharacterInfo.Save 调用：人正在副本里，存档位置用出口。人本身不动。</summary>
        internal static bool TryGetSavedExit(CharacterInfo info, out (int MapIndex, Point Location) saved)
        {
            saved = default;
            if (!LogoutToExit) return false;
            for (int i = 0; i < Runs.Count; i++)
            {
                DungeonRun run = Runs[i];
                if (!run.Members.Any(x => x.Info == info && x.CurrentMap == run.Map)) continue;
                saved = SavedExit(info, run.Info);
                return true;
            }
            return false;
        }

        private static (int MapIndex, Point Location) SavedExit(CharacterInfo character, DungeonInfo info)
        {
            Map exit = FindMap(info.ExitMapName);
            if (exit != null)
            {
                Point p = info.ExitPoint;
                if (p.IsEmpty || !exit.ValidPoint(p))
                    p = exit.WalkableCells != null && exit.WalkableCells.Count > 0 ? exit.WalkableCells[Envir.Random.Next(exit.WalkableCells.Count)] : Point.Empty;
                if (!p.IsEmpty) return (exit.Info.Index, p);
            }

            return (character.BindMapIndex, character.BindLocation);
        }

        /// <summary>登录/换图后补发计时（比如客户端重连）。</summary>
        public static void Resend(PlayerObject player)
        {
            DungeonRun run = GetRun(player);
            if (run != null) SendTimer(run, player);
        }

        #endregion

        #region 脚本

        /// <summary>脚本文字里的 &lt;$DUNGEONxxx&gt;。NPCSegment.ReplaceValue 调用。</summary>
        public static string ReplaceTokens(PlayerObject player, string text)
        {
            if (player == null || string.IsNullOrEmpty(text) || text.IndexOf("<$DUNGEON", StringComparison.OrdinalIgnoreCase) < 0) return text;

            Dictionary<string, string> args = CurrentArgs(player);

            return System.Text.RegularExpressions.Regex.Replace(text, @"<\$(DUNGEON[A-Za-z]+)(?:\(([^()<>]*)\))?>", m =>
            {
                string name = m.Groups[1].Value.ToUpperInvariant();
                string arg = m.Groups[2].Success ? m.Groups[2].Value.Trim() : null;

                switch (name)
                {
                    case "DUNGEONLEFT":
                        {
                            DungeonRun run = GetRun(player);
                            if (run == null || run.State != DungeonState.Running) return "0";
                            if (run.EndTime == long.MaxValue) return "-1";
                            return Math.Max(0, (run.EndTime - Envir.Time) / Settings.Second).ToString();
                        }
                    case "DUNGEONCOUNT":
                        return TodayCount(player, arg ?? args?.GetValueOrDefault("DUNGEONNAME") ?? string.Empty).ToString();
                    case "DUNGEONREMAIN":
                        {
                            DungeonInfo info = Find(arg ?? args?.GetValueOrDefault("DUNGEONNAME"));
                            return info == null ? "0" : (info.DailyLimit <= 0 ? "不限" : RemainCount(player, info).ToString());
                        }
                    case "DUNGEONPROGRESS":
                        {
                            DungeonRun run = GetRun(player);
                            return run == null ? string.Empty : ProgressText(run);
                        }
                }

                if (args != null && args.TryGetValue(name, out string value)) return value;
                return arg == null ? string.Empty : m.Value;
            });
        }

        private static Dictionary<string, string> CurrentArgs(PlayerObject player)
        {
            if (player.NPCData.TryGetValue(ArgKey, out object obj) && obj is Dictionary<string, string> args) return args;

            DungeonRun run = GetRun(player);
            if (run != null)
            {
                if (run.State != DungeonState.Running && player.NPCData.TryGetValue("DungeonLast", out object last) && last is Dictionary<string, string> lastArgs) return lastArgs;
                return BuildArgs(run, player);
            }

            //结算后已经出了副本：还能取上一次的结果（下线前有效）
            if (player.NPCData.TryGetValue("DungeonLast", out object l) && l is Dictionary<string, string> la) return la;
            return null;
        }

        /// <summary>#IF 检查。p[0]=子命令。</summary>
        public static bool Check(PlayerObject player, IList<string> p)
        {
            if (p.Count == 0) return false;
            string sub = p[0];
            DungeonRun run = GetRun(player);

            switch (sub)
            {
                case "IN":
                    return run != null && (p.Count < 2 || string.IsNullOrEmpty(p[1]) || string.Equals(run.Info.Name, p[1], StringComparison.OrdinalIgnoreCase));

                case "CANENTER":
                    return CheckEnter(player, Find(p.Count > 1 ? p[1] : null)) == null;

                case "TIME":
                    {
                        if (run == null || run.State != DungeonState.Running || p.Count < 3) return false;
                        long left = run.EndTime == long.MaxValue ? long.MaxValue : Math.Max(0, (run.EndTime - Envir.Time) / Settings.Second);
                        return long.TryParse(p[2], out long v) && Compare(p[1], left, v);
                    }

                case "COUNT":
                    {
                        if (p.Count < 4) return false;
                        return long.TryParse(p[3], out long v) && Compare(p[2], TodayCount(player, p[1]), v);
                    }

                case "KILLS":
                    {
                        if (run == null || p.Count < 3) return false;
                        return long.TryParse(p[2], out long v) && Compare(p[1], run.Kills, v);
                    }

                case "RESULT":
                case "GRADE":
                    {
                        if (p.Count < 2) return false;
                        Dictionary<string, string> args = CurrentArgs(player);
                        if (args == null) return false;
                        string have = args.GetValueOrDefault(sub == "RESULT" ? "DUNGEONRESULT" : "DUNGEONGRADE") ?? string.Empty;
                        return p.Skip(1).Any(x => string.Equals(x, have, StringComparison.OrdinalIgnoreCase));
                    }
            }

            return false;
        }

        private static bool Compare(string op, long left, long right)
        {
            switch (op)
            {
                case "=": case "==": return left == right;
                case "!=": case "<>": return left != right;
                case ">": return left > right;
                case "<": return left < right;
                case ">=": return left >= right;
                case "<=": return left <= right;
            }
            return false;
        }

        /// <summary>#ACT 动作。p[0]=子命令。</summary>
        public static void Act(PlayerObject player, IList<string> p)
        {
            if (p.Count == 0) return;
            DungeonRun run = GetRun(player);

            switch (p[0])
            {
                case "ENTER":
                    if (p.Count > 1) TryEnter(player, p[1]);
                    break;
                case "LEAVE":
                    if (run != null) Leave(player);
                    break;
                case "CLEAR":
                    if (run != null) Finish(run, DungeonResultType.Clear);
                    break;
                case "FAIL":
                    if (run != null) Finish(run, DungeonResultType.Fail);
                    break;
                case "ADDTIME":
                    if (run != null && run.State == DungeonState.Running && run.EndTime != long.MaxValue && p.Count > 1 && int.TryParse(p[1], out int sec))
                    {
                        // 客户端计时字段是有符号秒数，-1 只用于无限时。超过表示上限保持原倒计时。
                        long end = run.EndTime + (long)sec * Settings.Second;
                        if (end - Envir.Time > (long)int.MaxValue * Settings.Second) break;
                        run.EndTime = Math.Max(Envir.Time, end);
                        foreach (PlayerObject m in run.Members) SendTimer(run, m);
                    }
                    break;
                case "SETCOUNT":
                    if (p.Count > 2 && int.TryParse(p[2], out int count) && count >= 0)
                        SetTodayCount(player, p[1], count);
                    break;
            }
        }

        #endregion

        #region 玩家 / GM 命令

        /// <summary>聊天框 @ 命令，认出来返回 true。</summary>
        public static bool ProcessCommand(PlayerObject player, string[] parts)
        {
            switch (parts[0].ToUpperInvariant())
            {
                case "离开副本":
                case "LEAVEDUNGEON":
                    Leave(player);
                    return true;

                case "副本":
                case "DUNGEON":
                    {
                        DungeonRun run = GetRun(player);
                        if (run != null)
                        {
                            long left = run.State == DungeonState.Running ? run.EndTime : run.LeaveTime;
                            player.ReceiveChat(string.Format("【{0}】{1}  {2}  剩余 {3}", run.Info.Name,
                                run.State == DungeonState.Running ? "进行中" : ResultName(run.Result), ProgressText(run),
                                left == long.MaxValue ? "不限时" : TimeText((int)((left - Envir.Time) / Settings.Second))), ChatType.Hint);
                        }
                        foreach (DungeonInfo info in Dungeons)
                            player.ReceiveChat(string.Format("{0}：今天已进 {1} 次{2}", info.Name, TodayCount(player, info.Name),
                                info.DailyLimit > 0 ? "，每天 " + info.DailyLimit + " 次" : "，不限次数"), ChatType.Hint);
                        if (Dungeons.Count == 0) player.ReceiveChat("没有配置副本。", ChatType.Hint);
                        return true;
                    }

                case "重载副本":
                case "RELOADDUNGEON":
                    if (!player.IsGM) return false;
                    Load();
                    player.ReceiveChat(string.Format("副本配置已重载，共 {0} 个副本。正在进行的 {1} 个副本照旧，下次进入用新配置。", Dungeons.Count, Runs.Count), ChatType.Hint);
                    return true;

                case "进入副本":
                case "ENTERDUNGEON":
                    if (!player.IsGM) return false;
                    if (parts.Length < 2)
                    {
                        player.ReceiveChat("用法：@进入副本 副本名", ChatType.System);
                        return true;
                    }
                    TryEnter(player, parts[1]);
                    return true;

                case "结束副本":
                    {
                        if (!player.IsGM) return false;
                        DungeonRun run = GetRun(player);
                        if (run == null)
                        {
                            player.ReceiveChat("你不在副本里。", ChatType.System);
                            return true;
                        }
                        bool clear = parts.Length < 2 || parts[1] != "失败";
                        Finish(run, clear ? DungeonResultType.Clear : DungeonResultType.Fail);
                        return true;
                    }

                case "副本列表":
                    if (!player.IsGM) return false;
                    player.ReceiveChat(string.Format("进行中的副本 {0} 个（独立地图 {1} 个）：", Runs.Count, Runs.Count(x => x.OwnsMap)), ChatType.Hint);
                    foreach (DungeonRun run in Runs)
                        player.ReceiveChat(string.Format("#{0} {1} {2} 人：{3}  {4}", run.Id, run.Info.Name, run.Members.Count,
                            string.Join("、", run.Members.Select(x => x.Name)), ProgressText(run)), ChatType.Hint);
                    return true;

                case "清副本次数":
                    {
                        if (!player.IsGM) return false;
                        //@清副本次数 副本名 [玩家名]
                        if (parts.Length < 2) return true;
                        PlayerObject target = parts.Length > 2 ? Envir.GetPlayer(parts[2]) : player;
                        if (target == null)
                        {
                            player.ReceiveChat("找不到在线玩家 " + parts[2], ChatType.System);
                            return true;
                        }
                        SetTodayCount(target, parts[1], 0);
                        player.ReceiveChat(string.Format("{0} 的【{1}】今日次数已清零。", target.Name, parts[1]), ChatType.Hint);
                        return true;
                    }
            }

            return false;
        }

        #endregion
    }

    public enum DungeonState : byte { Running, Finished, Closed }

    public enum DungeonResultType : byte { Clear = 0, Timeout = 1, Fail = 2, Abandon = 3 }

    public enum DungeonGoal : byte { Script, All, Count, Kill }

    public class DungeonSpawn
    {
        public string Monster;
        public Point Location;
        public int Spread, Count = 1;
    }

    public class DungeonInfo
    {
        public string Name, MapName, ExitMapName;
        public Point EnterPoint, ExitPoint;
        public int TimeLimit;
        public bool Instance = true, SpawnOnce = true, CopyNPC;
        public List<DungeonSpawn> ExtraSpawns = new List<DungeonSpawn>();
        public int MinLevel, MaxLevel, DailyLimit;
        public int GroupMode, MinPlayers = 1, MaxPlayers, GroupRange;
        public DungeonGoal Goal = DungeonGoal.Script;
        public int GoalCount;
        public List<KeyValuePair<string, int>> GoalKills = new List<KeyValuePair<string, int>>();
        public bool GradeByKills;
        public List<KeyValuePair<string, int>> Grades = new List<KeyValuePair<string, int>>();
        public string BaseGrade = "C", FailGrade = "无";
        public int StayAfterClear = 30, StayAfterFail = 5;

        public string GradeFor(int usedSeconds, int kills)
        {
            foreach (var g in Grades)
            {
                if (GradeByKills ? kills >= g.Value : usedSeconds <= g.Value) return g.Key;
            }
            return BaseGrade;
        }

        private static Point ReadPoint(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return Point.Empty;
            string[] p = text.Split(new[] { ',', '，', ' ', ':' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length >= 2 && int.TryParse(p[0], out int x) && int.TryParse(p[1], out int y)) return new Point(x, y);
            return Point.Empty;
        }

        public static DungeonInfo Parse(string name, Dictionary<string, string> sec, out string error)
        {
            error = null;
            var warnings = new List<string>();

            if (name.Contains(' ')) { error = "副本名里不能有空格"; return null; }

            var info = new DungeonInfo { Name = name };
            info.MapName = DungeonSystem.Str(sec, "地图", string.Empty);
            if (string.IsNullOrWhiteSpace(info.MapName)) { error = "没写 地图="; return null; }

            info.EnterPoint = ReadPoint(DungeonSystem.Str(sec, "入口", string.Empty));
            info.ExitMapName = DungeonSystem.Str(sec, "出口地图", string.Empty);
            info.ExitPoint = ReadPoint(DungeonSystem.Str(sec, "出口", string.Empty));
            info.TimeLimit = Math.Max(0, DungeonSystem.Int(sec, "时限", 600));
            info.Instance = DungeonSystem.Bool(sec, "独立副本", true);
            info.SpawnOnce = DungeonSystem.Str(sec, "刷怪", "一次").Trim() != "原样";
            info.CopyNPC = DungeonSystem.Bool(sec, "复制NPC", false);
            info.MinLevel = Math.Max(0, DungeonSystem.Int(sec, "最低等级", 0));
            info.MaxLevel = Math.Max(0, DungeonSystem.Int(sec, "最高等级", 0));
            info.DailyLimit = Math.Max(0, DungeonSystem.Int(sec, "每日次数", 0));
            info.GroupMode = Math.Clamp(DungeonSystem.Int(sec, "组队", 0), 0, 2);
            info.MinPlayers = Math.Max(1, DungeonSystem.Int(sec, "最少人数", 1));
            info.MaxPlayers = Math.Max(0, DungeonSystem.Int(sec, "最多人数", 0));
            info.GroupRange = Math.Max(0, DungeonSystem.Int(sec, "组队范围", 0));
            info.StayAfterClear = Math.Max(0, DungeonSystem.Int(sec, "通关停留", 30));
            info.StayAfterFail = Math.Max(0, DungeonSystem.Int(sec, "失败停留", 5));
            info.BaseGrade = DungeonSystem.Str(sec, "保底评级", "C");
            info.FailGrade = DungeonSystem.Str(sec, "失败评级", "无");

            //额外刷怪=怪物名,x,y,范围,数量|...
            foreach (string part in DungeonSystem.Str(sec, "额外刷怪", string.Empty).Split(new[] { '|', '；', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] f = part.Split(new[] { ',', '，' }, StringSplitOptions.TrimEntries);
                if (f.Length < 3 || !int.TryParse(f[1], out int x) || !int.TryParse(f[2], out int y))
                {
                    warnings.Add("额外刷怪看不懂：" + part);
                    continue;
                }
                var spawn = new DungeonSpawn { Monster = f[0], Location = new Point(x, y) };
                if (f.Length > 3 && int.TryParse(f[3], out int spread)) spawn.Spread = Math.Max(0, spread);
                if (f.Length > 4 && int.TryParse(f[4], out int count)) spawn.Count = Math.Max(1, count);
                info.ExtraSpawns.Add(spawn);
            }
            if (!info.Instance && info.ExtraSpawns.Count > 0) warnings.Add("额外刷怪只在独立副本里刷，这个副本不是独立副本，忽略");

            //通关条件
            string goal = DungeonSystem.Str(sec, "通关", "脚本").Trim();
            if (goal == "全部" || goal.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            {
                info.Goal = DungeonGoal.All;
                if (!info.Instance) warnings.Add("通关=全部 只对独立副本有效，这个副本只能靠脚本 DUNGEONCLEAR 通关");
            }
            else if (goal.StartsWith("数量", StringComparison.Ordinal))
            {
                info.Goal = DungeonGoal.Count;
                int.TryParse(goal.Substring(2).Trim(':', '：', ' '), out info.GoalCount);
                if (info.GoalCount <= 0) { warnings.Add("通关=数量:N 的 N 不对，改成 1"); info.GoalCount = 1; }
            }
            else if (goal.StartsWith("击杀", StringComparison.Ordinal))
            {
                info.Goal = DungeonGoal.Kill;
                foreach (string part in goal.Substring(2).Trim(':', '：', ' ').Split(new[] { ',', '，' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    string[] kv = part.Split(new[] { '*', 'x', 'X', '×' }, StringSplitOptions.TrimEntries);
                    int n = 1;
                    if (kv.Length > 1 && !int.TryParse(kv[1], out n)) n = 1;
                    if (kv[0].Length > 0) info.GoalKills.Add(new KeyValuePair<string, int>(kv[0], Math.Max(1, n)));
                }
                if (info.GoalKills.Count == 0) warnings.Add("通关=击杀: 后面没写怪物，只能靠脚本通关");
            }
            else if (goal != "脚本")
            {
                warnings.Add("通关 写法看不懂（" + goal + "），按 脚本 处理");
            }

            //评分
            info.GradeByKills = DungeonSystem.Str(sec, "评分方式", "用时").Trim() == "击杀";
            foreach (string part in DungeonSystem.Str(sec, "评分", string.Empty).Split(new[] { ',', '，' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string[] kv = part.Split(new[] { ':', '：', '=' }, StringSplitOptions.TrimEntries);
                if (kv.Length == 2 && int.TryParse(kv[1], out int v)) info.Grades.Add(new KeyValuePair<string, int>(kv[0], v));
                else warnings.Add("评分看不懂：" + part);
            }

            if (warnings.Count > 0) error = string.Join("；", warnings);
            return info;
        }
    }

    public class DungeonRun
    {
        public int Id;
        public DungeonInfo Info;
        public Map Map;
        public bool OwnsMap;
        public List<PlayerObject> Members = new List<PlayerObject>();
        public HashSet<int> EverEntered = new HashSet<int>();
        public long StartTime, EndTime, LeaveTime, NextAliveCheck;
        public int Kills, UsedSeconds, PendingDeaths;
        public Dictionary<string, int> KillsByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public DungeonState State = DungeonState.Running;
        public DungeonResultType Result;
        public string Grade;
    }
}
