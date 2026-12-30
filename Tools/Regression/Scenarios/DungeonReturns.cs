using System.Drawing;
using System.Reflection;
using System.Text.Json;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal sealed class TownReturnProfile : FixtureProfile
{
    public override string Name => "town-return";

    public override void Config() => File.WriteAllText("Configs/Dungeon.ini", $"""
        [设置]
        开启=1
        每日重置时间={(DateTime.Now.Hour + 12) % 24}
        下线回出口=1
        最大副本数=10
        [验收洞]
        地图=regression-cave
        入口=19,15
        独立副本=1
        组队=0
        每日次数=2
        时限=120
        通关=脚本
        失败停留=0
        """);

    public override void World(Envir world)
    {
        var cave = new MapInfo { Index = ++world.MapIndex, FileName = "regression-cave", Title = "验收洞" };
        cave.SafeZones.Add(new SafeZoneInfo { Info = cave, Location = new Point(21, 15), Size = 1 });
        cave.Movements.Add(new MovementInfo { Source = new Point(23, 15), MapIndex = cave.Index, Destination = new Point(21, 15) });
        cave.Movements.Add(new MovementInfo { Source = new Point(24, 15), MapIndex = cave.Index, Destination = new Point(21, 15), NeedMove = true });
        world.MapInfoList.Add(cave);
        var scroll = Item(world, "QaTownScroll", ItemType.Scroll, item => item.Shape = 1);
        for (int i = 1; i <= 8; i++)
            Role(world, i, false, 40, i is 1 or 7 or 8 ? [scroll] : []).BindLocation = new Point(15, 15);
    }

    public override void Scripts() => File.Copy(Path.Combine(Settings.MapPath, "regression.map"),
        Path.Combine(Settings.MapPath, "regression-cave.map"));
}

internal static partial class Scenarios
{
    [Scenario(1474, "副本回城、结算和镜像地图的安全区")]
    public static async Task<string> TownReturns(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, evidence);
        await lab.Start(port, token, "town-return");
        string[] steps = ["回城卷", "回城复活", "到点送出", "主动离开", "下线再上", "镜像和原图", "旧回城点", "旧镜像"];
        var errors = new List<string>();
        for (int i = 0; i < steps.Length; i++)
        {
            using var bot = await Join(i + 1, port, false, token);
            await lab.RequestConfiguration(port, "town-" + (i + 1), "QA-TOWN-" + (i + 1), token);
            if (i == 2) await bot.Expect<S.DungeonTimer>(token, p => !p.Show);
            await bot.Ping(token);
            if (i < 4 && (bot.MapFile != "regression" || bot.Location != new Point(15, 15)))
                errors.Add($"{steps[i]} 落点 {bot.MapFile} {bot.Location}");
        }
        await lab.Stop();
        string[] rows = File.ReadAllLines(Path.Combine(evidence, "回城.txt"));
        errors.AddRange(rows.Where(s => !s.StartsWith("通过 ")));
        Check.That(rows.Length == steps.Length && new FileInfo(Path.Combine(evidence, $"server-{port}-errors.log")).Length == 0,
            "回城核对不全或服务端有错误");
        using var counts = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(lab.NodeDirectory(port), "Server.MirDungeon.json")));
        var records = counts.RootElement.EnumerateObject().ToArray();
        Check.That(records.Length == 5 && records.All(p => p.Value.GetProperty("验收洞").GetProperty("Count").GetInt32() == 1),
            "每日次数没有按人保留一次");
        await lab.Start(port, token, "resume-node");
        for (int i = 0; i < 5; i++)
        {
            using var back = await Join(i + 1, port, false, token);
            await back.Ping(token);
            if (back.MapFile != "regression" || back.Location != new Point(15, 15))
                errors.Add($"{steps[i]} 重登 {back.MapFile} {back.Location}");
        }
        Check.That(errors.Count == 0, string.Join("，", errors));
        return "五种出口及重登都在原城镇，每人一次，另核对本图传送、镜像与公开地图";
    }

    internal static async Task InspectTownReturn(Envir world, string report, int id)
    {
        var rows = new List<string>();
        // 角色进入、登记和回城都在同一轮完成，跟玩家实际进副本一样。
        await world.RunOnMainLoop(() =>
        {
            var player = world.GetCharacterInfo($"QaRole{id:D3}").Player;
            var safe = new Point(21, 15);
            bool Town() => player.BindMapIndex == 1 && player.BindLocation == new Point(15, 15);
            RecordContinuity(rows, $"角色 {id}", () =>
            {
                if (id is 7 or 8)
                {
                    Check.That(player.Teleport(world.GetMapByNameAndInstance("regression-cave"), safe), "进入原图失败");
                    if (id == 8) player.BindMapIndex = -99;
                    player.UseItem(player.Info.Inventory[0].UniqueID);
                    Check.That(player.CurrentMap.Info.Index == 1 && player.CurrentLocation == new Point(15, 15),
                        "旧回城点未能返回城镇");
                    return;
                }
                if (id == 6)
                {
                    var create = typeof(Envir).Assembly.GetType("Server.MirEnvir.GomMirrorMaps", true)!.GetMethod("Create")!;
                    Check.That(create.Invoke(null, ["regression-cave", "QaMirror", "验收镜像", 90, "regression", (ushort)0]) is true, "创建镜像失败");
                    Check.That(player.Teleport(world.GetMapByNameAndInstance("QaMirror"), safe) && player.InSafeZone && Town(), "镜像回城点不符");
                    var original = world.GetMapByNameAndInstance("regression-cave");
                    Check.That(player.Teleport(original, safe) && player.BindMapIndex == original.Info.Index &&
                        player.BindLocation == safe, "公开地图的安全区未生效");
                    return;
                }

                Check.That(DungeonSystem.TryEnter(player, "验收洞"), "没有进入独立副本");
                var run = DungeonSystem.GetRun(player) ?? throw new InvalidOperationException("进入后查不到角色所在的副本");
                var copy = run.Map;
                player.ActionTime = player.MovementTime = 0;
                bool links = true;
                if (id == 1) Check.That(player.Walk(MirDirection.Right), "没走进安全区");
                else if (id == 4)
                {
                    player.CheckMovement(new Point(24, 15));
                    bool same = player.NPCData.GetValueOrDefault("NPCMoveMap") == copy;
                    links = player.CheckMovement(new Point(23, 15)) && same && player.CurrentMap == copy &&
                        player.CurrentLocation == safe;
                }
                else Check.That(player.Teleport(copy, safe), "传送安全区失败");

                player.ActionTime = 0;
                player.Turn(MirDirection.Down);
                bool kept = player.InSafeZone && Town();
                switch (id)
                {
                    case 1: player.UseItem(player.Info.Inventory[0].UniqueID); break;
                    case 2: player.Dead = true; player.TownRevive(); break;
                    case 3: run.EndTime = world.Time; break;
                    case 4: DungeonSystem.Leave(player); break;
                }
                Check.That(links, "本图传送目标不符");
                if (id == 4) Check.That(!player.NPCData.ContainsKey("NPCMoveMap") && !player.NPCData.ContainsKey("NPCMoveCoord"),
                    "离开后仍留着临时地图的传送点");
                Check.That(kept && !player.Dead && DungeonSystem.TodayCount(player, "验收洞") == 1, "回城点、存活或次数不符");
                var loop = typeof(Envir).GetField("_thread", BindingFlags.Instance | BindingFlags.NonPublic);
                Check.That(loop?.GetValue(world) == Thread.CurrentThread, "副本回城核对没有在服务端主循环执行");
            });
        });
        File.AppendAllLines(Path.Combine(report, "回城.txt"), rows);
    }
}
