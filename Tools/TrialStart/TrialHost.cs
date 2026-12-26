using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using log4net;
using log4net.Appender;
using log4net.Config;
using log4net.Core;
using Server;
using Server.MirEnvir;

namespace TrialStart;

internal sealed class TrialResult
{
    public bool Completed { get; set; }
    public bool Listening { get; set; }
    public bool SurvivedWatch { get; set; }
    public string Failure { get; set; } = "";
    public double LoadSeconds { get; set; }
    public int WatchSeconds { get; set; }
    public long MemoryMegabytes { get; set; }
    public int Maps { get; set; }
    public int Items { get; set; }
    public int Monsters { get; set; }
    public int Npcs { get; set; }
    public int Accounts { get; set; }
    public int Characters { get; set; }
    public int AdminAccounts { get; set; }
    public int Guilds { get; set; }
    public int LiveMonsters { get; set; }
    public int StartPoints { get; set; }
    public int NewlyArchived { get; set; }
    public List<string> MissingMaps { get; set; } = [];
    public List<string> MissingScripts { get; set; } = [];
    public List<string> Errors { get; set; } = [];
    public List<string> Messages { get; set; } = [];
}

/// <summary>在临时副本里用引擎自己的代码真正开一次服，只听本机的一个空闲端口。</summary>
internal static class TrialHost
{
    public const int StartLimitSeconds = 240;

    private sealed class Collector : AppenderSkeleton
    {
        public readonly List<(bool Error, string Text)> Lines = [];

        protected override void Append(LoggingEvent entry)
        {
            string text = entry.RenderedMessage ?? "";
            if (entry.LoggerName is not nameof(LogType.Server)) return;
            lock (Lines) Lines.Add((entry.Level >= Level.Error, text));
        }

        public (bool Error, string Text)[] Snapshot()
        {
            lock (Lines) return Lines.ToArray();
        }
    }

    public static int Run(string output, int watchSeconds)
    {
        var result = new TrialResult { WatchSeconds = watchSeconds };
        var log = new Collector();
        log.ActivateOptions();
        BasicConfigurator.Configure(LogManager.GetRepository(Assembly.GetEntryAssembly()!), log);
        try
        {
            Trial(result, log, watchSeconds);
            result.Completed = true;
        }
        catch (Exception error)
        {
            result.Failure = "试开时程序报错：" + error.Message;
            result.Errors.Add(error.ToString());
        }
        foreach (var (isError, text) in log.Snapshot())
            (isError ? result.Errors : result.Messages).Add(text);
        File.WriteAllText(output, JsonSerializer.Serialize(result));
        // 主循环可能已经卡死，不等后台线程，直接结束这个临时进程。
        Environment.Exit(0);
        return 0;
    }

    private static void Trial(TrialResult result, Collector log, int watchSeconds)
    {
        int archived = CountArchives();
        Packet.IsServer = true;
        Settings.Load();
        Settings.IPAddress = IPAddress.Loopback.ToString();
        Settings.Port = FreePort();
        Settings.StartHTTPService = false;
        Settings.SaveDelay = 1440;

        Envir world = Envir.Main;
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        // 状态端口固定是 3000，试开时关掉，免得和别的服抢。
        (typeof(Envir).GetField("StatusPortEnabled", hidden) ?? throw new MissingFieldException("StatusPortEnabled")).SetValue(world, false);
        FieldInfo loop = typeof(Envir).GetField("_thread", hidden) ?? throw new MissingFieldException("_thread");

        var clock = Stopwatch.StartNew();
        world.Start();
        while (!world.NetworkListening && loop.GetValue(world) != null && clock.Elapsed.TotalSeconds < StartLimitSeconds)
        {
            Drain();
            Thread.Sleep(50);
        }
        result.LoadSeconds = clock.Elapsed.TotalSeconds;
        result.Listening = world.NetworkListening;
        result.Maps = world.MapInfoList.Count;
        result.Items = world.ItemInfoList.Count;
        result.Monsters = world.MonsterInfoList.Count;
        result.Npcs = world.NPCInfoList.Count;
        result.MissingMaps = world.MapInfoList.Select(map => map.FileName).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(name => !File.Exists(Path.Combine(Settings.MapPath, name + ".map"))).ToList();
        result.MissingScripts = world.NPCInfoList.Select(npc => npc.FileName).Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(name => !File.Exists(Path.Combine(Settings.NPCPath, name.Replace('\\', Path.DirectorySeparatorChar) + ".txt"))).ToList();
        if (!result.Listening)
        {
            result.Failure = loop.GetValue(world) != null ? $"等了 {StartLimitSeconds} 秒还没开好。" : "引擎自己停下来了，没有开成。";
            return;
        }

        result.StartPoints = world.StartPoints.Count;
        result.Accounts = world.AccountList.Count;
        result.Characters = world.CharacterList.Count;
        result.AdminAccounts = world.AccountList.Count(account => account.AdminAccount);
        result.Guilds = world.GuildList.Count;
        result.NewlyArchived = CountArchives() - archived;

        // 开着看一会儿：主循环退出，或者几秒都不再走动，都算没撑住。
        var watched = Stopwatch.StartNew();
        long tick = world.Time, moved = 0;
        result.SurvivedWatch = true;
        while (watched.Elapsed.TotalSeconds < watchSeconds)
        {
            Drain();
            Thread.Sleep(100);
            if (world.Time != tick) (tick, moved) = (world.Time, watched.ElapsedMilliseconds);
            if (loop.GetValue(world) == null || watched.ElapsedMilliseconds - moved > Math.Min(10000, watchSeconds * 700))
            {
                result.SurvivedWatch = false;
                result.Failure = loop.GetValue(world) == null ? "开起来以后不久就自己停了。" : "开起来以后卡住不动了。";
                return;
            }
        }
        result.LiveMonsters = world.MonsterCount;
        result.MemoryMegabytes = Process.GetCurrentProcess().WorkingSet64 / 1048576;

        var stop = Task.Run(world.Stop);
        if (!stop.Wait(TimeSpan.FromSeconds(60)))
        {
            result.SurvivedWatch = false;
            result.Failure = "停服时卡住，60 秒没有停下来。";
        }
    }

    private static void Drain()
    {
        while (MessageQueue.Instance.MessageLog.TryDequeue(out _)) { }
        while (MessageQueue.Instance.DebugLog.TryDequeue(out _)) { }
        while (MessageQueue.Instance.ChatLog.TryDequeue(out _)) { }
    }

    private static int CountArchives() =>
        Directory.Exists(Envir.ArchivePath) ? Directory.GetFiles(Envir.ArchivePath, "*.MirCA").Length : 0;

    private static ushort FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        try { return (ushort)((IPEndPoint)probe.LocalEndpoint).Port; }
        finally { probe.Stop(); }
    }
}
