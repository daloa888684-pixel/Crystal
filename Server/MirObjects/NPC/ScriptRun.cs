using System.Text;
using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>
/// 一次脚本执行。玩家点一下、怪物的一个事件页、一条定时页各算一次。
/// 循环、子页和同一时刻接着跳的页都记在同一次里，延时到点再跑的另算。
/// 脚本出错只停这一次，日志写明文件、行号、页名和命令。
/// </summary>
internal sealed class ScriptRun
{
    // 出生页会一层套一层地占栈，死亡页一次可以牵动很多只，分开设。
    internal const int SpawnDepth = 8, DeathDepth = 32;
    private const long ReportPeriod = 60_000, ConfigPeriod = 2_000;
    private const int MaxReports = 1024;

    internal readonly record struct Frame(ScriptRun Run, int Jumps, int Monsters, bool Background = false, int Pages = 0,
        List<DelayedAction> PageJumps = null, List<DelayedAction> SegmentJumps = null, PlayerObject DeadPlayer = null);
    [ThreadStatic] private static Frame now;

    // 同一点击可能接着走下一档判断或立即跳往子页。按角色记一次成功的收费升重。
    private HashSet<int> paidRanks;
    internal static bool HasPaidRank(PlayerObject player) => now.Run?.paidRanks?.Contains(player.Info.Index) == true;
    internal static void RecordPaidRank(PlayerObject player)
    {
        if (now.Run != null) (now.Run.paidRanks ??= []).Add(player.Info.Index);
    }

    private int steps;
    private volatile bool stopped;
    internal bool Stopped => stopped;

    internal readonly struct Scope(Frame previous) : IDisposable
    {
        public void Dispose() => now = previous;
    }

    /// <summary>正在执行里再进来的页算在同一次里。</summary>
    internal static Scope Begin(PlayerObject deadPlayer = null)
    {
        var scope = new Scope(now);
        now = now.Run == null ? new Frame(new ScriptRun(), 0, 0, Pages: 1, PageJumps: [], DeadPlayer: deadPlayer)
            : now with { Pages = now.Pages + 1, PageJumps = [], DeadPlayer = deadPlayer ?? now.DeadPlayer };
        return scope;
    }

    /// <summary>接着跳转过来的那一次往下数。别的来源是新的一次。</summary>
    internal static Scope Resume(PlayerObject player, DelayedAction action)
    {
        var scope = new Scope(now);
        bool background = action != null && (action.ScriptBackground ||
            action.ScriptOrigin != null && (player.NPCPage != action.ScriptOrigin || player.NPCObjectID != (uint)action.Params[0]));
        now = new Frame(action?.ScriptRun ?? new ScriptRun(), action?.ScriptJumps ?? 0, 0, background,
            DeadPlayer: action?.AllowDeadNpc == true && player.Dead ? player : null);
        return scope;
    }

    /// <summary>延时到点时玩家正开着别的页。</summary>
    internal static bool Background => now.Background;

    internal static bool AllowsDeadNpc(PlayerObject player) => player.Dead && now.DeadPlayer == player;

    /// <summary>过一会儿再跑的页，记下是从哪一页定的。</summary>
    internal static void Queue(PlayerObject player, DelayedAction action, NPCPage origin)
    {
        action.ScriptOrigin = origin;
        Queue(player, action);
    }

    /// <summary>怪物事件页。玩家脚本引出来的每只怪另算一次，怪物页引出来的算在一起，并记住套了几层。</summary>
    internal static Scope BeginMonster(int limit, out bool allowed)
    {
        var scope = new Scope(now);
        allowed = now.Monsters < limit;
        now = now.Monsters == 0 ? new Frame(new ScriptRun(), 0, 1, Pages: 1) : now with { Monsters = now.Monsters + 1 };
        return scope;
    }

    internal static bool InMonsterPage => now.Run != null && now.Monsters > 0;

    /// <summary>判断、动作和循环的每一圈各算一步。</summary>
    internal static void Step() => ReserveSteps(1);

    /// <summary>先计入连续执行所需的步数，确保收取至升重之间不会再被步数上限打断。</summary>
    internal static void ReserveSteps(int count)
    {
        var run = now.Run;
        if (run == null) return;
        if (run.stopped) throw new ScriptStopException(null);
        int limit = StepLimit;
        if (count > limit - run.steps)
            run.Stop($"这一次执行超过 {limit} 步，已停下。请检查循环有没有结束条件，上限在 Configs/ScriptLimits.ini");
        run.steps += count;
    }

    /// <summary>跳到别的页。马上就跑的算在这一次里，延时的到点另算。</summary>
    internal static void Queue(PlayerObject player, DelayedAction action)
    {
        if (now.Run != null && action.Time <= Envir.Main.Time)
        {
            if (now.Jumps >= JumpLimit)
                now.Run.Stop($"这一次执行连着跳转超过 {JumpLimit} 次，已停下。请检查有没有来回跳的页");
            action.ScriptRun = now.Run;
            action.ScriptJumps = now.Jumps + 1;
            action.AllowDeadNpc = AllowsDeadNpc(player);
        }
        action.ScriptBackground = now.Background;
        now.PageJumps?.Add(action);
        Track(action);
        player.ActionList.Add(action);
    }

    /// <summary>这一段排的，段里收取没成时一起撤。</summary>
    internal static void Track(DelayedAction action) => now.SegmentJumps?.Add(action);

    /// <summary>页出错了：它前面排好、马上要跑的页也不跑。从别的页里带出来的只停自己排的，外面那页照常往下走。</summary>
    internal static void Halt()
    {
        if (now.Run == null) return;
        if (now.Pages == 1) now.Run.stopped = true;
        foreach (DelayedAction action in now.PageJumps ?? [])
            if (action.ScriptRun != null) action.FlaggedToRemove = true;
    }

    /// <summary>一段动作开始，它排的页单独记着。段里带出来的别的页各记各的。</summary>
    internal static Scope BeginSegment()
    {
        var scope = new Scope(now);
        now = now with { SegmentJumps = [] };
        return scope;
    }

    /// <summary>这一段没收成，停下了：它自己排的页也不跑。到点把人接回去的照旧，不然人会留在那张图里。</summary>
    internal static void DropSegmentJumps()
    {
        foreach (DelayedAction action in now.SegmentJumps ?? [])
            if (action.Params.Length != 5) action.FlaggedToRemove = true;
    }

    private void Stop(string reason)
    {
        stopped = true;
        throw new ScriptStopException(reason);
    }

    #region 出错日志

    private static readonly object Gate = new();
    private static readonly Dictionary<string, Told> Recent = new();
    [ThreadStatic] private static ScriptPoint failedAt;

    /// <summary>已经写过的一处。Until 以前再出的只数次数，到点补一行，补给玩家时好知道出过几次。</summary>
    private sealed class Told(long until)
    {
        internal readonly long Until = until;
        internal int More;
        internal System.Threading.Timer Later;
    }

    /// <summary>放在 catch 的 when 里。这时还没退出出错的那一行，位置取得到。</summary>
    internal static bool Locate()
    {
        failedAt = ScriptPoint.Current;
        return true;
    }

    /// <summary>同一处同一种错一分钟记一次。返回这次要不要告诉玩家。</summary>
    internal static bool Report(Exception error, NPCScript script, string page, string who)
    {
        if (error is ScriptStopException { Reason: null }) return false; // 外层跟着停下，前面已经记过
        string reason = error is ScriptStopException stop ? stop.Reason
            : $"执行出错，只停这一次：{error.GetBaseException().Message}（{error.GetBaseException().GetType().Name}，{error.GetBaseException().TargetSite?.Name}）";
        var point = failedAt.Number > 0 ? failedAt : new ScriptPoint(script == null ? "定时脚本" : script.FileName + ".txt", 0, page);
        Write(point with { Role = null }, $"{reason}（{who}，页面 {page}）");
        return true;
    }

    internal static void Write(ScriptPoint point, string reason, string category = null)
    {
        // 随机坐标会变，首条照写详情，合计按原文件、行号和错误种类算。
        string key = $"{point.File}|{point.Number}|{category ?? reason}";
        lock (Gate)
        {
            long time = Environment.TickCount64;
            if (Recent.TryGetValue(key, out var told) && told.Until > time)
            {
                if (++told.More == 1) told.Later = new System.Threading.Timer(_ => Count(point, category ?? reason, told), null, told.Until - time, Timeout.Infinite);
                return;
            }
            if (Recent.Count >= MaxReports)
            {
                foreach (string old in Recent.Where(x => x.Value.Until <= time).Select(x => x.Key).ToArray()) Recent.Remove(old);
                if (Recent.Count >= MaxReports) Recent.Remove(Recent.MinBy(x => x.Value.Until).Key);
            }
            Recent[key] = new Told(time + ReportPeriod);
        }
        Log(point, reason);
    }

    private static void Count(ScriptPoint point, string reason, Told told)
    {
        int more;
        lock (Gate) more = told.More;
        told.Later.Dispose();
        Log(point, $"{reason}｜这一分钟里又出了 {more} 次");
    }

    private static void Log(ScriptPoint point, string reason)
    {
        if (point.Number > 0) point.Report(reason);
        else MessageQueue.Instance.Enqueue($"脚本报错｜{point.File}｜{point.Command}｜{reason}".ReplaceLineEndings(" "));
    }

    #endregion

    #region 上限 Configs/ScriptLimits.ini

    private static int stepLimit = 50000, jumpLimit = 200;
    private static long nextRead;
    private static DateTime readTime;
    private static int StepLimit { get { ReadLimits(); return stepLimit; } }
    private static int JumpLimit { get { ReadLimits(); return jumpLimit; } }

    private static void ReadLimits()
    {
        long time = Environment.TickCount64;
        if (time < Volatile.Read(ref nextRead)) return;
        lock (Gate)
        {
            if (time < nextRead) return;
            string file = Path.Combine(Settings.ConfigPath, "ScriptLimits.ini");
            try
            {
                if (!File.Exists(file))
                {
                    Directory.CreateDirectory(Settings.ConfigPath);
                    File.WriteAllLines(file,
                    [
                        "; 脚本一次执行的上限。玩家点一下算一次，点完接着跳的页也算在里面。改完两秒内生效。",
                        "; StepLimit=最多执行多少步，每条判断、每条动作、循环的每一圈各算一步，最少 100",
                        "; JumpLimit=最多连着跳转多少次（GOTO、CALL、RANDOMGOTO、GROUPGOTO），最少 1",
                        "[Limits]",
                        "StepLimit=50000",
                        "JumpLimit=200",
                    ], new UTF8Encoding(false));
                }
                DateTime changed = File.GetLastWriteTimeUtc(file);
                if (changed != readTime)
                {
                    var reader = new InIReader(file);
                    stepLimit = Math.Max(100, reader.ReadInt32("Limits", "StepLimit", 50000));
                    jumpLimit = Math.Max(1, reader.ReadInt32("Limits", "JumpLimit", 200));
                    readTime = changed;
                }
            }
            catch (Exception error)
            {
                MessageQueue.Instance.Enqueue("读取 ScriptLimits.ini 失败，先用原来的上限：" + error.Message);
            }
            Volatile.Write(ref nextRead, time + ConfigPeriod);
        }
    }

    #endregion
}

/// <summary>到了上限，整次执行停下。没有原因的是外层跟着停。</summary>
internal sealed class ScriptStopException(string reason) : Exception(reason)
{
    internal string Reason { get; } = reason;
}
