using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1601, "墙多的图撒怪也刷够数")]
    public static async Task<string> SpawnCounts(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string path = Path.Combine(evidence, "撒怪数量");
        await using (var sample = new Lab(root, path))
            await sample.Start(port, token, "storage-SpawnCounts");
        var rows = File.ReadAllLines(Path.Combine(path, "数量.txt"));
        var failed = rows.Where(row => row.StartsWith("失败 ")).ToArray();
        Check.That(rows.Length > 0 && failed.Length == 0, string.Join("；", failed));
        return "百格里只有一格能站，要一百只就有一百只，都站在能走的地方；没有落脚点会写日志；有人挡着换旁边，不叠上去；一个坏刷怪点不拖累后面的";
    }

    internal static void RulesSpawnCounts(Envir world, string report)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        const int side = 200;
        var rows = new List<string>();
        var breed = new MonsterInfo { Index = 9601, Name = "QaCrowd", Level = 1, AttackSpeed = 2500, MoveSpeed = 1800 };
        breed.Stats[Stat.HP] = 10;
        world.MonsterInfoList.Add(breed);
        Settings.Multithreaded = false; // 没有开主循环，怪不分给别的线程

        void Run(string label, Action<Map, PlayerObject> run) => RecordContinuity(rows, label, () => WithRuntimeConnection(connection =>
        {
            var map = new Map(new MapInfo { Index = 97, FileName = "qa-crowd", Title = "撒怪" })
                { Width = side, Height = side, Cells = new Cell[side, side], DoorIndex = new Door[side, side] };
            for (int x = 0; x < side; x++)
            for (int y = 0; y < side; y++)
                map.Cells[x, y] = new Cell { Attribute = x % 10 == 0 && y % 10 == 0 ? CellAttribute.Walk : CellAttribute.HighWall };
            map.GetWalkableCells();
            var actor = new PlayerObject
            {
                Info = new CharacterInfo { Index = 44, Name = "QaCaller", Level = 20, Heroes = [], AccountInfo = new AccountInfo() },
                Stats = new Stats(), CurrentMap = map, CurrentLocation = new Point(0, 0), Connection = connection
            };
            actor.Info.Player = actor;
            world.MapList.Add(map);
            try { run(map, actor); }
            finally
            {
                foreach (var monster in Crowd(map))
                {
                    map.RemoveObject(monster);
                    monster.Despawn();
                }
                world.MapList.Remove(map);
            }
        }));

        MonsterObject[] Crowd(Map map) => world.Objects.OfType<MonsterObject>().Where(monster => monster.CurrentMap == map).ToArray();

        void Script(PlayerObject actor, params string[] lines)
        {
            var segment = new NPCSegment(new NPCPage("[@撒怪]"), [], [], [], [], []);
            foreach (string line in lines) segment.ParseAct(segment.ActList, line);
            Check.That(segment.ActList.Count == lines.Length, $"只认出 {segment.ActList.Count} 行");
            typeof(NPCSegment).GetMethod("Act", hidden, [typeof(IList<NPCActions>), typeof(PlayerObject), typeof(bool).MakeByRefType()])!
                .Invoke(segment, [segment.ActList, actor, false]);
        }

        Run("范围撒怪", (map, actor) =>
        {
            Script(actor, "MONGENEX qa-crowd 100 100 QaCrowd 50 100");
            var crowd = Crowd(map);
            Check.That(crowd.Length == 100, $"要 100 只，刷了 {crowd.Length} 只");
            Check.That(crowd.All(monster => map.ValidPoint(monster.CurrentLocation) &&
                Functions.InRange(monster.CurrentLocation, new Point(100, 100), 50)), "有怪在墙里或者出了范围");
        });
        Run("没有落脚点", (map, actor) =>
        {
            for (int again = 0; again < 3; again++) Script(actor, "MONGENEX qa-crowd 5 5 QaCrowd 3 20"); // 定时页会一直跑，日志一分钟只记一条
            Check.That(Crowd(map).Length == 0, "墙里刷出了怪");
            Check.That(MessageQueue.Instance.MessageLog.Count(line => line.Contains("5,5 周围 3 格没有能站的地方")) == 1, "日志不是一条");
        });
        Run("先避开挡着的", (map, actor) =>
        {
            Script(actor, "MONGENEX qa-crowd 5 0 QaCrowd 5 2");
            Check.That(Crowd(map).Select(monster => monster.CurrentLocation).Distinct().Count() == 2, "旁边有空位却叠在一起");
            Script(actor, "MONGENEX qa-crowd 5 0 QaCrowd 5 1");
            Check.That(Crowd(map).Length == 2, "都站满了还叠上去");
            Check.That(!MessageQueue.Instance.MessageLog.Any(line => line.Contains("5,0 周围")), "站满了不算坐标写错");
        });
        Run("攻城的怪", (map, actor) =>
        {
            Script(actor, "MISSION qa-crowd 100 100", "PARAM1 50", "PARAM2 50", "PARAM3 80", "PARAM4 40", "MOBPLACE QaCrowd");
            Check.That(Crowd(map).Length == 80, $"要 80 只，刷了 {Crowd(map).Length} 只");
        });
        Run("随机落点", (map, actor) =>
        {
            for (int i = 0; i < 300; i++)
                Check.That(map.ValidPoint(actor.GetRandomPoint(1, 0, map)), "随机点落在墙里");
        });
        Run("坏刷怪点不拖累后面", (map, actor) =>
        {
            RespawnInfo Point(int x, int count) => new() { MonsterIndex = breed.Index, Location = new Point(x, 0), Count = (ushort)count, Delay = 30 };
            MapRespawn Add(RespawnInfo info, List<Point> cells)
            {
                var respawn = new MapRespawn(info) { Map = map, WalkableCells = cells };
                map.Respawns.Add(respawn);
                return respawn;
            }
            var bad = Add(Point(900, 1), []);
            var good = Add(Point(10, 0), [new Point(10, 0)]);
            typeof(Map).GetMethod("ProcessRespawns", hidden)!.Invoke(map, null);
            Check.That(bad.RespawnTime - world.Time == Settings.Minute, "坏的那个没有过一分钟再试");
            Check.That(good.RespawnTime - world.Time == 30 * Settings.Minute, $"后面那个等了 {(good.RespawnTime - world.Time) / 1000} 秒，应该是 1800 秒");
        });
        File.WriteAllLines(Path.Combine(report, "数量.txt"), rows);
    }
}
