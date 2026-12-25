using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;

namespace Regression;

internal static class Pressure
{
    public static async Task<string> Run(string root, string evidence, int actors, int seconds, CancellationToken token)
    {
        string log = Path.Combine(evidence, "压力");
        await using var lab = new Lab(root, log);
        await lab.Start(Lab.FirstPort, token, $"load-{actors}");
        var bots = new ConcurrentDictionary<int, Bot>();
        var latencies = new ConcurrentQueue<double>();
        var incidents = new ConcurrentQueue<string>();
        long actions = 0;
        int moves = 0, attacks = 0, pickups = 0, conversations = 0, disconnects = 0;
        var started = new Stopwatch();
        using var clock = CancellationTokenSource.CreateLinkedTokenSource(token);

        try
        {
            // Establish sessions one at a time on the common loopback source address.
            for (int id = 1; id <= actors; id++)
            {
                bots[id] = await Scenarios.Join(id, Lab.FirstPort, false, token);
                if (id % 10 == 0)
                    await Task.WhenAll(bots.Values.Select(bot => bot.Ping(token)));
            }
            Check.That(bots.Count == actors, $"仅 {bots.Count} 个角色进图");
            Console.WriteLine($"{actors} 机器人已进图，正式计时 {seconds} 秒");
            await File.WriteAllTextAsync(Path.Combine(log, "开始.json"),
                JsonSerializer.Serialize(new { Actors = actors, Seconds = seconds, Utc = DateTimeOffset.UtcNow }), token);
            started.Start();

            clock.CancelAfter(TimeSpan.FromSeconds(seconds));
            await Task.WhenAll(bots.Keys.Order().Select(Act).Append(RecordProgress()));
        }
        finally
        {
            foreach (var bot in bots.Values) bot.Dispose();
            await lab.Stop();
        }

        string snapshot = Path.Combine(log, $"server-{Lab.FirstPort}-accounts.json");
        using var state = JsonDocument.Parse(await File.ReadAllTextAsync(snapshot, token));
        var accounts = state.RootElement.EnumerateArray().ToArray();
        long gold = accounts.Sum(account => account.GetProperty("Gold").GetInt64());
        long credit = accounts.Sum(account => account.GetProperty("Credit").GetInt64());
        var items = accounts.SelectMany(account => account.GetProperty("Storage").EnumerateArray()
            .Concat(account.GetProperty("Characters").EnumerateArray().SelectMany(role => role.GetProperty("Items").EnumerateArray())))
            .ToArray();
        int duplicateIds = items.GroupBy(item => item.GetProperty("UniqueID").GetUInt64()).Count(group => group.Count() > 1);
        int swords = items.Where(item => item.GetProperty("ItemIndex").GetInt32() == Fixture.Sword)
            .Sum(item => item.GetProperty("Count").GetInt32());
        int errorLines = File.ReadLines(Path.Combine(log, $"server-{Lab.FirstPort}-errors.log")).Count();
        errorLines += File.ReadLines(Path.Combine(log, $"server-{Lab.FirstPort}-stderr.log")).Count(line => !string.IsNullOrWhiteSpace(line));
        var logs = File.ReadLines(Path.Combine(log, $"server-{Lab.FirstPort}.log"));
        var exceptions = logs.Where(line => line.Contains("System.", StringComparison.Ordinal) &&
            line.Contains("Exception", StringComparison.Ordinal)).Distinct().ToArray();
        var memory = File.ReadLines(Path.Combine(log, $"server-{Lab.FirstPort}-metrics.jsonl")).Select(line =>
        {
            using var doc = JsonDocument.Parse(line);
            return doc.RootElement.GetProperty("PrivateMemorySize64").GetInt64();
        }).ToArray();
        double[] elapsed = latencies.Order().ToArray();
        double p95 = elapsed.Length == 0 ? 0 : elapsed[(int)Math.Ceiling(elapsed.Length * 0.95) - 1];
        var summary = new
        {
            Actors = actors, WallSeconds = started.Elapsed.TotalSeconds, Actions = actions,
            Moves = moves, Attacks = attacks, Pickups = pickups, Conversations = conversations,
            KeepAliveP95Ms = Math.Round(p95, 2), KeepAliveMaxMs = elapsed.LastOrDefault(),
            KeepAlivesOver500Ms = elapsed.Count(time => time > 500), Disconnects = disconnects,
            StartingPrivateBytes = memory.FirstOrDefault(), EndingPrivateBytes = memory.LastOrDefault(),
            PeakPrivateBytes = memory.DefaultIfEmpty().Max(), AccountCount = accounts.Length,
            Gold = gold, ExpectedGold = actors * Fixture.StartingGold, Credit = credit, ExpectedCredit = 0,
            SeedEquipment = swords, ExpectedEquipment = actors, DuplicateIds = duplicateIds,
            ServerErrors = errorLines, LogExceptions = exceptions, Incidents = incidents.ToArray()
        };
        await File.WriteAllTextAsync(Path.Combine(log, "压力统计.json"),
            JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }), token);
        string result = $"{actors} 角色，{actions} 次行动，P95 {p95:F1} ms，掉线 {disconnects}，服务端错误 {errorLines}，金币 {gold}，元宝 {credit}，木剑 {swords}，重复编号 {duplicateIds}";
        Check.That(started.Elapsed.TotalSeconds >= seconds && accounts.Length == actors && gold == actors * Fixture.StartingGold &&
            credit == 0 && swords == actors && duplicateIds == 0 && disconnects == 0 && errorLines == 0 &&
            exceptions.Length == 0 && incidents.IsEmpty && elapsed.Length > 0 && p95 <= 500, result);
        return result;

        async Task RecordProgress()
        {
            try
            {
                while (!clock.IsCancellationRequested)
                {
                    string json = JsonSerializer.Serialize(new
                    {
                        Utc = DateTimeOffset.UtcNow, Actors = actors, Seconds = seconds,
                        Elapsed = started.Elapsed.TotalSeconds, Actions = Interlocked.Read(ref actions),
                        Disconnects = Volatile.Read(ref disconnects), Samples = latencies.Count
                    });
                    string progress = Path.Combine(log, "运行进度.json");
                    await File.WriteAllTextAsync(progress + ".tmp", json, clock.Token);
                    File.Move(progress + ".tmp", progress, overwrite: true);
                    await Task.Delay(TimeSpan.FromSeconds(30), clock.Token);
                }
            }
            catch (OperationCanceledException) when (clock.IsCancellationRequested) { }
        }

        async Task Act(int id)
        {
            var bot = bots[id];
            var random = new Random(20261224 + id);
            // Each role has its own random stream and a bounded command rate.
            while (!clock.Token.IsCancellationRequested)
            {
                try
                {
                    switch (random.Next(5))
                    {
                        case 0: case 1:
                            await bot.Walk((MirDirection)random.Next(8), clock.Token);
                            Interlocked.Increment(ref moves);
                            break;
                        case 2:
                            await bot.Attack((MirDirection)random.Next(8), clock.Token);
                            Interlocked.Increment(ref attacks);
                            break;
                        case 3:
                            await bot.PickUp(clock.Token);
                            Interlocked.Increment(ref pickups);
                            break;
                        default:
                            var npc = bot.Npcs.Values.FirstOrDefault();
                            if (npc != null)
                            {
                                await bot.Call(npc.ObjectID, clock.Token);
                                Interlocked.Increment(ref conversations);
                            }
                            break;
                    }
                    latencies.Enqueue(await bot.Ping(clock.Token));
                    Interlocked.Increment(ref actions);
                    await Task.Delay(random.Next(650, 1900), clock.Token);
                }
                catch (OperationCanceledException) when (clock.Token.IsCancellationRequested) { return; }
                catch (Exception error) when (error is IOException or System.Net.Sockets.SocketException or TimeoutException)
                {
                    Interlocked.Increment(ref disconnects);
                    incidents.Enqueue($"{DateTimeOffset.UtcNow:O} {bot.Name} {error.Message}");
                    return;
                }
                catch (Exception error)
                {
                    incidents.Enqueue($"{DateTimeOffset.UtcNow:O} {bot.Name} {error.Message}");
                    return;
                }
            }
        }
    }
}
