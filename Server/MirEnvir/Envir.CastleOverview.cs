using System.Drawing;
using Server.MirObjects;

namespace Server.MirEnvir;

public sealed record CastleDefenseStatus(string Kind, string Name, Point Location, int? Health, string State);
public sealed record CastleOverview(int Index, string Name, string Owner, uint Gold, byte TaxRate, bool AtWar,
    DateTime? WarEnds, CastleDefenseStatus[] Defenses)
{
    public ulong TodayIncome { get; init; }
    public uint TodayEnergy { get; init; }
    public uint DailyEnergy { get; init; }
    public CastleLevel Level { get; init; } = new();
}

public partial class Envir
{
    private readonly object castleOverviewLock = new();
    private volatile TaskCompletionSource<CastleOverview[]> pendingCastleOverview;

    public Task<CastleOverview[]> ReadCastleOverviewAsync()
    {
        lock (castleOverviewLock)
        {
            if (!NetworkListening) return Task.FromResult(Array.Empty<CastleOverview>());
            pendingCastleOverview ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
            return pendingCastleOverview.Task;
        }
    }

    private void ProcessCastleOverview()
    {
        if (pendingCastleOverview == null) return;

        TaskCompletionSource<CastleOverview[]> request;
        lock (castleOverviewLock)
        {
            request = pendingCastleOverview;
            pendingCastleOverview = null;
        }

        if (request == null) return;
        try
        {
            request.SetResult(Conquests.Select(castle =>
            {
                var guild = castle.GuildInfo;
                string owner = castle.Guild?.Guildindex == guild.Owner ? castle.Guild.Name
                    : guild.Owner > 0 ? GetGuild(guild.Owner)?.Name ?? $"行会编号 {guild.Owner}" : "无归属";
                var defenses = new List<CastleDefenseStatus>();
                foreach (var guard in castle.ArcherList)
                    if (guard.Info != null) defenses.Add(DefenseStatus("弓箭手", guard.Info.Name, guard.Info.Location, guard.ArcherMonster));
                foreach (var gate in castle.GateList)
                    if (gate.Info != null) defenses.Add(DefenseStatus("城门", gate.Info.Name, gate.Info.Location, gate.Gate));
                foreach (var wall in castle.WallList)
                    if (wall.Info != null) defenses.Add(DefenseStatus("城墙", wall.Info.Name, wall.Info.Location, wall.Wall));
                return new CastleOverview(castle.Info.Index, castle.Info.Name, owner, guild.GoldStorage, guild.NPCRate,
                    castle.WarIsOn, castle.ActiveWarEndTime, defenses.ToArray())
                {
                    TodayIncome = guild.TodayIncome, TodayEnergy = guild.TodayEnergy,
                    DailyEnergy = CastleFinance.DailyEnergy, Level = CastleLevel.Read(castle.Info.Index)
                };
            }).ToArray());
        }
        catch (Exception ex)
        {
            request.SetException(ex);
        }
    }

    private void CancelCastleOverview()
    {
        lock (castleOverviewLock)
        {
            pendingCastleOverview?.TrySetResult(Array.Empty<CastleOverview>());
            pendingCastleOverview = null;
        }
    }

    private static CastleDefenseStatus DefenseStatus(string kind, string name, Point location, MonsterObject monster)
    {
        string state = monster == null ? "未生成" : monster.Dead ? "已损毁" : "存活";
        return new CastleDefenseStatus(kind, name, location, monster?.HP, state);
    }
}
