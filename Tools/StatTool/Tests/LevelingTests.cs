// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Text.Json;
using Server.MirDatabase;
using Server.MirEnvir;

namespace StatTool.Tests;

internal static class LevelingTests
{
    public static void Run(string server, Func<string[], Process> child, Action<bool, string> check)
    {
        const string command = "--升级估算";
        bool offered = Jobs.Is([command, server]);
        check(offered, "数值工具提供独立的升级估算入口");
        if (!offered) return;
        string[] Stamp() => Directory.GetFiles(server, "*", SearchOption.AllDirectories).Order()
            .Select(f => $"{f} {File.GetLastWriteTimeUtc(f).Ticks} {Store.HashOf(File.ReadAllBytes(f))}").ToArray();

        Reply Read(int expected, params string[] extra)
        {
            var before = Stamp();
            using var worker = child([command, server, .. extra]);
            string text = worker.StandardOutput.ReadToEnd();
            worker.WaitForExit();
            var message = JsonSerializer.Deserialize<Reply>(text)!;
            check(worker.ExitCode == expected, "只读估算返回对应状态 " + message.Error);
            check(Stamp().SequenceEqual(before), "升级估算不改原目录内容和时间");
            return message;
        }

        var sample = Read(0).Levels!;
        check(sample.Maps is [{ Title: "青草坡" }], "所选数据库只有一张有刷怪的地图");
        check(sample.Levels.Take(4).Select(s => s.Level).SequenceEqual([1, 5, 10, 15]) &&
            sample.Levels[4].Required == 40_000_000, "按五级分档并读当前级到下一级的经验");
        check(sample.Targets.All(t => t.Name is not ("大首领" or "没地方刷的怪")), "不靠首领和没有刷怪点的怪升级");
        check(sample.Targets.Single(t => t.Name == "野怪" && t.Level == 15).Awards[6] == 100 && sample.ReduceByLevel, "引擎按等级差扣经验");
        check(Leveling.Estimate(sample, 30)[4].Maps.Count == 1, "只有一张图时不凑推荐数");
        string stray = Path.Combine(server, "不应写入.json");
        check(Read(2, "--结果", stray).Error.Length > 0 && !File.Exists(stray), "读取进程不接受写入选项");

        string configs = Path.Combine(server, "Configs");
        string setup = Path.Combine(configs, "Setup.ini"), limits = Path.Combine(configs, "LevelLimits.ini");
        string gates = Path.Combine(configs, "MapParameters.json");
        if (File.Exists(limits) || File.Exists(gates)) throw new InvalidOperationException("请用新生成的数值测试样例。");
        var original = File.ReadAllBytes(setup);
        try
        {
            File.WriteAllText(setup, "[Game]\r\nExpRate=1.5\r\n");
            File.WriteAllText(limits, "[Control]\r\nHighLevel=35\r\nFullSolo=1\r\n");
            File.WriteAllText(gates, "{\"m01\":{\"MinLevel\":20}}");
            var full = Read(0).Levels!;
            check(full.Levels.Last().Level == 30 && !full.ReduceByLevel && full.Multiplier == 1.5 &&
                full.Targets.Single(t => t.Name == "野怪" && t.Level == 15).Awards[6] == 225, "全额单人经验、全服倍率和等级上限");
            var rows = Leveling.Estimate(full, 30);
            check(rows[3].Maps.Count == 0 && rows[4].Maps.Count == 1, "最低等级以下不推荐，达到时可进");
            File.WriteAllText(gates, "{\"m01\":{\"MinRebirth\":1}}");
            check(Read(0).Levels!.Maps.Count == 0, "普通单人练级不推荐有转生门槛的图");
            File.WriteAllText(setup, "[Game]\r\nExpRate=0\r\n");
            File.Delete(gates);
            check(Leveling.Estimate(Read(0).Levels!, 30).All(s => s.Maps.Count == 0), "经验关闭时不显示无限大或零小时");
            File.WriteAllText(setup, "; 提示\r\n[Game]\r\nExpRate=不是数字\r\n");
            var bad = Read(2);
            check(bad.Error.Contains("Setup.ini") && bad.Error.Contains("第 3 行") && bad.Error.Contains("ExpRate"),
                "非法倍率按原始配置文件和行号说明，不拿默认值替代");
            File.WriteAllText(setup, "[Game]\r\nExpRate=1\r\n");
            File.WriteAllText(gates, "{\r\n  \"m01\": {\r\n    \"MinLevel\": -1\r\n  }\r\n}");
            bad = Read(2);
            check(bad.Error.Contains("MapParameters.json") && bad.Error.Contains("第 3 行") && bad.Error.Contains("最低等级"),
                "地图最低等级越界时标出原行");
            File.Delete(gates);
            File.WriteAllText(limits, "[Control]\r\nFullSolo=未知\r\n");
            bad = Read(2);
            check(bad.Error.Contains("LevelLimits.ini") && bad.Error.Contains("第 2 行") && bad.Error.Contains("FullSolo"),
                "全额经验开关填错能找回原行");
        }
        finally
        {
            File.WriteAllBytes(setup, original);
            File.Delete(limits);
            File.Delete(gates);
        }

        Rates(check);
    }

    private static void Rates(Action<bool, string> check)
    {
        var timer = new RespawnTimer { BaseSpawnRate = 12 };
        timer.Respawn.Add(new() { UserCount = 1, DelayLoss = .5 });
        timer.Respawn.Add(new() { UserCount = 2, DelayLoss = .25 });
        check(Leveling.Interval(new() { Delay = 0 }, timer) == 1 &&
            Leveling.Interval(new() { Delay = 8, RandomDelay = 2 }, timer) == 7.5, "固定和随机分钟使用引擎取整范围");
        check(Leveling.Interval(new() { Delay = 2, RandomDelay = 3 }, timer) == 2,
            "随机落到一分钟以内的部分都按一分钟");
        check(Leveling.Interval(new() { Delay = 99, RespawnTicks = 3 }, timer) == 18, "计时点按一人在线的计时间隔");
        var data = new LevelData([new(35, 10_800)], [new("白鹿", 35, 300, [30]), new("花鹿", 35, 600, [50])],
            [new("同名林", "a", 0, [new(0, 80), new(0, 40)]), new("同名林", "b", 0, [new(0, 36)]),
             new("山谷", "c", 0, [new(0, 600), new(1, 600)]), new("远山", "d", 0, [new(1, 60)])], 1, true, "");
        var maps = Leveling.Estimate(data, 30, 0).Single().Maps;
        check(maps.Take(3).Select(x => x.File).SequenceEqual(["c", "a", "d"]), "按经验排序，前三张不重复，同名按地图文件区分");
        check(maps[0] is { PerHour: 9600, Kills: 240, Limited: false, MainTarget: "花鹿" },
            "混打每两只用三十秒，一小时总共二百四十只");
        check(maps[1] is { PerHour: 3600, Hours: 3, Pace: LevelPace.Normal, Limited: true },
            "同图两个刷新点相加，恰好三小时不标黄");
        check(maps[3] is { Hours: 10, Pace: LevelPace.Slow }, "恰好十小时仍标黄");
        check((maps[3] with { Hours = 10.00001 }).Pace == LevelPace.VerySlow, "超过十小时才标红");
        var slower = Leveling.Estimate(data, 15, 0).Single().Maps;
        check(slower[0].PerHour == 4800 && slower[1] == maps[1], "伤害减半只影响打不完的图");
        check(Leveling.Estimate(data, 30, 5).Single().Maps[0].PerHour == 7200, "每只找怪五秒也算在一小时里");
        check(Leveling.Estimate(data with { Levels = [new(35, 0)] }, 30)[0].Maps.Count == 0, "升级经验为零不报瞬间升级");
        foreach (var pair in new[] { (0d, 0d), (double.NaN, 0d), (30d, -1d), (30d, double.PositiveInfinity) })
        {
            bool refused = false;
            try { Leveling.Estimate(data, pair.Item1, pair.Item2); }
            catch (UserException) { refused = true; }
            check(refused, "无效的伤害或找怪时间给中文提示");
        }
    }
}