using System.Drawing;
using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 的怪物攻城、记忆传送和在线泡经验（claude/gom-cmd2-maps）。
/// #ACT
///   MISSION 地图 X Y            怪物攻城的集合点，全服一个，重启后要重设
///   PARAM4 范围                 刷怪点周围多大一圈，配合 PARAM1（X）PARAM2（Y）PARAM3（数量）
///   MOBPLACE 怪物名             在集合点那张地图刷怪，刷出来就往集合点走，路上遇到人照打；大刀、弓箭守卫不打它们
///   TAGMAPINFO n               记下现在的地图和坐标，n = 1 到 6，跟着人物存
///   TAGMAPMOVE n               传送到记下的位置
///   SETAUTOGETEXP 秒 经验 是否安全区 地图 [0|1]   在线泡经验，下线失效；0 0 = 停。和安全区泡点用一个计时，两边都符合时只给这一份
/// 文字：&lt;$TAGMAPNAME1&gt; &lt;$TAGX1&gt; &lt;$TAGY1&gt; 到 6，没记过显示空白
/// </summary>
public partial class NPCSegment
{
    private const int ClassicGomTagCount = 6;
    private static (string Map, Point Location)? ClassicGomMission;
    private int ClassicGomParam4;

    static partial void AddClassicGomMaps(Dictionary<string, ClassicGomCommand> table)
    {
        table["MISSION"] = new("MISSION 地图 X Y",
            a => ClassicGomFirstError(ClassicGomCount(a, 3, 3), ClassicGomNumberAt(a, 1, 0, short.MaxValue, "X 坐标"), ClassicGomNumberAt(a, 2, 0, short.MaxValue, "Y 坐标")),
            World: true, Act: call =>
            {
                if (!call.Number(1, 0, short.MaxValue, "X 坐标", out long x) || !call.Number(2, 0, short.MaxValue, "Y 坐标", out long y)) return;
                var point = new Point((int)x, (int)y);
                if (VFMap(call.Player, call.Text(0)) is not { } map) call.Fail($"找不到地图「{call.Text(0)}」");
                else if (!map.ValidPoint(point)) call.Fail($"{map.Info.FileName} 的 {x},{y} 站不了人，集合点没有改");
                else ClassicGomMission = (ClassicGomMapName(map), point);
            });

        table["PARAM4"] = new("PARAM4 范围",
            a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), ClassicGomNumberAt(a, 0, 0, 100, "范围")), World: true,
            Act: call => call.Segment.ClassicGomParam4 = call.Number(0, 0, 100, "范围", out long range) ? (int)range : 0);

        table["MOBPLACE"] = new("先写 MISSION、PARAM1 X、PARAM2 Y、PARAM3 数量、PARAM4 范围，再写 MOBPLACE 怪物名",
            a => ClassicGomCount(a, 1, 1), World: true, Act: PlaceClassicGomMob);

        table["TAGMAPINFO"] = new("TAGMAPINFO 1（1 到 6）",
            a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), ClassicGomNumberAt(a, 0, 1, ClassicGomTagCount, "编号")),
            Act: call =>
            {
                if (!call.Number(0, 1, ClassicGomTagCount, "编号", out long tag) || call.Player.CurrentMap is not { } map) return;
                if (!ClassicGomTagAllowed(call.Player, map))
                {
                    call.Player.ReceiveChat("这里不能记录位置。", ChatType.System);
                    call.Stop();
                    return;
                }
                ScriptVars.SetString(call.Player, ClassicGomTagVar("地图", tag, true), ClassicGomMapName(map));
                ScriptVars.SetInt(call.Player, ClassicGomTagVar("X", tag, false), call.Player.CurrentLocation.X);
                ScriptVars.SetInt(call.Player, ClassicGomTagVar("Y", tag, false), call.Player.CurrentLocation.Y);
            });

        table["TAGMAPMOVE"] = new("TAGMAPMOVE 1（1 到 6）",
            a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), ClassicGomNumberAt(a, 0, 1, ClassicGomTagCount, "编号")),
            Act: call =>
            {
                var player = call.Player;
                if (!call.Number(0, 1, ClassicGomTagCount, "编号", out long tag)) return;
                if (player.Dead || player.CurrentMap is not { } here) { call.Stop(); return; }
                string name = ScriptVars.GetString(player, ClassicGomTagVar("地图", tag, true));
                if (name.Length == 0)
                {
                    player.ReceiveChat($"第 {tag} 个位置还没有记录。", ChatType.System);
                    call.Stop();
                    return;
                }
                if (here.Info.NoTeleport || here.Info.NoEscape)
                {
                    player.ReceiveChat("这里不能传送。", ChatType.System);
                    call.Stop();
                    return;
                }
                var point = new Point((int)ScriptVars.GetInt(player, ClassicGomTagVar("X", tag, false)), (int)ScriptVars.GetInt(player, ClassicGomTagVar("Y", tag, false)));
                if (Envir.GetMapByNameAndInstance(name) is { } map && ClassicGomTagAllowed(player, map) && player.RequestEtTeleport(map, point, "记忆传送")) return;
                player.ReceiveChat($"第 {tag} 个位置现在去不了。", ChatType.System);
                call.Stop();
            });

        table["SETAUTOGETEXP"] = new("SETAUTOGETEXP 60 100 1 3（秒 经验 是否安全区 地图，地图写 * 是任何地图）",
            a => ClassicGomFirstError(ClassicGomNumberAt(a, 0, 0, 86400, "秒数"), ClassicGomNumberAt(a, 1, 0, uint.MaxValue, "经验"),
                a.Count == 2 && a[0] == "0" ? null : ClassicGomFirstError(ClassicGomCount(a, 4, 5), ClassicGomNumberAt(a, 2, 0, 1, "是否安全区")),
                a.Count > 4 ? ClassicGomNumberAt(a, 4, 0, 1, "聚灵珠") : null),
            Act: call =>
            {
                if (!call.Number(0, 0, 86400, "秒数", out long seconds) || !call.Number(1, 0, uint.MaxValue, "经验", out long experience)) return;
                if (seconds == 0 || experience == 0)
                {
                    SafeZoneRewards.ClearScript(call.Player);
                    return;
                }
                if (!call.Number(2, 0, 1, "是否安全区", out long safe)) return;
                string name = call.Text(3).Trim();
                Map map = name == "*" ? null : VFMap(call.Player, name);
                if (name != "*" && map == null) call.Fail($"找不到地图「{name}」");
                else SafeZoneRewards.SetScript(call.Player, (int)seconds, (uint)experience, safe == 1, map == null ? null : ClassicGomMapName(map));
            });
    }

    static partial void AddClassicGomMapTokens(Dictionary<string, Func<PlayerObject, int, string>> table)
    {
        static Func<PlayerObject, int, string> Tag(Func<PlayerObject, int, string> read) => (player, tag) =>
            tag is < 1 or > ClassicGomTagCount ? null : ScriptVars.GetString(player, ClassicGomTagVar("地图", tag, true)).Length == 0 ? string.Empty : read(player, tag);

        table["TAGMAPNAME"] = Tag((player, tag) =>
        {
            string name = ScriptVars.GetString(player, ClassicGomTagVar("地图", tag, true));
            return Envir.GetMapByNameAndInstance(name)?.Info is { } info ? DisplayNames.Map(info.FileName, info.Title) : name;
        });
        table["TAGX"] = Tag((player, tag) => ScriptVars.GetString(player, ClassicGomTagVar("X", tag, false)));
        table["TAGY"] = Tag((player, tag) => ScriptVars.GetString(player, ClassicGomTagVar("Y", tag, false)));
    }

    /// <summary>禁止传送、禁止召回的图，副本，正在攻城的城堡，别人的皇宫，都不能记也不能去。</summary>
    private static bool ClassicGomTagAllowed(PlayerObject player, Map map) =>
        !map.Info.NoTeleport && !map.Info.NoRecall && !(map.DungeonInstance && map.Info.ScriptMirrorAlias == null) && !DungeonSystem.Runs.Any(run => run.Map == map) &&
        !Envir.Conquests.Any(castle => castle.WarIsOn && (castle.ConquestMap == map || castle.PalaceMap == map) || castle.PalaceMap == map && player.MyGuild?.Conquest != castle);

    /// <summary>镜像地图用它自己的编号，不然会认成原来那张。</summary>
    private static string ClassicGomMapName(Map map) => map.Info.ScriptMirrorAlias ?? map.Info.FileName;

    /// <summary>记忆传送存在人物脚本变量里，不改存档格式。</summary>
    private static ScriptVars.VarRef ClassicGomTagVar(string part, long tag, bool text) =>
        ScriptVars.Named(null, ScriptVars.VarScope.Player, $"记忆传送{tag}{part}", text);

    private static void PlaceClassicGomMob(ClassicGomCall call)
    {
        if (EtSpawnControl.PauseScript) return;
        var segment = call.Segment;
        if (ClassicGomMission is not { } mission)
        {
            call.Fail("还没有用 MISSION 设集合点");
            return;
        }
        if (!int.TryParse(segment.Param1, NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) || x < 0 || segment.Param2 < 0 ||
            segment.Param3 is < 1 or > ScriptMonsterLimit)
        {
            call.Fail($"PARAM1 要是 X 坐标，PARAM2 要是 Y 坐标，PARAM3 是数量（1 到 {ScriptMonsterLimit}），现在是「{segment.Param1}」「{segment.Param2}」「{segment.Param3}」");
            return;
        }
        if (Envir.GetMapByNameAndInstance(mission.Map) is not { } map)
        {
            call.Fail($"集合点的地图 {mission.Map} 不在了");
            return;
        }
        if (FindGomMonsterInfo(call.Text(0)) is not { } info)
        {
            call.Stop();
            return;
        }

        var center = new Point(x, segment.Param2);
        int range = segment.ClassicGomParam4;
        Point[] path = null;
        int placed = 0;
        for (int i = 0; i < segment.Param3; i++)
        {
            for (int attempt = 0; attempt < 16; attempt++)
            {
                var point = new Point(center.X + Envir.Random.Next(-range, range + 1), center.Y + Envir.Random.Next(-range, range + 1));
                if (!map.ValidPoint(point)) continue;
                var monster = MonsterObject.GetMonster(info);
                if (monster == null) return;
                path ??= SiegePath(map, map.ValidPoint(center) ? center : point, mission.Location);
                monster.StartSiege(path); // 先给路再放到地图上，免得守卫抢先打
                if (!monster.Spawn(map, point)) continue;
                placed++;
                break;
            }
        }
        if (placed == 0) call.Fail($"{map.Info.FileName} 的 {center.X},{center.Y} 周围 {range} 格没有能站的地方，一只也没刷出来");
    }

    private const int SiegePathsKept = 16;
    private const long SiegePathLife = 60_000;
    private static readonly List<(Map Map, Point From, Point To, Point[] Path, long Until)> SiegePaths = [];
    private static int _siegeSearches;
    private static long _siegeSearchUntil;

    /// <summary>同一个刷怪点到同一个集合点，一分钟内用同一条路。一秒最多找四次新的，再多的先直着走，免得全服卡住。</summary>
    private static Point[] SiegePath(Map map, Point from, Point to)
    {
        lock (SiegePaths)
        {
            SiegePaths.RemoveAll(kept => Envir.Time >= kept.Until);
            int known = SiegePaths.FindIndex(kept => kept.Map == map && kept.From == from && kept.To == to);
            if (known >= 0) return SiegePaths[known].Path;
            if (Envir.Time >= _siegeSearchUntil) (_siegeSearches, _siegeSearchUntil) = (0, Envir.Time + 1000);
            if (++_siegeSearches > 4) return [to];
            var path = FindSiegePath(map, from, to);
            if (SiegePaths.Count >= SiegePathsKept) SiegePaths.RemoveAt(0);
            SiegePaths.Add((map, from, to, path, Envir.Time + SiegePathLife));
            return path;
        }
    }

    /// <summary>
    /// 一批怪共用一条路。引擎的怪物只会朝目标直走，绕不开大片墙，所以先把路逐格找好。
    /// 只看地形，不看临时站着的人和怪；路太远或走不通时就直着走。
    /// </summary>
    private static Point[] FindSiegePath(Map map, Point from, Point to)
    {
        const int maxVisited = 60_000;
        var open = new PriorityQueue<Point, int>();
        var via = new Dictionary<Point, (Point Previous, int Cost)> { [from] = (from, 0) };
        var closed = new HashSet<Point>();
        open.Enqueue(from, 0);
        while (closed.Count < maxVisited && open.TryDequeue(out Point point, out _))
        {
            if (!closed.Add(point)) continue;
            if (point == to)
            {
                var path = new Point[via[to].Cost + 1];
                for (int i = path.Length - 1; i >= 0; i--, point = via[point].Previous) path[i] = point;
                return path;
            }
            int cost = via[point].Cost + 1;
            for (int i = 0; i < 8; i++)
            {
                var next = Functions.PointMove(point, (MirDirection)i, 1);
                if (!map.ValidPoint(next) || closed.Contains(next) || via.TryGetValue(next, out var seen) && seen.Cost <= cost) continue;
                via[next] = (point, cost);
                open.Enqueue(next, cost + Functions.MaxDistance(next, to));
            }
        }
        return [to];
    }
}
