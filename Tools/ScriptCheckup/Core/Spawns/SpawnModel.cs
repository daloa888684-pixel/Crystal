// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;

namespace ScriptCheckup;

public sealed record SpawnLimits
{
    public int MinimumCount { get; init; } = 8;
    public int OverlapPercent { get; init; } = 60;
    public int CellsPerMonster { get; init; } = 4;
    public int ScreenRadius { get; init; } = 16;
    public int NoticeLimit { get; init; } = 8;
    public int ScreenLimit { get; init; } = 30;
    public int LevelGap { get; init; } = 25;
    public int BeginnerLevel { get; init; } = 10;
    public int MaxResults { get; init; } = 50;

    internal void Validate()
    {
        Guard(MinimumCount, 2, 100000, "成堆只数");
        Guard(OverlapPercent, 51, 100, "重合百分比");
        Guard(CellsPerMonster, 1, 10000, "每只留格");
        Guard(ScreenRadius, 1, 100, "一屏半径");
        Guard(NoticeLimit, 1, 100000, "发现玩家");
        Guard(ScreenLimit, 1, 100000, "一屏只数");
        Guard(LevelGap, 1, 65535, "等级差");
        Guard(BeginnerLevel, 1, 65535, "新手等级");
        Guard(MaxResults, 1, 50, "显示条数");
        static void Guard(int number, int min, int max, string name)
        {
            if (number < min || number > max) throw new UserException($"{name}请填 {min} 到 {max}。");
        }
    }
}

public enum SpawnRisk { 落点被围, 刷怪成堆, 图外, 墙内, 无可刷格, 有路无怪, 等级悬殊, 新手图首领, 怪物缺失 }

public sealed record SpawnIssue(SpawnRisk Kind, string Map, string File, Point Position, long Count,
    string Detail, string Advice, double Priority, double? CellsPerMonster = null, double? Alerted = null, double? InView = null)
{
    public string Where => $"{Map} [{File}]（{Position.X},{Position.Y}）";
}

public sealed class SpawnSummary
{
    public required SpawnLimits Limits { get; init; }
    public int Maps { get; internal set; }
    public int Groups { get; internal set; }
    public int Landings { get; internal set; }
    public int WithSpawns { get; internal set; }
    public int Destinations { get; internal set; }
    public int InBoundsDestinations { get; internal set; }
    public int NearbyDestinations { get; internal set; }
    public int WalkableDestinations { get; internal set; }
    public int RiskyDestinations { get; internal set; }
    public int CheckedLandings { get; internal set; }
    public int RiskyLandings { get; internal set; }
    public double MaxAlerted { get; internal set; }
    public int Total { get; internal set; }
    public int SkippedMaps { get; internal set; }
    public IReadOnlyList<SpawnIssue> Issues { get; internal set; } = [];
    public SpawnIssue? WorstCrowd { get; internal set; }
    public List<string> Notes { get; } = [];
    public string DestinationCaption => $"其中传送目的地 {Destinations} 个，核实在图内 {InBoundsDestinations} 个，" +
        $"一屏内有主动怪可刷 {NearbyDestinations} 个。能站 {WalkableDestinations} 个，其中可能被围 {RiskyDestinations} 个。";
    public string Caption => $"地图 {Maps} 张，刷怪 {Groups} 组。落点 {Landings} 个，有刷怪 {WithSpawns} 个，" +
        $"核实 {CheckedLandings} 个，可能被围 {RiskyLandings} 个。共 {Total} 条，列出 {Issues.Count} 条。";
}

// World 读取完成后只用值对象，统计时不再访问引擎的全局表。
internal sealed record SpawnGroup(int Id, int Monster, string Name, int Level, int Sight, bool Hostile,
    bool Boss, Point Center, int Radius, int Count, bool Known = true);
internal sealed record SpawnLanding(Point At, string Source, bool Start = false, bool Destination = false);
internal sealed record SpawnZone(string Title, string File, List<SpawnGroup> Groups, List<SpawnLanding> Landings);