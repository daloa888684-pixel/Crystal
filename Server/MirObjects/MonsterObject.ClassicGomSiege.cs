using System.Drawing;
using Server.MirDatabase;

namespace Server.MirObjects;

/// <summary>老 GOM 的怪物攻城（claude/gom-cmd2-maps）：没有目标时沿着找好的路走向集合点，到了就守在那一片。</summary>
public partial class MonsterObject
{
    private const int SiegeEndReach = 4, SiegeSkip = 8;
    private const long SiegeStallTime = 15_000, SiegeBreakTime = 3_000;

    private Point[] _siegePath; // 一批怪共用，逐格相邻
    private int _siegeStep;
    private long _siegeStalledAt, _siegeSteppedAt;

    /// <summary>用 MOBPLACE 刷出来的，守卫不打。被人收服以后就跟主人走。</summary>
    internal bool OnSiege => _siegePath != null && Master == null;

    internal void StartSiege(Point[] path)
    {
        _siegePath = path;
        _siegeStep = 0;
        // 引擎只让有巡逻路线的怪在没人的地方也走动，所以留一个终点在路线里。
        Route.Clear();
        Route.Add(new RouteInfo { Location = path[^1] });
    }

    private bool ProcessSiege()
    {
        // 刚刷出来，或者停下来打过架、可能追出去很远：从最近的一格接着走。
        if (Envir.Time - _siegeSteppedAt > SiegeBreakTime)
        {
            _siegeStep = Enumerable.Range(0, _siegePath.Length).MinBy(i => (Functions.MaxDistance(CurrentLocation, _siegePath[i]), -i));
            _siegeStalledAt = Envir.Time + SiegeStallTime;
        }
        _siegeSteppedAt = Envir.Time;
        RoamTime = Envir.Time + 300;

        if (Functions.InRange(CurrentLocation, _siegePath[^1], SiegeEndReach)) return false; // 到了，在附近走动，走远了再回来

        // 下一格挨着才往下数，这样每一步都不会被墙角挡住；一直走不动（路被堵死）就往前跳几格再试。
        int before = _siegeStep;
        while (_siegeStep < _siegePath.Length - 1 && Functions.InRange(CurrentLocation, _siegePath[_siegeStep + 1], 1)) _siegeStep++;
        if (_siegeStep == before && Envir.Time >= _siegeStalledAt) _siegeStep = Math.Min(_siegeStep + SiegeSkip, _siegePath.Length - 1);
        if (_siegeStep != before) _siegeStalledAt = Envir.Time + SiegeStallTime;

        MoveTo(_siegePath[_siegeStep]);
        return true;
    }
}
