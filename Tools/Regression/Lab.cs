using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using log4net.Appender;
using log4net.Config;
using log4net.Core;
using log4net.Layout;
using Server;
using Server.MirEnvir;

namespace Regression;

internal sealed class Lab : IAsyncDisposable
{
    public const int FirstPort = 28741;
    public const int LastPort = 28743;
    public const string Password = "QaFixture723";
    private readonly string root;
    private readonly string report;
    private readonly string runId = Guid.NewGuid().ToString("N");
    private readonly List<(int Port, Process Process, string Log, Task Output, Task Error, string Profile)> hosts = [];
    private readonly HashSet<Process> audited = [];
    private readonly List<string> requestFailures = [];

    public Lab(string output, string reportDirectory)
    {
        report = reportDirectory;
        Directory.CreateDirectory(report);
        root = Path.Combine(output, "共享隔离区");
        Check.That(!Directory.Exists(root), $"隔离区正在使用或存在未清理产物 {root}");
        string? night = Environment.GetEnvironmentVariable("ENGINE_REGRESSION_NIGHT");
        if (Guid.TryParseExact(night, "N", out _))
        {
            string stage = Path.Combine(output, $".regression-init-{night}");
            Directory.CreateDirectory(stage);
            Check.That(!File.GetAttributes(stage).HasFlag(FileAttributes.ReparsePoint) &&
                Directory.EnumerateFileSystemEntries(stage).All(path =>
                    (Path.GetFileName(path) is ".nightly-owner" or ".regression-owner") &&
                    (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0),
                "隔离区启动标记目录不属于本轮");
            File.WriteAllText(Path.Combine(stage, ".nightly-owner"), night);
            File.WriteAllText(Path.Combine(stage, ".regression-owner"), runId);
            Directory.Move(stage, root);
        }
        else
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, ".regression-owner"), runId);
        }
    }

    public string NodeDirectory(int port) => Path.Combine(root, $"node-{port}");
    public string WorkspacePath(string name) => Path.Combine(root, name);
    public string AccountSnapshot(int port) => Path.Combine(report, $"server-{LabPorts.Node(port)}-accounts.json");

    // 每路保持独立的环回地址，重开换端口也不改变节点地址。
    internal static int LoopbackSlot { get; } = ReadLoopbackSlot();

    private static int ReadLoopbackSlot()
    {
        string? value = Environment.GetEnvironmentVariable("ENGINE_REGRESSION_LOOPBACK_SLOT");
        if (string.IsNullOrEmpty(value)) return 0;
        if (value.Length == 1 && value[0] is >= '1' and <= '8') return value[0] - '0';
        throw new InvalidOperationException("验收并发编号必须是 1 到 8");
    }

    public static IPAddress Address(int port) => IPAddress.Parse($"127.0.0.{41 + 10 * LoopbackSlot + LabPorts.Node(port) - FirstPort}");

    public async Task Start(int port, CancellationToken token, string profile = "main")
    {
        Check.That(port is >= FirstPort and <= LastPort, "隔离端口不符");
        int listener = LabPorts.Select(port);

        string node = NodeDirectory(port);
        if (profile is not ("merge-output" or "resume-node"))
            Check.That(!Directory.Exists(node), "隔离节点已存在");
        Directory.CreateDirectory(node);
        string launchId = Guid.NewGuid().ToString("N");
        string ready = Path.Combine(node, $"ready-{launchId}.json");
        var start = new ProcessStartInfo
        {
            FileName = Environment.ProcessPath!,
            WorkingDirectory = node,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Assembly.GetEntryAssembly()!.Location);
        foreach (string value in new[] { "--isolated-host", port.ToString(), profile, report })
            start.ArgumentList.Add(value);
        LabPorts.PassTo(start);
        start.Environment["ENGINE_REGRESSION_RUN"] = runId;
        start.Environment["ENGINE_REGRESSION_LAUNCH"] = launchId;
        var process = Process.Start(start) ?? throw new InvalidOperationException("隔离服务未启动");
        string suffix = profile == "resume-node" ? "-reopen" : "";
        string outputLog = Path.Combine(report, $"server-{port}{suffix}.log");
        hosts.Add((port, process, outputLog, Drain(process.StandardOutput, outputLog),
            Drain(process.StandardError, Path.Combine(report, $"server-{port}{suffix}-stderr.log")), profile));

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(80));
        try
        {
            if (profile is "runtime-exit" or "persist-probe" or "guild-save-probe" || profile.StartsWith("storage-", StringComparison.Ordinal))
            {
                await process.WaitForExitAsync(deadline.Token);
                Check.That(process.ExitCode == 0, "隔离测试进程未正常返回");
                return;
            }
            while (true)
            {
                if (process.HasExited) throw new InvalidOperationException($"隔离服 {port} 退出 {process.ExitCode}");
                if (File.Exists(ready))
                {
                    string text = LabFiles.Published(ready, deadline.Token);
                    if (text == $"{runId}:{process.Id}:{Address(port)}:{listener}") return;
                }
                await Task.Delay(150, deadline.Token);
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException($"隔离服 {port} 未公布自己的监听端口");
        }
    }

    public async Task RequestConfiguration(int port, string command, string marker, CancellationToken token)
    {
        var host = hosts.Last(entry => entry.Port == port && !entry.Process.HasExited);
        await using var input = new FileStream(host.Log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        input.Seek(0, SeekOrigin.End);
        using var stream = new StreamReader(input);
        await host.Process.StandardInput.WriteLineAsync(command);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        string seen = "";
        try
        {
            while (!seen.Contains(marker, StringComparison.Ordinal))
            {
                seen += await stream.ReadToEndAsync(deadline.Token);
                if (!seen.Contains(marker, StringComparison.Ordinal)) await Task.Delay(150, deadline.Token);
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException($"隔离服未确认配置动作 {marker}，回执 {seen}");
        }
    }

    /// <summary>让隔离服存盘后当场退出，不走停服。</summary>
    public async Task Crash(int port, string command, CancellationToken token)
    {
        var host = hosts.Last(entry => entry.Port == port && !entry.Process.HasExited);
        await host.Process.StandardInput.WriteLineAsync(command);
        await host.Process.WaitForExitAsync(token).WaitAsync(TimeSpan.FromSeconds(15), token);
    }

    // 模拟断电只使用本轮启动的进程对象，不重新从文件查找进程号。
    public async Task PowerOff(int port, CancellationToken token)
    {
        var host = hosts.Single(entry => entry.Port == port && !entry.Process.HasExited);
        host.Process.Kill();
        await host.Process.WaitForExitAsync(token);
    }

    private static async Task Drain(StreamReader source, string path)
    {
        await using var output = new StreamWriter(path) { AutoFlush = true };
        while (await source.ReadLineAsync() is { } message) await output.WriteLineAsync(message);
    }

    public int ExitCode(int port) => hosts.Last(h => h.Port == port).Process.ExitCode;

    public async Task Stop()
    {
        foreach (var host in hosts)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(35));
            if (!host.Process.HasExited)
            {
                try
                {
                    await host.Process.StandardInput.WriteLineAsync("stop");
                    await host.Process.WaitForExitAsync(deadline.Token);
                }
                catch (OperationCanceledException)
                {
                    host.Process.Kill();
                    await host.Process.WaitForExitAsync();
                }
            }
            await Task.WhenAll(host.Output, host.Error);
            if (!audited.Add(host.Process)) continue;
            try { AuditRequests(host.Port, host.Profile); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                requestFailures.Add($"请求日志核对失败 {host.Port} {e.Message}");
            }
        }
    }

    // 同一节点可能停服后原地重启，在下一次启动重建日志之前逐进程核对。
    private void AuditRequests(int port, string profile)
    {
        string log = Path.Combine(report, $"server-{port}-errors.log");
        if (!File.Exists(log))
        {
            requestFailures.Add($"缺少请求日志 {log}");
            return;
        }
        var lines = LabFiles.Read(() => File.ReadAllLines(log));
        var (expected, unexpected) = CountRequestErrors(lines, profile);
        File.AppendAllText(Path.Combine(report, "请求核对.tsv"),
            $"{port}\t{profile}\t{expected}\t{unexpected}" + Environment.NewLine);
        if (unexpected != 0)
        {
            string details = Path.Combine(report, "请求异常详情.log");
            File.AppendAllLines(details, lines
                .Where(line => line.Contains("运行异常｜处理客户端请求｜", StringComparison.Ordinal))
                .Select(line => $"{port}\t{profile}\t{line}"));
            requestFailures.Add($"{profile} 记录 {unexpected} 条意外请求异常，见 {details}");
        }
    }

    internal static (int Expected, int Unexpected) CountRequestErrors(IEnumerable<string> lines, string profile)
    {
        int expected = 0, unexpected = 0;
        foreach (string line in lines)
        {
            if (!line.Contains("运行异常｜处理客户端请求｜", StringComparison.Ordinal)) continue;
            // 原有运行连续性场景在监听前会用一个内存对象核对日志分级。
            if (profile == "runtime-checks" && expected == 0 &&
                line.EndsWith("｜封包 RuntimeFault｜原因 QaInbound", StringComparison.Ordinal))
                expected++;
            else
                unexpected++;
        }
        return (expected, unexpected);
    }

    public async ValueTask DisposeAsync()
    {
        await Stop();
        foreach (var host in hosts) host.Process.Dispose();
        if (File.ReadAllText(Path.Combine(root, ".regression-owner")) != runId ||
            File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint) ||
            Directory.EnumerateFileSystemEntries(root, "*", new EnumerationOptions
            {
                RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint
            }).Any(path => !Path.GetFullPath(path).StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"保留未确认的隔离目录 {root}");
        DeleteGeneratedTree(root);
        Check.That(requestFailures.Count == 0, string.Join("，", requestFailures));
    }

    private static void DeleteGeneratedTree(string directory)
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(directory))
        {
            var flags = File.GetAttributes(path);
            if (flags.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidOperationException($"隔离目录内出现链接 {path}");
            if (flags.HasFlag(FileAttributes.Directory)) DeleteGeneratedTree(path);
            else File.Delete(path);
        }
        Directory.Delete(directory);
    }

    private static void VerifyEndpoint(string endpoint, int port)
    {
        Check.That(endpoint == $"{Address(port)}:{port}", "实际启动的监听与隔离设置不同");
    }

    public static async Task RunHost(int port, string profile, string report)
    {
        string node = Directory.GetCurrentDirectory();
        string runId = Environment.GetEnvironmentVariable("ENGINE_REGRESSION_RUN") ?? "";
        string launchId = Environment.GetEnvironmentVariable("ENGINE_REGRESSION_LAUNCH") ?? "";
        Check.That(Guid.TryParseExact(launchId, "N", out _), "隔离宿主的启动标识无效");
        bool openMerge = profile == "merge-output";
        bool reopen = profile == "resume-node";
        Check.That(port is >= FirstPort and <= LastPort && Guid.TryParseExact(runId, "N", out _) &&
            Path.GetFileName(node) == $"node-{port}" &&
            Directory.GetParent(node)?.Name == "共享隔离区" &&
            File.ReadAllText(Path.Combine(node, "..", ".regression-owner")) == runId &&
            (openMerge || reopen
                ? (reopen || File.Exists("合区报告.json")) && File.Exists("Server.MirADB") && File.Exists("Server.MirDB") &&
                  File.Exists("Configs/Setup.ini")
                : !Directory.EnumerateFileSystemEntries(node).Any()), "隔离宿主只接受本轮生成的验收目录");

        LabPorts.ReadFromParent();
        int listener = LabPorts.Current(port);
        var errorLog = new FileAppender
        {
            File = Path.Combine(report, $"server-{port}-errors.log"),
            AppendToFile = false, ImmediateFlush = true, Threshold = Level.Error,
            Layout = new PatternLayout("%date{ISO8601} %-5level %message%newline")
        };
        errorLog.ActivateOptions();
        BasicConfigurator.Configure(errorLog);

        Packet.IsServer = true;
        if (openMerge || reopen)
        {
            LinuxPaths.ShareLocalization();
            Settings.Load();
            Settings.IPAddress = Address(port).ToString();
            Settings.Port = (ushort)listener;
            Settings.StartHTTPService = false;
            Settings.IPBlockSeconds = 0;
        }
        else Fixture.Build(listener, profile switch
        {
            "names" => "et-guild-list",
            "castle-records" => "castle-overview",
            "material-checks" or "script-load" => "asset-limits",
            "client-display" => "et-flow",
            "connection-full" => "equipment-names",
            _ => profile
        });
        var world = Envir.Main;
        if (profile == "names") Scenarios.PrepareNames(world);
        if (profile == "sessions") Scenarios.PrepareSessionRoster(world);
        if (profile == "castle-records") Scenarios.PrepareCastleRecords(world);
        if (profile == "connection-limits") Settings.MaxIP = 2;
        if (profile == "connection-full") Settings.MaxUser = 2;
        if (profile == "operator-custom") Settings.GMPassword = Guid.NewGuid().ToString("N");
        if (profile == "worker-fresh" || reopen && File.Exists("QaWorkerSettings"))
            Scenarios.CheckWorkerStart(world, report, profile == "worker-fresh");
        if (profile.StartsWith("storage-", StringComparison.Ordinal))
        {
            try
            {
                if (SettingsProbe.Handles(profile)) SettingsProbe.Run(world, report, profile, listener);
                else if (profile == "storage-counters") Scenarios.CheckCounters(world, report);
                else if (profile == "storage-names") Scenarios.CheckNameInputs(world, report);
                else if (profile == "storage-sessions") Scenarios.CheckLocalSessions(world, report);
                else if (profile == "storage-value-bounds") Scenarios.CheckValueBounds(world, report);
                else if (profile == "storage-castle-time") Scenarios.CheckCastleTime(world, report);
                else if (profile == "storage-connection-guard") Scenarios.CheckConnectionGuard(world, report);
                else if (profile == "storage-connection-limits") Scenarios.CheckConnectionLimits(world, report);
                else if (typeof(Scenarios).GetMethod("Rules" + profile["storage-".Length..],
                    BindingFlags.Static | BindingFlags.NonPublic) is { } rules) rules.Invoke(null, [world, report]);
                else Scenarios.StorageChecks(world, report, profile);
            }
            finally { errorLog.Close(); }
            return;
        }
        if (profile == "persist-probe")
        {
            try { Scenarios.StorageBeforeStart(world, report); }
            finally { errorLog.Close(); }
            return;
        }
        if (profile == "guild-save-probe")
        {
            try { Scenarios.GuildSaveBeforeStart(world, report); }
            finally { errorLog.Close(); }
            return;
        }
        if (profile == "runtime-checks") Scenarios.RuntimeChecksBeforeStart(world, report);
        if (profile == "runtime-exit")
        {
            try { Scenarios.VerifyRuntimeExit(world, report, listener); }
            finally { errorLog.Close(); }
            return;
        }
        world.Start();
        using var process = Process.GetCurrentProcess();
        using var measurement = new StreamWriter(Path.Combine(report, $"server-{port}-metrics.jsonl")) { AutoFlush = true };
        var control = Task.Run(Console.ReadLine);
        bool ready = false;
        int sample = 0;
        try
        {
            while (true)
            {
                if (control.IsCompleted)
                {
                    string? action = await control;
                    if (action is null or "stop") break;
                    control = Task.Run(Console.ReadLine);
                    if (profile == "rank-name" && await RankNameFixture.SetAnonymity(world, action)) continue;
                    if (action.StartsWith("fort-", StringComparison.Ordinal) &&
                        (profile == "castle-records" || (profile == "resume-node" && action == "fort-reopen")))
                    {
                        Scenarios.InspectCastleRecords(world, report, action[5..]);
                        Console.WriteLine("QA-FORT-DONE-" + action[5..]);
                        continue;
                    }
                    if (profile == "client-display" && action is "display-map" or "display-server")
                    {
                        lock (world.Connections)
                        {
                            var speaker = world.GetCharacterInfo("QaRole001").Player;
                            speaker.ShoutTime = 0;
                            speaker.HasMapShout = action == "display-map";
                            speaker.HasServerShout = action == "display-server";
                        }
                        Console.WriteLine("QA-DISPLAY-" + action[8..]);
                        continue;
                    }
                    if (action == "check-pages" && profile == "script-load")
                    {
                        Scenarios.InspectScriptLoading(world, report);
                        Console.WriteLine("QA-PAGES-OK");
                        continue;
                    }
                    if (profile == "town-return" && action.StartsWith("town-", StringComparison.Ordinal))
                    {
                        await Scenarios.InspectTownReturn(world, report, int.Parse(action[5..]));
                        Console.WriteLine("QA-TOWN-" + action[5..]);
                        continue;
                    }
                    if (profile == "market-assets" && action.StartsWith("deal-", StringComparison.Ordinal))
                    {
                        Scenarios.InspectDeal(world, report, action[5..]);
                        Console.WriteLine("QA-DEAL-" + action[5..]);
                        continue;
                    }
                    if (profile == "smith-held" && action.StartsWith("held-", StringComparison.Ordinal))
                    {
                        Scenarios.InspectHeldGoods(world, report, action[5..]);
                        Console.WriteLine("QA-HELD-OK-" + action[5..]);
                        continue;
                    }
                    if (action == "material-review" && profile == "material-checks")
                    {
                        Scenarios.InspectMaterials(world, report);
                        Console.WriteLine("QA-MATERIAL-OK");
                        continue;
                    }
                    if (action == "operator-review" && profile is "operator-custom" or "operator-default")
                    {
                        Scenarios.InspectOperator(world, report, profile == "operator-custom");
                        Console.WriteLine("QA-OPERATOR-OK");
                        continue;
                    }
                    if (profile == "connection-limits" && action == "peer-left")
                    {
                        Check.That(SpinWait.SpinUntil(() =>
                        {
                            lock (world.Connections) return world.Connections.Count == 1 && world.Players.Count == 1;
                        }, 5000), "等待同区角色正常退出超时");
                        Console.WriteLine("QA-PEER-LEFT");
                        continue;
                    }
                    if (profile == "persist-live" && action == "qa-save")
                    {
                        Check.That(Settings.SaveDelay == 5 && world.Players.Count == 2 && !world.Saving,
                            "在线存档检查前提不满足");
                        world.BeginSaveAccounts();
                        Console.WriteLine("QA-SAVE-START");
                        continue;
                    }
                    if (profile == "eight-boxes" && action == "eight-save")
                    {
                        await world.RunOnMainLoop(() => world.SaveAccounts());
                        Console.WriteLine(Envir.ConsoleSaveAlert.Length == 0 ? "QA-EIGHT-SAVED" : "QA-EIGHT-BLOCKED");
                        continue;
                    }
                    if (profile == "skill-ranks" && action == "rank-save")
                    {
                        await world.RunOnMainLoop(() => world.SaveAccounts());
                        Console.WriteLine(Envir.ConsoleSaveAlert.Contains("账号") ? "QA-RANK-BLOCKED" : "QA-RANK-OTHER");
                        continue;
                    }
                    if (profile == "weapon-oils" && action == "oil-save")
                    {
                        await world.RunOnMainLoop(() => world.SaveAccounts());
                        Console.WriteLine(Envir.ConsoleSaveAlert.Contains("账号") ? "QA-OIL-BLOCKED" : "QA-OIL-OTHER");
                        continue;
                    }
                    if (profile == "early-features" && action == "early-crash")
                    {
                        world.SaveAccounts();
                        System.Diagnostics.Process.GetCurrentProcess().Kill();
                    }
                    if (profile == "persist-live" && action is "qa-state" or "qa-wait-saved")
                    {
                        // 主档换好后，后台还要清报警、释放存盘锁。首次查报警仍立即回答。
                        if (action == "qa-wait-saved")
                        {
                            var wait = Stopwatch.StartNew();
                            while ((world.Saving || Envir.ConsoleSaveAlert.Length != 0) && wait.Elapsed < TimeSpan.FromSeconds(10))
                                await Task.Delay(25);
                        }
                        string state = Envir.ConsoleSaveAlert;
                        Check.That(world.Running && world.NetworkListening && world.Players.Count == 2 && !world.Saving,
                            "服务状态或存盘锁未恢复");
                        Console.WriteLine(state.Contains("账号") ? "QA-STATE-ALARM" : state.Length == 0 ?
                            "QA-STATE-SAVED" : "QA-STATE-OTHER");
                        continue;
                    }
                    if (action == "runtime-display" && profile == "runtime-checks")
                    {
                        Scenarios.SendRuntimeLetters(world);
                        Console.WriteLine("QA-DISPLAY");
                        continue;
                    }
                    if (action == "nation-level-save" && profile == "chat-extra-style")
                    {
                        Check.That(Settings.MinimumNationLevel == 0, "无国家等级配置的老服默认值错误");
                        Settings.ApplySetup(() =>
                        {
                            Settings.MinimumNationLevel = 11;
                            Settings.MinimumShoutLevel = 12;
                            Settings.ShowWhisperLevel = true;
                            Settings.WhisperLevelSuffix = "段";
                        });
                        Console.WriteLine("QA-NATION-LEVEL-SAVED");
                        continue;
                    }
                    if (action == "nation-level-edge" && profile == "resume-node")
                    {
                        Check.That(Settings.MinimumNationLevel == 11 && Settings.MinimumShoutLevel == 12 &&
                            Settings.ShowWhisperLevel && Settings.WhisperLevelSuffix == "段", "信息控制整页重启回读不符");
                        Settings.ApplySetup(() => Settings.MinimumNationLevel = 10);
                        Console.WriteLine("QA-NATION-LEVEL-EDGE");
                        continue;
                    }
                    if (action == "chat-extra-save" && profile == "chat-extra-style")
                    {
                        var channels = ChatColours.Channels.ToDictionary(c => c.Key);
                        ChatColours.Update([
                            (channels["GmWhisper"], "#A00111", "#B00111"),
                            (channels["MapHorn"], "#a00222", "#b00222"),
                            (channels["ServerHorn"], "#A00333", "#B00333"),
                            (channels["Nation"], "#A00444", "#B00444"),
                            (channels["Blessing"], "#A00555", "#B00555")]);
                        try
                        {
                            ChatColours.Update([(channels["Nation"], "#FFFFFF", ""), (channels["MapHorn"], "非法", "#AABBCC")]);
                            throw new InvalidDataException("无效颜色被接受");
                        }
                        catch (InvalidOperationException) { }
                        Console.WriteLine("QA-CHAT-EXTRA-SAVED");
                        continue;
                    }
                    if (action == "drop-hint-colour" && profile == "drop-chat-style")
                    {
                        var channel = ChatColours.Channels.Single(item => item.Key == "DropNotice");
                        ChatColours.Update([(channel, "#A13557", "#203040")]);
                        Console.WriteLine("QA-DROP-COLOUR-SAVED");
                        continue;
                    }

                    if (action == "notice-colours" && profile == "chat-notice-style")
                    {
                        var channels = ChatColours.Channels.ToDictionary(channel => channel.Key);
                        ChatColours.Update([
                            (channels["RedNotice"], "#A13557", ""),
                            (channels["GreenNotice"], "", "#203040"),
                            (channels["BlueNotice"], "#113355", "#557799"),
                        ]);
                        Console.WriteLine("QA-NOTICE-COLOURS-SAVED");
                        continue;
                    }

                    if ((action is "player-commands-save" or "player-commands-check") &&
                        (profile == "player-commands" || profile == "resume-node"))
                    {
                        if (action == "player-commands-save")
                        {
                            foreach (var row in world.GetPlayerCommandSettings())
                                world.UpdatePlayerCommand(row.Name, "验收" + row.Name, row.Name == "ALLOWTRADE" ? (ushort)11 : (ushort)0);
                            try
                            {
                                world.UpdatePlayerCommand("ALLOWTRADE", "MAKE", 0);
                                throw new InvalidOperationException("普通别名覆盖了管理命令");
                            }
                            catch (FormatException) { }
                        }
                        Check.That(world.GetPlayerCommandSettings().All(row =>
                            row.Alias == "验收" + row.Name && row.MinimumRoleLevel == (row.Name == "ALLOWTRADE" ? 11 : 0)),
                            "玩家命令整页保存读回不一致");
                        Console.WriteLine("QA-PLAYER-COMMANDS-SAVED");
                        continue;
                    }

                    if (action == "m2-extra-safe-zones-save" && profile == "m2-extra-safe-zones")
                    {
                        const string newZones = "regression|28|24|2\n";
                        var map = world.GetMapByNameAndInstance("regression");
                        var extra = new System.Drawing.Point(28, 24);
                        Check.That(ExtraMapSafeZones.ReadText().StartsWith(';') && map.GetSafeZone(extra) == null,
                            "空附加安全区不应产生保护");
                        ExtraMapSafeZones.Save(newZones);
                        Check.That(ExtraMapSafeZones.ReadText() == newZones && map.GetSafeZone(extra) == null,
                            "保存未落盘或未重启就改变游戏中安全区");
                        RejectZone("regression|28|24|51");
                        RejectZone("bad-map|28|24|2");
                        RejectZone("regression|5000|5000|0");
                        Check.That(ExtraMapSafeZones.ReadText() == newZones, "验证失败的安全区配置覆盖了原文件");
                        Console.WriteLine("QA-M2-EXTRA-SAFE-SAVED");
                        continue;

                        static void RejectZone(string text)
                        {
                            try { ExtraMapSafeZones.Save(text); }
                            catch (FormatException) { return; }
                            throw new InvalidOperationException("无效的附加安全区配置被保存");
                        }
                    }

                    if (action == "m2-monster-speech-save" && profile == "m2-monster-speech")
                    {
                        string saved = "QaSpeechSpider|Spawn|出现了\nQaSpeechSpider|Attack|开始攻击\nQaSpeechSpider|Death|倒下了\n";
                        Check.That(SmallGameConfigs.ReadMonsterSpeech().StartsWith(';') &&
                            !SmallGameConfigs.TryUpdateMonsterSpeech("QaSpeechSpider|未知时机|错误", out _, out _),
                            "默认配置或非法对白校验失败");
                        Check.That(SmallGameConfigs.TryUpdateMonsterSpeech(saved, out string result, out _), result);
                        Check.That(SmallGameConfigs.ReadMonsterSpeech() == saved &&
                            !SmallGameConfigs.TryUpdateMonsterSpeech("QaSpeechSpider|Spawn|覆盖失败\n错误行", out _, out _) &&
                            SmallGameConfigs.ReadMonsterSpeech() == saved, "非法批次改写了对白文件");
                        Console.WriteLine("QA-M2-MONSTER-SPEECH-SAVED");
                        continue;
                    }

                    if (action == "m2-monster-speech-reload" && profile == "m2-monster-speech")
                    {
                        string path = Path.Combine(Settings.EnvirPath, "MonsterSay.txt");
                        string previous = SmallGameConfigs.ReadMonsterSpeech();
                        File.WriteAllText(path, "QaSpeechSpider|错误|不应生效");
                        Check.That(!SmallGameConfigs.TryUpdateMonsterSpeech(null, out _, out _), "外部错误文件被应用");
                        File.WriteAllText(path, previous.Replace("出现了", "新一轮出现", StringComparison.Ordinal));
                        Check.That(SmallGameConfigs.TryUpdateMonsterSpeech(null, out string result, out _), result);
                        Console.WriteLine("QA-M2-MONSTER-SPEECH-RELOADED");
                        continue;
                    }

                    if (action == "qa-worker-empty" && profile == "monster-worker")
                    {
                        var actor = world.GetCharacterInfo("QaRole001").Player;
                        Check.That(Settings.Multithreaded && actor.Pets.Count == 0 && world.MonsterCount == 0 &&
                            actor.CurrentMap.MonsterCount == 0 && world.MobThreads.All(t => t.ObjectsList.Count == 0),
                            $"怪物移除后队列或计数不符。角色 {actor.Pets.Count}，地图 {actor.CurrentMap.MonsterCount}，世界 {world.MonsterCount}");
                        Console.WriteLine("QA-WORKER-EMPTY");
                        continue;
                    }

                    if (action == "qa-escape-empty" && profile == "et-escape-monsters")
                    {
                        var area = world.GetCharacterInfo("QaRole001").Player.CurrentMap;
                        Check.That(world.MonsterCount == 0 && area.MonsterCount == 0,
                            $"撤场后残留计数，全服 {world.MonsterCount}，本图 {area.MonsterCount}");
                        Console.WriteLine("QA-ESC-EMPTY");
                        continue;
                    }
                    if (action == "m2-player-text-save" && profile == "m2-character-strings")
                    {
                        await world.RunOnMainLoop(() => Scenarios.CheckPlayerStrings(world, afterRestart: false));
                        Console.WriteLine("QA-STR-SAVED");
                        continue;
                    }
                    if (action == "m2-player-text-read" && profile == "resume-node")
                    {
                        Scenarios.CheckPlayerStrings(world, afterRestart: true);
                        Console.WriteLine("QA-STR-REOPENED");
                        continue;
                    }
                    if (action == "balance-edit" && profile == "m2-character-balances" ||
                        action == "balance-restore" && profile == "resume-node")
                    {
                        await Scenarios.VerifyBalanceEditor(world, action == "balance-restore");
                        Console.WriteLine(action == "balance-edit" ? "QA-BALANCE-EDITED" : "QA-BALANCE-REOPENED");
                        continue;
                    }
                    if (profile is "summon-titles" or "resume-node" && action.StartsWith("summons-", StringComparison.Ordinal))
                    {
                        Scenarios.InspectSummons(world, report, action[8..]);
                        Console.WriteLine("QA-SUMMONS-" + action[8..]);
                        continue;
                    }
                    if (profile == "smith-quest" && action.StartsWith("quest-", StringComparison.Ordinal))
                    {
                        Scenarios.InspectQuestPets(world, report, action[6..]);
                        Console.WriteLine("QA-QUEST-OK-" + action[6..]);
                        continue;
                    }
                    if (action == "castle-overview-save" && profile == "castle-overview" ||
                        action == "castle-overview-reopen" && profile == "resume-node")
                    {
                        await Scenarios.VerifyCastleOverview(world, action == "castle-overview-reopen");
                        Console.WriteLine("QA-CASTLE-VIEW-CHECKED");
                        continue;
                    }
                    if (profile is "m2-variable-commit" or "resume-node" && action.StartsWith("m2-vars-", StringComparison.Ordinal))
                    {
                        string operation = action["m2-vars-".Length..];
                        await world.RunOnMainLoop(() => Scenarios.CheckVariableCommit(world, operation));
                        Console.WriteLine("QA-VARS-" + operation);
                        continue;
                    }
                    if (action == "m2-player-number-save" && profile == "m2-character-numbers")
                    {
                        await world.RunOnMainLoop(() => Scenarios.CheckPlayerNumbers(world, afterRestart: false));
                        Console.WriteLine("QA-CHAR-SAVED");
                        continue;
                    }
                    if (action == "m2-player-number-read" && profile == "resume-node")
                    {
                        Scenarios.CheckPlayerNumbers(world, afterRestart: true);
                        Console.WriteLine("QA-CHAR-REOPENED");
                        continue;
                    }
                    if (action == "m2-global-variables-save" && profile == "m2-global-variables")
                    {
                        var rows = ScriptVars.ReadM2GlobalVariables();
                        var number = rows.Single(row => row.Key == "G40");
                        var label = rows.Single(row => row.Key == "A40");
                        Check.That(!ScriptVars.M2GlobalEditing && number.Value == "7" && label.Value == "原值",
                            "默认只读或全局变量快照不符");
                        RequireRejected(() => ScriptVars.SaveM2GlobalVariables([new(number, "9")]),
                            "默认只读时保存成功");

                        ScriptVars.SaveM2GlobalEditing(true);
                        var stale = number with { Value = "6" };
                        RequireRejected(() => ScriptVars.SaveM2GlobalVariables([new(label, "错误保存"), new(stale, "9")]),
                            "过期快照没有拒绝");
                        RequireRejected(() => ScriptVars.SaveM2GlobalVariables([new(label, "错误保存"), new(number, "a9")]),
                            "非法整数没有拒绝");
                        Check.That(ScriptVars.ReadM2GlobalVariables().Single(row => row.Key == "A40").Value == "原值",
                            "失败的批次改变了已验证的行");
                        ScriptVars.SaveM2GlobalVariables([new(number, "9"), new(label, "新说明")]);
                        Console.WriteLine("QA-M2-GLOBAL-SAVED");

                        static void RequireRejected(Action action, string message)
                        {
                            try { action(); }
                            catch (InvalidOperationException) { return; }
                            throw new InvalidOperationException(message);
                        }
                        continue;
                    }
                    if (action == "m2-global-variables-read" && profile == "resume-node")
                    {
                        var rows = ScriptVars.ReadM2GlobalVariables();
                        Check.That(ScriptVars.M2GlobalEditing && rows.Single(row => row.Key == "G40").Value == "9" &&
                            rows.Single(row => row.Key == "A40").Value == "新说明", "全局变量和编辑开关重启读回失败");
                        ScriptVars.SaveM2GlobalEditing(false);
                        Console.WriteLine("QA-M2-GLOBAL-RESTARTED");
                        continue;
                    }

                    if (action == "m2-hint-background-save" && profile == "m2-hint-background")
                    {
                        Check.That(Settings.M2HintBackground.Length == 0 &&
                            Settings.TryNormalizeM2HintBackground(" #2854ab ", out _) &&
                            !Settings.TryNormalizeM2HintBackground("#2854az", out _), "M2 弹出说明颜色默认值或验证失效");
                        Settings.TryNormalizeM2HintBackground("#2854ab", out string color);
                        Settings.ApplySetup(() => Settings.M2HintBackground = color);
                        Console.WriteLine("QA-M2-HINT-SAVED");
                        continue;
                    }
                    if (action == "m2-hint-background-read" && profile == "resume-node")
                    {
                        Check.That(Settings.M2HintBackground == "#2854AB", "M2 弹出说明颜色重启读回不一致");
                        Console.WriteLine("QA-M2-HINT-RESTARTED");
                        continue;
                    }

                    if (action == "bag-layout-wide" && profile == "resume-node")
                    {
                        Settings.ApplySetup(() => Settings.ClientDisplay =
                            Settings.ClientDisplay.WithBagLayout(BagLayoutKind.Wide) with { PlayerBagLayout = false });
                        Console.WriteLine("QA-BAG-LAYOUT-SAVED");
                        continue;
                    }

                    if (action == "script-zone-name-save" && profile == "resume-node")
                    {
                        ScriptZoneName.Save("新区 · 六合");
                        Console.WriteLine("QA-SCRIPT-ZONE-NAME-SAVED");
                        continue;
                    }

                    if (action == "quality-save" && profile == "quality-tables")
                    {
                        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "EquipmentQualityProfile.txt"),
                            EquipmentQualityTables.PathName, overwrite: true);
                        Console.WriteLine("QA-QUALITY-SAVED");
                        continue;
                    }
                    if (action == "quality-switch" && profile == "resume-node" && File.Exists(EquipmentQualityTables.PathName))
                    {
                        var ini = new InIReader(EquipmentQualityTables.PathName);
                        ini.Write("General", "ScriptChance", 0);
                        Console.WriteLine("QA-QUALITY-SWITCHED");
                        continue;
                    }
                    if (action == "elements-save" && profile == "element-rolls")
                    {
                        File.WriteAllText(EquipmentElementRules.PathName, """
                            [General]
                            Tuning=默认值待调
                            Enabled=True
                            MonsterChance=100
                            CommandChance=0
                            ScriptChance=100
                            CriticalPower=150
                            ReflectPower=30
                            FatalPower=40
                            LegacyCombat=True
                            [All]
                            Element7=True
                            Element8=True
                            MaxPoints=8
                            [Weapon]
                            Override=True
                            Element0=True
                            MaxPoints=100
                            [Necklace]
                            Override=True
                            Element1=True
                            Element2=True
                            PickOne=True
                            PointChance=0
                            [Helmet]
                            Override=True
                            Element5=True
                            AttributeChance=0
                            """);
                        int cap = Settings.ClassBaseStats[(byte)MirClass.Warrior].Caps[Stat.CriticalRate];
                        Check.That(cap == 18 && Settings.CriticalRateWeight == 5 && Settings.CriticalDamageWeight == 50,
                            $"默认暴击条件变动 {cap}/{Settings.CriticalRateWeight}/{Settings.CriticalDamageWeight}");
                        Console.WriteLine($"QA 原生暴击上限 {cap}，原配置 {cap * Settings.CriticalRateWeight}%");
                        Console.WriteLine("QA-ELEMENTS-SAVED");
                        continue;
                    }
                    if (action == "elements-switch" && profile == "resume-node")
                    {
                        Check.That(Settings.CriticalRateWeight == 6 && Settings.CriticalDamageWeight == 50,
                            "隔离区原生暴击设置未生效");
                        Console.WriteLine("QA 原生暴击实测权重 6，暴伤权重 50");
                        var ini = new InIReader(EquipmentElementRules.PathName);
                        ini.Write("General", "ScriptChance", 0);
                        ini.Write("General", "CommandChance", 100);
                        Console.WriteLine("QA-ELEMENTS-SWITCHED");
                        continue;
                    }

                    if ((action is "console-on" or "console-off") && profile == "resume-node")
                    {
                        var opts = M2ConsoleOptions.Current;
                        bool enabled = action == "console-on";
                        var desired = enabled ? new M2ConsoleOptions(1, 1, 3, true, true, true, true) :
                            new M2ConsoleOptions(2, 1, 3);
                        Check.That(opts == desired && Settings.GoodsBuyPercent == 175 && Settings.GoodsSellPercent == 80,
                            $"环境读回不一致：{opts}，买入 {Settings.GoodsBuyPercent} 卖出 {Settings.GoodsSellPercent}");
                        M2ConsoleOptions.RateLimit(50, 50);
                        M2ConsoleOptions.RateLimit(51, 50);
                        M2ConsoleOptions.LoginRejected();
                        M2ConsoleOptions.ServerError(new InvalidOperationException("验收私有正文"));
                        var lines = new List<M2ConsoleOptions.Line>();
                        while (M2ConsoleOptions.Take(out var line)) lines.Add(line);
                        if (enabled)
                        {
                            bool One(M2ConsoleOptions.Category g, string marker) =>
                                lines.Count(x => x.Group == g && x.Message.Contains(marker, StringComparison.Ordinal)) == 1;
                            Check.That(One(M2ConsoleOptions.Category.Gm, "@MAKE") &&
                                One(M2ConsoleOptions.Category.Speed, "51") && One(M2ConsoleOptions.Category.Login, "登录被拒绝") &&
                                One(M2ConsoleOptions.Category.Error, "InvalidOperationException") &&
                                lines.Count(x => x.Group == M2ConsoleOptions.Category.Speed) == 1 &&
                                !lines.Any(x => x.Message.Contains("验收木剑") || x.Message.Contains("验收私有正文")),
                                "分类、脱敏或速率阈值错误 " + string.Join("|", lines.Select(x => x.Message)));
                            Console.WriteLine("QA-CONSOLE-ON");
                        }
                        else
                        {
                            Check.That(lines.Count == 0 && opts.BroadcastText(2) == null, "关闭仍有分类消息或在线广播");
                            Console.WriteLine("QA-CONSOLE-OFF");
                        }
                        continue;
                    }
                    if (action == "panel-save" && profile == "auto-panel")
                    {
                        var ini = new InIReader(Path.Combine(Settings.ConfigPath, "AutoPlay.ini"));
                        foreach (var key in new[] { "AllowWindow", "LockSettings", "TabName", "TopGreen", "NoShift" })
                            ini.Write("Panel", key, true);
                        ini.Write("Panel", "ClassicStyle", 1);
                        ini.Write("Panel", "MoveMs", 300);
                        ini.Write("Panel", "AttackMs", 425);
                        ini.Write("Panel", "MagicMs", 305);
                        Console.WriteLine("QA-PANEL-SAVED");
                        continue;
                    }

                    if (profile == "smith-use" && action.StartsWith("use-", StringComparison.Ordinal))
                    {
                        Scenarios.InspectItemUse(world, report, action[4..]);
                        Console.WriteLine("QA-USE-OK-" + action[4..]);
                        continue;
                    }
                    if (action == "potion-presets-save" && profile == "auto-potion-presets")
                    {
                        var ini = new InIReader(Path.Combine(Settings.ConfigPath, "AutoPlay.ini"));
                        ini.Write("Potion", "PresetNames", "PresetLevelPotion，验收大红药");
                        Console.WriteLine("QA-POTION-PRESETS-SAVED");
                        continue;
                    }

                    if ((action == "monster-level-enable" && profile == "monster-level-display") ||
                        (action == "monster-level-disable" && profile == "resume-node"))
                    {
                        var display = new MonsterLevelDisplayRules.Options(action == "monster-level-enable", "{level}级 · {name}");
                        MonsterLevelDisplayRules.Update(display);
                        Check.That(MonsterLevelDisplayRules.Saved == display, "怪物等级显示保存值不一致");
                        Console.WriteLine("QA-MONSTER-LEVEL-SAVED");
                        continue;
                    }

                    if ((action == "status-controls-enable" && profile == "status-controls") ||
                        (action == "status-controls-run-only" && profile == "resume-node"))
                    {
                        var rules = action == "status-controls-enable"
                            ? new StatusControlRules.Options(ParalysisActions.All, AttackMode.Peace)
                            : new StatusControlRules.Options(ParalysisActions.Run, null);
                        StatusControlRules.Update(rules);
                        Check.That(StatusControlRules.Saved == rules, "状态控制整页保存值不一致");
                        Console.WriteLine("QA-STATUS-CONTROLS-SAVED");
                        continue;
                    }

                    if (action == "coordinate-rules-save" && profile == "world-coordinates")
                    {
                        var offline = world.GetCharacterInfo("QaRole001");
                        Check.That(offline != null && offline.Player?.Node == null, "失效坐标用例必须使用离线验收角色");
                        offline!.CurrentMapIndex = -1;
                        offline.BindMapIndex = -1;
                        WorldCoordinateRules.Update(new WorldCoordinateRules.Options(3, 2, "regression", 21, 21));
                        Console.WriteLine("QA-COORDINATES-SAVED");
                        continue;
                    }

                    if (profile == "smith-rent" && action.StartsWith("rent-", StringComparison.Ordinal))
                    {
                        Scenarios.InspectSockets(world, report, action[5..]);
                        Console.WriteLine("QA-RENT-OK-" + action[5..]);
                        continue;
                    }
                    if (profile == "smith-rent" && action == "goods-live")
                    {
                        Scenarios.InspectGoods(world, report);
                        Console.WriteLine("QA-GOODS-OK-live");
                        continue;
                    }
                    if (action == "shop-description-save" && profile == "shop-description")
                    {
                        var first = world.GameShopList.Single(item => item.GIndex == 1);
                        var second = world.GameShopList.Single(item => item.GIndex == 2);
                        GameShopDescriptions.Update(true, first, "甲组药水\n仅比奇活动使用");
                        GameShopDescriptions.Update(true, second, "乙组药水说明");
                        Console.WriteLine("QA-SHOP-DESCRIPTION-SAVED");
                        continue;
                    }

                    if (action == "robot-schedules-save" && profile == "m2-robot-schedules")
                    {
                        string draft = File.ReadAllText(Path.Combine(Settings.EnvirPath, "QaRobotDraft.txt")).ReplaceLineEndings("\n");
                        var settings = new RobotScheduleSettings(true, draft);
                        settings.Save();
                        Check.That(RobotScheduleSettings.Read() == settings, "Robot 整页保存后读回不一致");
                        try
                        {
                            new RobotScheduleSettings(true, "#AutoRun NPC SEC 0 @公告\n[@公告]\n#ACT\nBREAK").Save();
                            throw new InvalidOperationException("错误的 Robot 秒数没有拒绝");
                        }
                        catch (FormatException) { }
                        Check.That(RobotScheduleSettings.Read() == settings, "Robot 校验错误覆盖了存档");
                        Console.WriteLine("QA-ROBOT-SAVED");
                        continue;
                    }

                    if (action == "qmission-save" && profile == "et-login")
                    {
                        string draft = File.ReadAllText(Path.Combine(Settings.EnvirPath, "QaMissionDraft.txt"));
                        var settings = new QuestMissionSettings(true, "主线任务", draft);
                        settings.Save();
                        var saved = QuestMissionSettings.Read();
                        Check.That(saved.Enabled && saved.Pages == settings.Pages &&
                            saved.Script.ReplaceLineEndings().TrimEnd() == draft.ReplaceLineEndings().TrimEnd(), "QMission 配置保存回读不一致");
                        try
                        {
                            (settings with { Pages = "缺失任务页" }).Save();
                            throw new InvalidOperationException("QMission 保存了缺失的任务页");
                        }
                        catch (FormatException) { }
                        Check.That(QuestMissionSettings.Read() == saved, "QMission 无效保存改变了原文件");
                        Console.WriteLine("QA-MISSION-SAVED");
                        continue;
                    }

                    if (action == "chat-bans-seed" && profile == "m2-chat-ban-list")
                    {
                        File.WriteAllText("QaChatBanFixture", "true");
                        var first = world.GetCharacterInfo("QaRole001");
                        var second = world.GetCharacterInfo("QaRole002");
                        Check.That(first != null && second != null, "禁言验收缺角色");
                        ChatBanStore.Set(first!.Index, DateTime.UtcNow.AddMinutes(2));
                        ChatBanStore.Set(second!.Index, DateTime.UtcNow.AddMinutes(2));
                        var preview = ChatBanStore.Preview();
                        Check.That(preview.Count == 2 && ChatBanStore.Preview().SequenceEqual(preview), "预检修改或遗漏了禁言");
                        ChatBanStore.Set(second.Index, DateTime.UtcNow.AddMinutes(4));
                        Check.That(ChatBanStore.Clear(preview) == 1 && ChatBanStore.Preview().Single().CharacterId == second.Index,
                            "旧预检未精确清除，或清除了续期的禁言");
                        Console.WriteLine("QA-CHAT-BANS-PREVIEW-CHECKED");
                        continue;
                    }

                    if (action == "chat-bans-clear" && profile == "resume-node" && File.Exists("QaChatBanFixture"))
                    {
                        var preview = ChatBanStore.Preview();
                        var second = world.GetCharacterInfo("QaRole002");
                        Check.That(preview.Count == 1 && preview[0].CharacterId == second?.Index, "续期禁言停服之后未读回");
                        Check.That(ChatBanStore.Clear(preview) == 1 && ChatBanStore.Preview().Count == 0,
                            "确认后未清除预检中的禁言");
                        Console.WriteLine("QA-CHAT-BANS-CLEARED");
                        continue;
                    }

                    var configuration = action switch
                    {
                        "qfunction" => Envir.ConfigurationReload.QFunction,
                        "qmanage" => Envir.ConfigurationReload.QManage,
                        "qmission" => Envir.ConfigurationReload.QuestMission,
                        "robot-schedules" => Envir.ConfigurationReload.RobotSchedules,
                        _ => throw new InvalidOperationException("隔离服不认可该控制指令")
                    };
                    world.ReloadConfiguration(configuration);
                }
                var messages = MessageQueue.Instance.MessageLog;
                while (messages.TryDequeue(out var message)) Console.Write(message);
                while (MessageQueue.Instance.ChatLog.TryDequeue(out _)) { }
                while (MessageQueue.Instance.DebugLog.TryDequeue(out _)) { }
                if (!world.Running) throw new InvalidOperationException("隔离服内部循环停止");
                if (!ready && world.NetworkListening)
                {
                    string endpoint = world.GetActiveEndpoints().Game;
                    VerifyEndpoint(endpoint, listener);
                    // 同一节点可多次重启。先关闭文件再发布，上一轮的读取者不会阻塞本轮。
                    string marker = $"ready-{launchId}.json";
                    File.WriteAllText(marker + ".tmp", $"{runId}:{Environment.ProcessId}:{endpoint}");
                    File.Move(marker + ".tmp", marker);
                    ready = true;
                }
                if (sample++ % 10 == 0)
                {
                    process.Refresh();
                    int connections;
                    lock (world.Connections) connections = world.Connections.Count;
                    await measurement.WriteLineAsync(JsonSerializer.Serialize(new
                    {
                        Utc = DateTimeOffset.UtcNow, process.PrivateMemorySize64, process.WorkingSet64,
                        Connections = connections, Envir.LastRunTime, Envir.LastRealCount
                    }));
                }
                await Task.WhenAny(control, Task.Delay(500));
            }
        }
        finally
        {
            if (profile == "persist-close" && world.AccountList.Count == 2)
            {
                world.AccountList.Single(a => a.AccountID == "QaAccount001").Gold = Fixture.StartingGold + 37;
                // 故障限于清场视图，不更改真实待保存的角色集合。
                world.CharacterList.Add(null!);
            }
            world.Stop();
            if (profile == "script-load") Scenarios.RestartScripts(world, report);
            if (profile is "names" or "resume-node") Scenarios.InspectNames(world, report);
            if (profile is "sessions" or "resume-node") Scenarios.InspectSessionRoster(world, report);
            if (profile.StartsWith("archive-", StringComparison.Ordinal) || profile == "resume-node")
                Scenarios.InspectRoleProbe(world, report);
            if (profile == "persist-live" && !world.Saving && !world.Running && !world.NetworkListening &&
                typeof(Envir).GetProperty("ConsoleSaveAlert")?.GetValue(null) is "")
                Console.WriteLine("QA-STOP-OK");
            if (profile == "worker-fresh")
            {
                Settings.ApplySetup(() => { Settings.Multithreaded = true; Settings.ThreadLimit = 2; });
                File.WriteAllText("QaWorkerSettings", "scheduled");
                File.AppendAllText(Path.Combine(report, "检查.txt"),
                    (File.ReadAllLines("Configs/Setup.ini").Any(s => s.Trim().Equals("Multithreaded=True",
                        StringComparison.OrdinalIgnoreCase)) ? "通过 " : "失败 ") + "保存" + Environment.NewLine);
            }
            while (MessageQueue.Instance.MessageLog.TryDequeue(out var message)) Console.Write(message);
            var accounts = world.AccountList.OrderBy(account => account.AccountID).Select(account => new
            {
                account.AccountID, account.Gold, account.Credit,
                Storage = account.Storage.Where(item => item != null).Select(item => new { item.UniqueID, item.ItemIndex, item.Count }),
                Characters = account.Characters.Select(role => new
                {
                    role.Name, role.Level, role.GuildIndex,
                    Mail = role.Mail.Select(mail => new { mail.Message, mail.Collected, mail.Gold,
                        Items = mail.Items.Select(item => new { item.UniqueID, item.ItemIndex, item.Count }) }),
                    Items = role.Inventory.Concat(role.Equipment).Where(item => item != null)
                        .Select(item => new { item.UniqueID, item.ItemIndex, item.Count })
                })
            });
            await File.WriteAllTextAsync(Path.Combine(report, $"server-{port}-accounts.json"), JsonSerializer.Serialize(accounts));
            errorLog.Close();
        }
    }
}
