// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Server.MirDatabase;

namespace ScriptCheckup.Tests;

internal static class SpawnTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        void Test(string name, bool ok) => check("刷怪体检 " + name, ok, "");
        static SpawnGrid Grid(int n, Func<int, int, bool>? canWalk = null) => new(n, n,
            from x in Enumerable.Range(0, n)
            from y in Enumerable.Range(0, n)
            where canWalk == null || canWalk(x, y)
            select new Point(x, y));
        static SpawnGroup Group(int id, int x, int y, int count, int spread = 0, int sight = 2) =>
            new(id, 1, "野怪", 16, sight, true, false, new(x, y), spread, count);
        static SpawnZone Zone(List<SpawnGroup> rows, params SpawnLanding[] starts) => new("试验谷", "Test", rows, [.. starts]);
        var land = Grid(41);
        SpawnSummary Scan(SpawnZone zone, SpawnLimits? limits = null, SpawnGrid? grid = null) =>
            SpawnCheck.Analyze([zone], limits ?? new(), _ => grid ?? land);
        var center = new SpawnLanding(new(20, 20), "入口", Destination: true);
        var four = Zone([Group(1, 20, 20, 20, 5), Group(2, 20, 20, 25, 5), Group(3, 20, 20, 25, 5), Group(4, 20, 20, 25, 5)], center);
        var scan = Scan(four);
        var crowd = scan.Issues.Single(r => r.Kind == SpawnRisk.刷怪成堆);
        Test("原地四组，交叠格不能重复算", crowd.Count == 95 && Math.Abs(crowd.CellsPerMonster!.Value - 121.0 / 95) < 1e-8);
        Test("刷点可追溯", crowd.Detail.Contains("1、2、3、4") && crowd.Advice.Contains("分散"));
        var close = scan.Issues.Single(r => r.Kind == SpawnRisk.落点被围);
        Test("一屏是配置总数，发现只按视野内格数", close.InView == 95 && Math.Abs(close.Alerted!.Value - 95.0 * 25 / 121) < 1e-8);
        Test("离门远的中心也会覆盖门口", Scan(Zone([Group(1, 38, 20, 350, 20, 4)], center)).RiskyLandings == 1);
        Test("刚好达到发现阈值", Scan(Zone([Group(1, 18, 20, 8)], center)).RiskyLandings == 1);
        Test("刚好在一屏边缘", Scan(Zone([Group(1, 36, 20, 30)], center)).RiskyLandings == 1);
        Test("两个条件均差一只", Scan(Zone([Group(1, 22, 22, 7), Group(2, 36, 20, 22)], center)).RiskyLandings == 0);
        Test("提高阈值不会沿用上次结果", Scan(four, new() { NoticeLimit = 100, ScreenLimit = 100 }).RiskyLandings == 0);
        Test("同格被动怪不算围攻", Scan(Zone([Group(1, 20, 20, 150) with { Hostile = false }], center)).RiskyLandings == 0);
        var blocked = Grid(41, (x, y) => x != 18 || y != 20);
        Test("零范围落墙没有可刷格", Scan(Zone([Group(1, 18, 20, 9)]), grid: blocked).Issues.Single().Kind == SpawnRisk.无可刷格);
        Test("中心是墙但能刷到周边", Scan(Zone([Group(1, 18, 20, 9, 2)]), grid: blocked).Issues.Single().Kind == SpawnRisk.墙内);
        Test("界外坐标不溢出", Scan(Zone([Group(1, int.MaxValue, -1, 12, 65535)])).Issues.Single().Kind == SpawnRisk.图外);
        var only = Grid(41, (x, y) => x == 20 && y == 20);
        Test("小图不能只把中心挪到图外", Scan(Zone([Group(1, 20, 20, 8, 6)], center), grid: only)
            .Issues.Single().Advice.Contains("先缩小范围"));
        Test("一格可走时按一格分布", Scan(Zone([Group(1, 20, 20, 8, 6)], center), grid: only).MaxAlerted == 8);
        Test("有路无怪", Scan(Zone([], center)).Issues.Single().Kind == SpawnRisk.有路无怪 && Scan(Zone([])).Total == 0);
        var boss = Group(1, 9, 9, 2) with { Boss = true, Level = 35 };
        var weak = Group(2, 5, 5, 1) with { Level = 10, Monster = 2 };
        var levels = Scan(Zone([boss, weak]));
        Test("首领和等级差检查", levels.Issues.Any(i => i.Kind == SpawnRisk.新手图首领) && levels.Issues.Any(i => i.Kind == SpawnRisk.等级悬殊));
        Test("门槛可调", Scan(Zone([boss, weak]), new() { BeginnerLevel = 9, LevelGap = 26 }).Total == 0);
        var mix = Scan(Zone([Group(1, 5, 5, 5, 2), Group(2, 7, 5, 6, 2) with { Monster = 2 }]));
        Test("不同种的范围恰好重合六成", mix.Issues.Single().Count == 11 && Math.Abs(mix.Issues.Single().CellsPerMonster!.Value - 35d / 11) < 1e-8);
        Test("部分相邻不连成一大团", Scan(Zone([Group(1, 5, 5, 5, 2), Group(2, 7, 5, 6, 2), Group(3, 9, 5, 7, 2)])).Issues.All(i => i.Count < 18));
        Test("单向出口不当成入口", Scan(Zone([], new SpawnLanding(new(1, 1), "门口"))).Total == 0);
        var danger = four with { Groups = [.. four.Groups.Select(g => g with { Level = 45 }), weak] };
        var normal = Zone(Enumerable.Range(1, 100).Select(i => Group(i, 20, 20, 20, 12)).ToList());
        var rank = SpawnCheck.Analyze([normal, danger], new(), _ => land);
        Test("守门强敌比普通怪多组混刷更靠前", rank.Issues.First().Count == 95 && rank.Issues[0].Detail.Contains("刷区叠在"));
        var away = Scan(danger with { Landings = [new(new(14, 14), "门口")] });
        Test("门口在刷区外不算守门", !away.Issues.Any(i => i.Detail.Contains("刷区叠在")));
        Test("先排再截", SpawnCheck.Analyze([normal, danger], new() { MaxResults = 1 }, _ => land).Issues.Single().Count == 95);
        var many = SpawnCheck.Analyze(Enumerable.Repeat(four, 40), new(), _ => land);
        Test("上限五十条", many.Total == 80 && many.Issues.Count == 50);
        Test("可走、图内、一屏可刷分开计", Scan(Zone([Group(8, 20, 20, 20)], center,
            new(new(18, 20), "传送", Destination: true), new(new(-1, 20), "传送", Destination: true)), grid: blocked)
            is { Destinations: 3, InBoundsDestinations: 2, WalkableDestinations: 1, NearbyDestinations: 2, RiskyDestinations: 1 });
        Test("缺图保留重合提醒，不猜落点或墙", SpawnCheck.Analyze([four], new(), _ => throw new IOException("缺地图"))
            is { SkippedMaps: 1, CheckedLandings: 0, Issues: [{ Kind: SpawnRisk.刷怪成堆 }] });
        Test("找不到编号不算会攻击", Scan(Zone([Group(1, 20, 20, 900) with { Known = false }], center))
            is { RiskyLandings: 0, Issues: [{ Kind: SpawnRisk.怪物缺失 }] });
        static bool Reject<T>(Action run) where T : Exception
        {
            try { run(); return false; } catch (T) { return true; }
        }
        Test("阈值越界", Reject<UserException>(() => Scan(four, new() { MaxResults = 51 })) &&
            Reject<UserException>(() => Scan(four, new() { NoticeLimit = 0 })) &&
            Reject<UserException>(() => Scan(four, new() { OverlapPercent = 50 })));
        Test("可以停止", Reject<OperationCanceledException>(() => SpawnCheck.Analyze([four], new(), _ => land, new CancellationToken(true))));

        var first = new MapInfo { Index = 1, Title = "起点", FileName = "A" };
        var second = new MapInfo { Index = 2, Title = "目标", FileName = "B" };
        var arrival = new Point(2, 2);
        first.Movements.Add(new() { Source = new(0, 1), MapIndex = 2, Destination = arrival });
        first.Movements.Add(new() { Source = new(0, 2), MapIndex = 2, Destination = arrival });
        first.Movements.Add(new() { Source = new(0, 2), MapIndex = 99, Destination = arrival });
        second.SafeZones.Add(new() { Location = arrival, StartPoint = true });
        second.Movements.Add(new() { Source = arrival, MapIndex = 2, Destination = arrival });
        second.Respawns.Add(new() { RespawnIndex = 100, Location = arrival, Count = 14, MonsterIndex = 1 });
        second.Respawns.Add(new() { RespawnIndex = 101, Location = arrival, Count = 0, MonsterIndex = 2 });
        MonsterInfo guard = new() { Index = 1, Name = "城里守卫", AI = 6 };
        var parts = SpawnCheck.Collect([first, second], [guard], out int invalid);
        Test("传送源和目标分图，复活同点去重", parts[0].Landings.Count == 2 &&
            parts[1].Landings is [{ Start: true, Destination: true }] && invalid == 1);
        Test("换顺序仍保留复活属性", SpawnCheck.Collect([second, first], [guard], out _)[0].Landings is [{ Start: true, Destination: true }]);
        Test("停刷项和守卫", parts[1].Groups is [{ Id: 100, Hostile: false }]);
        Test("重号不能任取一条", SpawnCheck.Collect([second], [guard, guard], out _)[0].Groups is [{ Known: false }] &&
            Reject<UserException>(() => SpawnCheck.Collect([first, first], [guard], out _)));

        string folder = Directory.CreateDirectory(Path.Combine(work, "刷怪")).FullName;
        var map = new byte[52 + 6 * 12];
        map[0] = 3; map[2] = 2; map[52 + 1] = 128;
        string terrain = Path.Combine(folder, "Test.map");
        File.WriteAllBytes(terrain, map);
        var tiles = SpawnGrid.Read(terrain);
        Test("引擎读地形，坐标轴及墙正确", tiles.Width == 3 && tiles.Height == 2 &&
            tiles.Count(SpawnBox.Around(new(0, 0), 0)) == 0 && tiles.Count(SpawnBox.Around(new(0, 0), 6)) == 5);
        Test("地图没被改动", File.ReadAllBytes(terrain).SequenceEqual(map));
        var huge = new byte[20] { 1, 0, 0x43, 0x23, 0xff, 0x7f, 0xff, 0x7f, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        Test("过大尺寸在分配前拒绝", Reject<InvalidDataException>(() => SpawnGrid.Validate(huge)));
        Test("截断地图头和格子区", Reject<InvalidDataException>(() => SpawnGrid.Validate(map.AsSpan(0, 16))) &&
            Reject<InvalidDataException>(() => SpawnGrid.Validate(map.AsSpan(0, 62))));
        Test("缺库时报错", Reject<UserException>(() => SpawnCheck.Scan(folder)));
        File.WriteAllBytes(terrain, [1, 2, 3]);
        Test("坏图不拖垮其他地图", SpawnCheck.Inspect([four, four with { File = "缺" }], folder, new(), null, default)
            is { SkippedMaps: 2, Total: 2, Notes.Count: 3 });
        var report = Scan(four with { Title = "[x](a)|<br>\n" });
        string output = Path.Combine(folder, "报告.md");
        SpawnReport.Write(report, output);
        var body = File.ReadAllText(output);
        Test("报告只新建，不能覆盖地图或旧报告", Reject<IOException>(() => SpawnReport.Write(scan, output)) &&
            Reject<UserException>(() => SpawnReport.Write(scan, terrain)) && body == File.ReadAllText(output) &&
            File.ReadAllBytes(terrain).SequenceEqual(new byte[] { 1, 2, 3 }));
        Test("报告不把名字当链接和表格", !body.Contains("[x]") && !body.Contains("<br>") && body.Contains("&#124;") && body.Contains("95"));
    }
}