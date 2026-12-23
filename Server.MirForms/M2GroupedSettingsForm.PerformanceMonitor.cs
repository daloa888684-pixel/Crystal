using System.Diagnostics;
using Server.MirEnvir;

namespace Server;

internal sealed partial class M2GroupedSettingsForm
{
    private void AddPerformanceMonitorPage()
    {
        var tab = Page("运行监测", "实时采样，每秒刷新。调整怪物处理参数请切回「怪物处理与线程」。");
        var status = Metric("PerformanceListen");
        var players = Metric("PerformanceOnline");
        var monsters = Metric("PerformanceMonsters");
        var workers = Metric("PerformanceWorkers");
        var workingSet = Metric("PerformanceWorkingSet");
        var managedMemory = Metric("PerformanceManagedMemory");
        var processThreads = Metric("PerformanceProcessThreads");

        M2OptionLayout.ArrangePage(tab,
            [
                M2OptionLayout.Group("游戏与连接", ("监听状态", status), ("在线角色", players), ("场景怪物", monsters)),
                M2OptionLayout.Group("怪物处理", ("已初始化线程组数", workers))
            ],
            [
                M2OptionLayout.Group("M2 进程资源", ("工作集", workingSet), ("托管堆", managedMemory),
                    ("进程线程数", processThreads))
            ]);

        var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) =>
        {
            if (!tab.Visible) return;

            using var process = Process.GetCurrentProcess();
            var world = Envir.Main;
            status.Text = world.NetworkListening ? "监听中" : "未监听";
            players.Text = world.PlayerCount.ToString();
            monsters.Text = world.MonsterCount.ToString();
            workers.Text = world.Running ? world.MobThreads.Count(worker => worker != null).ToString() : "未启动";
            workingSet.Text = $"{Environment.WorkingSet / 1048576d:0.0} MiB";
            managedMemory.Text = $"{GC.GetTotalMemory(false) / 1048576d:0.0} MiB";
            processThreads.Text = process.Threads.Count.ToString();
        };
        tab.VisibleChanged += (_, _) =>
        {
            if (tab.Visible) timer.Start();
            else timer.Stop();
        };
        Disposed += (_, _) => timer.Dispose();
    }

    private static Label Metric(string name) => new()
    {
        Name = name, Text = "等待采样", AutoSize = true, TextAlign = ContentAlignment.MiddleLeft
    };
}
