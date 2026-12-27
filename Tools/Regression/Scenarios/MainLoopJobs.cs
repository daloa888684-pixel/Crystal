using System.Reflection;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1411, "M2 操作排到主循环，改过的数据库不被存回旧的")]
    public static async Task<string> MainLoopJobs(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "M2排队");
        await using (var sample = new Lab(root, report))
            await sample.Start(Lab.FirstPort, token, "storage-MainLoop");
        string[] rows = await File.ReadAllLinesAsync(Path.Combine(report, "M2排队.txt"), token);
        Check.That(rows.Length == 7 && rows.All(row => row.StartsWith("通过", StringComparison.Ordinal)), string.Join("；", rows));
        return "停服时当场做，开服时在主循环里做，出错会回给界面；没改过的金币和元宝不写回；开服时改的数据库自动存盘后还在，重新开服读到新的";
    }

    internal static void RulesMainLoop(Envir world, string report) => CheckMainLoop(world, report).GetAwaiter().GetResult();

    private static async Task CheckMainLoop(Envir world, string report)
    {
        var rows = new List<string>();
        var editor = Envir.Edit;
        const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        // 引擎里没有这个入口时按没有排队处理，方便拿旧版本对照。
        var entry = typeof(Envir).GetMethod("RunOnMainLoop", inside);
        Task Queue(Action work)
        {
            if (entry != null) return (Task)entry.Invoke(world, [work])!;
            work();
            return Task.CompletedTask;
        }

        await Run("停服时当场做", async () =>
        {
            int thread = 0;
            var task = Queue(() => thread = Environment.CurrentManagedThreadId);
            Check.That(task.IsCompleted && thread != 0, "没有当场执行");
            await task;
        });
        await Run("只提交改过的框", () =>
        {
            var role = new CharacterInfo { Name = "QaRole", Level = 10, AccountInfo = new AccountInfo { Gold = 1000, Credit = 50 } };
            var shown = M2BasicText.Read(role);
            role.AccountInfo.Gold = 5000; // 打开窗口以后又收到了钱
            role.AccountInfo.Credit = 80;
            M2BasicProfile.Apply(role, shown, shown with { Level = "20" });
            Check.That(role.Level == 20 && role.AccountInfo.Gold == 5000 && role.AccountInfo.Credit == 80, "没改的金币元宝被写回去了");
            bool refused = false;
            try { M2BasicProfile.Apply(role, shown, shown with { Gold = "1" }); }
            catch (InvalidOperationException) { refused = true; }
            Check.That(refused && role.AccountInfo.Gold == 5000, "余额变过还照旧改掉了");
            M2BasicProfile.Apply(role, M2BasicText.Read(role), M2BasicText.Read(role) with { Gold = "7" });
            Check.That(role.AccountInfo.Gold == 7, "改金币没有生效");
            return Task.CompletedTask;
        });

        world.Start();
        try
        {
            Check.That(SpinWait.SpinUntil(() => world.NetworkListening, 60000), "服务端没有启动");
            await Run("开服时在主循环里做", async () =>
            {
                int first = 0, second = 0, here = Environment.CurrentManagedThreadId;
                await Queue(() => first = Environment.CurrentManagedThreadId);
                await Queue(() => second = Environment.CurrentManagedThreadId);
                Check.That(first == second && first != here && first != 0, "没有排到主循环");
                bool failed = false;
                try { await Queue(() => throw new InvalidOperationException("QA")); }
                catch (InvalidOperationException error) when (error.Message == "QA") { failed = true; }
                Check.That(failed && world.Running, "出错没有回给界面");
            });
            await Run("改过的数据库不被存回旧的", async () =>
            {
                Check.That(editor.LoadDB(), "编辑区没有读到世界库");
                uint old = world.ItemInfoList[0].Price;
                editor.ItemInfoList[0].Price = old + 777;
                editor.SaveDB();
                for (ulong ticks = 4321; ticks < 4324; ticks++)
                {
                    await Queue(() =>
                    {
                        world.RespawnTick.CurrentTickcounter = ticks;
                        typeof(Envir).GetMethod("SaveWorldOnTick", inside)!.Invoke(world, null);
                    });
                    Check.That(editor.LoadDB() && editor.ItemInfoList[0].Price == old + 777, "改的价格被存回旧的");
                    Check.That(editor.RespawnTick.CurrentTickcounter >= ticks, "刷怪计数没有存下来");
                }
                Envir.SaveMapClimate(world.MapInfoList[0].Index, LightSetting.Night, world.MapInfoList[0].WeatherParticles);
                Check.That(editor.LoadDB() && editor.ItemInfoList[0].Price == old + 777 && editor.MapInfoList[0].Light == LightSetting.Night,
                    "改天气把价格存回旧的");
                world.DragonInfo.MonsterName = "QaDragon";
                world.SaveDB();
                Check.That(editor.LoadDB() && editor.ItemInfoList[0].Price == old + 777 && editor.DragonInfo.MonsterName == "QaDragon",
                    "赤龙设置没有存下，或者把价格存回旧的");
                editor.ItemInfoList[0].Price = old + 778;
                editor.SaveDB();
                Check.That(editor.LoadDB() && editor.ItemInfoList[0].Price == old + 778 && editor.DragonInfo.MonsterName == "QaDragon",
                    "再改数据库时丢了赤龙设置");
            });
        }
        finally { world.Stop(); }
        await Run("停服后当场做", async () =>
        {
            Check.That(!world.Running, "没有停服");
            bool done = false;
            await Queue(() => done = true);
            Check.That(done, "没有执行");
        });
        await Run("停服后改库再存赤龙设置", () =>
        {
            Check.That(editor.LoadDB(), "编辑区没有读到世界库");
            uint old = editor.ItemInfoList[0].Price;
            editor.ItemInfoList[0].Price = old + 9;
            editor.SaveDB();
            world.DragonInfo.MonsterName = "QaStopped";
            world.SaveDB();
            Check.That(editor.LoadDB() && editor.ItemInfoList[0].Price == old + 9 && editor.DragonInfo.MonsterName == "QaStopped",
                "停服后存赤龙设置，把刚改的数据库存回旧的");
            world.DragonInfo.MonsterName = "QaAgain";
            editor.ItemInfoList[0].Price = old + 10;
            editor.SaveDB();
            Check.That(editor.LoadDB() && editor.ItemInfoList[0].Price == old + 10 && editor.DragonInfo.MonsterName == "QaAgain",
                "停服后再改数据库，丢了赤龙设置");
            return Task.CompletedTask;
        });
        await Run("重新开服读到新的", () =>
        {
            uint price = editor.ItemInfoList[0].Price;
            Check.That(world.LoadDB() && world.ItemInfoList[0].Price == price, "没有读到改过的库");
            world.ItemInfoList[0].Price = price + 1;
            world.SaveDB();
            Check.That(editor.LoadDB() && editor.ItemInfoList[0].Price == price + 1, "重新读库以后应当恢复整库存盘");
            return Task.CompletedTask;
        });
        File.WriteAllLines(Path.Combine(report, "M2排队.txt"), rows);

        async Task Run(string name, Func<Task> work)
        {
            try { await work(); rows.Add("通过 " + name); }
            catch (Exception error) { rows.Add($"失败 {name} {error.Message}"); }
        }
    }
}
