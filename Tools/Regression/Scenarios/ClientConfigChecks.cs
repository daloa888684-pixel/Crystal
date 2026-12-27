using Client.MirNetwork;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1502, "客户端配置保存")]
    public static async Task<string> VerifyClientConfig(string root, string evidence, CancellationToken token)
    {
        string dir = Path.Combine(evidence, "客户端配置");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "AutoPlay.ini");
        var reports = new List<string>();
        var diagnostic = InIReader.Diagnostic;
        InIReader.Diagnostic = reports.Add;
        InIReader.MergeOnSave = true;
        try
        {
            File.WriteAllLines(file, ["[大号]", "LowHPPercent=30", "", "[小号]", "LowHPPercent=20"]);
            var first = new InIReader(file);
            var second = new InIReader(file);
            first.Write("大号", "LowHPPercent", 60);
            second.Write("小号", "LowHPPercent", 25);
            second.Write("小号", "Radius", 9);
            var now = new InIReader(file);
            Check.That(now.ReadExisting("大号", "LowHPPercent") == "60", "同时打开时，另一个角色刚存的设置被改回去了");
            Check.That(now.ReadExisting("小号", "LowHPPercent") == "25" && now.ReadExisting("小号", "Radius") == "9", "自己的设置没有存上");
            Check.That(File.ReadAllText(file + ".bak").Contains("LowHPPercent=30") ||
                       File.ReadAllText(file + ".bak").Contains("LowHPPercent=60"), "没有留下上一份");

            DateTime stamp = File.GetLastWriteTimeUtc(file);
            await Task.Delay(30, token);
            second.Write("小号", "Radius", 9);
            Check.That(File.GetLastWriteTimeUtc(file) == stamp, "内容没变也重写了一遍");

            string before = File.ReadAllText(file);
            using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var late = new InIReader(file);
                Check.That(late.Unreadable, "一直读不出来，没有认出来");
                Check.That(late.ReadInt32("大号", "LowHPPercent", 5) == 5, "读不出来时没有用默认值");
            }
            Check.That(File.ReadAllText(file) == before, "读不出来时用默认值盖掉了原来的文件");

            var holder = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Task release = Task.Run(async () => { await Task.Delay(150, token); holder.Dispose(); }, token);
            var retried = new InIReader(file);
            await release;
            Check.That(!retried.Unreadable && retried.ReadExisting("大号", "LowHPPercent") == "60", "短时间被占用，没有再读一次");
            Check.That(reports.Count == 1 && !reports[0].Contains("LowHPPercent=60"), $"提示应当只有一条，实际 {reports.Count}");

            // 一直写不进去：每一项都存一次，也不能把调用的人停住；能写以后要补上。
            string locked = Path.Combine(dir, "Locked.ini");
            File.WriteAllLines(locked, ["[A]", "K0=旧"]);
            InIReader.RetryNow();
            var busy = new InIReader(locked);
            using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 70; i++) busy.Write("A", "K" + i, "新" + i);
                for (int i = 0; i < 5; i++) _ = new InIReader(locked).ReadString("A", "没有" + i, "默认");
                Check.That(clock.ElapsedMilliseconds < 3000, $"存不上时停了 {clock.ElapsedMilliseconds} 毫秒");
            }
            InIReader.RetryNow();
            busy.Write("A", "K70", "新70");
            var healed = new InIReader(locked);
            Check.That(healed.ReadExisting("A", "K0") == "新0" && healed.ReadExisting("A", "K69") == "新69" && healed.ReadExisting("A", "K70") == "新70",
                "能写以后没有把前面的补上");
            reports.Clear();

            string fresh = Path.Combine(dir, "KeyBinds.ini");
            var created = new InIReader(fresh);
            created.Write("Guide", "01", "说明");
            Check.That(File.ReadAllLines(fresh).SequenceEqual(["[Guide]", "01=说明"]) && !File.Exists(fresh + ".bak"), "第一次建文件不对");
            Check.That(Directory.GetFiles(dir, "*.tmp").Length == 0, "留下了临时文件");

            InIReader.MergeOnSave = false;
            var plain = new InIReader(fresh);
            plain.Write("Guide", "02", "二");
            Check.That(File.ReadAllLines(fresh).Contains("02=二") && !File.Exists(fresh + ".bak"), "没有打开时，原来的写法变了");
        }
        finally
        {
            InIReader.MergeOnSave = false;
            InIReader.Diagnostic = diagnostic;
        }

        Check.That(Network.CanDial("127.0.0.1", 7000) && Network.CanDial("a.example", 65535) &&
                   !Network.CanDial("", 7000) && !Network.CanDial(" ", 7000) && !Network.CanDial(null, 7000) &&
                   !Network.CanDial("127.0.0.1", 0) && !Network.CanDial("127.0.0.1", 65536) &&
                   !Network.CanDial("127.0.0.1", -1), "服务器地址和端口的检查不对");

        return "两边同时保存只改自己动过的项，留上一份，没变就不重写；读不出来不会盖掉原文件，短时间占用会再读；地址和端口先检查";
    }
}
