using System.Diagnostics;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1443, "换天日期的开服等待和原件保护")]
    public static async Task<string> StartupDailyDate(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "日期读档");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-StartupDailyDate");
        var rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        Check.That(rows.Length == 2 && rows.All(r => r.StartsWith("通过 ")), string.Join("，", rows));
        return "持续占用保留原件并停止开服，等候中恢复后读到原日期";
    }

    internal static void RulesStartupDailyDate(Envir world, string report)
    {
        const string path = "Server.MirDailyDate.txt";
        Settings.Multithreaded = false;
        typeof(Envir).GetField("StatusPortEnabled", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(world, false);
        var thread = typeof(Envir).GetField("_thread", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var rows = new List<string>();
        world.AccountList.Add(new AccountInfo { Index = ++world.NextAccountID, AccountID = "QaDayStart", Gold = 375 });
        world.SaveAccounts();
        string today = DateTime.UtcNow.Date.ToString("yyyy-MM-dd");
        File.WriteAllText(path, today);
        byte[] account = File.ReadAllBytes(Envir.AccountPath);
        void Start()
        {
            world.Start();
            Check.That(SpinWait.SpinUntil(() => thread.GetValue(world) == null || world.NetworkListening,
                TimeSpan.FromSeconds(15)), "开服超时");
        }
        RecordContinuity(rows, "持续占用", () =>
        {
            try
            {
                using (HoldVariableBatchFile(path))
                {
                    var watch = Stopwatch.StartNew();
                    Start();
                    string message = world.SaveAlert;
                    Check.That(!world.Running && !world.NetworkListening && message.Contains(path) &&
                        !message.Contains("请恢复") && message.Contains("被占用"), "开服状态或提示错误 " + message);
                    Check.That(watch.ElapsedMilliseconds is >= 500 and <= 10000, "等待时间不对");
                    world.SaveAccounts();
                    Check.That(world.SaveAlert == message, "拦停后的提示变了");
                }
                Check.That(File.ReadAllText(path) == today && File.ReadAllBytes(Envir.AccountPath).SequenceEqual(account),
                    "日期或账号原件变了");
            }
            finally { if (world.Running) world.Stop(); }
        });
        RecordContinuity(rows, "等候中解除", () =>
        {
            using var hold = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
            var release = Task.Run(() => { Thread.Sleep(400); hold.Dispose(); });
            try
            {
                Start();
                Check.That(world.NetworkListening && world.Running && world.SaveAlert.Length == 0 &&
                    world.AccountList.Single().Gold == 375 && release.IsCompleted, "未等候日期文件或账号未恢复 " + world.SaveAlert);
                long batch = (long)typeof(Envir).GetField("dailyDateBatch", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(world)!;
                Check.That(batch == -1, "今天的记录未读回");
            }
            finally { release.GetAwaiter().GetResult(); world.Stop(); }
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
